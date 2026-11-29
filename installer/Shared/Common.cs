using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TpmtSetup
{
    internal static class AppInfo
    {
        public const string ProductName = "TPMT 权限管理工具";
        public const string ShortName = "TPMT";
        public const string ProductFullName = "Trantor Permission Management Tool";
        public const string Version = "1.0.0";
        public const string Publisher = "TPMT Project";
        public const string Homepage = "https://github.com/T-Nasya/TPMT";
        public const string Copyright = "Copyright © 2026 TPMT Project";
        public const string License = "MIT License";
        public const string ServiceName = "TPMTBroker";
        public const string ServiceDisplayName = "TPMT 权限管理服务";
        public const string MainExe = "TPMT.exe";
        public const string BrokerExe = "TPMT.Broker.exe";
        public const string UninstallExe = "Uninstall.exe";
        public const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\TPMT";
        public const string AppPathKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\TPMT.exe";

        public static string DefaultInstallDir
        {
            get
            {
                string programFiles = Environment.GetEnvironmentVariable("ProgramW6432");
                if (string.IsNullOrEmpty(programFiles))
                {
                    programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                }
                if (string.IsNullOrEmpty(programFiles)) programFiles = @"C:\Program Files";
                return Path.Combine(programFiles, ShortName);
            }
        }

        public static string InstalledDir
        {
            get
            {
                try
                {
                    using (RegistryKey key = Registry.LocalMachine.OpenSubKey(UninstallKey))
                    {
                        if (key == null) return null;
                        string location = key.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(location)) return location;
                    }
                }
                catch
                {
                }
                return null;
            }
        }

        public static string InstalledVersion
        {
            get
            {
                try
                {
                    using (RegistryKey key = Registry.LocalMachine.OpenSubKey(UninstallKey))
                    {
                        if (key == null) return null;
                        return key.GetValue("DisplayVersion") as string;
                    }
                }
                catch
                {
                }
                return null;
            }
        }

        public static bool IsInstalled
        {
            get
            {
                string dir = InstalledDir;
                return !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, MainExe));
            }
        }

        public static bool IsAdministrator()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static string DataDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), ShortName); }
        }

        public static string UserDataDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ShortName); }
        }
    }

    internal sealed class SetupLog
    {
        private readonly object _sync = new object();
        public string FilePath { get; private set; }

        public SetupLog(string filePath)
        {
            FilePath = filePath;
        }

        public static string CreateDefaultPath(string prefix)
        {
            return Path.Combine(Path.GetTempPath(), prefix + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
        }

        public void Write(string message)
        {
            try
            {
                lock (_sync)
                {
                    File.AppendAllText(FilePath, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + message + "\r\n", new UTF8Encoding(false));
                }
            }
            catch
            {
            }
        }
    }

    internal sealed class InstallerException : Exception
    {
        public InstallerException(string message) : base(message)
        {
        }

        public InstallerException(string message, Exception inner) : base(message, inner)
        {
        }
    }

    internal static class FsUtil
    {
        public static string ValidateTarget(string path, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(path))
            {
                error = "请选择安装位置。";
                return null;
            }

            string full;
            try
            {
                full = Path.GetFullPath(path.Trim().Trim('"'));
            }
            catch (Exception ex)
            {
                error = "安装路径无效：" + ex.Message;
                return null;
            }

            string root = Path.GetPathRoot(full);
            if (string.Equals(full.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                error = "不能直接安装到磁盘根目录。";
                return null;
            }

            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrEmpty(windows) &&
                full.StartsWith(windows + "\\", StringComparison.OrdinalIgnoreCase))
            {
                error = "不能安装到 Windows 系统目录。";
                return null;
            }

            if (full.Length > 180)
            {
                error = "安装路径过长，请选择更短的目录。";
                return null;
            }

            if (full.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                error = "安装路径包含无效字符。";
                return null;
            }

            return full.TrimEnd('\\');
        }

        public static void EnsureWritable(string directory)
        {
            try
            {
                Directory.CreateDirectory(directory);
                string probe = Path.Combine(directory, ".tpmt-write-probe-" + Guid.NewGuid().ToString("N") + ".tmp");
                using (FileStream stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.WriteByte(0);
                }
                File.Delete(probe);
            }
            catch (Exception ex)
            {
                throw new InstallerException("无法写入安装目录：" + directory + "\r\n" + ex.Message, ex);
            }
        }

        public static long DirectorySizeKb(string directory)
        {
            long total = 0;
            try
            {
                foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        total += new FileInfo(file).Length;
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
            return total / 1024L;
        }

        public static void TryDeleteDirectory(string directory)
        {
            try
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
            catch
            {
            }
        }

        public static void TryDeleteFile(string file)
        {
            try
            {
                if (File.Exists(file))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                    File.Delete(file);
                }
            }
            catch
            {
            }
        }

        public static bool DeleteAllExcept(string directory, string keepFile, SetupLog log)
        {
            bool ok = true;
            try
            {
                foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
                {
                    if (!string.IsNullOrEmpty(keepFile) &&
                        string.Equals(Path.GetFullPath(file), Path.GetFullPath(keepFile), StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    try
                    {
                        File.SetAttributes(file, FileAttributes.Normal);
                        File.Delete(file);
                    }
                    catch (Exception ex)
                    {
                        ok = false;
                        log.Write("无法删除文件 " + file + "：" + ex.Message);
                    }
                }

                foreach (string dir in Directory.GetDirectories(directory, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        if (Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir);
                    }
                    catch
                    {
                    }
                }
            }
            catch (Exception ex)
            {
                ok = false;
                log.Write("清理目录失败：" + ex.Message);
            }
            return ok;
        }
    }

    internal static class RegistryStore
    {
        public static void WriteInstallInfo(string installDir, long estimatedSizeKb)
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.CreateSubKey(AppInfo.UninstallKey))
                {
                    key.SetValue("DisplayName", AppInfo.ProductName + "（" + AppInfo.ShortName + "）", RegistryValueKind.String);
                    key.SetValue("DisplayVersion", AppInfo.Version, RegistryValueKind.String);
                    key.SetValue("Publisher", AppInfo.Publisher, RegistryValueKind.String);
                    key.SetValue("URLInfoAbout", AppInfo.Homepage, RegistryValueKind.String);
                    key.SetValue("HelpLink", AppInfo.Homepage, RegistryValueKind.String);
                    key.SetValue("DisplayIcon", Path.Combine(installDir, AppInfo.MainExe) + ",0", RegistryValueKind.String);
                    key.SetValue("InstallLocation", installDir, RegistryValueKind.String);
                    key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
                    key.SetValue("UninstallString", "\"" + Path.Combine(installDir, AppInfo.UninstallExe) + "\"", RegistryValueKind.String);
                    key.SetValue("QuietUninstallString", "\"" + Path.Combine(installDir, AppInfo.UninstallExe) + "\" /S", RegistryValueKind.String);
                    key.SetValue("EstimatedSize", (int)Math.Max(1, estimatedSizeKb), RegistryValueKind.DWord);
                    key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    key.SetValue("Comments", "以 TrustedInstaller / SYSTEM 等身份运行程序，并管理文件与文件夹访问权限。", RegistryValueKind.String);
                }

                using (RegistryKey appPath = Registry.LocalMachine.CreateSubKey(AppInfo.AppPathKey))
                {
                    appPath.SetValue("", Path.Combine(installDir, AppInfo.MainExe), RegistryValueKind.String);
                    appPath.SetValue("Path", installDir, RegistryValueKind.String);
                }
            }
            catch (Exception ex)
            {
                throw new InstallerException("写入安装信息失败：" + ex.Message, ex);
            }
        }

        public static void RemoveInstallInfo()
        {
            try
            {
                Registry.LocalMachine.DeleteSubKeyTree(AppInfo.UninstallKey, false);
            }
            catch
            {
            }
            try
            {
                Registry.LocalMachine.DeleteSubKeyTree(AppInfo.AppPathKey, false);
            }
            catch
            {
            }
        }
    }

    internal static class ShortcutStore
    {
        public static string StartMenuFolder
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs", AppInfo.ShortName);
            }
        }

        public static string DesktopLink
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                    AppInfo.ProductName + ".lnk");
            }
        }

        public static void CreateAll(string installDir, bool desktopShortcut)
        {
            Directory.CreateDirectory(StartMenuFolder);
            string mainExe = Path.Combine(installDir, AppInfo.MainExe);
            string uninstallExe = Path.Combine(installDir, AppInfo.UninstallExe);
            string icon = mainExe + ",0";

            CreateShortcut(Path.Combine(StartMenuFolder, AppInfo.ProductName + ".lnk"), mainExe, "", installDir, icon,
                "以 TrustedInstaller / SYSTEM 身份启动程序并管理文件权限");
            CreateShortcut(Path.Combine(StartMenuFolder, "卸载 " + AppInfo.ShortName + ".lnk"), uninstallExe, "", installDir, icon,
                "卸载 " + AppInfo.ProductName);
            if (desktopShortcut)
            {
                CreateShortcut(DesktopLink, mainExe, "", installDir, icon,
                    "以 TrustedInstaller / SYSTEM 身份启动程序并管理文件权限");
            }
        }

        public static void RemoveAll()
        {
            FsUtil.TryDeleteFile(DesktopLink);
            try
            {
                string folder = StartMenuFolder;
                if (Directory.Exists(folder))
                {
                    foreach (string file in Directory.GetFiles(folder)) FsUtil.TryDeleteFile(file);
                    try
                    {
                        if (Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder);
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
        }

        private static void CreateShortcut(string linkPath, string targetPath, string arguments, string workingDirectory,
            string iconLocation, string description)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) throw new InvalidOperationException("当前系统无法创建快捷方式（WScript.Shell 不可用）。");

            object shell = null;
            object shortcut = null;
            try
            {
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell,
                    new object[] { linkPath });
                Type shortcutType = shortcut.GetType();
                shortcutType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
                shortcutType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { arguments ?? "" });
                shortcutType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDirectory });
                shortcutType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { iconLocation });
                shortcutType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description ?? "" });
                shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            finally
            {
                if (shortcut != null) Marshal.ReleaseComObject(shortcut);
                if (shell != null) Marshal.ReleaseComObject(shell);
            }
        }
    }

    internal static class ProcessHelper
    {
        public static int Run(string fileName, string arguments, int timeoutMs, out string output)
        {
            StringBuilder buffer = new StringBuilder();
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(fileName, arguments);
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.WindowStyle = ProcessWindowStyle.Hidden;
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;

                using (Process process = new Process())
                {
                    process.StartInfo = info;
                    process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) buffer.AppendLine(e.Data);
                    };
                    process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) buffer.AppendLine(e.Data);
                    };
                    process.Start();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    if (!process.WaitForExit(timeoutMs))
                    {
                        try
                        {
                            process.Kill();
                        }
                        catch
                        {
                        }
                        output = buffer.ToString();
                        return -1;
                    }
                    process.WaitForExit();
                    output = buffer.ToString();
                    return process.ExitCode;
                }
            }
            catch (Exception ex)
            {
                output = ex.Message;
                return -1;
            }
        }

        public static void KillByName(string processName, SetupLog log)
        {
            Process[] processes;
            try
            {
                processes = Process.GetProcessesByName(processName);
            }
            catch
            {
                return;
            }

            int current = Process.GetCurrentProcess().Id;
            foreach (Process process in processes)
            {
                try
                {
                    if (process.Id == current || process.HasExited) continue;
                    log.Write("正在关闭进程 " + processName + ".exe（PID " + process.Id + "）");
                    if (!process.CloseMainWindow())
                    {
                        process.Kill();
                    }
                    else if (!process.WaitForExit(3000))
                    {
                        process.Kill();
                        process.WaitForExit(3000);
                    }
                }
                catch (Exception ex)
                {
                    log.Write("无法关闭进程 " + processName + "：" + ex.Message);
                }
                finally
                {
                    process.Dispose();
                }
            }
        }
    }

    internal static class NativeService
    {
        private const uint SC_MANAGER_CONNECT = 0x0001;
        private const uint SERVICE_QUERY_STATUS = 0x0004;
        private const uint SERVICE_STOP = 0x0020;
        private const uint SERVICE_DELETE = 0x10000;
        private const int SC_STATUS_PROCESS_INFO = 0;
        private const uint SERVICE_CONTROL_STOP = 0x00000001;
        private const int ERROR_SERVICE_DOES_NOT_EXIST = 1060;

        [StructLayout(LayoutKind.Sequential)]
        private struct SERVICE_STATUS_PROCESS
        {
            public uint dwServiceType;
            public uint dwCurrentState;
            public uint dwControlsAccepted;
            public uint dwWin32ExitCode;
            public uint dwServiceSpecificExitCode;
            public uint dwCheckPoint;
            public uint dwWaitHint;
            public uint dwProcessId;
            public uint dwServiceFlags;
        }

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr OpenSCManager(string machineName, string databaseName, uint desiredAccess);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr OpenService(IntPtr scm, string serviceName, uint desiredAccess);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool QueryServiceStatusEx(IntPtr service, int infoLevel, IntPtr buffer, int bufferSize,
            out int bytesNeeded);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool ControlService(IntPtr service, uint control, IntPtr status);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool DeleteService(IntPtr service);

        [DllImport("advapi32.dll")]
        private static extern bool CloseServiceHandle(IntPtr handle);

        public static int GetState()
        {
            IntPtr scm = OpenSCManager(null, null, SC_MANAGER_CONNECT);
            if (scm == IntPtr.Zero) return -1;
            IntPtr service = IntPtr.Zero;
            try
            {
                service = OpenService(scm, AppInfo.ServiceName, SERVICE_QUERY_STATUS);
                if (service == IntPtr.Zero)
                {
                    return Marshal.GetLastWin32Error() == ERROR_SERVICE_DOES_NOT_EXIST ? 0 : -1;
                }

                IntPtr buffer = Marshal.AllocHGlobal(4096);
                try
                {
                    int needed;
                    if (!QueryServiceStatusEx(service, SC_STATUS_PROCESS_INFO, buffer, 4096, out needed)) return -1;
                    SERVICE_STATUS_PROCESS status = (SERVICE_STATUS_PROCESS)Marshal.PtrToStructure(
                        buffer, typeof(SERVICE_STATUS_PROCESS));
                    return (int)status.dwCurrentState;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            finally
            {
                if (service != IntPtr.Zero) CloseServiceHandle(service);
                CloseServiceHandle(scm);
            }
        }

        public static bool Exists()
        {
            int state = GetState();
            return state > 0;
        }

        public static bool IsRunning()
        {
            return GetState() == 4;
        }

        public static bool Stop(SetupLog log)
        {
            IntPtr scm = OpenSCManager(null, null, SC_MANAGER_CONNECT);
            if (scm == IntPtr.Zero)
            {
                log.Write("无法连接服务控制管理器：" + new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message);
                return false;
            }

            IntPtr service = IntPtr.Zero;
            try
            {
                service = OpenService(scm, AppInfo.ServiceName, SERVICE_QUERY_STATUS | SERVICE_STOP);
                if (service == IntPtr.Zero)
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == ERROR_SERVICE_DOES_NOT_EXIST) return true;
                    log.Write("打开服务失败：" + new System.ComponentModel.Win32Exception(error).Message);
                    return false;
                }

                IntPtr buffer = Marshal.AllocHGlobal(4096);
                try
                {
                    if (!ControlService(service, SERVICE_CONTROL_STOP, buffer))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error != 1062) log.Write("停止服务失败：" + new System.ComponentModel.Win32Exception(error).Message);
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            finally
            {
                if (service != IntPtr.Zero) CloseServiceHandle(service);
                CloseServiceHandle(scm);
            }

            for (int i = 0; i < 60; i++)
            {
                if (GetState() == 1) return true;
                Thread.Sleep(500);
            }
            log.Write("等待代理服务停止超时。");
            return false;
        }

        public static bool Delete(SetupLog log)
        {
            IntPtr scm = OpenSCManager(null, null, SC_MANAGER_CONNECT);
            if (scm == IntPtr.Zero) return false;
            IntPtr service = IntPtr.Zero;
            try
            {
                service = OpenService(scm, AppInfo.ServiceName, SERVICE_DELETE | SERVICE_QUERY_STATUS);
                if (service == IntPtr.Zero)
                {
                    return Marshal.GetLastWin32Error() == ERROR_SERVICE_DOES_NOT_EXIST;
                }
                if (!DeleteService(service))
                {
                    int error = Marshal.GetLastWin32Error();
                    log.Write("删除服务失败：" + new System.ComponentModel.Win32Exception(error).Message);
                    return false;
                }
            }
            finally
            {
                if (service != IntPtr.Zero) CloseServiceHandle(service);
                CloseServiceHandle(scm);
            }

            for (int i = 0; i < 20; i++)
            {
                if (GetState() == 0) return true;
                Thread.Sleep(250);
            }
            return false;
        }
    }

    internal static class ServiceHelper
    {
        public static bool Exists()
        {
            return NativeService.Exists();
        }

        public static bool Stop(SetupLog log)
        {
            if (!NativeService.Exists()) return true;
            log.Write("正在停止代理服务 " + AppInfo.ServiceName + "…");
            return NativeService.Stop(log);
        }

        public static bool Uninstall(SetupLog log)
        {
            if (!NativeService.Exists()) return true;
            bool stopped = NativeService.Stop(log);
            bool deleted = NativeService.Delete(log);
            log.Write("代理服务卸载：" + (stopped && deleted ? "完成" : "未完全成功"));
            return stopped && deleted;
        }

        public static bool Install(string brokerExe, SetupLog log, out string error)
        {
            error = null;
            if (!File.Exists(brokerExe))
            {
                error = "找不到 " + AppInfo.BrokerExe;
                return false;
            }

            string output;
            int code = ProcessHelper.Run(brokerExe, "--install", 90000, out output);
            log.Write("安装代理服务，退出码 " + code + "：" + output.Trim());
            if (code != 0)
            {
                error = string.IsNullOrWhiteSpace(output) ? "退出码 " + code : output.Trim();
                return false;
            }
            return true;
        }
    }

    internal static class Payload
    {
        public const string ResourceName = "TPMT.Setup.payload.zip";

        public static bool IsAvailable
        {
            get { return Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName) != null; }
        }

        public static int Extract(string destination, Action<int, string> report, Func<bool> isCancelled, SetupLog log)
        {
            string root = Path.GetFullPath(destination);
            if (!root.EndsWith("\\", StringComparison.Ordinal)) root += "\\";

            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName))
            {
                if (stream == null) throw new InstallerException("安装包数据缺失，无法继续安装。");

                using (ZipArchive archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    int total = archive.Entries.Count;
                    int done = 0;
                    int lastPercent = -1;

                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        if (isCancelled != null && isCancelled()) throw new OperationCanceledException();

                        string relative = entry.FullName.Replace('/', '\\').TrimStart('\\');
                        if (relative.Length == 0)
                        {
                            done++;
                            continue;
                        }

                        string full = Path.GetFullPath(Path.Combine(root, relative));
                        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new InstallerException("安装包包含非法路径：" + entry.FullName);
                        }

                        bool isDirectory = entry.FullName.EndsWith("/", StringComparison.Ordinal) ||
                                           entry.FullName.EndsWith("\\", StringComparison.Ordinal);
                        if (isDirectory)
                        {
                            Directory.CreateDirectory(full);
                        }
                        else
                        {
                            string parent = Path.GetDirectoryName(full);
                            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                            using (Stream input = entry.Open())
                            using (FileStream output = new FileStream(full, FileMode.Create, FileAccess.Write,
                                       FileShare.None, 131072))
                            {
                                input.CopyTo(output, 131072);
                            }
                            try
                            {
                                File.SetLastWriteTime(full, entry.LastWriteTime.DateTime);
                            }
                            catch
                            {
                            }
                        }

                        done++;
                        int percent = total == 0 ? 100 : (int)(done * 100L / total);
                        if (percent != lastPercent && (percent % 2 == 0 || done == total))
                        {
                            lastPercent = percent;
                            if (report != null) report(percent, "正在释放 " + relative);
                        }
                    }

                    log.Write("已释放 " + done + " 个文件到 " + destination);
                    return done;
                }
            }
        }
    }

    internal sealed class InstallOptions
    {
        public string InstallDir = AppInfo.DefaultInstallDir;
        public bool DesktopShortcut = true;
        public bool InstallService = true;
        public bool LaunchAfter = true;
        public bool CreateShortcuts = true;
        public bool WriteRegistry = true;
        public bool TestMode;
    }

    internal sealed class InstallResult
    {
        public string InstallDir;
        public int Files;
        public readonly List<string> Warnings = new List<string>();
    }

    internal static class InstallEngine
    {
        public static InstallResult Install(InstallOptions options, SetupLog log, Action<int, string> report,
            Func<bool> isCancelled)
        {
            string error;
            string dir = FsUtil.ValidateTarget(options.InstallDir, out error);
            if (dir == null) throw new InstallerException(error);

            if (!options.TestMode && !AppInfo.IsAdministrator())
            {
                throw new InstallerException("安装程序需要管理员权限。请右键选择“以管理员身份运行”。");
            }

            InstallResult result = new InstallResult();
            result.InstallDir = dir;
            log.Write("开始安装 " + AppInfo.ProductName + " " + AppInfo.Version);
            log.Write("目标目录：" + dir);
            log.Write("测试模式：" + options.TestMode);

            report(1, "正在检查安装目录…");
            FsUtil.EnsureWritable(dir);

            if (isCancelled != null && isCancelled()) throw new OperationCanceledException();

            report(4, "正在关闭正在运行的 TPMT…");
            ProcessHelper.KillByName("TPMT", log);

            bool serviceExisted = !options.TestMode && ServiceHelper.Exists();
            if (serviceExisted)
            {
                report(7, "正在停止 TPMT 代理服务…");
                if (!ServiceHelper.Stop(log))
                {
                    result.Warnings.Add("代理服务未能及时停止，部分文件可能无法覆盖。");
                }
            }

            if (isCancelled != null && isCancelled()) throw new OperationCanceledException();

            report(10, "正在释放程序文件…");
            int files = Payload.Extract(dir, delegate(int percent, string message)
            {
                report(10 + percent * 66 / 100, message);
            }, isCancelled, log);
            result.Files = files;

            string mainExe = Path.Combine(dir, AppInfo.MainExe);
            string uninstallExe = Path.Combine(dir, AppInfo.UninstallExe);
            if (!File.Exists(mainExe))
            {
                throw new InstallerException("安装包不完整：未找到 " + AppInfo.MainExe);
            }
            if (!File.Exists(uninstallExe))
            {
                throw new InstallerException("安装包不完整：未找到 " + AppInfo.UninstallExe);
            }

            if (!options.TestMode)
            {
                if (options.CreateShortcuts)
                {
                    report(80, "正在创建快捷方式…");
                    try
                    {
                        ShortcutStore.CreateAll(dir, options.DesktopShortcut);
                    }
                    catch (Exception ex)
                    {
                        log.Write("创建快捷方式失败：" + ex.Message);
                        result.Warnings.Add("快捷方式创建失败：" + ex.Message);
                    }
                }

                if (options.WriteRegistry)
                {
                    report(86, "正在写入安装信息…");
                    RegistryStore.WriteInstallInfo(dir, FsUtil.DirectorySizeKb(dir));
                }

                if (options.InstallService)
                {
                    report(92, "正在安装常驻代理服务…");
                    string broker = Path.Combine(dir, AppInfo.BrokerExe);
                    string serviceError;
                    if (!ServiceHelper.Install(broker, log, out serviceError))
                    {
                        result.Warnings.Add("代理服务安装失败：" + serviceError);
                    }
                }
                else if (serviceExisted)
                {
                    report(92, "正在移除常驻代理服务…");
                    if (!ServiceHelper.Uninstall(log))
                    {
                        result.Warnings.Add("代理服务移除失败，可在“设置”页重试。");
                    }
                }
            }

            report(100, "安装完成");
            log.Write("安装完成，共 " + files + " 个文件。");
            foreach (string warning in result.Warnings) log.Write("警告：" + warning);
            return result;
        }
    }

    internal sealed class UninstallOptions
    {
        public string InstallDir;
        public bool RemoveService = true;
        public bool RemoveData;
        public bool TestMode;
    }

    internal sealed class UninstallResult
    {
        public readonly List<string> Warnings = new List<string>();
        public bool SelfDeleteRequired;
    }

    internal static class UninstallEngine
    {
        public static UninstallResult Uninstall(UninstallOptions options, SetupLog log, Action<int, string> report)
        {
            UninstallResult result = new UninstallResult();
            string dir;
            try
            {
                dir = Path.GetFullPath(options.InstallDir);
            }
            catch (Exception ex)
            {
                throw new InstallerException("卸载目录无效：" + ex.Message, ex);
            }

            log.Write("开始卸载 " + AppInfo.ProductName + "，目录：" + dir);

            report(3, "正在关闭 TPMT…");
            ProcessHelper.KillByName("TPMT", log);

            if (!options.TestMode)
            {
                if (options.RemoveService)
                {
                    report(12, "正在停止并删除代理服务…");
                    if (!ServiceHelper.Uninstall(log))
                    {
                        result.Warnings.Add("代理服务未能完全删除，可在重启后重试。");
                    }
                }

                report(28, "正在删除快捷方式…");
                ShortcutStore.RemoveAll();

                report(38, "正在清理安装信息…");
                RegistryStore.RemoveInstallInfo();

                if (options.RemoveData)
                {
                    report(48, "正在删除日志与设置…");
                    FsUtil.TryDeleteDirectory(AppInfo.DataDir);
                    FsUtil.TryDeleteDirectory(AppInfo.UserDataDir);
                }
            }

            report(60, "正在删除程序文件…");
            if (Directory.Exists(dir))
            {
                if (options.TestMode)
                {
                    try
                    {
                        Directory.Delete(dir, true);
                    }
                    catch (Exception ex)
                    {
                        log.Write("测试模式删除目录失败：" + ex.Message);
                        result.Warnings.Add("目录删除失败：" + ex.Message);
                    }
                }
                else
                {
                    string self = Process.GetCurrentProcess().MainModule != null
                        ? Process.GetCurrentProcess().MainModule.FileName
                        : null;
                    bool cleaned = FsUtil.DeleteAllExcept(dir, self, log);
                    result.SelfDeleteRequired = true;
                    if (!cleaned)
                    {
                        result.Warnings.Add("部分文件正被占用，将在卸载程序退出后自动删除。");
                    }
                }
            }

            report(100, "卸载完成");
            return result;
        }

        public static void ScheduleRemoval(string directory)
        {
            try
            {
                string batch = Path.Combine(Path.GetTempPath(), "tpmt-remove-" + Guid.NewGuid().ToString("N") + ".cmd");
                StringBuilder script = new StringBuilder();
                script.AppendLine("@echo off");
                script.AppendLine("ping -n 4 127.0.0.1 >nul 2>&1");
                script.AppendLine("rmdir /s /q \"" + directory + "\" >nul 2>&1");
                script.AppendLine("del /f /q \"%~f0\" >nul 2>&1");
                File.WriteAllText(batch, script.ToString(), Encoding.Default);

                ProcessStartInfo info = new ProcessStartInfo("cmd.exe", "/c \"" + batch + "\"");
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.WindowStyle = ProcessWindowStyle.Hidden;
                info.WorkingDirectory = Path.GetTempPath();
                Process.Start(info);
            }
            catch
            {
            }
        }
    }

    internal sealed class Branding
    {
        private static Image _logo;
        private static bool _logoLoaded;

        public static Image Logo
        {
            get
            {
                if (!_logoLoaded)
                {
                    _logoLoaded = true;
                    try
                    {
                        using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("TPMT.Setup.Logo.png"))
                        {
                            if (stream != null)
                            {
                                using (Image image = Image.FromStream(stream))
                                {
                                    _logo = new Bitmap(image);
                                }
                            }
                        }
                    }
                    catch
                    {
                    }
                }
                return _logo;
            }
        }

        public static Icon AppIcon()
        {
            try
            {
                return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                return null;
            }
        }
    }
}
