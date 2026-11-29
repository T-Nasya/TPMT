using System;
using System.Threading;
using TPMT.Core.Broker;
using TPMT.Core.Logging;
using TPMT.Core.Models;
using TPMT.Core.Security;
using TPMT.Core.Service;

namespace TPMT.UI.Services;

/// <summary>界面与代理层之间的门面：优先使用系统服务，其次本地代理，最后只读。</summary>
public sealed class UiBroker : IDisposable
{
    private readonly BrokerClient _client = new();
    private BrokerHost? _local;
    private readonly object _gate = new();
    private bool _serviceRestarted;

    public bool UseService { get; private set; }
    public bool Elevated { get; private set; }
    public string ModeName => UseService ? "系统服务" : _local != null ? "本地代理" : "只读";

    public static UiBroker Create()
    {
        var broker = new UiBroker { Elevated = TokenService.IsCurrentProcessElevated() };

        // 服务探测：冷启动时服务可能还在初始化，重试一次
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                var ping = broker._client.Ping(2500);
                if (ping.Ok)
                {
                    broker.UseService = true;
                    // 服务进程可能是旧构建，重启一次以加载当前版本
                    if (broker.Elevated && !string.Equals(ping.BuildId, TpmtPaths.BuildId, StringComparison.Ordinal))
                        broker.UpgradeService();
                    return broker;
                }
            }
            catch { }
            Thread.Sleep(250);
        }

        if (broker.Elevated)
        {
            try
            {
                broker._local = new BrokerHost(null, false);
            }
            catch (Exception ex)
            {
                TpmtLog.Warn("本地代理初始化失败：" + ex.Message);
            }
        }

        TpmtLog.Info("代理模式：" + (broker.UseService ? "系统服务"
            : broker._local != null ? "本地进程" : "只读"));
        return broker;
    }

    /// <summary>服务构建号与当前程序不一致时，重启服务以加载最新二进制。</summary>
    private void UpgradeService()
    {
        try
        {
            TpmtLog.Warn("代理服务构建号不一致，正在重启服务以加载新版本");
            ServiceControl.Stop(out _);
            ServiceControl.Start(out var startError);
            for (var i = 0; i < 12; i++)
            {
                var ping = _client.Ping(800);
                if (ping.Ok)
                {
                    TpmtLog.Info("代理服务已更新：" + ping.BuildId);
                    return;
                }
                Thread.Sleep(300);
            }
            TpmtLog.Error("代理服务重启后仍不可用：" + startError);
        }
        catch (Exception ex)
        {
            TpmtLog.Error("重启代理服务异常：" + ex.Message);
        }
    }

    /// <summary>服务端若仍为旧版本并拒绝管理员客户端，自动重启服务并重试一次。</summary>
    private BrokerResponse? CallService(Func<BrokerResponse?> action)
    {
        var response = action();
        if (response == null || response.Ok || !Elevated || _serviceRestarted) return response;
        if (response.Error == null || !response.Error.Contains("以管理员身份运行")) return response;

        _serviceRestarted = true;
        TpmtLog.Warn("代理服务拒绝了管理员客户端，正在重启服务以加载新版本");
        ServiceControl.Stop(out _);
        ServiceControl.Start(out var startError);
        for (var i = 0; i < 10; i++)
        {
            if (_client.Ping(800).Ok) break;
            Thread.Sleep(300);
        }
        if (!string.IsNullOrEmpty(startError))
        {
            TpmtLog.Error("重启代理服务失败：" + startError);
            return response;
        }
        return action() ?? response;
    }

    /// <summary>服务安装/启动后重新探测，切换到服务模式。</summary>
    public void Reconnect()
    {
        try
        {
            if (_client.Ping(1200).Ok)
            {
                UseService = true;
                lock (_gate)
                {
                    _local?.Dispose();
                    _local = null;
                }
            }
        }
        catch { }
    }

    public BrokerResponse Launch(LaunchRequest request)
    {
        // 若界面启动时服务尚未就绪，发起提权操作前再探测一次
        if (!UseService && _local != null) Reconnect();
        if (UseService) return CallService(() => _client.Launch(request)) ?? Error("代理无响应");

        var result = ProcessLauncher.Launch(request);
        if (!result.Ok && (request.Mode == "TrustedInstaller" || request.Mode == "System"))
        {
            result.Error = (result.Error ?? "启动失败") +
                           "（提示：当前未连接 TPMT 代理服务；SYSTEM / TrustedInstaller 启动需要以 LocalSystem 运行的服务支持会话切换，请在「设置」中启动服务。）";
        }
        return new BrokerResponse { Ok = result.Ok, Error = result.Error, LaunchResult = result, Message = result.Warning };
    }

    public BrokerResponse SetPermissions(PermissionSpec spec)
    {
        if (!UseService && _local != null) Reconnect();
        if (UseService) return CallService(() => _client.SetPermissions(spec)) ?? Error("代理无响应");

        var result = PermissionService.Apply(spec);
        return new BrokerResponse { Ok = result.Ok, Error = result.Error, Warning = result.Warning, Permission = result };
    }

    public BrokerResponse Processes()
    {
        if (UseService) return _client.Processes() ?? Error("代理无响应");
        return new BrokerResponse { Ok = true, Processes = ProcessInventory.Snapshot() };
    }

    public BrokerResponse Diagnose()
    {
        if (UseService)
        {
            var response = CallService(() => _client.Diagnose()) ?? Error("代理无响应");
            if (!response.Ok && response.Error != null && response.Error.Contains("未知操作"))
            {
                return new BrokerResponse
                {
                    Ok = true,
                    Log = "代理服务正在运行旧版本，无法执行诊断。\n\n" +
                          "请在「设置」中先点击「停止」，再点击「启动」，让服务加载新版本后重试。"
                };
            }
            return response;
        }
        if (_local != null) return _local.Handle(new BrokerRequest { Op = "diagnose" }, Environment.ProcessId);
        return Error("需要管理员权限才能运行诊断。");
    }

    public string ReadLog() => UseService
        ? (_client.Log()?.Log ?? TpmtLog.Tail(400))
        : TpmtLog.Tail(400);

    private static BrokerResponse Error(string message) => new() { Ok = false, Error = message };

    public void Dispose()
    {
        lock (_gate)
        {
            _local?.Dispose();
            _local = null;
        }
    }
}