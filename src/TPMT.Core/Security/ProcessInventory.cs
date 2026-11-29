using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using TPMT.Core.Interop;
using TPMT.Core.Models;

namespace TPMT.Core.Security;

public static class ProcessInventory
{
    public static List<ProcessEntry> Snapshot()
    {
        var list = new List<ProcessEntry>();
        var names = new Dictionary<int, string>();
        var snap = Native.CreateToolhelp32Snapshot(Native.TH32CS_SNAPPROCESS, 0);
        if (snap != IntPtr.Zero && snap != new IntPtr(-1))
        {
            try
            {
                var entry = new Native.PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<Native.PROCESSENTRY32W>() };
                if (Native.Process32FirstW(snap, ref entry))
                {
                    do
                    {
                        var pid = (int)entry.th32ProcessID;
                        if (pid > 0) names[pid] = entry.szExeFile;
                    } while (Native.Process32NextW(snap, ref entry));
                }
            }
            finally { Native.CloseHandle(snap); }
        }

        var accountCache = new Dictionary<string, string>();
        foreach (var pair in names)
        {
            var item = new ProcessEntry { Pid = pair.Key, Name = pair.Value };
            Native.ProcessIdToSessionId((uint)pair.Key, out var session);
            item.SessionId = (int)session;

            var proc = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pair.Key);
            if (proc == IntPtr.Zero)
            {
                item.User = "—";
                item.Integrity = "—";
                list.Add(item);
                continue;
            }

            try
            {
                item.ExePath = QueryImagePath(proc);
                if (Native.OpenProcessToken(proc, Native.TOKEN_QUERY, out var token))
                {
                    using (token)
                    {
                        var identity = TokenService.Describe(token);
                        if (!accountCache.TryGetValue(identity.Sid, out var account))
                        {
                            account = string.IsNullOrEmpty(identity.AccountName) ? identity.Sid : identity.AccountName;
                            accountCache[identity.Sid] = account;
                        }
                        item.Sid = identity.Sid;
                        item.User = account;
                        item.Integrity = identity.Integrity;
                        item.Elevated = identity.Elevated;
                        item.Queryable = true;
                    }
                }
                else
                {
                    item.User = "—";
                }
            }
            finally { Native.CloseHandle(proc); }

            list.Add(item);
        }

        return list.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Pid).ToList();
    }

    public static string QueryImagePath(IntPtr process)
    {
        var sb = new StringBuilder(1024);
        uint size = (uint)sb.Capacity;
        if (Native.QueryFullProcessImageNameW(process, 0, sb, ref size)) return sb.ToString();
        return "";
    }

    public static string? GetImagePath(int pid)
    {
        var proc = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (proc == IntPtr.Zero) return null;
        try
        {
            var path = QueryImagePath(proc);
            return string.IsNullOrEmpty(path) ? null : path;
        }
        finally { Native.CloseHandle(proc); }
    }

    public static bool IsRunning(string path)
    {
        var name = System.IO.Path.GetFileName(path);
        foreach (var probe in Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(name)))
        {
            try
            {
                var full = GetImagePath(probe.Id);
                if (full != null && string.Equals(full, path, StringComparison.OrdinalIgnoreCase)) return true;
            }
            finally { probe.Dispose(); }
        }
        return false;
    }
}
