using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("TPMT 安装程序")]
[assembly: AssemblyDescription("TPMT 权限管理工具安装程序")]
[assembly: AssemblyCompany("TPMT Project")]
[assembly: AssemblyProduct("TPMT 权限管理工具")]
[assembly: AssemblyCopyright("Copyright © 2026 TPMT Project")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace TpmtSetup
{
    internal sealed class SetupCommandLine
    {
        public bool Silent;
        public bool Test;
        public bool NoDesktop;
        public bool NoService;
        public bool NoLaunch;
        public bool Help;
        public string InstallDir;
        public string LogPath;
        public string PreviewDir;

        public static SetupCommandLine Parse(string[] args)
        {
            SetupCommandLine result = new SetupCommandLine();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = (args[i] ?? "").Trim();
                string lower = arg.ToLowerInvariant();

                if (lower == "/s" || lower == "--silent" || lower == "--quiet" || lower == "/quiet")
                {
                    result.Silent = true;
                }
                else if (lower == "--test")
                {
                    result.Test = true;
                    result.Silent = true;
                }
                else if (lower == "--no-desktop" || lower == "/nodesktop")
                {
                    result.NoDesktop = true;
                }
                else if (lower == "--no-service" || lower == "/noservice")
                {
                    result.NoService = true;
                }
                else if (lower == "--no-launch" || lower == "/nolaunch")
                {
                    result.NoLaunch = true;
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

    internal static class SetupProgram
    {
        [STAThread]
        private static int Main(string[] args)
        {
            SetupCommandLine cli = SetupCommandLine.Parse(args);

            if (cli.Help)
            {
                MessageBox.Show(
                    "TPMT 安装程序\r\n\r\n" +
                    "  /S 或 --silent       静默安装\r\n" +
                    "  --dir=<路径>          指定安装目录\r\n" +
                    "  --no-desktop          不创建桌面快捷方式\r\n" +
                    "  --no-service          不安装常驻代理服务\r\n" +
                    "  --no-launch           安装完成后不启动\r\n" +
                    "  --log=<文件>          指定日志文件\r\n" +
                    "  --test                测试模式（不写注册表、不建快捷方式、不装服务）\r\n\r\n" +
                    "默认安装目录：" + AppInfo.DefaultInstallDir,
                    AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }

            string logPath = string.IsNullOrEmpty(cli.LogPath)
                ? SetupLog.CreateDefaultPath("TPMT-Setup")
                : cli.LogPath;
            SetupLog log = new SetupLog(logPath);
            log.Write("TPMT 安装程序 " + AppInfo.Version + " 启动");
            log.Write("命令行：" + string.Join(" ", args));

            if (!string.IsNullOrEmpty(cli.PreviewDir))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (InstallerForm form = new InstallerForm(log))
                {
                    form.SavePreview(cli.PreviewDir);
                }
                return 0;
            }

            if (cli.Silent)
            {
                try
                {
                    InstallOptions options = new InstallOptions();
                    options.InstallDir = string.IsNullOrEmpty(cli.InstallDir) ? AppInfo.DefaultInstallDir : cli.InstallDir;
                    options.DesktopShortcut = !cli.NoDesktop;
                    options.InstallService = !cli.NoService;
                    options.LaunchAfter = false;
                    options.CreateShortcuts = !cli.Test;
                    options.WriteRegistry = !cli.Test;
                    options.TestMode = cli.Test;

                    if (cli.Test)
                    {
                        options.InstallService = false;
                        options.CreateShortcuts = false;
                        options.WriteRegistry = false;
                    }

                    InstallResult result = InstallEngine.Install(options, log, delegate(int percent, string message)
                    {
                        log.Write("[" + percent.ToString("000") + "%] " + message);
                    }, delegate { return false; });

                    log.Write("静默安装完成，共 " + result.Files + " 个文件。");
                    return 0;
                }
                catch (Exception ex)
                {
                    log.Write("静默安装失败：" + ex);
                    if (!cli.Test)
                    {
                        MessageBox.Show("安装失败：\r\n" + ex.Message + "\r\n\r\n日志：\r\n" + logPath,
                            AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    return 1;
                }
            }

            if (!AppInfo.IsAdministrator())
            {
                MessageBox.Show("安装程序需要管理员权限。请右键选择“以管理员身份运行”。",
                    AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (InstallerForm form = new InstallerForm(log))
            {
                Application.Run(form);
            }
            return 0;
        }
    }
}
