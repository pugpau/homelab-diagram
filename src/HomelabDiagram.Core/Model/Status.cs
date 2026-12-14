using System.Text.Json.Serialization;

namespace HomelabDiagram.Core.Model;

/// <summary>
/// Health of a card, a port or a link, set by a monitoring tool (netmap): ok, warning, critical, or unknown (not monitored,
/// not seen lately). Optional: a file without it draws as before.
/// </summary>
public enum NodeStatus
{
    [JsonStringEnumMemberName("ok")] Ok,
    [JsonStringEnumMemberName("warning")] Warning,
    [JsonStringEnumMemberName("critical")] Critical,
    [JsonStringEnumMemberName("unknown")] Unknown,
}

/// <summary>How sure a monitoring tool is about a link: confirmed (LLDP, CDP, written by hand), inferred (from a switch's MAC
/// table), unknown. Inferred links are drawn dashed.</summary>
public enum LinkConfidence
{
    [JsonStringEnumMemberName("confirmed")] Confirmed,
    [JsonStringEnumMemberName("inferred")] Inferred,
    [JsonStringEnumMemberName("unknown")] Unknown,
}

/// <summary>
/// One problem a monitoring tool found on a card, a port or a link: what, how bad, since when, last seen, the measured value
/// and the threshold, which tool, and when it went away. Times are ISO 8601 texts as the tool wrote them.
/// </summary>
public sealed record Issue
{
    public required string Id { get; init; }
    /// <summary>The kind of problem, as the tool names it: ping_loss, port_down, in_errors, utilization…</summary>
    public required string Type { get; init; }
    /// <summary>ok, warning or critical.</summary>
    public string Severity { get; init; } = "warning";
    /// <summary>device, interface, link or network.</summary>
    public string? TargetKind { get; init; }
    public string? TargetId { get; init; }
    public string? FirstDetected { get; init; }
    public string? LastSeen { get; init; }
    /// <summary>The measured value, as text ("loss 25 %", "0.1 %").</summary>
    public string? Value { get; init; }
    public string? Threshold { get; init; }
    /// <summary>The tool that found it (librenms, zabbix, ledger…).</summary>
    public string? Source { get; init; }
    /// <summary>When it was no longer seen; null while it is open.</summary>
    public string? ResolvedAt { get; init; }
    /// <summary>The id of the upstream problem this one is a consequence of (the switch above went down).</summary>
    public string? CausedBy { get; init; }
    /// <summary>The topmost problem of an outage: the one to look at first.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RootCandidate { get; init; }

    [JsonIgnore] public bool Open => ResolvedAt is null;
}

/// <summary>Reading the status fields together.</summary>
public static class StatusInfo
{
    public static int Rank(NodeStatus? s) => s switch
    {
        NodeStatus.Critical => 3,
        NodeStatus.Warning => 2,
        NodeStatus.Unknown => 1,
        NodeStatus.Ok => 0,
        _ => -1,
    };

    /// <summary>The worst of a card's own status and its ports'; null when none is set.</summary>
    public static NodeStatus? Worst(Project p, Node n)
    {
        var worst = n.Status;
        var ports = n switch { DeviceNode d => d.Ports, InternetNode i => i.Ports, _ => [] };
        foreach (var port in ports)
            if (Rank(port.Status) > Rank(worst)) worst = port.Status;
        return worst;
    }

    /// <summary>The rank of an issue's severity word (critical &gt; warning &gt; the rest), the same scale as <see cref="Rank"/>.</summary>
    public static int SeverityRank(string? severity) => severity switch { "critical" => 3, "warning" => 2, "unknown" => 1, _ => 0 };

    /// <summary>The open problems of a node, worst first.</summary>
    public static IEnumerable<Issue> OpenIssues(Node n) =>
        (n.Issues ?? []).Where(i => i.Open).OrderByDescending(i => SeverityRank(i.Severity));
}
