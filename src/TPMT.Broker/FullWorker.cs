using System;
using System.Collections.Generic;
using System.IO;
using TPMT.Core.Interop;
using TPMT.Core.Logging;
using TPMT.Core.Models;
using TPMT.Core.Security;

namespace TPMT.Broker;

/// <summary>以 TrustedInstaller 身份运行：尝试 NtCreateToken，失败则回退到 TI 令牌，仅启动 cmd.exe。</summary>
internal static class FullWorker
{
    public static int Run(string resultPath)
    {
        var lines = new List<string>();
        TokenService.EnableAllPrivileges();
        SafeTokenHandle? token = null;
        var source = "完全态（NtCreateToken）";
        var note = "";

        try
        {
            token = FullTokenService.Create(out var tokenError);
            if (token == null)
            {
                token = FullTokenService.CreateTrustedInstallerFallback(out _, out var fallbackError);
                if (token == null)
                {
                    lines.Add("ok=0");
                    lines.Add("error=完全态令牌创建失败：" + tokenError + "；回退失败：" + fallbackError);
                    File.WriteAllLines(resultPath, lines);
                    return 1;
                }

                source = "完全态（TrustedInstaller 令牌）";
                note = "NtCreateToken 不可用：" + tokenError;
                TpmtLog.Warn(note);
            }

            var outcome = ProcessLauncher.LaunchWithToken(token, new LaunchRequest
            {
                Mode = "Full",
                FileName = "cmd.exe",
                Wait = false
            });

            lines.Add("ok=" + (outcome.Ok ? "1" : "0"));
            lines.Add("pid=" + outcome.Pid);
            lines.Add("identity=" + outcome.Identity);
            lines.Add("source=" + source);
            lines.Add("note=" + note);
            lines.Add("error=" + (outcome.Error ?? ""));
            File.WriteAllLines(resultPath, lines);
            return outcome.Ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            lines.Add("ok=0");
            lines.Add("error=" + ex.Message);
            File.WriteAllLines(resultPath, lines);
            return 1;
        }
        finally
        {
            token?.Dispose();
        }
    }
}
