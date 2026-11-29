using System;
using System.Collections.Generic;
using TPMT.Core.Security;

namespace TPMT.Core.Models;

public sealed class LaunchRequest
{
    public string Mode { get; set; } = "TrustedInstaller";
    public int SourcePid { get; set; }
    public string FileName { get; set; } = "";
    public string Arguments { get; set; } = "";
    public string? WorkingDirectory { get; set; }
    public bool Wait { get; set; }
    public bool Hidden { get; set; }
    public int WaitTimeoutMs { get; set; } = 600000;
    public int CallerPid { get; set; }

    public ElevationMode ToElevationMode()
    {
        return Mode switch
        {
            "System" => ElevationMode.System,
            "CurrentUser" => ElevationMode.CurrentUser,
            "Process" => ElevationMode.SpecificProcess,
            "Full" => ElevationMode.Full,
            _ => ElevationMode.TrustedInstaller
        };
    }
}

public sealed class LaunchOutcome
{
    public bool Ok { get; set; }
    public int Pid { get; set; }
    public int ExitCode { get; set; } = -1;
    public bool Waited { get; set; }
    public string? Error { get; set; }
    public string? Warning { get; set; }
    public string Identity { get; set; } = "";
    public string Source { get; set; } = "";
    public string CommandLine { get; set; } = "";
    public string? Log { get; set; }
}

public sealed class ProcessEntry
{
    public int Pid { get; set; }
    public string Name { get; set; } = "";
    public string? ExePath { get; set; }
    public string User { get; set; } = "";
    public string Sid { get; set; } = "";
    public string Integrity { get; set; } = "";
    public bool Elevated { get; set; }
    public int SessionId { get; set; }
    public bool Queryable { get; set; }
    public string Display => Name + "  (" + Pid + ")";
}
