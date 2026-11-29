using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using TPMT.Core.Interop;
using TPMT.Core.Logging;

namespace TPMT.Core.Security;

public enum ElevationMode
{
    TrustedInstaller,
    System,
    CurrentUser,
    SpecificProcess,
    Full
}

public sealed class TokenIdentity
{
    public string Sid { get; set; } = "";
    public string AccountName { get; set; } = "";
    public string Integrity { get; set; } = "未知";
    public bool Elevated { get; set; }
    public string ElevationType { get; set; } = "";
    public int SessionId { get; set; }
    public List<string> Privileges { get; set; } = new();

    public bool IsTrustedInstaller => Sid == Tokens.TrustedInstallerSid;
    public bool IsSystem => Sid == Tokens.SystemSid;
    public bool IsAdministrators => Sid == Tokens.AdministratorsSid;

    /// <summary>令牌组中是否包含 TrustedInstaller 服务 SID（新版 Windows 中该服务以 LocalSystem 运行，SID 在组里）。</summary>
    public bool TrustedInstallerMember { get; set; }

    public string Display
    {
        get
        {
            var name = string.IsNullOrEmpty(AccountName) ? Sid : AccountName;
            return TrustedInstallerMember && Sid != Tokens.TrustedInstallerSid
                ? name + "（含 TrustedInstaller）"
                : name;
        }
    }
}

public static class Tokens
{
    public const string SystemSid = "S-1-5-18";
    public const string LocalServiceSid = "S-1-5-19";
    public const string NetworkServiceSid = "S-1-5-20";
    public const string AdministratorsSid = "S-1-5-32-544";
    public const string UsersSid = "S-1-5-32-545";
    public const string EveryoneSid = "S-1-1-0";
    public const string TrustedInstallerSid = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";

    public const string IntegritySystem = "S-1-16-16384";
    public const string IntegrityHigh = "S-1-16-12288";
    public const string IntegrityMedium = "S-1-16-8192";
    public const string IntegrityLow = "S-1-16-4096";

    public static int IntegrityRid(string sid)
    {
        var idx = sid.LastIndexOf('-');
        return idx >= 0 && int.TryParse(sid[(idx + 1)..], out var rid) ? rid : 0;
    }

    public static string IntegrityName(string sid)
    {
        return IntegrityRid(sid) switch
        {
            0 => "Untrusted",
            4096 => "Low",
            8192 => "Medium",
            12288 => "High",
            16384 => "System",
            20480 => "Protected",
            _ => "Unknown"
        };
    }

    public static string IntegritySid(string name) => name switch
    {
        "System" => IntegritySystem,
        "High" => IntegrityHigh,
        "Medium" => IntegrityMedium,
        "Low" => IntegrityLow,
        _ => IntegrityMedium
    };
}

public static class TokenService
{
    private static readonly string[] DesiredPrivileges =
    {
        "SeDebugPrivilege",
        "SeAssignPrimaryTokenPrivilege",
        "SeIncreaseQuotaPrivilege",
        "SeImpersonatePrivilege",
        "SeTcbPrivilege",
        "SeSecurityPrivilege",
        "SeBackupPrivilege",
        "SeRestorePrivilege",
        "SeTakeOwnershipPrivilege",
        "SeRelabelPrivilege",
        "SeCreateSymbolicLinkPrivilege",
        "SeLoadDriverPrivilege",
        "SeSystemEnvironmentPrivilege"
    };

    public static int CurrentSessionId
    {
        get
        {
            Native.ProcessIdToSessionId(Native.GetCurrentProcessId(), out var sid);
            return (int)sid;
        }
    }

    public static int ActiveConsoleSessionId => (int)Native.WTSGetActiveConsoleSessionId();

    public static bool IsCurrentProcessElevated()
    {
        if (!Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TOKEN_QUERY, out var token))
            return false;
        using (token)
        {
            var ptr = GetInfoBuffer(token, Native.TokenElevation, 4);
            if (ptr == IntPtr.Zero) return false;
            try
            {
                var elev = Marshal.PtrToStructure<Native.TOKEN_ELEVATION>(ptr);
                return elev.TokenIsElevated != 0;
            }
            finally { Marshal.FreeHGlobal(ptr); }
        }
    }

    public static bool IsCurrentProcessAdmin()
    {
        if (!Native.ConvertStringSidToSidW(Tokens.AdministratorsSid, out var sid)) return false;
        try
        {
            return Native.CheckTokenMembership(IntPtr.Zero, sid, out var member) && member;
        }
        finally { Native.LocalFree(sid); }
    }

    public static TokenIdentity DescribeCurrent()
    {
        if (!Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TOKEN_QUERY, out var token))
            return new TokenIdentity();
        using (token) return Describe(token);
    }

    public static string CurrentUserSid()
    {
        if (!Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TOKEN_QUERY, out var token)) return "";
        using (token) return Describe(token).Sid;
    }

    /// <summary>
    /// 直接解析 TokenGroups 判断组成员资格。
    /// 注意：CheckTokenMembership 对主令牌会返回 ERROR_INVALID_PARAMETER，不能用于跨进程令牌。
    /// </summary>
    public static bool IsTokenMemberOf(SafeTokenHandle token, string sidString)
    {
        var ptr = GetInfoBuffer(token, Native.TokenGroups, 8);
        if (ptr == IntPtr.Zero) return false;
        try
        {
            var count = Marshal.ReadInt32(ptr);
            var entrySize = Marshal.SizeOf<Native.SID_AND_ATTRIBUTES>();
            var offset = IntPtr.Size == 8 ? 8 : 4;
            const uint seGroupUseForDenyOnly = 0x10;
            for (var i = 0; i < count; i++)
            {
                var entry = Marshal.PtrToStructure<Native.SID_AND_ATTRIBUTES>(IntPtr.Add(ptr, offset + i * entrySize));
                if (!string.Equals(SidToString(entry.Sid), sidString, StringComparison.OrdinalIgnoreCase)) continue;
                return (entry.Attributes & seGroupUseForDenyOnly) == 0;
            }
            return false;
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    public static bool EnablePrivilege(string name)
    {
        if (!Native.OpenProcessToken(Native.GetCurrentProcess(),
                Native.TOKEN_ADJUST_PRIVILEGES | Native.TOKEN_QUERY, out var token))
            return false;
        using (token)
        {
            if (!Native.LookupPrivilegeValueW(null, name, out var luid)) return false;
            var tp = new Native.TOKEN_PRIVILEGES
            {
                PrivilegeCount = 1,
                Privileges = new Native.LUID_AND_ATTRIBUTES { Luid = luid, Attributes = Native.SE_PRIVILEGE_ENABLED }
            };
            if (!Native.AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero)) return false;
            return Marshal.GetLastWin32Error() != Native.ERROR_NOT_ALL_ASSIGNED;
        }
    }

    /// <summary>尽可能启用提权所需的全套特权，返回未能获得的特权列表。</summary>
    public static List<string> EnableAllPrivileges()
    {
        var missing = new List<string>();
        foreach (var name in DesiredPrivileges)
        {
            if (!EnablePrivilege(name)) missing.Add(name);
        }
        return missing;
    }

    /// <summary>启用指定令牌中的全部特权（用于完全态回退令牌）。</summary>
    public static void EnableAllPrivilegesOnToken(SafeTokenHandle token)
    {
        try
        {
            var size = 0;
            Native.GetTokenInformation(token, Native.TokenPrivileges, IntPtr.Zero, 0, out size);
            if (size <= 0) return;

            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (!Native.GetTokenInformation(token, Native.TokenPrivileges, buffer, size, out _)) return;

                var count = Marshal.ReadInt32(buffer);
                var entrySize = Marshal.SizeOf<Native.LUID_AND_ATTRIBUTES>();
                for (var i = 0; i < count; i++)
                {
                    var entry = Marshal.PtrToStructure<Native.LUID_AND_ATTRIBUTES>(IntPtr.Add(buffer, 4 + i * entrySize));
                    entry.Attributes = Native.SE_PRIVILEGE_ENABLED;
                    var state = new Native.TOKEN_PRIVILEGES { PrivilegeCount = 1, Privileges = entry };
                    Native.AdjustTokenPrivileges(token, false, ref state, 0, IntPtr.Zero, IntPtr.Zero);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
        }
    }

    /// <summary>打开当前进程令牌用于调整特权。</summary>
    public static SafeTokenHandle? OpenCurrentTokenForAdjust(out string error)
    {
        error = "";
        if (Native.OpenProcessToken(Native.GetCurrentProcess(),
                Native.TOKEN_ADJUST_PRIVILEGES | Native.TOKEN_QUERY, out var token))
            return token;

        error = "无法打开当前令牌：" + Win32Error.LastText();
        return null;
    }

    /// <summary>读取令牌中的特权及启用状态。</summary>
    public static List<(string Name, bool Enabled)> GetTokenPrivileges(SafeTokenHandle token)
    {
        var result = new List<(string, bool)>();
        try
        {
            var size = 0;
            Native.GetTokenInformation(token, Native.TokenPrivileges, IntPtr.Zero, 0, out size);
            if (size <= 0) return result;

            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (!Native.GetTokenInformation(token, Native.TokenPrivileges, buffer, size, out _)) return result;

                var count = Marshal.ReadInt32(buffer);
                var entrySize = Marshal.SizeOf<Native.LUID_AND_ATTRIBUTES>();
                for (var i = 0; i < count; i++)
                {
                    var entry = Marshal.PtrToStructure<Native.LUID_AND_ATTRIBUTES>(IntPtr.Add(buffer, 4 + i * entrySize));

                    // 受限令牌中被移除的特权无法再启用，不计入
                    if ((entry.Attributes & 0x4) != 0) continue;

                    var name = new StringBuilder(128);
                    var length = name.Capacity;
                    if (!Native.LookupPrivilegeNameW(null, ref entry.Luid, name, ref length)) continue;
                    result.Add((name.ToString(), (entry.Attributes & Native.SE_PRIVILEGE_ENABLED) != 0));
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
        }

        return result;
    }

    public static SafeTokenHandle? OpenProcessTokenById(int pid, out string error)
    {
        error = "";
        var proc = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (proc == IntPtr.Zero)
        {
            error = "无法打开进程 " + pid + "：" + Win32Error.LastText();
            return null;
        }
        try
        {
            if (!Native.OpenProcessToken(proc, Native.TOKEN_DUPLICATE | Native.TOKEN_QUERY | Native.TOKEN_ASSIGN_PRIMARY, out var token))
            {
                error = "无法读取进程 " + pid + " 的令牌：" + Win32Error.LastText();
                return null;
            }
            return token;
        }
        finally { Native.CloseHandle(proc); }
    }

    public static SafeTokenHandle? DuplicatePrimary(SafeTokenHandle source, out string error)
    {
        error = "";
        const uint access = Native.TOKEN_ASSIGN_PRIMARY | Native.TOKEN_DUPLICATE | Native.TOKEN_QUERY |
                            Native.TOKEN_ADJUST_DEFAULT | Native.TOKEN_ADJUST_SESSIONID |
                            Native.TOKEN_ADJUST_PRIVILEGES | Native.TOKEN_ADJUST_GROUPS | Native.TOKEN_IMPERSONATE;

        if (Native.DuplicateTokenEx(source, access, IntPtr.Zero, Native.SECURITY_IMPERSONATION, Native.TokenPrimary, out var dup))
            return dup;
        if (Native.DuplicateTokenEx(source, Native.MAXIMUM_ALLOWED, IntPtr.Zero, Native.SECURITY_IMPERSONATION, Native.TokenPrimary, out dup))
            return dup;
        error = "复制主令牌失败：" + Win32Error.LastText();
        return null;
    }

    public static TokenIdentity Describe(SafeTokenHandle token)
    {
        var identity = new TokenIdentity();
        var userPtr = GetInfoBuffer(token, Native.TokenUser, 8);
        if (userPtr != IntPtr.Zero)
        {
            try
            {
                var user = Marshal.PtrToStructure<Native.TOKEN_USER>(userPtr);
                identity.Sid = SidToString(user.User.Sid);
                identity.AccountName = AccountName(user.User.Sid);
            }
            finally { Marshal.FreeHGlobal(userPtr); }
        }

        var integPtr = GetInfoBuffer(token, Native.TokenIntegrityLevel, 8);
        if (integPtr != IntPtr.Zero)
        {
            try
            {
                var label = Marshal.PtrToStructure<Native.TOKEN_MANDATORY_LABEL>(integPtr);
                var sid = SidToString(label.Label.Sid);
                identity.Integrity = Tokens.IntegrityName(sid) + " (" + Tokens.IntegrityRid(sid) + ")";
            }
            finally { Marshal.FreeHGlobal(integPtr); }
        }

        var elevPtr = GetInfoBuffer(token, Native.TokenElevation, 4);
        if (elevPtr != IntPtr.Zero)
        {
            try { identity.Elevated = Marshal.PtrToStructure<Native.TOKEN_ELEVATION>(elevPtr).TokenIsElevated != 0; }
            finally { Marshal.FreeHGlobal(elevPtr); }
        }

        var typePtr = GetInfoBuffer(token, Native.TokenElevationType, 4);
        if (typePtr != IntPtr.Zero)
        {
            try
            {
                var value = Marshal.ReadInt32(typePtr);
                identity.ElevationType = value switch { 1 => "默认", 2 => "完全提升", 3 => "受限", _ => value.ToString() };
            }
            finally { Marshal.FreeHGlobal(typePtr); }
        }

        var sessPtr = GetInfoBuffer(token, Native.TokenSessionId, 4);
        if (sessPtr != IntPtr.Zero)
        {
            try { identity.SessionId = Marshal.ReadInt32(sessPtr); }
            finally { Marshal.FreeHGlobal(sessPtr); }
        }

        identity.Privileges = GetPrivileges(token);
        identity.TrustedInstallerMember = IsTokenMemberOf(token, Tokens.TrustedInstallerSid);
        return identity;
    }

    public static List<string> GetPrivileges(SafeTokenHandle token)
    {
        var list = new List<string>();
        var ptr = GetInfoBuffer(token, Native.TokenPrivileges, 8);
        if (ptr == IntPtr.Zero) return list;
        try
        {
            var count = Marshal.ReadInt32(ptr);
            var entrySize = Marshal.SizeOf<Native.LUID_AND_ATTRIBUTES>();
            for (int i = 0; i < count; i++)
            {
                var entryPtr = IntPtr.Add(ptr, 4 + i * entrySize);
                var entry = Marshal.PtrToStructure<Native.LUID_AND_ATTRIBUTES>(entryPtr);
                var name = new StringBuilder(128);
                var len = name.Capacity;
                var luid = entry.Luid;
                if (Native.LookupPrivilegeNameW(null, ref luid, name, ref len))
                {
                    var state = (entry.Attributes & Native.SE_PRIVILEGE_ENABLED) != 0 ? "✓" : "·";
                    list.Add(state + " " + name);
                }
            }
        }
        finally { Marshal.FreeHGlobal(ptr); }
        return list;
    }

    public static string SidToString(IntPtr sid)
    {
        if (sid == IntPtr.Zero) return "";
        if (!Native.ConvertSidToStringSidW(sid, out var str)) return "";
        try { return Marshal.PtrToStringUni(str) ?? ""; }
        finally { Native.LocalFree(str); }
    }

    public static string AccountName(IntPtr sid)
    {
        if (sid == IntPtr.Zero) return "";
        var name = new StringBuilder(256);
        var domain = new StringBuilder(256);
        int nameLen = name.Capacity, domainLen = domain.Capacity;
        if (!Native.LookupAccountSidW(null, sid, name, ref nameLen, domain, ref domainLen, out _))
            return SidToString(sid);
        var n = name.ToString();
        var d = domain.ToString();
        return string.IsNullOrEmpty(d) ? n : d + "\\" + n;
    }

    public static string AccountNameFromSidString(string sid)
    {
        if (!Native.ConvertStringSidToSidW(sid, out var ptr)) return sid;
        try { return AccountName(ptr); }
        finally { Native.LocalFree(ptr); }
    }

    public static bool TrySetSessionId(SafeTokenHandle token, int sessionId)
    {
        if (!EnablePrivilege("SeTcbPrivilege"))
        {
            TpmtLog.Debug("SeTcbPrivilege 不可用，跳过令牌会话修改");
            return false;
        }
        var value = sessionId;
        if (!Native.SetTokenInformation(token, Native.TokenSessionId, ref value, sizeof(int)))
        {
            TpmtLog.Debug("SetTokenInformation(TokenSessionId) 失败: " + Win32Error.LastText());
            return false;
        }
        return true;
    }

    public static int GetSessionId(SafeTokenHandle token)
    {
        var ptr = GetInfoBuffer(token, Native.TokenSessionId, 4);
        if (ptr == IntPtr.Zero) return 0;
        try { return Marshal.ReadInt32(ptr); }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    /// <summary>按模式获取可用于 CreateProcessAsUser 的主令牌。</summary>
    public static SafeTokenHandle? Acquire(ElevationMode mode, int sourcePid, out string error, out string source)
    {
        error = "";
        source = "";
        EnableAllPrivileges();

        switch (mode)
        {
            case ElevationMode.TrustedInstaller:
                return AcquireTrustedInstaller(out error, out source);
            case ElevationMode.System:
                return AcquireSystem(out error, out source);
            case ElevationMode.CurrentUser:
            {
                source = "当前进程 (" + Environment.UserName + ")";
                if (!Native.OpenProcessToken(Native.GetCurrentProcess(),
                        Native.TOKEN_DUPLICATE | Native.TOKEN_QUERY | Native.TOKEN_ASSIGN_PRIMARY, out var own))
                {
                    error = "无法打开当前进程令牌：" + Win32Error.LastText();
                    return null;
                }
                using (own)
                {
                    var dup = DuplicatePrimary(own, out error);
                    return dup;
                }
            }
            case ElevationMode.SpecificProcess:
            {
                var raw = OpenProcessTokenById(sourcePid, out error);
                if (raw == null) return null;
                using (raw)
                {
                    var identity = Describe(raw);
                    source = "PID " + sourcePid + " / " + identity.Display;
                    return DuplicatePrimary(raw, out error);
                }
            }
            default:
                error = "未知的提权模式";
                return null;
        }
    }

    private static SafeTokenHandle? AcquireSystem(out string error, out string source)
    {
        error = "";
        source = "";

        // 代理服务本身即以 LocalSystem 运行：直接复制自身令牌最可靠，避免受保护进程无法打开的问题
        var self = DescribeCurrent();
        if (self.Sid == Tokens.SystemSid)
        {
            if (Native.OpenProcessToken(Native.GetCurrentProcess(),
                    Native.TOKEN_DUPLICATE | Native.TOKEN_QUERY | Native.TOKEN_ASSIGN_PRIMARY, out var own))
            {
                using (own)
                {
                    var duplicate = DuplicatePrimary(own, out var dupError);
                    if (duplicate != null)
                    {
                        source = "当前 SYSTEM 进程";
                        var targetSession = ActiveConsoleSessionId == 0 ? CurrentSessionId : ActiveConsoleSessionId;
                        TrySetSessionId(duplicate, targetSession);
                        return duplicate;
                    }
                    error = dupError;
                }
            }
            else
            {
                error = "无法打开当前 SYSTEM 令牌：" + Win32Error.LastText();
            }
        }
        var session = ActiveConsoleSessionId == 0 ? CurrentSessionId : ActiveConsoleSessionId;
        var candidates = new List<(string Name, int? Session)>
        {
            ("winlogon.exe", session),
            ("winlogon.exe", null),
            ("services.exe", null)
        };

        foreach (var (name, sess) in candidates)
        {
            foreach (var pid in FindProcessIds(name, sess))
            {
                var raw = OpenProcessTokenById(pid, out var err);
                if (raw == null) { error = err; continue; }
                using (raw)
                {
                    var identity = Describe(raw);
                    if (identity.Sid != Tokens.SystemSid) continue;
                    var dup = DuplicatePrimary(raw, out var dupErr);
                    if (dup != null)
                    {
                        source = name + " (PID " + pid + ")";
                        TrySetSessionId(dup, session);
                        return dup;
                    }
                    error = dupErr;
                }
            }
        }

        if (string.IsNullOrEmpty(error))
            error = "未找到 SYSTEM 令牌来源进程（winlogon.exe / services.exe），请确认已启用 SeDebugPrivilege。";
        return null;
    }

    private static SafeTokenHandle? AcquireTrustedInstaller(out string error, out string source)
    {
        error = "";
        source = "";
        var pid = EnsureTrustedInstaller(out var ensureError);
        if (pid <= 0)
        {
            error = ensureError;
            return null;
        }

        var raw = OpenProcessTokenById(pid, out var tokenError);
        if (raw == null)
        {
            error = tokenError;
            return null;
        }
        using (raw)
        {
            var identity = Describe(raw);
            if (identity.Sid != Tokens.TrustedInstallerSid && !identity.TrustedInstallerMember)
            {
                error = "TrustedInstaller.exe 的令牌中不含 TrustedInstaller 服务 SID：" + identity.Display;
                return null;
            }
            var dup = DuplicatePrimary(raw, out var dupError);
            if (dup == null)
            {
                error = dupError;
                return null;
            }
            source = "TrustedInstaller.exe (PID " + pid + ")";
            var session = ActiveConsoleSessionId == 0 ? CurrentSessionId : ActiveConsoleSessionId;
            TrySetSessionId(dup, session);
            return dup;
        }
    }

    /// <summary>确保 Windows Modules Installer 服务运行，并返回 TrustedInstaller.exe 的 PID。</summary>
    public static int EnsureTrustedInstaller(out string error)
    {
        error = "";
        var existing = FindProcessIds("TrustedInstaller.exe", null);
        if (existing.Count > 0) return existing[0];

        var scm = Native.OpenSCManagerW(null, null, Native.SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero)
        {
            error = "无法连接服务控制管理器：" + Win32Error.LastText() + "（需要管理员权限）";
            return 0;
        }

        IntPtr service = IntPtr.Zero;
        try
        {
            service = Native.OpenServiceW(scm, "TrustedInstaller",
                Native.SERVICE_START | Native.SERVICE_QUERY_STATUS);
            if (service == IntPtr.Zero)
            {
                error = "无法打开 TrustedInstaller 服务（Windows Modules Installer）：" + Win32Error.LastText();
                return 0;
            }

            if (!Native.StartServiceW(service, 0, IntPtr.Zero))
            {
                var code = Win32Error.Last;
                if (code != Native.ERROR_SERVICE_ALREADY_RUNNING)
                    TpmtLog.Warn("启动 TrustedInstaller 服务返回: " + Win32Error.Text(code));
            }

            var status = new Native.SERVICE_STATUS_PROCESS();
            var size = Marshal.SizeOf<Native.SERVICE_STATUS_PROCESS>();
            for (int i = 0; i < 40; i++)
            {
                if (Native.QueryServiceStatusEx(service, Native.SC_STATUS_PROCESS_INFO, ref status, size, out _))
                {
                    if (status.dwCurrentState == Native.SERVICE_RUNNING && status.dwProcessId != 0)
                    {
                        var found = FindProcessIds("TrustedInstaller.exe", null);
                        if (found.Count > 0) return found[0];
                    }
                }
                Thread.Sleep(250);
            }

            var pids = FindProcessIds("TrustedInstaller.exe", null);
            if (pids.Count > 0) return pids[0];

            error = "TrustedInstaller 服务未能及时就绪，请确认 \"Windows Modules Installer\" 服务未被禁用。";
            return 0;
        }
        finally
        {
            if (service != IntPtr.Zero) Native.CloseServiceHandle(service);
            if (scm != IntPtr.Zero) Native.CloseServiceHandle(scm);
        }
    }

    public static List<int> FindProcessIds(string exeName, int? sessionId)
    {
        var result = new List<int>();
        var snap = Native.CreateToolhelp32Snapshot(Native.TH32CS_SNAPPROCESS, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return result;
        try
        {
            var entry = new Native.PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<Native.PROCESSENTRY32W>() };
            if (!Native.Process32FirstW(snap, ref entry)) return result;
            do
            {
                if (!string.Equals(entry.szExeFile, exeName, StringComparison.OrdinalIgnoreCase)) continue;
                var pid = (int)entry.th32ProcessID;
                if (pid == 0) continue;
                if (sessionId.HasValue)
                {
                    if (!Native.ProcessIdToSessionId((uint)pid, out var sid) || sid != (uint)sessionId.Value) continue;
                }
                result.Add(pid);
            } while (Native.Process32NextW(snap, ref entry));
        }
        finally { Native.CloseHandle(snap); }
        return result;
    }

    private static IntPtr GetInfoBuffer(SafeTokenHandle token, int infoClass, int initialSize)
    {
        Native.GetTokenInformation(token, infoClass, IntPtr.Zero, 0, out var needed);
        var size = Math.Max(needed, initialSize);
        if (size <= 0) return IntPtr.Zero;
        var buffer = Marshal.AllocHGlobal(size);
        if (Native.GetTokenInformation(token, infoClass, buffer, size, out _))
            return buffer;
        Marshal.FreeHGlobal(buffer);
        return IntPtr.Zero;
    }
}
