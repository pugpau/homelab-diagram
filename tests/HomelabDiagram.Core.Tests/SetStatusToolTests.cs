using System.Text.Json.Nodes;
using HomelabDiagram.Core.Commands;
using HomelabDiagram.Core.Layout;
using HomelabDiagram.Core.Mcp;
using HomelabDiagram.Core.Model;

namespace HomelabDiagram.Core.Tests;

/// <summary>netmap FR-D12: set_status sets the status and the issues of cards, ports and links in one call = one undo step (a Batch).</summary>
public class SetStatusToolTests
{
    private static ToolOutcome Run(Project p, string args) =>
        McpTools.Run("set_status", JsonNode.Parse(args)!.AsObject(), new ToolContext(p));

    private const string Args = """
        {"items":[
          {"id":"pc","status":"critical","lastSeen":"2026-12-14T09:15:00","source":"librenms",
           "issues":[{"id":"ping_loss:pc","type":"ping_loss","severity":"critical","targetKind":"device","targetId":"pc",
                      "firstDetected":"2026-12-14T09:00:00","lastSeen":"2026-12-14T09:15:00","value":"3 回連続で応答なし","source":"librenms"}]},
          {"id":"sw","port":"p1","status":"warning"},
          {"link":"c1","status":"warning","confidence":"inferred",
           "issues":[{"id":"in_errors:sw:p1","type":"in_errors","severity":"warning","value":"0.05%"}]}
        ]}
        """;

    [Fact]
    public void Sets_status_and_issues_on_a_card_a_port_and_a_link_as_one_batch()
    {
        var p = TestData.Small();
        var outcome = Run(p, Args);
        Assert.Null(outcome.Error);
        var batch = Assert.IsType<Batch>(outcome.Command);
        Assert.True(McpTools.IsAssistantStep(batch.Label), batch.Label);
        var r = batch.Apply(p);
        Assert.True(r.Ok, r.Error);
        var q = r.Project!;
        var pc = q.Find<DeviceNode>("pc")!;
        Assert.Equal(NodeStatus.Critical, pc.Status);
        Assert.Equal("ping_loss", Assert.Single(pc.Issues!).Type);
        Assert.Equal(("2026-12-14T09:15:00", "librenms"), (pc.LastSeen, pc.Source));
        Assert.Equal(NodeStatus.Warning, q.Find<DeviceNode>("sw")!.Ports.Single(x => x.Id == "p1").Status);
        var c1 = q.FindLink("c1")!;
        Assert.Equal((NodeStatus.Warning, LinkConfidence.Inferred), (c1.Status, c1.Confidence));
        Assert.Equal("in_errors", Assert.Single(c1.Issues!).Type);
        // one undo step takes it all back
        var h = new History(p);
        h.Dispatch(MakeRoom.With(p, batch));
        h.Undo();
        Assert.Equal(ProjectJson.Serialize(p), ProjectJson.Serialize(h.Current));
    }

    [Fact]
    public void Clearing_removes_the_fields_again()
    {
        var p = Run(TestData.Small(), Args).Command!.Apply(TestData.Small()).Project!;
        var cleared = Run(p, """{"items":[{"id":"pc","status":null,"issues":null},{"link":"c1","status":null}]}""");
        Assert.Null(cleared.Error);
        var q = cleared.Command!.Apply(p).Project!;
        Assert.Null(q.Find("pc")!.Status);
        Assert.Null(q.Find("pc")!.Issues);
        Assert.Null(q.FindLink("c1")!.Status);
        Assert.Equal(LinkConfidence.Inferred, q.FindLink("c1")!.Confidence);   // left alone
    }

    [Theory]
    [InlineData("""{"items":[{"id":"nope","status":"ok"}]}""", "nope")]
    [InlineData("""{"items":[{"id":"sw","port":"p9","status":"ok"}]}""", "p9")]
    [InlineData("""{"items":[{"link":"c9","status":"ok"}]}""", "c9")]
    [InlineData("""{"items":[{"id":"pc","status":"broken"}]}""", "broken")]
    [InlineData("""{"items":[]}""", "items")]
    public void Refuses_unknown_targets_and_words_and_changes_nothing(string args, string mentioned)
    {
        var p = TestData.Small();
        var outcome = Run(p, args);
        Assert.NotNull(outcome.Error);
        Assert.Contains(mentioned, outcome.Error!);
        Assert.Null(outcome.Command);
    }

    [Fact]
    public void Status_words_are_accepted_in_any_case()
    {
        var p = TestData.Small();
        var outcome = Run(p, """{"items":[{"id":"pc","status":"CRITICAL"},{"link":"c1","confidence":"Inferred"}]}""");
        Assert.Null(outcome.Error);
        var q = outcome.Command!.Apply(p).Project!;
        Assert.Equal((NodeStatus.Critical, LinkConfidence.Inferred), (q.Find("pc")!.Status, q.FindLink("c1")!.Confidence));
    }

    [Fact]
    public void Setting_what_is_already_there_changes_nothing()
    {
        var p = Run(TestData.Small(), Args).Command!.Apply(TestData.Small()).Project!;
        var again = Run(p, Args);
        Assert.Null(again.Error);
        Assert.Null(again.Command);
        Assert.Contains("Nothing changed", again.Text);
    }
}
