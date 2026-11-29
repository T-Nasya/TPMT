using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using TPMT.Core.Interop;
using TPMT.Core.Logging;

namespace TPMT.Core.Security;

public sealed class PermissionSpec
{
    public string Path { get; set; } = "";
    /// <summary>被授权的账户 SID。</summary>
    public string TargetSid { get; set; } = "";
    /// <summary>接管所有者时使用的账户 SID（通常是操作者本人）。</summary>
    public string OwnerSid { get; set; } = "";
    public bool Recursive { get; set; } = true;
    public bool TakeOwnership { get; set; } = true;
    /// <summary>仅保留所选权限项：删除其他所有 ACE，只保留所选账户的勾选项。</summary>
    public bool Exclusive { get; set; }
    public bool FullControl { get; set; }
    public bool Modify { get; set; }
    public bool ReadExecute { get; set; }
    public bool Read { get; set; }
    public bool Write { get; set; }
    public bool Special { get; set; }
}

public sealed class PermissionResult
{
    public bool Ok { get; set; }
    public int Items { get; set; }
    public int Failed { get; set; }
    public string? Error { get; set; }
    public string? Warning { get; set; }
}

/// <summary>为指定账户重写文件/文件夹的 DACL，并可选地接管所有者。</summary>
public static class PermissionService
{
    public const uint FullControlMask = 0x1F01FF;   // 完全控制
    public const uint ModifyMask = 0x1301BF;        // 修改
    public const uint ReadExecuteMask = 0x1200A9;   // 读取和执行
    public const uint ReadMask = 0x120089;          // 读取
    public const uint WriteMask = 0x120116;         // 写入
    public const uint SpecialMask = 0x1F0000;       // 删除 / 读权限 / 改权限 / 取得所有权 / 同步

    public const string SystemSid = "S-1-5-18";
    public const string AdministratorsSid = "S-1-5-32-544";
    public const string TrustedInstallerSid = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";

    private const int MaxItems = 5000;

    public static uint BuildMask(PermissionSpec spec)
    {
        var mask = 0u;
        if (spec.FullControl) mask |= FullControlMask;
        if (spec.Modify) mask |= ModifyMask;
        if (spec.ReadExecute) mask |= ReadExecuteMask;
        if (spec.Read) mask |= ReadMask;
        if (spec.Write) mask |= WriteMask;
        if (spec.Special) mask |= SpecialMask;
        return mask;
    }

    public static PermissionResult Apply(PermissionSpec spec)
    {
        var result = new PermissionResult();
        try
        {
            if (string.IsNullOrWhiteSpace(spec.Path))
            {
                result.Error = "请选择文件或文件夹。";
                return result;
            }

            var full = Path.GetFullPath(spec.Path);
            var isDirectory = Directory.Exists(full);
            if (!isDirectory && !File.Exists(full))
            {
                result.Error = "路径不存在：" + full;
                return result;
            }

            if (ValidateTarget(full, out var reason))
            {
                result.Error = reason;
                return result;
            }

            var target = string.IsNullOrWhiteSpace(spec.TargetSid)
                ? (string.IsNullOrWhiteSpace(spec.OwnerSid) ? CurrentUserSid() : spec.OwnerSid)
                : spec.TargetSid;
            var owner = string.IsNullOrWhiteSpace(spec.OwnerSid) ? target : spec.OwnerSid;

            TokenService.EnablePrivilege("SeTakeOwnershipPrivilege");
            TokenService.EnablePrivilege("SeRestorePrivilege");
            TokenService.EnablePrivilege("SeSecurityPrivilege");

            var mask = BuildMask(spec);

            var targets = new List<string> { full };
            if (isDirectory && spec.Recursive) CollectChildren(full, targets);

            var errors = new List<string>();
            var tookOwner = false;
            var applied = 0;
            foreach (var item in targets)
            {
                if (ApplyOne(item, target, owner, mask, spec.TakeOwnership || spec.Exclusive, spec.Exclusive, out var error, out var ownerTaken))
                {
                    applied++;
                    tookOwner |= ownerTaken;
                }
                else
                {
                    result.Failed++;
                    if (errors.Count < 3) errors.Add(Path.GetFileName(item) + "：" + error);
                }
            }

            result.Items = applied;
            result.Ok = result.Failed == 0;
            if (errors.Count > 0) result.Error = string.Join("；", errors);
            if (tookOwner) result.Warning = "已将对象所有者改为操作者账户。";
            if (spec.Exclusive) result.Warning = "已仅保留所选权限项，其他账户的 ACE 已移除。";
            if (mask == 0) result.Warning = "未勾选任何权限：所选账户不会获得访问权。";
            if (isDirectory && spec.Recursive && targets.Count >= MaxItems)
                result.Warning = "对象超过 " + MaxItems + " 个，仅处理了前 " + MaxItems + " 个。";

            TpmtLog.Info("已设置权限：" + full + "，对象 " + applied + "，掩码 0x" + mask.ToString("X"));
            return result;
        }
        catch (Exception ex)
        {
            result.Error = ex.Message;
            TpmtLog.Error("设置权限失败：" + ex);
            return result;
        }
    }

    private static bool ApplyOne(string path, string targetSid, string ownerSid, uint mask,
        bool takeOwnership, bool exclusive, out string error, out bool ownerTaken)
    {
        error = "";
        ownerTaken = takeOwnership && TrySetOwner(path, ownerSid, out _);

        if (TrySetDacl(path, targetSid, mask, exclusive, out error)) return true;

        // 没有 WRITE_DAC 时，先取得所有权再重试
        if (!ownerTaken && TrySetOwner(path, ownerSid, out _))
        {
            ownerTaken = true;
            return TrySetDacl(path, targetSid, mask, exclusive, out error);
        }

        return false;
    }

    private static bool TrySetDacl(string path, string targetSid, uint mask, bool exclusive, out string error)
    {
        error = "";
        var sddl = "D:P";

        // 未勾选的权限用拒绝 ACE 显式体现（拒绝优先），与安全属性中的"拒绝"对应
        var denyMask = FullControlMask & ~mask;
        if (denyMask != 0)
            sddl += "(D;OICI;0x" + denyMask.ToString("X") + ";;;" + targetSid + ")";

        if (!exclusive)
        {
            // SYSTEM / Administrators 默认保留完全控制；当它们本身就是授权对象时，按勾选授予
            if (!string.Equals(targetSid, SystemSid, StringComparison.OrdinalIgnoreCase))
                sddl += "(A;OICI;FA;;;SY)";
            if (!string.Equals(targetSid, AdministratorsSid, StringComparison.OrdinalIgnoreCase))
                sddl += "(A;OICI;FA;;;BA)";
        }

        if (mask != 0)
            sddl += "(A;OICI;0x" + mask.ToString("X") + ";;;" + targetSid + ")";

        if (!Native.ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, 1, out var descriptor, out _))
        {
            error = Win32Error.Text(Win32Error.Last);
            return false;
        }

        try
        {
            if (!Native.GetSecurityDescriptorDacl(descriptor, out _, out var dacl, out _))
            {
                error = Win32Error.Text(Win32Error.Last);
                return false;
            }

            var rc = Native.SetNamedSecurityInfoW(path, Native.SE_FILE_OBJECT,
                Native.DACL_SECURITY_INFORMATION | Native.PROTECTED_DACL_SECURITY_INFORMATION,
                IntPtr.Zero, IntPtr.Zero, dacl, IntPtr.Zero);
            if (rc != 0)
            {
                error = Win32Error.Text((int)rc);
                return false;
            }

            return true;
        }
        finally
        {
            Native.LocalFree(descriptor);
        }
    }

    private static bool TrySetOwner(string path, string ownerSid, out string error)
    {
        error = "";
        if (!Native.ConvertStringSidToSidW(ownerSid, out var sidPtr))
        {
            error = Win32Error.Text(Win32Error.Last);
            return false;
        }

        try
        {
            var rc = Native.SetNamedSecurityInfoW(path, Native.SE_FILE_OBJECT, Native.OWNER_SECURITY_INFORMATION,
                sidPtr, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (rc != 0)
            {
                error = Win32Error.Text((int)rc);
                return false;
            }

            return true;
        }
        finally
        {
            Native.LocalFree(sidPtr);
        }
    }

    private static void CollectChildren(string root, List<string> targets)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0 && targets.Count < MaxItems)
        {
            var current = stack.Pop();
            IEnumerable<string> children;
            try { children = Directory.EnumerateFileSystemEntries(current); }
            catch { continue; }

            foreach (var child in children)
            {
                targets.Add(child);
                if (targets.Count >= MaxItems) break;
                try
                {
                    if (Directory.Exists(child) &&
                        (File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0)
                    {
                        stack.Push(child);
                    }
                }
                catch { }
            }
        }
    }

    private static bool ValidateTarget(string full, out string reason)
    {
        reason = "";
        var root = Path.GetPathRoot(full);
        if (!string.IsNullOrEmpty(root) && string.Equals(full.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
        {
            reason = "不能对整个驱动器根目录设置权限。";
            return true;
        }

        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (string.Equals(full.TrimEnd('\\'), windows.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
        {
            reason = "不能对 Windows 目录根设置权限，请选择具体的子项。";
            return true;
        }

        return false;
    }

    /// <summary>读取对象 DACL 的 SDDL，用于校验。</summary>
    public static string? ReadDaclSddl(string path)
    {
        var rc = Native.GetNamedSecurityInfoW(path, Native.SE_FILE_OBJECT, Native.DACL_SECURITY_INFORMATION,
            out _, out _, out _, out _, out var descriptor);
        if (rc != 0) return null;

        try
        {
            if (!Native.ConvertSecurityDescriptorToStringSecurityDescriptorW(descriptor, 1,
                    Native.DACL_SECURITY_INFORMATION, out var text, out _))
                return null;

            try { return Marshal.PtrToStringUni(text); }
            finally { Native.LocalFree(text); }
        }
        finally
        {
            Native.LocalFree(descriptor);
        }
    }

    private static string CurrentUserSid()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User?.Value ?? "";
    }
}
