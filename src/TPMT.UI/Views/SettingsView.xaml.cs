using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TPMT.Core.Logging;
using TPMT.Core.Service;

namespace TPMT.UI.Views;

public partial class SettingsView : UserControl, IPageAware
{
    public SettingsView()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateState();
    }

    public void OnShown() => UpdateState();

    private void UpdateState()
    {
        AutoElevateToggle.IsChecked = App.Settings.AutoElevate;
        DataDirText.Text = TpmtPaths.DataDir;
        var state = ServiceControl.Query(out var pid, out var error);
        ServiceChipText.Text = state switch
        {
            TpmtServiceState.Running => "运行中",
            TpmtServiceState.Stopped => "已停止",
            TpmtServiceState.NotInstalled => "未安装",
            TpmtServiceState.StartPending => "启动中",
            TpmtServiceState.StopPending => "停止中",
            _ => "未知"
        };
        var brushKey = state == TpmtServiceState.Running ? "SuccessBrush"
            : state == TpmtServiceState.Stopped ? "WarningBrush" : "TextMuted";
        ServiceChipText.Foreground = (Brush)FindResource(brushKey);
        ServicePidText.Text = pid > 0 ? "PID " + pid : (string.IsNullOrEmpty(error) ? "" : error);
        InstallButton.Content = state == TpmtServiceState.NotInstalled ? "安装并启动" : "重新安装";

        InstallButton.IsEnabled = App.IsElevated;
        StartButton.IsEnabled = App.IsElevated;
        StopButton.IsEnabled = App.IsElevated;
        UninstallButton.IsEnabled = App.IsElevated;

        if (!App.IsElevated)
        {
            ServiceDesc.Text = "当前为普通权限，无法安装或控制系统服务。请点击「以管理员身份重启」后再操作。";
            ServiceChipText.Text = "需要管理员";
            ServiceChipText.Foreground = (Brush)FindResource("WarningBrush");
        }
        else
        {
            ServiceDesc.Text = "代理服务以 LocalSystem 身份常驻运行，负责令牌复制与会话切换，让提权启动在 TPMT 界面关闭后依然可用。";
        }
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        var exe = ServiceControl.LocateBrokerExecutable();
        if (exe == null)
        {
            MessageBox.Show("找不到 TPMT.Broker.exe，请确认程序目录完整。", "TPMT", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        InstallButton.IsEnabled = false;
        try
        {
            var ok = await Task.Run(() => ServiceControl.Install(exe, out var error));
            UpdateState();
            if (!ok) MessageBox.Show("安装服务失败，请查看日志。", "TPMT", MessageBoxButton.OK, MessageBoxImage.Warning);
            else App.Broker.Reconnect();
        }
        finally { InstallButton.IsEnabled = true; }
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        var ok = await Task.Run(() => ServiceControl.Start(out var _));
        UpdateState();
        if (ok) App.Broker.Reconnect();
    }

    private async void Stop_Click(object sender, RoutedEventArgs e)
    {
        await Task.Run(() => ServiceControl.Stop(out var _));
        UpdateState();
    }

    private async void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("卸载代理服务？正在运行的提权进程不受影响，之后将无法再启动 SYSTEM / TrustedInstaller 程序。", "TPMT",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        await Task.Run(() => ServiceControl.Uninstall(out var _));
        UpdateState();
    }

    private async void Diagnose_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var response = await Task.Run(() => App.Broker.Diagnose());
            var text = response.Ok ? (response.Log ?? "无诊断信息") : (response.Error ?? "诊断失败");
            MessageBox.Show(text, "TPMT 诊断", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "TPMT 诊断", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void AutoElevate_Changed(object sender, RoutedEventArgs e)
    {
        if (App.Settings == null) return;
        App.Settings.AutoElevate = AutoElevateToggle.IsChecked == true;
        App.Settings.Save();
    }

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        (Window.GetWindow(this) as MainWindow)?.RequestElevation();
    }

    private void OpenData_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(TpmtPaths.DataDir);
            Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = TpmtPaths.DataDir, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "TPMT");
        }
    }
}