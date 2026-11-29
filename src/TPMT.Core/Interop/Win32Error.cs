using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace TPMT.Core.Interop;

internal static class Win32Error
{
    public static int Last => Marshal.GetLastWin32Error();

    public static string Text(int code)
    {
        if (code == 0) return "操作成功";
        try
        {
            return new Win32Exception(code).Message + " (0x" + code.ToString("X8") + ")";
        }
        catch
        {
            return "未知错误 (0x" + code.ToString("X8") + ")";
        }
    }

    public static string LastText() => Text(Last);
}
