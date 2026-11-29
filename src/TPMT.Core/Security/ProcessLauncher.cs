using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using TPMT.Core.Interop;
using TPMT.Core.Logging;
using TPMT.Core.Models;
using TPMT.Core.Service;
using Microsoft.Win32;

namespace TPMT.Core.Security;

/// <summary>
/// 使用目标令牌创建进程。核心流程与 NSudo 一致：打开来源进程令牌 → 复制为可分配主令牌 → CreateProcessAsUser。
/// </summary>
public static class ProcessLauncher
{
    public static LaunchOutcome Launch(LaunchRequest request)
    {
        var outcome = new LaunchOutcome();
        try
        {
            var mode = request.ToElevationMode();

            // 完全态：由 TrustedInstaller 工作进程执行
            if (mode == ElevationMode.Full) return LaunchFullViaWorker(request);

            var exe = ResolveExecutable(request.FileName);
            if (exe == null)
            {
                outcome.Error = "找不到可执行文件：" + request.FileName;
                return outcome;
            }

            // 当前用户模式且自身未提权时直接创建，避免不必要的特权要求
            if (mode == ElevationMode.CurrentUser && !TokenService.IsCurrentProcessElevated())
                return LaunchDirect(exe, request);

            TokenService.EnableAllPrivileges();

            SafeTokenHandle? token = null;
            string source = "";
            string error = "";
            try
            {
                if (mode == ElevationMode.CurrentUser && request.CallerPid > 0 && request.CallerPid != Environment.ProcessId)
                {
                    var raw = TokenService.OpenProcessTokenById(request.CallerPid, out var rawError);
                    if (raw == null)
                    {
                        error = rawError;
                    }
                    else
                    {
                        using (raw)
                        {
                            token = TokenService.DuplicatePrimary(raw, out var dupError);
                            if (token == null) error = dupError;
                            else source = "调用方进程 (PID " + request.CallerPid + ")";
                        }
                    }
                }
                else
                {
                    token = TokenService.Acquire(mode, request.SourcePid, out error, out source);
                }

                if (token == null)
                {
                    outcome.Error = string.IsNullOrEmpty(error)
                        ? "无法获取目标令牌，请确认本程序以管理员身份运行。"
                        : error;
                    return outcome;
                }

                var identity = TokenService.Describe(token);
                outcome.Identity = identity.Display + "  ·  " + identity.Integrity + "  ·  Session " + identity.SessionId;
                outcome.Source = source;

                var session = TokenService.ActiveConsoleSessionId;
                if (session == 0 || session == unchecked((int)0xFFFFFFFF)) session = TokenService.CurrentSessionId;
                var sessionReady = TokenService.GetSessionId(token) == session;
                if (!sessionReady)
                {
                    sessionReady = TokenService.TrySetSessionId(token, session);
                    if (!sessionReady)
                        TpmtLog.Warn("无法把令牌会话切换到 " + session + "，将优先使用 CreateProcessWithTokenW（seclogon）");
                }

                var args = string.IsNullOrWhiteSpace(request.Arguments) ? "" : " " + request.Arguments;
                var commandLine = new StringBuilder(Quote(exe) + args);
                outcome.CommandLine = commandLine.ToString();

                var workingDir = string.IsNullOrWhiteSpace(request.WorkingDirectory)
                    ? Path.GetDirectoryName(exe) ?? Environment.SystemDirectory
                    : request.WorkingDirectory;
                if (!Directory.Exists(workingDir)) workingDir = Environment.SystemDirectory;

                uint flags = Native.CREATE_UNICODE_ENVIRONMENT;
                if (IsConsoleSubsystem(exe)) flags |= Native.CREATE_NEW_CONSOLE;
                if (request.Hidden)
                {
                    flags &= ~Native.CREATE_NEW_CONSOLE;
                    flags |= Native.CREATE_NO_WINDOW;
                }

                var environment = BuildEnvironment(token);
                var startup = new Native.STARTUPINFO
                {
                    cb = Marshal.SizeOf<Native.STARTUPINFO>(),
                    lpDesktop = "winsta0\\default",
                    dwFlags = (int)Native.STARTF_USESHOWWINDOW,
                    wShowWindow = (short)Native.SW_SHOWNORMAL
                };

                try
                {
                    // 若令牌会话无法切换（例如非 SYSTEM 进程缺少 SeTcbPrivilege），
                    // 优先走 seclogon：CreateProcessWithTokenW 会把进程创建在调用方会话。
                    bool tokenFirst = sessionReady;
                    var errors = new List<string>();

                    for (int attempt = 0; attempt < 2; attempt++)
                    {
                        bool useProcessAsUser = (attempt == 0) == tokenFirst;
                        var buffer = new StringBuilder(Quote(exe) + args);
                        Native.PROCESS_INFORMATION pi = default;

                        bool created = useProcessAsUser
                            ? Native.CreateProcessAsUserW(token, exe, buffer, IntPtr.Zero, IntPtr.Zero, false,
                                flags, environment, workingDir, ref startup, out pi)
                            : Native.CreateProcessWithTokenW(token, 0, exe, buffer, flags, environment, workingDir, ref startup, out pi);

                        if (created) return Complete(pi, request, outcome);

                        var code = Win32Error.LastText();
                        errors.Add((useProcessAsUser ? "CreateProcessAsUser" : "CreateProcessWithTokenW") + "：" + code);
                        TpmtLog.Warn((useProcessAsUser ? "CreateProcessAsUser" : "CreateProcessWithTokenW") + " 失败：" + code);
                    }

                    outcome.Error = "创建进程失败：" + string.Join("；", errors);
                    return outcome;
                }
                finally
                {
                    if (environment != IntPtr.Zero) Native.DestroyEnvironmentBlock(environment);
                }
            }
            finally
            {
                token?.Dispose();
            }
        }
        catch (Exception ex)
        {
            outcome.Error = ex.Message;
            TpmtLog.Error("启动进程异常：" + ex);
            return outcome;
        }
    }

    public static LaunchOutcome LaunchWithToken(SafeTokenHandle token, LaunchRequest request)
    {
        var outcome = new LaunchOutcome();
        try
        {
            var exe = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            var identity = TokenService.Describe(token);
            outcome.Identity = identity.Display + "  ·  " + identity.Integrity + "  ·  Session " + identity.SessionId;
            outcome.Source = request.Mode == "Full" ? "完全态" : request.Mode;

            var session = TokenService.ActiveConsoleSessionId;
            if (session == 0 || session == unchecked((int)0xFFFFFFFF)) session = TokenService.CurrentSessionId;
            if (TokenService.GetSessionId(token) != session) TokenService.TrySetSessionId(token, session);

            outcome.CommandLine = Quote(exe);
            var workingDir = Environment.SystemDirectory;
            var flags = Native.CREATE_UNICODE_ENVIRONMENT | Native.CREATE_NEW_CONSOLE;

            var environment = BuildEnvironment(token);
            var startup = new Native.STARTUPINFO
            {
                cb = Marshal.SizeOf<Native.STARTUPINFO>(),
                lpDesktop = "winsta0\\default",
                dwFlags = (int)Native.STARTF_USESHOWWINDOW,
                wShowWindow = (short)Native.SW_SHOWNORMAL
            };

            try
            {
                var errors = new List<string>();
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    var useProcessAsUser = attempt == 0;
                    var buffer = new StringBuilder(Quote(exe));
                    Native.PROCESS_INFORMATION pi = default;

                    var created = useProcessAsUser
                        ? Native.CreateProcessAsUserW(token, exe, buffer, IntPtr.Zero, IntPtr.Zero, false,
                            flags, environment, workingDir, ref startup, out pi)
                        : Native.CreateProcessWithTokenW(token, 0, exe, buffer, flags, environment, workingDir,
                            ref startup, out pi);

                    if (created) return Complete(pi, request, outcome);

                    var code = Win32Error.LastText();
                    errors.Add((useProcessAsUser ? "CreateProcessAsUser" : "CreateProcessWithTokenW") + "：" + code);
                    TpmtLog.Warn("完全态进程创建失败：" + code);
                }

                outcome.Error = "创建进程失败：" + string.Join("；", errors);
                return outcome;
            }
            finally
            {
                if (environment != IntPtr.Zero) Native.DestroyEnvironmentBlock(environment);
            }
        }
        catch (Exception ex)
        {
            outcome.Error = ex.Message;
            TpmtLog.Error("完全态启动异常：" + ex);
            return outcome;
        }
    }

    /// <summary>以 TrustedInstaller 工作进程执行完全态，并读取其结果。</summary>
    private static LaunchOutcome LaunchFullViaWorker(LaunchRequest request)
    {
        var outcome = new LaunchOutcome();
        try
        {
            var broker = ServiceControl.LocateBrokerExecutable();
            if (string.IsNullOrEmpty(broker))
            {
                outcome.Error = "找不到 TPMT.Broker.exe，无法以 TrustedInstaller 执行完全态。";
                return outcome;
            }

            try { Directory.CreateDirectory(TpmtPaths.DataDir); } catch { }
            var resultPath = Path.Combine(TpmtPaths.DataDir, "full-" + Guid.NewGuid().ToString("N") + ".txt");

            var worker = Launch(new LaunchRequest
            {
                Mode = "TrustedInstaller",
                FileName = broker,
                Arguments = "--full-worker \"" + resultPath + "\"",
                Hidden = true,
                Wait = true,
                WaitTimeoutMs = 120000
            });

            if (!worker.Ok)
            {
                outcome.Error = "无法以 TrustedInstaller 启动完全态工作进程：" + (worker.Error ?? "未知错误");
                return outcome;
            }

            if (!File.Exists(resultPath))
            {
                outcome.Error = "完全态工作进程未返回结果。";
                return outcome;
            }

            var lines = File.ReadAllLines(resultPath);
            try { File.Delete(resultPath); } catch { }

            string Get(string key) =>
                lines.FirstOrDefault(l => l.StartsWith(key + "=", StringComparison.Ordinal))?.Substring(key.Length + 1) ?? "";

            outcome.Ok = Get("ok") == "1";
            outcome.Pid = int.TryParse(Get("pid"), out var pid) ? pid : 0;
            outcome.Identity = Get("identity");
            outcome.Source = Get("source");
            outcome.Error = outcome.Ok ? null : Get("error");

            var note = Get("note");
            if (!string.IsNullOrEmpty(note)) TpmtLog.Warn(note);
            return outcome;
        }
        catch (Exception ex)
        {
            outcome.Error = ex.Message;
            TpmtLog.Error("完全态工作进程异常：" + ex);
            return outcome;
        }
    }

    private static LaunchOutcome LaunchDirect(string exe, LaunchRequest request)
    {
        var outcome = new LaunchOutcome { CommandLine = Quote(exe) + " " + request.Arguments };
        try
        {
            var psi = new ProcessStartInfo(exe)
            {
                Arguments = request.Arguments ?? "",
                UseShellExecute = false,
                WorkingDirectory = string.IsNullOrWhiteSpace(request.WorkingDirectory)
                    ? Path.GetDirectoryName(exe) ?? Environment.SystemDirectory
                    : request.WorkingDirectory
            };
            var process = Process.Start(psi);
            if (process == null)
            {
                outcome.Error = "无法启动进程";
                return outcome;
            }
            outcome.Ok = true;
            outcome.Pid = process.Id;
            outcome.Identity = Environment.UserName + "  ·  当前进程令牌";
            outcome.Source = "当前进程";
            if (request.Wait)
            {
                var timeout = Math.Max(1000, request.WaitTimeoutMs);
                if (process.WaitForExit(timeout))
                {
                    outcome.Waited = true;
                    outcome.ExitCode = process.ExitCode;
                }
                else
                {
                    outcome.Warning = "等待超时，进程仍在运行";
                }
            }
            process.Dispose();
            return outcome;
        }
        catch (Exception ex)
        {
            outcome.Error = ex.Message;
            return outcome;
        }
    }

    private static LaunchOutcome Complete(Native.PROCESS_INFORMATION pi, LaunchRequest request, LaunchOutcome outcome)
    {
        outcome.Ok = true;
        outcome.Pid = pi.dwProcessId;
        Native.CloseHandle(pi.hThread);
        try
        {
            if (request.Wait)
            {
                var timeout = (uint)Math.Max(1000, Math.Min(request.WaitTimeoutMs, 24 * 3600 * 1000));
                var wait = Native.WaitForSingleObject(pi.hProcess, timeout);
                if (wait == 0)
                {
                    Native.GetExitCodeProcess(pi.hProcess, out var code);
                    outcome.Waited = true;
                    outcome.ExitCode = (int)code;
                }
                else
                {
                    outcome.Warning = "等待超时，进程仍在运行";
                }
            }
        }
        finally { Native.CloseHandle(pi.hProcess); }

        TpmtLog.Info("已启动 PID=" + outcome.Pid + " 身份=" + outcome.Identity + " 命令行=" + outcome.CommandLine);
        return outcome;
    }

    private static IntPtr BuildEnvironment(SafeTokenHandle token)
    {
        // 优先使用登录用户的环境变量，保证 TEMP / USERPROFILE 正常
        var session = TokenService.ActiveConsoleSessionId;
        foreach (var pid in TokenService.FindProcessIds("explorer.exe", (int)session))
        {
            var raw = TokenService.OpenProcessTokenById(pid, out _);
            if (raw == null) continue;
            using (raw)
            {
                var dup = TokenService.DuplicatePrimary(raw, out _);
                if (dup == null) continue;
                using (dup)
                {
                    if (Native.CreateEnvironmentBlock(out var env, dup, false)) return env;
                }
            }
        }

        if (Native.CreateEnvironmentBlock(out var own, token, false)) return own;
        return IntPtr.Zero;
    }

    public static string? ResolveExecutable(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var text = Environment.ExpandEnvironmentVariables(input.Trim().Trim('"'));
        if (File.Exists(text)) return Path.GetFullPath(text);

        var hasDir = text.Contains('\\') || text.Contains('/');
        var candidates = new List<string> { text };
        if (!Path.HasExtension(text)) candidates.Add(text + ".exe");

        foreach (var candidate in candidates)
        {
            if (hasDir) continue;
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                var trimmed = dir.Trim();
                if (trimmed.Length == 0) continue;
                try
                {
                    var full = Path.Combine(trimmed, candidate);
                    if (File.Exists(full)) return Path.GetFullPath(full);
                }
                catch { }
            }
            var system32 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32");
            var sysPath = Path.Combine(system32, candidate);
            if (File.Exists(sysPath)) return sysPath;
        }

        var name = Path.GetFileName(text);
        if (!string.IsNullOrEmpty(name))
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + name);
                if (key?.GetValue(null) is string appPath && File.Exists(appPath)) return appPath;
            }
            catch { }
        }
        return null;
    }

    public static bool IsConsoleSubsystem(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new BinaryReader(stream);
            if (stream.Length < 0x40) return false;
            if (reader.ReadUInt16() != 0x5A4D) return false;
            stream.Position = 0x3C;
            var peOffset = reader.ReadInt32();
            if (peOffset <= 0 || peOffset > stream.Length - 0x40) return false;
            stream.Position = peOffset;
            if (reader.ReadUInt32() != 0x00004550) return false;
            stream.Position = peOffset + 4 + 20 + 68;
            var subsystem = reader.ReadUInt16();
            return subsystem == 3;
        }
        catch
        {
            return false;
        }
    }

    public static string Quote(string value) => "\"" + value + "\"";
}