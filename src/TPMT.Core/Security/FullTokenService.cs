using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using TPMT.Core.Interop;
using TPMT.Core.Logging;

namespace TPMT.Core.Security;

/// <summary>
/// 完全态：按《令牌.md》的方式，借用 csrss 的 SeCreateTokenPrivilege，
/// 通过 NtCreateToken 创建一个拥有本机全部身份与全部特权的 SYSTEM 级令牌。
/// </summary>
public static class FullTokenService
{
    private const uint TokenAllAccess = 0xF01FF;
    private const int TokenPrimary = 1;
    private const int TokenImpersonation = 2;
    private const int SecurityImpersonation = 2;
    private const uint SePrivilegeEnabled = 0x2;

    private static readonly (string Sid, uint Attributes)[] GroupList =
    {
        ("S-1-5-18", 0x5),                                                       // SYSTEM
        ("S-1-5-32-544", 0x4),                                                   // Administrators
        ("S-1-5-32-545", 0x4),                                                   // Users
        ("S-1-5-11", 0x4),                                                       // Authenticated Users
        ("S-1-1-0", 0x4),                                                        // Everyone
        ("S-1-5-4", 0x4),                                                        // INTERACTIVE
        ("S-1-2-1", 0x4),                                                        // CONSOLE LOGON
        ("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", 0x4),  // TrustedInstaller
        ("S-1-16-16384", 0x60)                                                   // System mandatory label
    };

    private static readonly string[] PrivilegeNames =
    {
        "SeCreateTokenPrivilege", "SeAssignPrimaryTokenPrivilege", "SeLockMemoryPrivilege",
        "SeIncreaseQuotaPrivilege", "SeMachineAccountPrivilege", "SeTcbPrivilege",
        "SeSecurityPrivilege", "SeTakeOwnershipPrivilege", "SeLoadDriverPrivilege",
        "SeSystemProfilePrivilege", "SeSystemtimePrivilege", "SeProfileSingleProcessPrivilege",
        "SeIncreaseBasePriorityPrivilege", "SeCreatePagefilePrivilege", "SeCreatePermanentPrivilege",
        "SeBackupPrivilege", "SeRestorePrivilege", "SeShutdownPrivilege", "SeDebugPrivilege",
        "SeAuditPrivilege", "SeSystemEnvironmentPrivilege", "SeChangeNotifyPrivilege",
        "SeRemoteShutdownPrivilege", "SeUndockPrivilege", "SeSyncAgentPrivilege",
        "SeEnableDelegationPrivilege", "SeManageVolumePrivilege", "SeImpersonatePrivilege",
        "SeCreateGlobalPrivilege", "SeTrustedCredManAccessPrivilege", "SeRelabelPrivilege",
        "SeIncreaseWorkingSetPrivilege", "SeTimeZonePrivilege", "SeCreateSymbolicLinkPrivilege",
        "SeDelegationPrivilege", "SeReserveProcessorPrivilege"
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct SID_AND_ATTRIBUTES
    {
        public IntPtr Sid;
        public uint Attributes;
    }

    /// <summary>csrss 不可访问时的回退：直接使用 TrustedInstaller 令牌并启用其全部特权。</summary>
    public static SafeTokenHandle? CreateTrustedInstallerFallback(out string source, out string error)
    {
        source = "";
        var token = TokenService.Acquire(ElevationMode.TrustedInstaller, 0, out error, out source);
        if (token != null) TokenService.EnableAllPrivilegesOnToken(token);
        return token;
    }

    public static SafeTokenHandle? Create(out string error)
    {
        error = "";
        var session = (int)TokenService.ActiveConsoleSessionId;

        // 1) 当前进程令牌（SYSTEM / TrustedInstaller）若持有 SeCreateTokenPrivilege，直接创建
        if (TokenService.EnablePrivilege("SeCreateTokenPrivilege") &&
            TokenService.EnablePrivilege("SeTcbPrivilege"))
        {
            var direct = CreateTokenCore(session, out var directError);
            if (direct != null)
            {
                TpmtLog.Info("完全态令牌已用当前令牌的 SeCreateTokenPrivilege 创建");
                return direct;
            }

            error = "当前令牌创建失败：" + directError;
        }
        else
        {
            error = "当前令牌没有 SeCreateTokenPrivilege";
        }

        // 2) 借用 csrss.exe 的 SeCreateTokenPrivilege
        TokenService.EnablePrivilege("SeDebugPrivilege");

        var csrss = Process.GetProcessesByName("csrss")
            .OrderByDescending(p => p.SessionId == session)
            .FirstOrDefault();
        if (csrss == null)
        {
            error += "；未找到 csrss.exe";
            return null;
        }

        var process = Native.OpenProcess(0x1000, false, csrss.Id);
        if (process == IntPtr.Zero)
            process = Native.OpenProcess(0x1000 | 0x0400, false, csrss.Id);
        if (process == IntPtr.Zero)
        {
            error += "；无法打开 csrss.exe（" + Win32Error.LastText() + "）";
            return null;
        }

        try
        {
            if (!Native.OpenProcessToken(process, 0x0002 | 0x0008 | 0x0004, out var csrssToken))
            {
                error += "；无法打开 csrss 令牌：" + Win32Error.LastText();
                return null;
            }

            using (csrssToken)
            {
                if (!Native.DuplicateTokenEx(csrssToken, TokenAllAccess, IntPtr.Zero,
                        SecurityImpersonation, TokenImpersonation, out var impersonation))
                {
                    error += "；复制 csrss 令牌失败：" + Win32Error.LastText();
                    return null;
                }

                using (impersonation)
                {
                    if (!Native.ImpersonateLoggedOnUser(impersonation))
                    {
                        error += "；模拟 csrss 令牌失败：" + Win32Error.LastText();
                        return null;
                    }

                    try
                    {
                        if (!Native.OpenThreadToken(Native.GetCurrentThread(), 0x0020 | 0x0008, true,
                                out var threadToken))
                        {
                            error += "；打开线程令牌失败：" + Win32Error.LastText();
                            return null;
                        }

                        using (threadToken)
                        {
                            if (!EnableTokenPrivilege(threadToken, "SeCreateTokenPrivilege", out var privilegeError))
                            {
                                error += "；" + privilegeError;
                                return null;
                            }

                            EnableTokenPrivilege(threadToken, "SeTcbPrivilege", out _);
                        }

                        var token = CreateTokenCore(session, out var coreError);
                        if (token == null) error += "；csrss 创建失败：" + coreError;
                        return token;
                    }
                    finally
                    {
                        Native.RevertToSelf();
                    }
                }
            }
        }
        catch (Exception ex)
        {
            error += "；" + ex.Message;
            TpmtLog.Error("创建完全态令牌异常：" + ex);
            return null;
        }
        finally
        {
            Native.CloseHandle(process);
        }
    }

    private static SafeTokenHandle? CreateTokenCore(int session, out string error)
    {
        error = "";
        try
        {
            using var arena = new Arena();
            var user = BuildUser(arena);
            var groups = BuildGroups(arena);
            var privileges = BuildPrivileges(arena, out var privilegeCount);
            var owner = BuildPointer(arena, arena.Sid("S-1-5-32-544"));
            var primary = BuildPointer(arena, arena.Sid("S-1-5-18"));
            var dacl = BuildDefaultDacl(arena, out var securityDescriptor);
            var source = BuildTokenSource(arena);

            var authenticationId = new Native.LUID { LowPart = 0x3e7, HighPart = 0 };
            long expiration = 0;

            var status = Native.NtCreateToken(out var rawToken, TokenAllAccess, IntPtr.Zero,
                TokenPrimary, ref authenticationId, ref expiration,
                user, groups, privileges, owner, primary, dacl, source);

            if (securityDescriptor != IntPtr.Zero) Native.LocalFree(securityDescriptor);

            if (status != 0)
            {
                error = "NtCreateToken 失败：0x" + status.ToString("X8");
                return null;
            }

            var token = new SafeTokenHandle(rawToken, true);
            var tokenSession = session;
            if (!Native.SetTokenInformation(token, 12, ref tokenSession, 4))
                TpmtLog.Warn("完全态令牌设置会话失败：" + Win32Error.LastText());

            TpmtLog.Info("完全态令牌已创建：特权 " + privilegeCount + " 项，组 " +
                         GroupList.Length + " 个，Session " + session);
            return token;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    private static bool EnableTokenPrivilege(SafeTokenHandle token, string name, out string error)
    {
        error = "";
        if (!Native.LookupPrivilegeValueW(null, name, out var luid))
        {
            error = "系统不支持特权 " + name;
            return false;
        }

        var state = new Native.TOKEN_PRIVILEGES
        {
            PrivilegeCount = 1,
            Privileges = new Native.LUID_AND_ATTRIBUTES { Luid = luid, Attributes = SePrivilegeEnabled }
        };

        if (!Native.AdjustTokenPrivileges(token, false, ref state, 0, IntPtr.Zero, IntPtr.Zero))
        {
            error = "启用 " + name + " 失败：" + Win32Error.LastText();
            return false;
        }

        if (Win32Error.Last != 0)
        {
            error = "csrss 令牌中没有 " + name;
            return false;
        }

        return true;
    }

    private static IntPtr BuildUser(Arena arena)
    {
        var memory = arena.Alloc(Marshal.SizeOf<SID_AND_ATTRIBUTES>());
        var entry = new SID_AND_ATTRIBUTES { Sid = arena.Sid("S-1-5-18") };
        Marshal.StructureToPtr(entry, memory, false);
        return memory;
    }

    private static IntPtr BuildGroups(Arena arena)
    {
        var entrySize = Marshal.SizeOf<SID_AND_ATTRIBUTES>();
        var memory = arena.Alloc(8 + entrySize * GroupList.Length);
        Marshal.WriteInt32(memory, GroupList.Length);

        for (var i = 0; i < GroupList.Length; i++)
        {
            var entry = new SID_AND_ATTRIBUTES
            {
                Sid = arena.Sid(GroupList[i].Sid),
                Attributes = GroupList[i].Attributes
            };
            Marshal.StructureToPtr(entry, IntPtr.Add(memory, 8 + i * entrySize), false);
        }

        return memory;
    }

    private static IntPtr BuildPrivileges(Arena arena, out int count)
    {
        var luids = new List<Native.LUID>();
        foreach (var name in PrivilegeNames)
        {
            if (Native.LookupPrivilegeValueW(null, name, out var luid)) luids.Add(luid);
        }

        count = luids.Count;
        var entrySize = Marshal.SizeOf<Native.LUID_AND_ATTRIBUTES>();
        var memory = arena.Alloc(4 + entrySize * count);
        Marshal.WriteInt32(memory, count);

        for (var i = 0; i < count; i++)
        {
            var entry = new Native.LUID_AND_ATTRIBUTES { Luid = luids[i], Attributes = SePrivilegeEnabled };
            Marshal.StructureToPtr(entry, IntPtr.Add(memory, 4 + i * entrySize), false);
        }

        return memory;
    }

    private static IntPtr BuildPointer(Arena arena, IntPtr sid)
    {
        var memory = arena.Alloc(IntPtr.Size);
        Marshal.WriteIntPtr(memory, sid);
        return memory;
    }

    private static IntPtr BuildDefaultDacl(Arena arena, out IntPtr securityDescriptor)
    {
        var memory = arena.Alloc(IntPtr.Size);
        Marshal.WriteIntPtr(memory, IntPtr.Zero);

        securityDescriptor = IntPtr.Zero;
        if (!Native.ConvertStringSecurityDescriptorToSecurityDescriptorW(
                "D:(A;;FA;;;SY)(A;;FA;;;BA)", 1, out securityDescriptor, out _))
        {
            return memory;
        }

        if (Native.GetSecurityDescriptorDacl(securityDescriptor, out _, out var dacl, out _))
            Marshal.WriteIntPtr(memory, dacl);

        return memory;
    }

    private static IntPtr BuildTokenSource(Arena arena)
    {
        var memory = arena.Alloc(16);
        var name = Encoding.ASCII.GetBytes("TPMT");
        Marshal.Copy(name, 0, memory, name.Length);

        Native.AllocateLocallyUniqueId(out var luid);
        Marshal.WriteInt32(memory, 8, unchecked((int)luid.LowPart));
        Marshal.WriteInt32(memory, 12, luid.HighPart);
        return memory;
    }

    private sealed class Arena : IDisposable
    {
        private readonly List<IntPtr> _buffers = new();
        private readonly List<IntPtr> _sids = new();

        public IntPtr Alloc(int size)
        {
            var memory = Marshal.AllocHGlobal(size);
            _buffers.Add(memory);
            return memory;
        }

        public IntPtr Sid(string value)
        {
            if (!Native.ConvertStringSidToSidW(value, out var sid))
                throw new InvalidOperationException("无法解析 SID：" + value);
            _sids.Add(sid);
            return sid;
        }

        public void Dispose()
        {
            foreach (var buffer in _buffers) Marshal.FreeHGlobal(buffer);
            foreach (var sid in _sids) Native.LocalFree(sid);
        }
    }
}
