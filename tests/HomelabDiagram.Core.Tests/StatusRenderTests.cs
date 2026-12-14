using System.Text.Json.Nodes;
using HomelabDiagram.Core.Commands;
using HomelabDiagram.Core.Export;
using HomelabDiagram.Core.Layout;
using HomelabDiagram.Core.Model;
using HomelabDiagram.Core.Themes;

namespace HomelabDiagram.Core.Tests;

/// <summary>
/// netmap FR-D20〜D23: a card, a port and a cable with a status are drawn in the status colour and with a mark (shape, not only
/// colour); the "status" layer hides all of it (and the export follows); an inferred cable is dashed; a lost-candidate card is faded.
/// </summary>
public class StatusRenderTests
{
    private static string Svg(Project p) => SvgExporter.Export(AutoPlace.Apply(p), new ExportOptions { Redacted = false });

    private static Project WithStatus() => TestData.Small().Run(
        new SetNodeProps { Id = "pc", Props = new JsonObject { ["status"] = "critical" } },
        new SetNodeProps { Id = "srv", Props = new JsonObject { ["status"] = "warning" } },
        new SetPort { Node = "sw", Port = "p1", Props = new JsonObject { ["status"] = "critical" } },
        new SetLink { Id = "c1", Props = new JsonObject { ["status"] = "critical", ["confidence"] = "inferred" } });

    [Fact]
    public void Theme_has_status_colours()
    {
        var t = Theme.Load("dark");
        Assert.All(new[] { t.StatusOk, t.StatusWarning, t.StatusCritical, t.StatusUnknown }, c => Assert.StartsWith("#", c));
        Assert.NotEqual(t.StatusWarning, t.StatusCritical);
    }

    [Fact]
    public void A_card_with_a_status_gets_the_colour_and_a_mark()
    {
        var svg = Svg(WithStatus());
        var t = Theme.Load("dark");
        Assert.Contains("status-critical", svg);
        Assert.Contains("status-warning", svg);
        Assert.Contains(t.StatusCritical, svg);
        Assert.Contains("status-mark", svg);   // the shape beside the colour
    }

    [Fact]
    public void A_port_with_a_status_is_marked_on_its_jack()
    {
        var svg = Svg(WithStatus());
        Assert.Contains("jack-status", svg);
    }

    /// <summary>The export is XML: no element may carry two class attributes (a second one made a file no XML reader opened).</summary>
    [Fact]
    public void The_export_with_every_status_mark_is_well_formed_xml()
    {
        var p = WithStatus().Run(new SetNodeProps { Id = "srv", Props = new JsonObject { ["tags"] = new JsonArray("netmap:lost-candidate") } });
        System.Xml.Linq.XDocument.Parse(Svg(p));
        System.Xml.Linq.XDocument.Parse(Svg(ProjectJson.Deserialize(File.ReadAllText(Repo.Path_("tests", "HomelabDiagram.Core.Tests", "Data", "netmap-status.homelab.json")))));
    }

    [Fact]
    public void An_inferred_cable_is_dashed_and_a_confirmed_one_is_not()
    {
        var p = WithStatus();
        var svg = Svg(p);
        Assert.Contains("confidence-inferred", svg);
        var confirmed = p.Run(new SetLink { Id = "c1", Props = new JsonObject { ["confidence"] = "confirmed" } });
        Assert.DoesNotContain("confidence-inferred", Svg(confirmed));
    }

    [Fact]
    public void Hiding_the_status_layer_draws_nothing_of_it_in_the_export_too()
    {
        var p = WithStatus().Run(new SetStatusLayer { Hidden = true });
        Assert.True(p.HideStatus);
        var svg = Svg(p);
        Assert.DoesNotContain("status-critical", svg);
        Assert.DoesNotContain("status-mark", svg);
        Assert.DoesNotContain("jack-status", svg);
        Assert.DoesNotContain("confidence-inferred", svg);   // the dash belongs to the layer too (FR-D23)
        var lost = TestData.Small().Run(
            new SetNodeProps { Id = "pc", Props = new JsonObject { ["tags"] = new JsonArray("netmap:lost-candidate") } },
            new SetStatusLayer { Hidden = true });
        Assert.DoesNotContain("lost-candidate", Svg(lost));
        var json = ProjectJson.Serialize(p);
        Assert.Contains("\"hideStatus\": true", json);
        Assert.True(ProjectJson.Deserialize(json).HideStatus);
        Assert.DoesNotContain("hideStatus", ProjectJson.Serialize(TestData.Small()));
    }

    [Fact]
    public void A_lost_candidate_card_is_faded()
    {
        var p = TestData.Small().Run(new SetNodeProps { Id = "pc", Props = new JsonObject { ["tags"] = new JsonArray("netmap:lost-candidate") } });
        Assert.Contains("lost-candidate", Svg(p));
        Assert.DoesNotContain("lost-candidate", Svg(TestData.Small()));
    }

    /// <summary>The netmap sample as an SVG, for the record of what the status layer looks like (set HOMELAB_EXPORT_DIR).</summary>
    [Fact]
    public void Netmap_sample_exports_with_the_status_layer()
    {
        var p = ProjectJson.Deserialize(File.ReadAllText(Repo.Path_("tests", "HomelabDiagram.Core.Tests", "Data", "netmap-status.homelab.json")));
        var svg = Svg(p);
        Assert.Contains("status-critical", svg);
        var dir = Environment.GetEnvironmentVariable("HOMELAB_EXPORT_DIR");
        if (dir is not null)
        {
            File.WriteAllText(Path.Combine(dir, "netmap-status.svg"), svg);
            File.WriteAllText(Path.Combine(dir, "netmap-status-hidden.svg"), Svg(p.Run(new SetStatusLayer { Hidden = true })));
        }
    }
}
