using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using TPMT.Core.Interop;

namespace TPMT.UI;

/// <summary>以用户（中等完整性）身份接收资源管理器拖放，再转发给提权主窗口。</summary>
public partial class DropAgentWindow : Window
{
    private readonly IntPtr _target;
    private HwndSource? _source;
    private IntPtr _hwnd;
    private DispatcherTimer? _watch;

    public DropAgentWindow(IntPtr target)
    {
        InitializeComponent();
        _target = target;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;

        WindowBridge.MakeDropOverlay(_hwnd);
        WindowBridge.SetOwner(_hwnd, _target);

        _source = HwndSource.FromHwnd(_hwnd);
        _source?.AddHook(WndProc);

        WindowBridge.SendText(_target, _hwnd, "READY;" + _hwnd.ToInt64());

        _watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _watch.Tick += (_, _) => { if (!WindowBridge.IsAlive(_target)) Close(); };
        _watch.Start();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WindowBridge.WmCopyData && WindowBridge.IsTextMessage(lParam))
        {
            var text = WindowBridge.ReadText(lParam);
            if (text != null && text.StartsWith("TEXT;", StringComparison.Ordinal))
            {
                Label.Text = text[5..];
                handled = true;
            }
        }

        return IntPtr.Zero;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
        {
            Label.Text = paths[0];
            WindowBridge.SendText(_target, _hwnd, "PATH;" + paths[0]);
        }

        e.Handled = true;
    }
}
