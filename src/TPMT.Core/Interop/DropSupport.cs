using System;
using System.Text;
using TPMT.Core.Logging;

namespace TPMT.Core.Interop;

/// <summary>让窗口接收来自较低完整性进程（资源管理器）的拖放。</summary>
public static class DropSupport
{
    public const int WmDropFiles = 0x0233;

    public static void Enable(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        var filter = Native.ChangeWindowMessageFilterEx(hwnd, Native.WM_DROPFILES, Native.MSGFLT_ALLOW, IntPtr.Zero);
        filter &= Native.ChangeWindowMessageFilterEx(hwnd, Native.WM_COPYDATA, Native.MSGFLT_ALLOW, IntPtr.Zero);
        filter &= Native.ChangeWindowMessageFilterEx(hwnd, Native.WM_COPYGLOBALDATA, Native.MSGFLT_ALLOW, IntPtr.Zero);
        Native.ChangeWindowMessageFilter(Native.WM_DROPFILES, Native.MSGFLT_ALLOW);
        Native.ChangeWindowMessageFilter(Native.WM_COPYGLOBALDATA, Native.MSGFLT_ALLOW);
        Native.DragAcceptFiles(hwnd, true);

        // 双保险：显式设置 WS_EX_ACCEPTFILES
        var style = Native.GetWindowLongPtrW(hwnd, Native.GWL_EXSTYLE).ToInt64();
        if ((style & Native.WS_EX_ACCEPTFILES) == 0)
            Native.SetWindowLongPtrW(hwnd, Native.GWL_EXSTYLE, new IntPtr(style | Native.WS_EX_ACCEPTFILES));

        TpmtLog.Info("拖放支持已启用：hwnd=0x" + hwnd.ToString("X") + " filter=" + filter +
                     " exstyle=0x" + Native.GetWindowLongPtrW(hwnd, Native.GWL_EXSTYLE).ToInt64().ToString("X"));
    }

    public static string? FirstPath(IntPtr hDrop)
    {
        var count = (int)Native.DragQueryFileW(hDrop, 0xFFFFFFFF, null, 0);
        if (count <= 0) return null;
        var buffer = new StringBuilder(1024);
        return Native.DragQueryFileW(hDrop, 0, buffer, (uint)buffer.Capacity) > 0 ? buffer.ToString() : null;
    }

    public static void Finish(IntPtr hDrop) => Native.DragFinish(hDrop);
}