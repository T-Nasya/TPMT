using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using TPMT.Core.Interop;
using TPMT.Core.Logging;
using TPMT.Core.Models;
using TPMT.Core.Security;
using TPMT.UI.Views;

namespace TPMT.UI.Services;

/// <summary>管理中等完整性的拖放代理窗口：启动、定位、转发路径。</summary>
public sealed class DropAgentHost : IDisposable
{
    private readonly Window _owner;
    private readonly ContentControl _pages;
    private readonly DispatcherTimer _timer;
    private IntPtr _agent;
    private DateTime _lastLaunch = DateTime.MinValue;

    public event Action<string>? PathDropped;

    public DropAgentHost(Window owner, ContentControl pages)
    {
        _owner = owner;
        _pages = pages;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => Update();
    }

    public void Start()
    {
        _timer.Start();
        EnsureAgent();
    }

    public void Handle(string message)
    {
        if (message.StartsWith("READY;", StringComparison.Ordinal) &&
            long.TryParse(message[6..], out var handle))
        {
            _agent = new IntPtr(handle);
            TpmtLog.Info("拖放代理已就绪：hwnd=0x" + _agent.ToString("X"));
            Update();
        }
        else if (message.StartsWith("PATH;", StringComparison.Ordinal))
        {
            PathDropped?.Invoke(message[5..]);
        }
    }

    public void SetTargetText(string path) =>
        Send("TEXT;" + (string.IsNullOrEmpty(path) ? "拖放文件或文件夹到此处" : path));

    private void EnsureAgent()
    {
        if (_agent != IntPtr.Zero) return;
        if ((DateTime.UtcNow - _lastLaunch).TotalSeconds < 5) return;
        _lastLaunch = DateTime.UtcNow;

        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe)) return;

        var ownerHandle = new WindowInteropHelper(_owner).Handle;
        if (ownerHandle == IntPtr.Zero) return;

        var explorer = TokenService.FindProcessIds("explorer.exe",
            (int)TokenService.ActiveConsoleSessionId).FirstOrDefault();

        var outcome = ProcessLauncher.Launch(new LaunchRequest
        {
            Mode = explorer > 0 ? "Process" : "CurrentUser",
            SourcePid = explorer,
            FileName = exe,
            Arguments = "--drop-agent " + ownerHandle.ToInt64(),
            Wait = false
        });

        if (outcome.Ok) TpmtLog.Info("拖放代理已启动：PID=" + outcome.Pid);
        else TpmtLog.Warn("拖放代理启动失败：" + outcome.Error);
    }

    private void Update()
    {
        if (_agent == IntPtr.Zero)
        {
            EnsureAgent();
            return;
        }

        if (_pages.Content is not FileManagerView view || !view.IsVisible ||
            _owner.WindowState == WindowState.Minimized)
        {
            WindowBridge.Hide(_agent);
            return;
        }

        var zone = view.DropTarget;
        if (zone.ActualWidth <= 0 || zone.ActualHeight <= 0) return;

        var topLeft = zone.PointToScreen(new Point(0, 0));
        var bottomRight = zone.PointToScreen(new Point(zone.ActualWidth, zone.ActualHeight));
        var width = (int)(bottomRight.X - topLeft.X);
        var height = (int)(bottomRight.Y - topLeft.Y);
        if (width <= 0 || height <= 0) return;

        // 目标区域滚动出视野时隐藏代理
        var ownerTop = _owner.PointToScreen(new Point(0, 0)).Y;
        var ownerBottom = _owner.PointToScreen(new Point(0, _owner.ActualHeight)).Y;
        if (topLeft.Y < ownerTop + 44 || bottomRight.Y > ownerBottom - 28)
        {
            WindowBridge.Hide(_agent);
            return;
        }

        WindowBridge.ShowAt(_agent, (int)topLeft.X, (int)topLeft.Y, width, height);
    }

    private void Send(string message)
    {
        if (_agent == IntPtr.Zero) return;
        WindowBridge.SendText(_agent, IntPtr.Zero, message);
    }

    public void Dispose()
    {
        _timer.Stop();
        WindowBridge.Close(_agent);
        _agent = IntPtr.Zero;
    }
}