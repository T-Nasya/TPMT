using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("TPMT 卸载程序")]
[assembly: AssemblyDescription("TPMT 权限管理工具卸载程序")]
[assembly: AssemblyCompany("TPMT Project")]
[assembly: AssemblyProduct("TPMT 权限管理工具")]
[assembly: AssemblyCopyright("Copyright © 2026 TPMT Project")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace TpmtSetup
{
    internal sealed class UninstallCommandLine
    {
        public bool Silent;
        public bool Test;
        public bool RemoveData;
        public bool KeepService;
        public bool Help;
        public string InstallDir;
        public string LogPath;
        public string PreviewDir;

        public static UninstallCommandLine Parse(string[] args)
        {
            UninstallCommandLine result = new UninstallCommandLine();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = (args[i] ?? "").Trim();
                string lower = arg.ToLowerInvariant();

                if (lower == "/s" || lower == "--silent" || lower == "--quiet")
                {
                    result.Silent = true;
                }
                else if (lower == "--test")
                {
                    result.Test = true;
                    result.Silent = true;
                }
                else if (lower == "--remove-data" || lower == "/removedata")
                {
                    result.RemoveData = true;
                }
                else if (lower == "--keep-service" || lower == "/keepservice")
                {
                    result.KeepService = true;
                }
                else if (lower == "--help" || lower == "-h" || lower == "/?" || lower == "/help")
                {
                    result.Help = true;
                }
                else if (lower.StartsWith("--dir=") || lower.StartsWith("/d="))
                {
                    result.InstallDir = arg.Substring(arg.IndexOf('=') + 1).Trim('"');
                }
                else if (lower == "--dir" || lower == "/d")
                {
                    if (i + 1 < args.Length) result.InstallDir = args[++i].Trim('"');
                }
                else if (lower.StartsWith("--log="))
                {
                    result.LogPath = arg.Substring(6).Trim('"');
                }
                else if (lower.StartsWith("--preview="))
                {
                    result.PreviewDir = arg.Substring(10).Trim('"');
                }
            }
            return result;
        }
    }

    internal static class UninstallProgram
    {
        [STAThread]
        private static int Main(string[] args)
        {
            UninstallCommandLine cli = UninstallCommandLine.Parse(args);

            if (cli.Help)
            {
                MessageBox.Show(
                    "TPMT 卸载程序\r\n\r\n" +
                    "  /S 或 --silent       静默卸载\r\n" +
                    "  --remove-data         同时删除运行日志与个人设置\r\n" +
                    "  --keep-service        保留常驻代理服务\r\n" +
                    "  --dir=<路径>          指定安装目录（默认使用本程序所在目录）\r\n" +
                    "  --log=<文件>          指定日志文件\r\n" +
                    "  --test                测试模式（仅删除指定目录，不写注册表、不操作系统服务）",
                    AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }

            string installDir = string.IsNullOrEmpty(cli.InstallDir)
                ? Path.GetDirectoryName(Application.ExecutablePath)
                : cli.InstallDir;
            if (string.IsNullOrEmpty(installDir)) installDir = AppInfo.DefaultInstallDir;

            string logPath = string.IsNullOrEmpty(cli.LogPath)
                ? SetupLog.CreateDefaultPath("TPMT-Uninstall")
                : cli.LogPath;
            SetupLog log = new SetupLog(logPath);
            log.Write("TPMT 卸载程序 " + AppInfo.Version + " 启动");
            log.Write("命令行：" + string.Join(" ", args));
            log.Write("目标目录：" + installDir);

            if (!string.IsNullOrEmpty(cli.PreviewDir))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (UninstallForm form = new UninstallForm(installDir, log))
                {
                    form.SavePreview(cli.PreviewDir);
                }
                return 0;
            }

            if (!cli.Test && !AppInfo.IsAdministrator())
            {
                MessageBox.Show("卸载程序需要管理员权限。请右键选择“以管理员身份运行”。",
                    AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }

            if (cli.Silent)
            {
                try
                {
                    UninstallOptions options = new UninstallOptions();
                    options.InstallDir = installDir;
                    options.RemoveService = !cli.KeepService;
                    options.RemoveData = cli.RemoveData;
                    options.TestMode = cli.Test;

                    UninstallResult result = UninstallEngine.Uninstall(options, log, delegate(int percent, string message)
                    {
                        log.Write("[" + percent.ToString("000") + "%] " + message);
                    });

                    if (result.SelfDeleteRequired) UninstallEngine.ScheduleRemoval(installDir);
                    log.Write("静默卸载完成。");
                    return 0;
                }
                catch (Exception ex)
                {
                    log.Write("静默卸载失败：" + ex);
                    return 1;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (UninstallForm form = new UninstallForm(installDir, log))
            {
                Application.Run(form);
            }
            return 0;
        }
    }
}
