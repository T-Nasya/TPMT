using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using TPMT.Core.Broker;
using TPMT.Core.Models;
using TPMT.Core.Security;

namespace TPMT.Broker;

internal static class SelfTest
{
    private sealed class Result
    {
        public string Name { get; set; } = "";
        public bool Ok { get; set; }
        public string Detail { get; set; } = "";
    }

    public static int Run()
    {
        var results = new List<Result>();
        void Check(string name, Func<string> action)
        {
            try
            {
                var detail = action();
                results.Add(new Result { Name = name, Ok = true, Detail = detail });
            }
            catch (Exception ex)
            {
                results.Add(new Result { Name = name, Ok = false, Detail = ex.Message });
            }
        }

        var elevated = TokenService.IsCurrentProcessElevated();
        var self = TokenService.DescribeCurrent();
        Console.WriteLine("TPMT 自检 · " + Environment.OSVersion.VersionString + " · 提权=" + elevated +
                          " · 账户=" + self.Display + " · 完整性=" + self.Integrity +
                          " · Session=" + TokenService.CurrentSessionId);

        var caseRoot = Path.Combine(Path.GetTempPath(), "aegis-selftest-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(caseRoot);

        try
        {
            Check("运行环境", () =>
            {
                var missing = TokenService.EnableAllPrivileges();
                return "管理员=" + TokenService.IsCurrentProcessAdmin() +
                       "，未获得特权=" + (missing.Count == 0 ? "无" : string.Join(",", missing));
            });

            Check("进程枚举", () =>
            {
                var list = ProcessInventory.Snapshot();
                return "共 " + list.Count + " 个进程，可查询 " + list.Count(p => p.Queryable) + " 个";
            });

            if (!elevated)
            {
                results.Add(new Result { Name = "令牌获取 (SYSTEM)", Ok = true, Detail = "SKIP: 需要管理员权限" });
                results.Add(new Result { Name = "令牌获取 (TrustedInstaller)", Ok = true, Detail = "SKIP: 需要管理员权限" });
                results.Add(new Result { Name = "完全态令牌 (NtCreateToken)", Ok = true, Detail = "SKIP: 需要管理员权限" });
            }
            else
            {
                Check("令牌获取 (SYSTEM)", () =>
                {
                    using var token = TokenService.Acquire(ElevationMode.System, 0, out var error, out var source);
                    if (token == null) throw new Exception(error);
                    var identity = TokenService.Describe(token);
                    return source + " → " + identity.Display + " / " + identity.Integrity;
                });

                Check("令牌获取 (TrustedInstaller)", () =>
                {
                    using var token = TokenService.Acquire(ElevationMode.TrustedInstaller, 0, out var error, out var source);
                    if (token == null) throw new Exception(error);
                    var identity = TokenService.Describe(token);
                    return source + " → " + identity.Display + " / " + identity.Integrity;
                });

                Check("完全态令牌 (NtCreateToken)", () =>
                {
                    using var token = FullTokenService.Create(out var error);
                    if (token != null)
                    {
                        var identity = TokenService.Describe(token);
                        return "NtCreateToken → " + identity.Display + " / " + identity.Integrity + " / Session " + identity.SessionId;
                    }

                    using var fallback = FullTokenService.CreateTrustedInstallerFallback(out var source, out var fallbackError);
                    if (fallback == null) throw new Exception(error + "；回退失败：" + fallbackError);
                    var fallbackIdentity = TokenService.Describe(fallback);
                    return "NtCreateToken 失败（" + error + "），回退 " + source + " → " +
                           fallbackIdentity.Display + " / " + fallbackIdentity.Integrity;
                });
            }

            Check("令牌特权全开", () =>
            {
                using var token = TokenService.OpenCurrentTokenForAdjust(out var error);
                if (token == null) throw new Exception(error);

                var before = TokenService.GetTokenPrivileges(token);
                TokenService.EnableAllPrivilegesOnToken(token);
                var after = TokenService.GetTokenPrivileges(token);
                var enabledBefore = before.Count(p => p.Enabled);
                var enabledAfter = after.Count(p => p.Enabled);
                if (enabledAfter < enabledBefore) throw new Exception("启用后特权数量反而减少");
                return "特权 " + enabledBefore + " -> " + enabledAfter + " / " + after.Count;
            });

            Check("以当前用户启动进程", () =>
            {
                var outFile = Path.Combine(caseRoot, "launch.txt");
                var outcome = ProcessLauncher.Launch(new LaunchRequest
                {
                    Mode = "CurrentUser",
                    FileName = "cmd.exe",
                    Arguments = "/c echo aegis-launch> \"" + outFile + "\"",
                    Wait = true,
                    WaitTimeoutMs = 15000
                });
                if (!outcome.Ok) throw new Exception(outcome.Error);
                if (!File.Exists(outFile)) throw new Exception("进程已启动但未产生输出文件");
                return "PID=" + outcome.Pid + "，退出码=" + outcome.ExitCode + "，输出文件已生成";
            });

            Check("文件权限 (DACL)", () =>
            {
                var file = Path.Combine(caseRoot, "acl.txt");
                File.WriteAllText(file, "x");
                var sid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? "";

                var applied = PermissionService.Apply(new PermissionSpec
                {
                    Path = file,
                    TargetSid = sid, OwnerSid = sid,
                    Recursive = false,
                    TakeOwnership = true,
                    ReadExecute = true
                });
                if (!applied.Ok) throw new Exception(applied.Error);

                var denied = false;
                try
                {
                    using var stream = new FileStream(file, FileMode.Open, FileAccess.Write);
                }
                catch (UnauthorizedAccessException)
                {
                    denied = true;
                }

                var restored = PermissionService.Apply(new PermissionSpec
                {
                    Path = file,
                    TargetSid = sid, OwnerSid = sid,
                    Recursive = false,
                    TakeOwnership = true,
                    FullControl = true
                });
                if (!restored.Ok) throw new Exception("恢复权限失败：" + restored.Error);

                File.Delete(file);
                if (!TokenService.IsCurrentProcessElevated() && !denied)
                    throw new Exception("应用只读权限后仍可写入");

                // 通过 BrokerHost 的 acl 操作再走一次（验证服务端处理路径）
                var file2 = Path.Combine(caseRoot, "acl2.txt");
                File.WriteAllText(file2, "y");
                using (var host = new BrokerHost(null, false))
                {
                    var response = host.Handle(new BrokerRequest
                    {
                        Op = "acl",
                        Acl = new PermissionSpec
                        {
                            Path = file2,
                            TargetSid = sid, OwnerSid = sid,
                            Recursive = false,
                            TakeOwnership = true,
                            Read = true
                        }
                    }, Environment.ProcessId);
                    if (!response.Ok || response.Permission == null)
                        throw new Exception("BrokerHost acl 失败：" + response.Error);
                }

                PermissionService.Apply(new PermissionSpec
                {
                    Path = file2,
                    TargetSid = sid, OwnerSid = sid,
                    Recursive = false,
                    TakeOwnership = true,
                    FullControl = true
                });
                File.Delete(file2);

                var file3 = Path.Combine(caseRoot, "acl3.txt");
                File.WriteAllText(file3, "z");
                var exclusive = PermissionService.Apply(new PermissionSpec
                {
                    Path = file3,
                    TargetSid = sid,
                    OwnerSid = sid,
                    Recursive = false,
                    TakeOwnership = true,
                    ReadExecute = true,
                    Exclusive = true
                });
                if (!exclusive.Ok) throw new Exception("仅保留权限项失败：" + exclusive.Error);

                var sddl = PermissionService.ReadDaclSddl(file3) ?? "";
                if (sddl.Contains("S-1-5-18") || sddl.Contains("S-1-5-32-544"))
                    throw new Exception("独占模式仍保留了 SYSTEM/Administrators：" + sddl);
                if (!sddl.Contains(sid))
                    throw new Exception("独占模式缺少所选账户：" + sddl);

                PermissionService.Apply(new PermissionSpec
                {
                    Path = file3,
                    TargetSid = sid,
                    OwnerSid = sid,
                    Recursive = false,
                    TakeOwnership = true,
                    FullControl = true
                });
                File.Delete(file3);

                return "只读权限已应用，写入被拒绝=" + denied + "，Broker 路径正常，独占模式=" + sddl;
            });
        }
        finally
        {
            try { Directory.Delete(caseRoot, true); } catch (Exception ex) { Console.WriteLine("清理临时目录失败: " + ex.Message); }
        }

        var passed = results.Count(r => r.Ok);
        Console.WriteLine();
        foreach (var result in results)
        {
            Console.WriteLine((result.Ok ? "  [通过] " : "  [失败] ") + result.Name + " — " + result.Detail);
        }
        Console.WriteLine();
        Console.WriteLine("结果：" + passed + "/" + results.Count + " 通过");
        Console.WriteLine(JsonSerializer.Serialize(results, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }));
        return results.All(r => r.Ok) ? 0 : 1;
    }
}