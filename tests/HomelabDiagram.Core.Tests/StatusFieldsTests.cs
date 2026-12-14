using System.Text.Json.Nodes;
using HomelabDiagram.Core.Commands;
using HomelabDiagram.Core.Model;

namespace HomelabDiagram.Core.Tests;

/// <summary>
/// netmap (FR-D25): optional status fields on nodes, ports and links: status (ok / warning / critical / unknown), issues[],
/// lastSeen, source, and confidence on links. Optional, so the schema version stays 3 and old files open unchanged.
/// </summary>
public class StatusFieldsTests
{
    private static string Netmap => Repo.Path_("tests", "HomelabDiagram.Core.Tests", "Data", "netmap-status.homelab.json");

    [Fact]
    public void A_netmap_file_opens_keeps_its_status_fields_and_has_no_problems()
    {
        var p = ProjectJson.Deserialize(File.ReadAllText(Netmap));
        Assert.Equal(3, p.SchemaVersion);
        var edge = p.Find<DeviceNode>("dev-001d73aabb01")!;
        Assert.Equal(NodeStatus.Critical, edge.Status);
        var issue = Assert.Single(edge.Issues!, i => i.Type == "ping_loss");
        Assert.Equal("critical", issue.Severity);
        Assert.NotNull(issue.FirstDetected);
        Assert.Null(issue.ResolvedAt);
        Assert.NotNull(edge.LastSeen);
        Assert.Contains("snmp", edge.Source!);
        var core = p.Find<DeviceNode>("dev-00000c112201")!;
        Assert.Equal(NodeStatus.Ok, core.Status);
        Assert.All(p.Links.Where(l => l.Kind == LinkKind.Cable), l => Assert.NotNull(l.Confidence));
        Assert.Contains(p.Links, l => l.Confidence == LinkConfidence.Inferred);
        Assert.Empty(Problems.Check(p));
        // save and open again: nothing is lost
        var json = ProjectJson.Serialize(p);
        Assert.Contains("\"status\": \"critical\"", json);
        Assert.Contains("\"confidence\": \"inferred\"", json);
        Assert.Equal(json, ProjectJson.Serialize(ProjectJson.Deserialize(json)));
    }

    [Fact]
    public void Old_files_without_status_fields_open_with_nothing_set_and_write_nothing_new()
    {
        var p = TestData.Small();
        Assert.All(p.Nodes, n => { Assert.Null(n.Status); Assert.Null(n.Issues); Assert.Null(n.LastSeen); Assert.Null(n.Source); });
        Assert.All(p.Links, l => { Assert.Null(l.Status); Assert.Null(l.Confidence); });
        var json = ProjectJson.Serialize(p);
        Assert.DoesNotContain("\"status\"", json);
        Assert.DoesNotContain("\"issues\"", json);
        Assert.DoesNotContain("\"confidence\"", json);
        Assert.Equal(3, Project.CurrentSchemaVersion);
    }

    [Fact]
    public void Status_fields_are_set_through_commands_like_everything_else()
    {
        var issues = new JsonArray(new JsonObject
        {
            ["id"] = "in_errors:sw:p1", ["type"] = "in_errors", ["severity"] = "warning", ["targetKind"] = "interface",
            ["targetId"] = "sw:p1", ["firstDetected"] = "2026-12-14T09:00:00", ["lastSeen"] = "2026-12-14T09:15:00",
            ["value"] = "受信エラー 0.05%", ["threshold"] = "0.01%", ["source"] = "librenms",
        });
        var p = TestData.Small().Run(
            new SetNodeProps { Id = "sw", Props = new JsonObject { ["status"] = "warning", ["issues"] = issues, ["lastSeen"] = "2026-12-14T09:15:00", ["source"] = "snmp" } },
            new SetPort { Node = "sw", Port = "p1", Props = new JsonObject { ["status"] = "warning" } },
            new SetLink { Id = "c1", Props = new JsonObject { ["status"] = "warning", ["confidence"] = "confirmed" } });
        var sw = p.Find<DeviceNode>("sw")!;
        Assert.Equal(NodeStatus.Warning, sw.Status);
        Assert.Equal("in_errors", Assert.Single(sw.Issues!).Type);
        Assert.Equal(NodeStatus.Warning, sw.Ports.Single(x => x.Id == "p1").Status);
        Assert.Equal((NodeStatus.Warning, LinkConfidence.Confirmed), (p.FindLink("c1")!.Status, p.FindLink("c1")!.Confidence));
        // removing: null takes the field away again
        var cleared = p.Run(new SetNodeProps { Id = "sw", Props = new JsonObject { ["status"] = null, ["issues"] = null } });
        Assert.Null(cleared.Find<DeviceNode>("sw")!.Status);
        Assert.Null(cleared.Find<DeviceNode>("sw")!.Issues);
    }

    [Fact]
    public void An_unknown_status_word_is_refused()
    {
        var r = new SetNodeProps { Id = "sw", Props = new JsonObject { ["status"] = "broken" } }.Apply(TestData.Small());
        Assert.False(r.Ok);
    }

    [Fact]
    public void Worst_status_of_a_card_counts_its_ports()
    {
        var p = TestData.Small().Run(new SetPort { Node = "sw", Port = "p1", Props = new JsonObject { ["status"] = "critical" } });
        Assert.Equal(NodeStatus.Critical, StatusInfo.Worst(p, p.Find("sw")!));
        Assert.Null(StatusInfo.Worst(p, p.Find("pc")!));
    }
}
