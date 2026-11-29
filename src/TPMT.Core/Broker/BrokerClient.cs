using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using TPMT.Core.Logging;
using TPMT.Core.Models;
using TPMT.Core.Security;

namespace TPMT.Core.Broker;

public sealed class BrokerClient
{
    private readonly string _pipeName;

    public BrokerClient(string? pipeName = null) => _pipeName = pipeName ?? TpmtPaths.PipeName;

    public BrokerResponse Ping(int timeoutMs = 1500)
    {
        return Call(new BrokerRequest { Op = "ping" }, timeoutMs) ?? new BrokerResponse { Ok = false, Error = "代理无响应" };
    }

    public bool IsAvailable(int timeoutMs = 1200)
    {
        try { return Ping(timeoutMs).Ok; }
        catch { return false; }
    }

    public BrokerResponse? Call(BrokerRequest request, int timeoutMs = 180000)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            pipe.Connect(Math.Max(300, Math.Min(timeoutMs, 5000)));

            using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, true) { AutoFlush = true };
            using var reader = new StreamReader(pipe, new UTF8Encoding(false), false, 4096, true);

            writer.WriteLine(JsonSerializer.Serialize(request, BrokerJson.Options));
            writer.Flush();

            // PipeStream 不支持 ReadTimeout / WriteTimeout，改用异步读取 + 等待实现超时控制
            var readTask = reader.ReadLineAsync();
            if (!readTask.Wait(timeoutMs))
            {
                _ = readTask.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                return new BrokerResponse { Ok = false, Error = "等待代理响应超时" };
            }

            var line = readTask.Result;
            if (string.IsNullOrEmpty(line)) return new BrokerResponse { Ok = false, Error = "代理返回空响应" };
            return JsonSerializer.Deserialize<BrokerResponse>(line, BrokerJson.Options);
        }
        catch (Exception ex)
        {
            return new BrokerResponse { Ok = false, Error = "无法连接 TPMT 代理服务：" + ex.Message };
        }
    }

    public BrokerResponse? Launch(LaunchRequest request) => Call(new BrokerRequest { Op = "launch", Launch = request }, Math.Max(10000, request.WaitTimeoutMs + 5000));

    public BrokerResponse? Processes() => Call(new BrokerRequest { Op = "processes" }, 30000);

    public BrokerResponse? SetPermissions(PermissionSpec spec) =>
        Call(new BrokerRequest { Op = "acl", Acl = spec }, 180000);

    public BrokerResponse? Log() => Call(new BrokerRequest { Op = "log" }, 10000);

    public BrokerResponse? Diagnose() => Call(new BrokerRequest { Op = "diagnose" }, 60000);
}