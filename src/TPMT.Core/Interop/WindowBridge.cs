using System;
using System.Runtime.InteropServices;
using System.Text;

namespace TPMT.Core.Interop;

/// <summary>拖放代理与主窗口之间的轻量窗口协作。</summary>
public static class WindowBridge
{
    public const long MessageTag = 0x544D5054; // "TPMT"
    public const int WmCopyData = 0x004A;

    public static void MakeDropOverlay(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        var style = Native.GetWindowLongPtrW(hwnd, Native.GWL_EXSTYLE).ToInt64();
        Native.SetWindowLongPtrW(hwnd, Native.GWL_EXSTYLE,
            new IntPtr(style | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE));
    }

    public static void SetOwner(IntPtr hwnd, IntPtr owner)
    {
        if (hwnd == IntPtr.Zero || owner == IntPtr.Zero) return;
        Native.SetWindowLongPtrW(hwnd, Native.GWLP_HWNDPARENT, owner);
    }

    public static void Hide(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero) Native.ShowWindow(hwnd, Native.SW_HIDE);
    }

    public static void ShowAt(IntPtr hwnd, int x, int y, int width, int height)
    {
        if (hwnd == IntPtr.Zero) return;
        Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, width, height,
            Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
    }

    public static bool IsAlive(IntPtr hwnd) => hwnd != IntPtr.Zero && Native.IsWindow(hwnd);

    public static void Close(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero) Native.PostMessageW(hwnd, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    public static void SendText(IntPtr target, IntPtr sender, string message)
    {
        if (target == IntPtr.Zero) return;

        var bytes = Encoding.Unicode.GetBytes(message);
        var pointer = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, pointer, bytes.Length);
            var data = new Native.COPYDATASTRUCT
            {
                dwData = (IntPtr)MessageTag,
                cbData = bytes.Length,
                lpData = pointer
            };
            Native.SendMessageW(target, Native.WM_COPYDATA, sender, ref data);
        }
        finally
        {
            Marshal.FreeHGlobal(pointer);
        }
    }

    public static bool IsTextMessage(IntPtr lParam)
    {
        if (lParam == IntPtr.Zero) return false;
        var data = Marshal.PtrToStructure<Native.COPYDATASTRUCT>(lParam);
        return data.dwData == (IntPtr)MessageTag && data.cbData > 0;
    }

    public static string? ReadText(IntPtr lParam)
    {
        if (!IsTextMessage(lParam)) return null;
        var data = Marshal.PtrToStructure<Native.COPYDATASTRUCT>(lParam);
        return Marshal.PtrToStringUni(data.lpData, data.cbData / 2);
    }
}
