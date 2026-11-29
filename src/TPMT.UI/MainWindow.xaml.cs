using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using TPMT.Core.Interop;
using TPMT.Core.Logging;
using TPMT.Core.Service;
using TPMT.UI.Services;
using TPMT.UI.Views;

namespace TPMT.UI;

public partial class MainWindow : Window
{
    private readonly Dictionary<string, UserControl> _pages = new();
    private HwndSource? _dropSource;
    private DropAgentHost? _dropAgent;
    private string _current = "NavLaunch";

    public MainWindow()
    {
        InitializeComponent();
        Width = Math.Min(Math.Max(MinWidth, App.Settings.WindowWidth), SystemParameters.WorkArea.Width);
        Height = Math.Min(Math.Max(MinHeight, App.Settings.WindowHeight), SystemParameters.WorkArea.Height);
        SizeChanged += (_, _) => AdaptLayout();
        Loaded += OnLoaded;
        SourceInitialized += (_, _) => EnableDrop();
        Closing += (_, _) =>
        {
            App.Settings.WindowWidth = RestoreBounds.Width;
            App.Settings.WindowHeight = RestoreBounds.Height;
            App.Settings.Save();
        };
        Application.Current.Exit += (_, _) => App.Broker?.Dispose();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ElevationBanner.Visibility = App.IsElevated ? Visibility.Collapsed : Visibility.Visible;
        ElevationPill.Visibility = App.IsElevated ? Visibility.Collapsed : Visibility.Visible;
        ElevationText.Text = App.IsElevated ? "管理员模式" : "普通权限";
        ElevationDot.Fill = (Brush)FindResource(App.IsElevated ? "SuccessBrush" : "WarningBrush");

        AdaptLayout();
        UpdateServiceState();
        MaybeOfferServiceInstall();
        switch (App.InitialPage.ToLowerInvariant())
        {
            case "files": NavFiles.IsChecked = true; break;
            case "log": NavLog.IsChecked = true; break;
            case "settings": NavSettings.IsChecked = true; break;
            default: Navigate("NavLaunch"); break;
        }
    }

    private async void MaybeOfferServiceInstall()
    {
        if (!App.IsElevated || App.Settings.ServicePromptShown) return;
        var state = ServiceControl.Query(out _, out _);
        if (state != TpmtServiceState.NotInstalled) return;

        App.Settings.ServicePromptShown = true;
        App.Settings.Save();

        var result = MessageBox.Show(
            "TPMT 需要以 LocalSystem 身份常驻的代理服务，才能：\n" +
            "· 让提权启动在界面关闭后依然可用\n" +
            "· 以 TrustedInstaller / SYSTEM 身份在桌面启动程序\n\n" +
            "是否立即安装并启动代理服务？",
            "TPMT", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        var exe = ServiceControl.LocateBrokerExecutable();
        if (exe == null)
        {
            SetStatus("未找到 TPMT.Broker.exe，无法安装服务", true);
            return;
        }

        SetStatus("正在安装代理服务…");
        var ok = await Task.Run(() => ServiceControl.Install(exe, out var error));
        UpdateServiceState();
        if (ok)
        {
            App.Broker.Reconnect();
            SetStatus("代理服务已安装并启动");
        }
        else
        {
            SetStatus("代理服务安装失败，请查看日志或在设置中重试", true);
        }
    }

    private void StartDropAgent()
    {
        _dropAgent = new DropAgentHost(this, PageHost);
        _dropAgent.PathDropped += path =>
        {
            if (PageHost.Content is FileManagerView view) view.HandleDroppedPath(path);
        };
        _dropAgent.Start();
    }

    private void EnableDrop()
    {
        if (_dropSource != null) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        DropSupport.Enable(hwnd);
        _dropSource = HwndSource.FromHwnd(hwnd);
        _dropSource?.AddHook(DropHook);
    }

    private IntPtr DropHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WindowBridge.WmCopyData && WindowBridge.IsTextMessage(lParam))
        {
            var text = WindowBridge.ReadText(lParam);
            if (!string.IsNullOrEmpty(text)) _dropAgent?.Handle(text);
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == DropSupport.WmDropFiles)
        {
            try
            {
                var path = DropSupport.FirstPath(wParam);
                if (!string.IsNullOrEmpty(path))
                {
                    if (PageHost.Content is FileManagerView view)
                    {
                        view.HandleDroppedPath(path);
                        TpmtLog.Info("收到拖放：" + path);
                    }
                    else
                    {
                        TpmtLog.Info("收到拖放但当前不在文件管理页：" + path);
                    }
                }
            }
            finally
            {
                DropSupport.Finish(wParam);
            }

            handled = true;
        }

        return IntPtr.Zero;
    }

    private void AdaptLayout()
    {
        if (SidebarColumn == null) return;
        SidebarColumn.Width = new GridLength(ActualWidth < 1080 ? 200 : 236);
    }

    private void UpdateServiceState()
    {
        var state = ServiceControl.Query(out _, out _);
        switch (state)
        {
            case TpmtServiceState.Running:
                ServiceStateText.Text = "运行中";
                ServiceDot.Fill = (Brush)FindResource("SuccessBrush");
                break;
            case TpmtServiceState.Stopped:
                ServiceStateText.Text = "已停止";
                ServiceDot.Fill = (Brush)FindResource("WarningBrush");
                break;
            case TpmtServiceState.NotInstalled:
                ServiceStateText.Text = "未安装";
                ServiceDot.Fill = (Brush)FindResource("TertiaryLabel");
                break;
            default:
                ServiceStateText.Text = state.ToString();
                ServiceDot.Fill = (Brush)FindResource("TertiaryLabel");
                break;
        }

        SetStatus(App.Broker?.ModeName switch
        {
            "系统服务" => "代理：系统服务（SYSTEM 常驻）",
            "本地代理" => "代理：本地进程（关闭后无法执行提权启动）",
            _ => App.IsElevated ? "代理未就绪" : "普通权限 · 只读"
        });
    }

    public void SetStatus(string text, bool error = false)
    {
        StatusText.Text = text;
        StatusDot.Fill = (Brush)FindResource(error ? "DangerBrush" : "SuccessBrush");
    }

    private void Navigate(string key)
    {
        if (!_pages.TryGetValue(key, out var page))
        {
            page = key switch
            {
                "NavFiles" => new FileManagerView(),
                "NavLog" => new LogView(),
                "NavSettings" => new SettingsView(),
                _ => new LaunchView()
            };
            _pages[key] = page;
            if (page is FileManagerView files)
                files.TargetChanged += path => _dropAgent?.SetTargetText(path);
        }

        PageHost.Content = page;
        _current = key;
        if (page is IPageAware aware) aware.OnShown();
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        if (sender is RadioButton button) Navigate(button.Name);
    }

    private void NavSettings_Click(object sender, RoutedEventArgs e) => NavSettings.IsChecked = true;

    private void Elevation_Click(object sender, RoutedEventArgs e)
    {
        if (!App.IsElevated) RestartElevated();
        else NavSettings.IsChecked = true;
    }

    private void RestartElevated_Click(object sender, RoutedEventArgs e) => RestartElevated();

    public void RequestElevation() => RestartElevated();

    private void RestartElevated()
    {
        if (App.IsElevated) return;
        if (MessageBox.Show("将以管理员身份重新启动 TPMT，是否继续？", "TPMT",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        if (App.TryRelaunchElevated()) Close();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _dropAgent?.Dispose();
        base.OnClosing(e);
    }
}

public interface IPageAware
{
    void OnShown();
}