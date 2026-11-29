using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using TPMT.Core.Security;

namespace TPMT.UI.Views;

public partial class FileManagerView : UserControl
{
    private string? _target;

    public event Action<string>? TargetChanged;

    public FrameworkElement DropTarget => DropZone;

    public FileManagerView()
    {
        InitializeComponent();
    }

    /// <summary>由主窗口的 WM_DROPFILES 钩子转发。</summary>
    public void HandleDroppedPath(string path) => SetTarget(path);


    private void ChooseFile_Click(object sender, RoutedEventArgs e) => PickFile();

    private void ChooseFolder_Click(object sender, RoutedEventArgs e) => PickFolder();

    private void PickFile()
    {
        var dialog = new OpenFileDialog { Title = "选择文件", Filter = "所有文件|*.*" };
        if (dialog.ShowDialog() == true) SetTarget(dialog.FileName);
    }

    private void PickFolder()
    {
        var dialog = new OpenFolderDialog { Title = "选择文件夹" };
        if (dialog.ShowDialog() == true) SetTarget(dialog.FolderName);
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        _target = null;
        TargetText.Text = "点击选择文件或文件夹";
        TargetText.Foreground = (Brush)FindResource("SecondaryLabel");
        TargetIcon.Text = "\uE8B7";
        TargetMeta.Text = "";
        if (PromptPanel != null) PromptPanel.Visibility = Visibility.Collapsed;
        if (ChoicePanel != null) ChoicePanel.Visibility = Visibility.Visible;
        if (ClearButton != null) ClearButton.Visibility = Visibility.Collapsed;
        SetStatus("已清除目标。", false);
        TargetChanged?.Invoke("");
    }

    private void SetTarget(string path)
    {
        _target = path;
        var isDirectory = Directory.Exists(path);
        TargetText.Text = path;
        TargetText.Foreground = (Brush)FindResource("LabelBrush");
        TargetIcon.Text = isDirectory ? "\uE8B7" : "\uE8A5";

        try
        {
            TargetMeta.Text = isDirectory
                ? "文件夹 · " + Directory.EnumerateFileSystemEntries(path, "*", SearchOption.AllDirectories).Count() + " 个子项"
                : "文件 · " + FormatSize(new FileInfo(path).Length);
        }
        catch
        {
            TargetMeta.Text = isDirectory ? "文件夹" : "文件";
        }

        if (PromptPanel != null) PromptPanel.Visibility = Visibility.Visible;
        if (ChoicePanel != null) ChoicePanel.Visibility = Visibility.Collapsed;
        if (ClearButton != null) ClearButton.Visibility = Visibility.Visible;
        SetStatus("", false);
        TargetChanged?.Invoke(path);
    }

    private void Exclusive_Changed(object sender, RoutedEventArgs e)
    {
        if (ExclusiveToggle == null || OwnershipToggle == null) return;
        var exclusive = ExclusiveToggle.IsChecked == true;
        OwnershipToggle.IsEnabled = !exclusive;
        if (exclusive) OwnershipToggle.IsChecked = true;
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (_target == null)
        {
            SetStatus("请先选择文件或文件夹。", true);
            return;
        }

        if (!App.IsElevated && !App.Broker.UseService)
        {
            SetStatus("需要管理员权限：请点击左下角「提升」后重试。", true);
            return;
        }

        var operatorSid = WindowsIdentity.GetCurrent().User?.Value ?? "";
        var exclusive = ExclusiveToggle.IsChecked == true;
        var spec = new PermissionSpec
        {
            Path = _target,
            TargetSid = SelectedTargetSid(),
            OwnerSid = operatorSid,
            Recursive = RecursiveToggle.IsChecked == true,
            TakeOwnership = OwnershipToggle.IsChecked == true || exclusive,
            Exclusive = exclusive,
            FullControl = FullControlCheck.IsChecked == true,
            Modify = ModifyCheck.IsChecked == true,
            ReadExecute = ReadExecuteCheck.IsChecked == true,
            Read = ReadCheck.IsChecked == true,
            Write = WriteCheck.IsChecked == true,
            Special = SpecialCheck.IsChecked == true
        };

        if (exclusive)
        {
            if (MessageBox.Show("将删除其他所有权限（包括 SYSTEM 与 Administrators），仅保留所选账户的勾选项，并把所有者改为当前账户。是否继续？",
                    "TPMT", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }
        }
        else if (PermissionService.BuildMask(spec) == 0 &&
            MessageBox.Show("未勾选任何权限，所选账户将无法访问该对象。是否继续？",
                "TPMT", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        SetBusy(true);
        SetStatus("正在应用权限…", false);
        try
        {
            var response = await Task.Run(() => App.Broker.SetPermissions(spec));
            var result = response.Permission;
            if (response.Ok && result != null)
            {
                var text = "已为 " + result.Items + " 个对象设置权限（" + SelectedTargetName() + "）。";
                if (!string.IsNullOrEmpty(response.Warning)) text += " " + response.Warning;
                SetStatus(text, false);
            }
            else
            {
                SetStatus(response.Error ?? "应用失败。", true);
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private string SelectedTargetSid()
    {
        if (PrincipalTi.IsChecked == true) return PermissionService.TrustedInstallerSid;
        if (PrincipalSystem.IsChecked == true) return PermissionService.SystemSid;
        if (PrincipalAdmins.IsChecked == true) return PermissionService.AdministratorsSid;
        return WindowsIdentity.GetCurrent().User?.Value ?? "";
    }

    private string SelectedTargetName()
    {
        if (PrincipalTi.IsChecked == true) return "TrustedInstaller";
        if (PrincipalSystem.IsChecked == true) return "SYSTEM";
        if (PrincipalAdmins.IsChecked == true) return "Administrators";
        return "当前用户";
    }

    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (_target == null)
        {
            SetStatus("请先选择文件或文件夹。", true);
            return;
        }

        if (!App.IsElevated)
        {
            if (MessageBox.Show("恢复继承权限需要管理员权限，是否以管理员身份重新启动？", "TPMT",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                App.TryRelaunchElevated();
            }
            return;
        }

        if (MessageBox.Show("将删除显式权限，恢复为从父级继承的权限。是否继续？", "TPMT",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        SetBusy(true);
        try
        {
            var exitCode = await Task.Run(() => RunIcacls(_target));
            SetStatus(exitCode == 0 ? "已恢复继承权限。" : "恢复失败，icacls 退出码 " + exitCode + "。", exitCode != 0);
        }
        catch (Exception ex)
        {
            SetStatus("恢复失败：" + ex.Message, true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private static int RunIcacls(string path)
    {
        var info = new ProcessStartInfo
        {
            FileName = "icacls.exe",
            Arguments = "\"" + path + "\" /reset /T /C /Q",
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var process = Process.Start(info);
        if (process == null) return -1;
        process.WaitForExit(120000);
        return process.HasExited ? process.ExitCode : -1;
    }

    private void SetBusy(bool busy)
    {
        BusyBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        ApplyButton.IsEnabled = !busy;
    }

    private void SetStatus(string text, bool error)
    {
        StatusText.Text = text;
        StatusText.Foreground = (Brush)FindResource(error ? "DangerBrush" : "TertiaryLabel");
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
        return (bytes / 1024.0 / 1024.0).ToString("0.0") + " MB";
    }
}
