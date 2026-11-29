using System;
using System.Runtime.InteropServices;
using System.Threading;
using TPMT.Core.Interop;
using TPMT.Core.Logging;

namespace TPMT.Core.Service;

/// <summary>Windows 服务宿主：注册服务主函数与控制处理，管理组件生命周期。</summary>
public static class TpmtServiceHost
{
    private static IntPtr _statusHandle;
    private static readonly ManualResetEvent StopEvent = new(false);
    private static Native.ServiceMainDelegate? _serviceMain;
    private static Native.HandlerExDelegate? _handler;
    private static Func<IDisposable>? _factory;

    public static void Run(Func<IDisposable> componentFactory)
    {
        _factory = componentFactory;
        _serviceMain = ServiceMain;
        var table = new Native.SERVICE_TABLE_ENTRY[2];
        table[0].lpServiceName = TpmtPaths.ServiceName;
        table[0].lpServiceProc = Marshal.GetFunctionPointerForDelegate(_serviceMain);
        table[1].lpServiceName = null;
        table[1].lpServiceProc = IntPtr.Zero;

        if (!Native.StartServiceCtrlDispatcherW(table))
        {
            TpmtLog.Error("StartServiceCtrlDispatcher 失败：" + Win32Error.LastText());
        }
    }

    private static void ServiceMain(int argc, IntPtr argv)
    {
        _handler = HandleControl;
        _statusHandle = Native.RegisterServiceCtrlHandlerExW(TpmtPaths.ServiceName,
            Marshal.GetFunctionPointerForDelegate(_handler), IntPtr.Zero);

        SetStatus(Native.SERVICE_START_PENDING, 0, 4000);
        IDisposable? component = null;
        try
        {
            TpmtPaths.EnsureDirectories();
            LegacyCleanup.Run();
            Native.ProcessIdToSessionId(Native.GetCurrentProcessId(), out var session);
            TpmtLog.Info("TPMT 代理服务启动，Session=" + session);
            component = _factory?.Invoke();
            SetStatus(Native.SERVICE_RUNNING, Native.SERVICE_ACCEPT_STOP | Native.SERVICE_ACCEPT_SHUTDOWN, 0);
            StopEvent.WaitOne();
            SetStatus(Native.SERVICE_STOP_PENDING, 0, 5000);
        }
        catch (Exception ex)
        {
            TpmtLog.Error("服务运行失败：" + ex);
            SetStatus(Native.SERVICE_STOPPED, 0, 0, 1);
            try { component?.Dispose(); } catch { }
            return;
        }

        try { component?.Dispose(); } catch (Exception ex) { TpmtLog.Error("服务停止清理失败：" + ex.Message); }
        SetStatus(Native.SERVICE_STOPPED, 0, 0);
        TpmtLog.Info("TPMT 代理服务已停止");
    }

    private static int HandleControl(int control, int eventType, IntPtr eventData, IntPtr context)
    {
        switch (control)
        {
            case (int)Native.SERVICE_CONTROL_STOP:
            case (int)Native.SERVICE_CONTROL_SHUTDOWN:
                SetStatus(Native.SERVICE_STOP_PENDING, 0, 5000);
                StopEvent.Set();
                return 0;
            default:
                return 0;
        }
    }

    private static void SetStatus(uint state, uint accepted, uint waitHint, uint exitCode = 0)
    {
        if (_statusHandle == IntPtr.Zero) return;
        var status = new Native.SERVICE_STATUS
        {
            dwServiceType = Native.SERVICE_WIN32_OWN_PROCESS,
            dwCurrentState = state,
            dwControlsAccepted = accepted,
            dwWin32ExitCode = exitCode,
            dwWaitHint = waitHint
        };
        Native.SetServiceStatus(_statusHandle, ref status);
    }
}