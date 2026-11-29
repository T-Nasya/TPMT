using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TPMT.Core.Interop;
using TPMT.Core.Logging;
using TPMT.Core.Security;

namespace TPMT.Core.Broker;

/// <summary>命名管道服务端。仅允许管理员连接后执行写操作。</summary>
public sealed class BrokerServer : IDisposable
{
    private readonly BrokerHost _host;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;

    public BrokerServer(BrokerHost host, string? pipeName = null)
    {
        _host = host;
        _pipeName = pipeName ?? TpmtPaths.PipeName;
    }

    public void Start()
    {
        _loop = Task.Run(LoopAsync);
        TpmtLog.Info("Broker 管道服务已启动：" + _pipeName);
    }

    private async Task LoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = new NamedPipeServerStream(_pipeName, PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync(_cts.Token).ConfigureAwait(false);
                _ = Task.Run(() => HandleAsync(pipe));
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                TpmtLog.Warn("管道监听异常：" + ex.Message);
                try { pipe?.Dispose(); } catch { }
                await Task.Delay(800).ConfigureAwait(false);
            }
        }
    }

    private async Task HandleAsync(NamedPipeServerStream pipe)
    {
        using (pipe)
        {
            try
            {
                var clientPid = GetClientPid(pipe);
                var authorized = IsAuthorized(clientPid);
                using var reader = new StreamReader(pipe, new UTF8Encoding(false), false, 4096, true);
                using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, true) { AutoFlush = true };

                var line = await reader.ReadLineAsync().ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(line))
                {
                    await writer.WriteLineAsync(Serialize(new BrokerResponse { Ok = false, Error = "空请求" })).ConfigureAwait(false);
                    return;
                }

                BrokerRequest? request;
                try { request = JsonSerializer.Deserialize<BrokerRequest>(line, BrokerJson.Options); }
                catch (Exception ex)
                {
                    await writer.WriteLineAsync(Serialize(new BrokerResponse { Ok = false, Error = "协议解析失败：" + ex.Message })).ConfigureAwait(false);
                    return;
                }

                if (request == null)
                {
                    await writer.WriteLineAsync(Serialize(new BrokerResponse { Ok = false, Error = "无效请求" })).ConfigureAwait(false);
                    return;
                }

                if (!authorized && request.Op is not ("ping" or "list" or "log"))
                {
                    await writer.WriteLineAsync(Serialize(new BrokerResponse
                    {
                        Ok = false,
                        Error = "该操作需要管理员权限，请以管理员身份运行 TPMT。"
                    })).ConfigureAwait(false);
                    return;
                }

                var response = _host.Handle(request, clientPid);
                await writer.WriteLineAsync(Serialize(response)).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // 客户端提前断开（超时或退出）时无需告警
                TpmtLog.Debug("管道连接已关闭：" + ex.Message);
            }
        }
    }

    private static string Serialize(BrokerResponse response)
        => JsonSerializer.Serialize(response, BrokerJson.Options);

    private static int GetClientPid(NamedPipeServerStream pipe)
    {
        try
        {
            var handle = pipe.SafePipeHandle.DangerousGetHandle();
            if (Native.GetNamedPipeClientProcessId(handle, out var pid)) return (int)pid;
        }
        catch { }
        return 0;
    }

    private static bool IsAuthorized(int pid)
    {
        if (pid <= 0) return false;
        var proc = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (proc == IntPtr.Zero) return false;
        try
        {
            if (!Native.OpenProcessToken(proc, Native.TOKEN_QUERY, out var token)) return false;
            using (token)
            {
                var identity = TokenService.Describe(token);
                if (!identity.Elevated && !identity.IsSystem) return false;
                return identity.IsSystem || TokenService.IsTokenMemberOf(token, Tokens.AdministratorsSid);
            }
        }
        finally { Native.CloseHandle(proc); }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _loop?.Wait(1500); } catch { }
        _cts.Dispose();
    }
}
