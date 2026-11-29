using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TPMT.Core.Logging;
using TPMT.Core.Security;
using TPMT.Core.Service;
using TPMT.UI.Services;

namespace TPMT.UI;

public partial class App : Application
{
    public static UiSettings Settings { get; private set; } = new();
    public static UiBroker Broker { get; private set; } = null!;
    public static bool IsElevated { get; private set; }
    public static string Version => "1.0.0";
    public static string InitialPage { get; private set; } = "launch";
    public static string? ScreenshotPath { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();

        if (args.Contains("--drop-agent"))
        {
            var index = Array.IndexOf(args, "--drop-agent");
            long handle = index + 1 < args.Length && long.TryParse(args[index + 1], out var parsed) ? parsed : 0;
            var agent = new DropAgentWindow(new IntPtr(handle));
            MainWindow = agent;
            agent.Show();
            return;
        }

        Settings = UiSettings.Load();
        IsElevated = TokenService.IsCurrentProcessElevated();

        TpmtLog.Info("TPMT UI 启动 · 提权=" + IsElevated + " · Session=" + TokenService.CurrentSessionId);

        if (!IsElevated && Settings.AutoElevate &&
            !args.Contains("--no-elevate") && !args.Contains("--restarted"))
        {
            if (TryRelaunchElevated())
            {
                Shutdown();
                return;
            }
        }

        if (IsElevated) LegacyMigration.Run();
        Broker = UiBroker.Create();
        if (IsElevated) LegacyCleanup.Run();
        InitialPage = args.FirstOrDefault(a => a.StartsWith("--page=", StringComparison.OrdinalIgnoreCase))?[7..] ?? "launch";
        ScreenshotPath = args.FirstOrDefault(a => a.StartsWith("--screenshot=", StringComparison.OrdinalIgnoreCase))?["--screenshot=".Length..];

        var window = new MainWindow();
        MainWindow = window;
        window.Show();

        if (!string.IsNullOrEmpty(ScreenshotPath))
        {
            window.Dispatcher.BeginInvoke(new Action(async () =>
            {
                await System.Threading.Tasks.Task.Delay(1400);
                try { SaveScreenshot(window, ScreenshotPath!); }
                catch (Exception ex) { TpmtLog.Error("截图失败：" + ex); }
                Shutdown();
            }), DispatcherPriority.Background);
        }
    }

    private static void SaveScreenshot(Window window, string path)
    {
        if (window.Content is not FrameworkElement content) return;
        var width = (int)Math.Max(1, content.ActualWidth);
        var height = (int)Math.Max(1, content.ActualHeight);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = System.IO.File.Create(path);
        encoder.Save(stream);
    }

    public static bool TryRelaunchElevated()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;

            var psi = new ProcessStartInfo { UseShellExecute = true, Verb = "runas" };
            if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            {
                var dll = Path.Combine(AppContext.BaseDirectory, "TPMT.dll");
                psi.FileName = exe;
                psi.Arguments = Quote(dll) + " --restarted";
            }
            else
            {
                psi.FileName = exe;
                psi.Arguments = "--restarted";
            }

            Process.Start(psi);
            TpmtLog.Info("已请求以管理员身份重新启动");
            return true;
        }
        catch (Exception ex)
        {
            TpmtLog.Warn("请求提权失败（用户取消或 UAC 不可用）：" + ex.Message);
            return false;
        }
    }

    private static string Quote(string value) => "\"" + value + "\"";

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        TpmtLog.Error("未处理异常：" + e.Exception);
        MessageBox.Show(e.Exception.Message, "TPMT 出现异常", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}