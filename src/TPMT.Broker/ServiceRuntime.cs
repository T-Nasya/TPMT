using System;
using TPMT.Core.Broker;
using TPMT.Core.Logging;
using TPMT.Core.Service;

namespace TPMT.Broker;

/// <summary>以 Windows 服务方式运行（LocalSystem），提供提权启动与内核级保护。</summary>
internal static class ServiceRuntime
{
    public static void Run()
    {
        TpmtServiceHost.Run(() =>
        {
            TpmtPaths.EnsureDirectories();
            var host = new BrokerHost(null, true);
            var server = new BrokerServer(host);
            server.Start();
            return new Composite(server, host);
        });
    }

    private sealed class Composite : IDisposable
    {
        private readonly BrokerServer _server;
        private readonly BrokerHost _host;

        public Composite(BrokerServer server, BrokerHost host)
        {
            _server = server;
            _host = host;
        }

        public void Dispose()
        {
            try { _server.Dispose(); } catch { }
            try { _host.Dispose(); } catch { }
        }
    }
}
