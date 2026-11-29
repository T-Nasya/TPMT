using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using TPMT.Core.Models;
using TPMT.Core.Security;

namespace TPMT.UI.Views;

public partial class LaunchView : UserControl, IPageAware
{
    public LaunchView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (string.IsNullOrEmpty(ProgramBox.Text))
            {
                ProgramBox.Text = App.Settings.LastProgram ?? "cmd.exe";
                SelectMode(App.Settings.LastMode);
            }

            UpdateEnvironmentChip();
        };
        UpdateModeHint();
    }

    public void OnShown() => UpdateEnvironmentChip();

    private void UpdateEnvironmentChip()
    {
        EnvChip.Text = (App.IsElevated ? "管理员" : "普通权限") + " · Session " + TokenService.CurrentSessionId;
    }

    private string SelectedMode => ModeFull?.IsChecked == true ? "Full"
        : ModeSystem?.IsChecked == true ? "System"
        : ModeAdmin?.IsChecked == true ? "CurrentUser"
        : "TrustedInstaller";

    private void SelectMode(string? mode)
    {
        switch (mode)
        {
            case "System": ModeSystem.IsChecked = true; break;
            case "CurrentUser": ModeAdmin.IsChecked = true; break;
            default: ModeTI.IsChecked = true; break;
        }

        UpdateModeHint();
    }

    private bool _suppressMode;

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        if (ModeFull == null)
        {
            return;
        }

        if (_suppressMode)
        {
            UpdateModeHint();
            return;
        }

        if (ModeFull.IsChecked == true)
        {
            var result = MessageBox.Show(
                "完全态将按 NtCreateToken 方式创建一个拥有本机全部身份与全部特权的 SYSTEM 级令牌，仅用于打开 cmd.exe。\n\n" +
                "该 cmd 可读写任意系统文件、加载驱动、修改服务与内核对象，等同于整台计算机的控制权。\n\n" +
                "请仅在完全信任本机环境且确需时使用，完成后立即关闭 cmd。是否继续？",
                "TPMT · 完全态安全确认", MessageBoxButton.YesNo, MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes)
            {
                _suppressMode = true;
                ModeTI.IsChecked = true;
                _suppressMode = false;
                UpdateModeHint();
                return;
            }
        }

        ApplyModeUi();
        UpdateModeHint();
    }

    private void ApplyModeUi()
    {
        if (FullNotice == null || ProgramBox == null || LaunchButton == null || ModeFull == null ||
            BrowseButton == null || QuickPanel == null) return;

        var full = ModeFull.IsChecked == true;
        FullNotice.Visibility = full ? Visibility.Visible : Visibility.Collapsed;
        ProgramBox.IsEnabled = !full;
        BrowseButton.Visibility = full ? Visibility.Collapsed : Visibility.Visible;
        QuickPanel.Visibility = full ? Visibility.Collapsed : Visibility.Visible;

        if (full)
        {
            ProgramBox.Text = "cmd.exe";
            FullConfirm.IsChecked = false;
            LaunchButton.IsEnabled = false;
        }
        else
        {
            LaunchButton.IsEnabled = true;
        }
    }

    private void FullConfirm_Changed(object sender, RoutedEventArgs e)
    {
        if (LaunchButton == null || FullConfirm == null || ModeFull?.IsChecked != true) return;
        LaunchButton.IsEnabled = FullConfirm.IsChecked == true;
    }

    private void UpdateModeHint()
    {
        if (ModeHint == null) return;
        ModeHint.Text = SelectedMode switch
        {
            "System" => "以 SYSTEM 身份启动：拥有内核对象与服务的最高访问权限，可操作大部分系统资源与注册表。",
            "CurrentUser" => "使用当前账户的完整令牌启动 —— 若 TPMT 已提权，则子进程同样拥有管理员权限。",
            "Full" => "完全态：以 NtCreateToken 创建拥有本机全部身份与全部特权的 SYSTEM 令牌，仅用于打开 cmd.exe；该窗口等同于整机控制权。",
            _ => "TrustedInstaller 是 Windows 模块安装程序的专用账户，对系统文件拥有比 SYSTEM 更高的权限。适用于修改受保护的系统文件；GUI 程序将出现在当前桌面。"
        };
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择要启动的程序",
            Filter = "可执行文件|*.exe;*.com;*.bat;*.cmd;*.msc;*.cpl|所有文件|*.*",
            InitialDirectory = App.Settings.LastBrowseDirectory ?? Environment.SystemDirectory
        };
        if (dialog.ShowDialog() == true)
        {
            ProgramBox.Text = dialog.FileName;
            App.Settings.LastBrowseDirectory = Path.GetDirectoryName(dialog.FileName);
        }
    }

    private void Quick_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string target) ProgramBox.Text = target;
    }

    private async void Launch_Click(object sender, RoutedEventArgs e)
    {
        var full = SelectedMode == "Full";
        if (full && FullConfirm.IsChecked != true)
        {
            LaunchStatus.Text = "请先阅读并勾选完全态风险确认";
            return;
        }

        var program = full
            ? Path.Combine(Environment.SystemDirectory, "cmd.exe")
            : (ProgramBox.Text ?? "").Trim();
        if (program.Length == 0)
        {
            LaunchStatus.Text = "请先指定要启动的程序";
            return;
        }

        if (!App.IsElevated && SelectedMode != "CurrentUser")
        {
            var result = MessageBox.Show("提权启动需要管理员权限。是否以管理员身份重启 TPMT？",
                "TPMT", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result == MessageBoxResult.Yes)
                (Window.GetWindow(this) as MainWindow)?.RequestElevation();
            LaunchStatus.Text = "需要管理员权限";
            return;
        }

        var mode = SelectedMode;
        var request = new LaunchRequest
        {
            Mode = mode,
            FileName = program,
            Arguments = "",
            WorkingDirectory = null,
            Wait = false,
            WaitTimeoutMs = 30 * 60 * 1000,
            SourcePid = 0
        };

        LaunchButton.IsEnabled = false;
        BusyBar.Visibility = Visibility.Visible;
        LaunchStatus.Text = "正在创建进程…";
        ResultCard.Visibility = Visibility.Collapsed;

        try
        {
            var response = await Task.Run(() => App.Broker.Launch(request));
            var outcome = response.LaunchResult;
            ShowResult(response.Ok, outcome, response.Error, response.Message);
            if (response.Ok && mode != "Full")
            {
                App.Settings.LastProgram = program;
                App.Settings.LastMode = mode;
                App.Settings.Save();
            }
        }
        catch (Exception ex)
        {
            ShowResult(false, null, ex.Message, null);
        }
        finally
        {
            LaunchButton.IsEnabled = ModeFull.IsChecked != true || FullConfirm.IsChecked == true;
            BusyBar.Visibility = Visibility.Collapsed;
            LaunchStatus.Text = "";
        }
    }

    private void ShowResult(bool ok, LaunchOutcome? outcome, string? error, string? warning)
    {
        ResultCard.Visibility = Visibility.Visible;
        ResultIcon.Text = ok ? "\uE73E" : "\uE7BA";
        ResultIcon.Foreground = (Brush)FindResource(ok ? "SuccessBrush" : "DangerBrush");
        ResultTitle.Text = ok ? "进程已启动" : "启动失败";
        ResultPidChip.Visibility = ok && outcome != null && outcome.Pid > 0 ? Visibility.Visible : Visibility.Collapsed;
        ResultPid.Text = "PID " + (outcome?.Pid ?? 0);

        if (!ok)
        {
            ResultDetail.Text = error ?? "未知错误";
            ResultCommand.Text = "";
            return;
        }

        var detail = "身份：" + (outcome?.Identity ?? "未知");
        if (!string.IsNullOrEmpty(outcome?.Source)) detail += " · " + outcome.Source;
        if (outcome?.Waited == true) detail += " · 退出码 " + outcome.ExitCode;
        if (!string.IsNullOrEmpty(warning)) detail += " · " + warning;
        ResultDetail.Text = detail;
        ResultCommand.Text = outcome?.CommandLine ?? "";
    }
}
