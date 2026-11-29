using System;
using System.IO;
using System.Runtime.InteropServices;
using TPMT.Core.Interop;
using TPMT.Core.Logging;
using TPMT.Core.Security;

namespace TPMT.Core.Service;

public enum TpmtServiceState
{
    NotInstalled,
    Stopped,
    Running,
    StartPending,
    StopPending,
    Unknown
}

/// <summary>安装 / 启动 / 停止 / 卸载常驻代理服务（LocalSystem 权限）。</summary>
public static class ServiceControl
{
    public const string ServiceName = TpmtPaths.ServiceName;

    public static TpmtServiceState Query(out int processId, out string error)
    {
        processId = 0;
        error = "";
        var scm = Native.OpenSCManagerW(null, null, Native.SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero)
        {
            error = "无法连接服务控制管理器：" + Win32Error.LastText();
            return TpmtServiceState.Unknown;
        }
        IntPtr service = IntPtr.Zero;
        try
        {
            service = Native.OpenServiceW(scm, ServiceName, Native.SERVICE_QUERY_STATUS);
            if (service == IntPtr.Zero)
            {
                var code = Win32Error.Last;
                if (code == Native.ERROR_SERVICE_DOES_NOT_EXIST) return TpmtServiceState.NotInstalled;
                error = Win32Error.Text(code);
                return TpmtServiceState.Unknown;
            }

            var status = new Native.SERVICE_STATUS_PROCESS();
            if (!Native.QueryServiceStatusEx(service, Native.SC_STATUS_PROCESS_INFO, ref status,
                    Marshal.SizeOf<Native.SERVICE_STATUS_PROCESS>(), out _))
            {
                error = Win32Error.LastText();
                return TpmtServiceState.Unknown;
            }
            processId = (int)status.dwProcessId;
            return status.dwCurrentState switch
            {
                Native.SERVICE_RUNNING => TpmtServiceState.Running,
                Native.SERVICE_STOPPED => TpmtServiceState.Stopped,
                Native.SERVICE_START_PENDING => TpmtServiceState.StartPending,
                Native.SERVICE_STOP_PENDING => TpmtServiceState.StopPending,
                _ => TpmtServiceState.Unknown
            };
        }
        finally
        {
            if (service != IntPtr.Zero) Native.CloseServiceHandle(service);
            Native.CloseServiceHandle(scm);
        }
    }

    public static bool Install(string brokerExe, out string error)
    {
        error = "";
        if (!File.Exists(brokerExe))
        {
            error = "找不到代理服务程序：" + brokerExe;
            return false;
        }
        if (!TokenService.IsCurrentProcessElevated())
        {
            error = "安装系统服务需要管理员权限";
            return false;
        }

        var binPath = "\"" + brokerExe + "\" --service";
        var scm = Native.OpenSCManagerW(null, null, Native.SC_MANAGER_CONNECT | Native.SC_MANAGER_CREATE_SERVICE);
        if (scm == IntPtr.Zero)
        {
            error = "无法连接服务控制管理器：" + Win32Error.LastText();
            return false;
        }

        IntPtr service = IntPtr.Zero;
        try
        {
            service = Native.OpenServiceW(scm, ServiceName,
                Native.SERVICE_START | Native.SERVICE_STOP | Native.SERVICE_QUERY_STATUS | Native.SERVICE_CHANGE_CONFIG | Native.DELETE | Native.WRITE_DAC);
            if (service != IntPtr.Zero)
            {
                if (!Native.ChangeServiceConfigW(service, Native.SERVICE_WIN32_OWN_PROCESS, Native.SERVICE_AUTO_START,
                        Native.SERVICE_ERROR_NORMAL, binPath, null, IntPtr.Zero, null, null, null,
                        TpmtPaths.ServiceDisplayName))
                {
                    error = "更新服务配置失败：" + Win32Error.LastText();
                    return false;
                }
            }
            else
            {
                var openError = Win32Error.Last;
                if (openError != Native.ERROR_SERVICE_DOES_NOT_EXIST)
                {
                    error = "打开服务失败：" + Win32Error.Text(openError);
                    return false;
                }

                service = Native.CreateServiceW(scm, ServiceName, TpmtPaths.ServiceDisplayName,
                    Native.SERVICE_ALL_ACCESS, Native.SERVICE_WIN32_OWN_PROCESS, Native.SERVICE_AUTO_START,
                    Native.SERVICE_ERROR_NORMAL, binPath, null, IntPtr.Zero, null, null, null);
                if (service == IntPtr.Zero)
                {
                    var code = Win32Error.Last;
                    if (code == Native.ERROR_SERVICE_EXISTS) return Start(out error);
                    error = "创建服务失败：" + Win32Error.Text(code);
                    return false;
                }
            }

            if (!Native.StartServiceW(service, 0, IntPtr.Zero))
            {
                var code = Win32Error.Last;
                if (code != Native.ERROR_SERVICE_ALREADY_RUNNING)
                {
                    error = "启动服务失败：" + Win32Error.Text(code);
                    return false;
                }
            }

            for (int i = 0; i < 40; i++)
            {
                var status = new Native.SERVICE_STATUS_PROCESS();
                if (Native.QueryServiceStatusEx(service, Native.SC_STATUS_PROCESS_INFO, ref status,
                        Marshal.SizeOf<Native.SERVICE_STATUS_PROCESS>(), out _) &&
                    status.dwCurrentState == Native.SERVICE_RUNNING)
                {
                    TpmtLog.Info("TPMT 代理服务已启动，PID " + status.dwProcessId);
                    return true;
                }
                Thread.Sleep(200);
            }

            error = "服务已安装，但未在预期时间内进入运行状态";
            return false;
        }
        finally
        {
            if (service != IntPtr.Zero) Native.CloseServiceHandle(service);
            Native.CloseServiceHandle(scm);
        }
    }

    public static bool Start(out string error)
    {
        error = "";
        var scm = Native.OpenSCManagerW(null, null, Native.SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero) { error = "无法连接服务控制管理器：" + Win32Error.LastText(); return false; }
        IntPtr service = IntPtr.Zero;
        try
        {
            service = Native.OpenServiceW(scm, ServiceName, Native.SERVICE_START | Native.SERVICE_QUERY_STATUS);
            if (service == IntPtr.Zero)
            {
                error = "服务未安装：" + Win32Error.LastText();
                return false;
            }
            if (!Native.StartServiceW(service, 0, IntPtr.Zero))
            {
                var code = Win32Error.Last;
                if (code != Native.ERROR_SERVICE_ALREADY_RUNNING)
                {
                    error = "启动服务失败：" + Win32Error.Text(code);
                    return false;
                }
            }
            for (int i = 0; i < 40; i++)
            {
                var status = new Native.SERVICE_STATUS_PROCESS();
                if (Native.QueryServiceStatusEx(service, Native.SC_STATUS_PROCESS_INFO, ref status,
                        Marshal.SizeOf<Native.SERVICE_STATUS_PROCESS>(), out _) &&
                    status.dwCurrentState == Native.SERVICE_RUNNING) return true;
                Thread.Sleep(200);
            }
            error = "服务未进入运行状态";
            return false;
        }
        finally
        {
            if (service != IntPtr.Zero) Native.CloseServiceHandle(service);
            Native.CloseServiceHandle(scm);
        }
    }

    public static bool Stop(out string error)
    {
        error = "";
        var scm = Native.OpenSCManagerW(null, null, Native.SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero) { error = Win32Error.LastText(); return false; }
        IntPtr service = IntPtr.Zero;
        try
        {
            service = Native.OpenServiceW(scm, ServiceName, Native.SERVICE_STOP | Native.SERVICE_QUERY_STATUS);
            if (service == IntPtr.Zero) { error = Win32Error.LastText(); return false; }
            var status = new Native.SERVICE_STATUS();
            Native.ControlService(service, Native.SERVICE_CONTROL_STOP, ref status);
            for (int i = 0; i < 50; i++)
            {
                var process = new Native.SERVICE_STATUS_PROCESS();
                if (Native.QueryServiceStatusEx(service, Native.SC_STATUS_PROCESS_INFO, ref process,
                        Marshal.SizeOf<Native.SERVICE_STATUS_PROCESS>(), out _) &&
                    process.dwCurrentState == Native.SERVICE_STOPPED) return true;
                Thread.Sleep(200);
            }
            error = "停止服务超时";
            return false;
        }
        finally
        {
            if (service != IntPtr.Zero) Native.CloseServiceHandle(service);
            Native.CloseServiceHandle(scm);
        }
    }

    public static bool Uninstall(out string error)
    {
        error = "";
        Stop(out _);
        var scm = Native.OpenSCManagerW(null, null, Native.SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero) { error = Win32Error.LastText(); return false; }
        IntPtr service = IntPtr.Zero;
        try
        {
            service = Native.OpenServiceW(scm, ServiceName, Native.DELETE | Native.SERVICE_QUERY_STATUS);
            if (service == IntPtr.Zero)
            {
                var code = Win32Error.Last;
                if (code == Native.ERROR_SERVICE_DOES_NOT_EXIST) return true;
                error = Win32Error.Text(code);
                return false;
            }
            if (!Native.DeleteService(service))
            {
                error = "删除服务失败：" + Win32Error.LastText();
                return false;
            }
            TpmtLog.Info("已卸载 TPMT 代理服务");
            return true;
        }
        finally
        {
            if (service != IntPtr.Zero) Native.CloseServiceHandle(service);
            Native.CloseServiceHandle(scm);
        }
    }

    public static string? LocateBrokerExecutable()
    {
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "TPMT.Broker.exe"),
            Path.Combine(baseDir, "broker", "TPMT.Broker.exe"),
            Path.Combine(baseDir, "..", "..", "..", "..", "TPMT.Broker", "bin", "Debug", "net8.0-windows", "TPMT.Broker.exe"),
            Path.Combine(baseDir, "..", "..", "..", "..", "TPMT.Broker", "bin", "Release", "net8.0-windows", "TPMT.Broker.exe")
        };
        foreach (var candidate in candidates)
        {
            try { if (File.Exists(Path.GetFullPath(candidate))) return Path.GetFullPath(candidate); }
            catch { }
        }
        return null;
    }
}
