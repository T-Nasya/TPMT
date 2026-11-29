using System;
using System.Linq;
using System.Text;
using System.Threading;
using TPMT.Core.Broker;
using TPMT.Core.Logging;
using TPMT.Core.Service;

namespace TPMT.Broker;

internal static class Program
{
    private static int Main(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        LegacyCleanup.Run();
        var first = args.Length > 0 ? args[0].ToLowerInvariant() : "";

        if (first == "--full-worker")
        {
            if (args.Length < 2)
            {
                Console.WriteLine("缺少结果文件路径");
                return 2;
            }

            return FullWorker.Run(args[1]);
        }

        switch (first)
        {
            case "--service":
                ServiceRuntime.Run();
                return 0;

            case "--console":
                return RunConsole();

            case "--selftest":
                return SelfTest.Run();

            case "--install":
            {
                var exe = Environment.ProcessPath ?? "";
                var ok = ServiceControl.Install(exe, out var error);
                Console.WriteLine(ok ? "服务安装并启动成功" : "失败：" + error);
                return ok ? 0 : 1;
            }

            case "--start":
            {
                var ok = ServiceControl.Start(out var error);
                Console.WriteLine(ok ? "服务已启动" : "失败：" + error);
                return ok ? 0 : 1;
            }

            case "--stop":
            {
                var ok = ServiceControl.Stop(out var error);
                Console.WriteLine(ok ? "服务已停止" : "失败：" + error);
                return ok ? 0 : 1;
            }

            case "--uninstall":
            {
                var ok = ServiceControl.Uninstall(out var error);
                Console.WriteLine(ok ? "服务已卸载" : "失败：" + error);
                return ok ? 0 : 1;
            }

            case "--pipe-test":
            {
                var client = new BrokerClient();
                for (var i = 0; i < 3; i++)
                {
                    var response = client.Ping(3000);
                    Console.WriteLine("ping " + (i + 1) + "：ok=" + response.Ok +
                                      " mode=" + response.ServiceMode + " msg=" + response.Message +
                                      (string.IsNullOrEmpty(response.Error) ? "" : " err=" + response.Error));
                    Thread.Sleep(200);
                }
                return 0;
            }

            case "--status":
            {
                var state = ServiceControl.Query(out var pid, out var error);
                Console.WriteLine("状态=" + state + " PID=" + pid + (string.IsNullOrEmpty(error) ? "" : " 错误=" + error));
                return 0;
            }

            default:
                PrintHelp();
                return 0;
        }
    }

    private static int RunConsole()
    {
        TpmtPaths.EnsureDirectories();
        Console.WriteLine("TPMT Broker 控制台模式（Session " + Core.Security.TokenService.CurrentSessionId + "）");
        using var host = new BrokerHost(null, false);
        using var server = new BrokerServer(host);
        server.Start();
        Console.WriteLine("管道 " + TpmtPaths.PipeName + " 已就绪，按 Ctrl+C 退出。");

        var wait = new ManualResetEventSlim();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            wait.Set();
        };
        wait.Wait();
        return 0;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("TPMT Broker —— Trantor Permission Management Tool 代理程序");
        Console.WriteLine();
        Console.WriteLine("  --service     作为 Windows 服务运行（由 SCM 调用）");
        Console.WriteLine("  --console     控制台模式，供调试使用");
        Console.WriteLine("  --install     安装并启动服务（需要管理员）");
        Console.WriteLine("  --start       启动服务");
        Console.WriteLine("  --stop        停止服务");
        Console.WriteLine("  --uninstall   卸载服务");
        Console.WriteLine("  --status      查看服务状态");
        Console.WriteLine("  --selftest    运行能力自检");
        Console.WriteLine("  --pipe-test   测试与常驻代理服务的命名管道通信");
    }
}