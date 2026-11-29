using System;
using System.Text;
using TPMT.Core.Logging;
using TPMT.Core.Security;

namespace TPMT.Core.Broker;

/// <summary>服务端与本地进程共用的一套操作实现。</summary>
public sealed class BrokerHost : IDisposable
{
    public bool ServiceMode { get; }

    public BrokerHost(string? dataDir = null, bool serviceMode = false)
    {
        ServiceMode = serviceMode;
    }

    public BrokerResponse Handle(BrokerRequest request, int callerPid)
    {
        try
        {
            switch (request.Op)
            {
                case "ping":
                    return new BrokerResponse
                    {
                        Ok = true,
                        ServiceMode = ServiceMode,
                        Elevated = TokenService.IsCurrentProcessElevated(),
                        Version = typeof(BrokerHost).Assembly.GetName().Version?.ToString() ?? "1.0.0",
                        BuildId = TpmtPaths.BuildId,
                        Message = "TPMT Broker 就绪"
                    };

                case "launch":
                {
                    if (request.Launch == null) return Fail("缺少启动参数");
                    if (request.Launch.CallerPid <= 0) request.Launch.CallerPid = callerPid;
                    var result = ProcessLauncher.Launch(request.Launch);
                    return new BrokerResponse
                    {
                        Ok = result.Ok,
                        Error = result.Error,
                        Warning = result.Warning,
                        LaunchResult = result
                    };
                }

                case "acl":
                {
                    if (request.Acl == null) return Fail("缺少权限参数");
                    var permission = PermissionService.Apply(request.Acl);
                    return new BrokerResponse
                    {
                        Ok = permission.Ok,
                        Error = permission.Error,
                        Warning = permission.Warning,
                        Permission = permission
                    };
                }

                case "processes":
                    return new BrokerResponse { Ok = true, Processes = ProcessInventory.Snapshot() };

                case "log":
                    return new BrokerResponse { Ok = true, Log = TpmtLog.Tail(500) };

                case "diagnose":
                {
                    var report = new StringBuilder();
                    var self = TokenService.DescribeCurrent();
                    report.AppendLine("代理身份：" + self.Display + "　完整性：" + self.Integrity +
                                      "　会话：" + TokenService.CurrentSessionId);
                    report.AppendLine("已提权：" + (TokenService.IsCurrentProcessElevated() ? "是" : "否") +
                                      "　服务模式：" + (ServiceMode ? "是" : "否"));
                    report.AppendLine();

                    using (var system = TokenService.Acquire(ElevationMode.System, 0, out var systemError, out var systemSource))
                    {
                        report.AppendLine("SYSTEM 令牌：" + (system != null
                            ? "可用（" + systemSource + "）"
                            : "失败：" + systemError));
                    }

                    var tiPid = TokenService.EnsureTrustedInstaller(out var tiError);
                    report.AppendLine("TrustedInstaller 进程：" + (tiPid > 0 ? "PID " + tiPid : "不可用：" + tiError));
                    if (tiPid > 0)
                    {
                        using var ti = TokenService.Acquire(ElevationMode.TrustedInstaller, 0, out var tiTokenError, out var tiSource);
                        report.AppendLine("TrustedInstaller 令牌：" + (ti != null
                            ? "可用（" + tiSource + "）"
                            : "失败：" + tiTokenError));
                    }
                    else
                    {
                        report.AppendLine("TrustedInstaller 令牌：未测试");
                    }

                    return new BrokerResponse { Ok = true, Log = report.ToString() };
                }

                default:
                    return Fail("未知操作：" + request.Op);
            }
        }
        catch (Exception ex)
        {
            TpmtLog.Error("Broker 处理 " + request.Op + " 失败：" + ex);
            return Fail(ex.Message);
        }
    }

    private static BrokerResponse Fail(string message) => new() { Ok = false, Error = message };

    public void Dispose()
    {
    }
}