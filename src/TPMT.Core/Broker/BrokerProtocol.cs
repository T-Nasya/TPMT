using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using TPMT.Core.Models;
using TPMT.Core.Security;

namespace TPMT.Core.Broker;

public sealed class BrokerRequest
{
    public string Op { get; set; } = "";
    public LaunchRequest? Launch { get; set; }
    public PermissionSpec? Acl { get; set; }
}

public sealed class BrokerResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public string? Message { get; set; }
    public string? Warning { get; set; }
    public List<ProcessEntry>? Processes { get; set; }
    public LaunchOutcome? LaunchResult { get; set; }
    public PermissionResult? Permission { get; set; }
    public bool ServiceMode { get; set; }
    public bool Elevated { get; set; }
    public string? Version { get; set; }
    public string? BuildId { get; set; }
    public string? Log { get; set; }
}

public static class BrokerJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true
    };
}