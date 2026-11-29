using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using TPMT.Core.Logging;

namespace TPMT.UI.Views;

public partial class LogView : UserControl, IPageAware
{
    public LogView()
    {
        InitializeComponent();
        Loaded += (_, _) => Refresh();
    }

    public void OnShown() => Refresh();

    private async void Refresh()
    {
        try
        {
            var text = await Task.Run(() => App.Broker.ReadLog());
            if (string.IsNullOrEmpty(text)) text = await Task.Run(() => TpmtLog.Tail(400));
            if (string.IsNullOrEmpty(text)) text = "暂无日志记录。";
            LogBox.Text = text;
            LogBox.ScrollToEnd();
            LogCountText.Text = text.Split('\n').Length + " 行";
            LogPathText.Text = TpmtPaths.LogFile;
        }
        catch (Exception ex)
        {
            LogBox.Text = "读取日志失败：" + ex.Message;
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => Refresh();

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(TpmtPaths.LogDir);
            Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = TpmtPaths.LogDir, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "TPMT");
        }
    }
}