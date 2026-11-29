using System.Text.Json.Nodes;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>
/// Structure templates may carry large modules (ADR 0051) and turned multi-cell machines (ADR 0050): the loader checks them, the build puts them in the world and the
/// content hash only changes when they are present. Level 08 (Heavy Foundry) is the shipped example.
/// </summary>
public class SpanTemplateTests
{
    private static readonly ContentDb C = TestContent.CoreFloor;

    private static string WithEdit(Action<JsonObject> edit)
    {
        var root = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "core.json")))!.AsObject();
        edit(root);
        return root.ToJsonString();
    }

    private static JsonObject Foundry(JsonObject root) => root["structure_templates"]!["foundry_station"]!.AsObject();

    [Fact]
    public void The_foundry_template_loads_its_large_modules_and_turned_machines()
    {
        var t = C.Templates["foundry_station"];
        Assert.Equal(new[] { new DesignSpan(0, 0, -2, 2), new DesignSpan(0, 0, 1, 3) }, t.Spans);
        var press = t.Machines.Single(m => m.Name == "press");
        Assert.Equal(1, press.Turn);
        Assert.True(C.Machines[press.Type].IsMultiCell);
        // Every span fits what a station may build that large (the loader cannot know the structure kind).
        foreach (var sp in t.Spans!)
            Assert.True(ModuleKindIds.MaxSpan(StructureKind.Station, t.Modules.First(m => (m.Mx, m.My, m.Mz) == (sp.Mx, sp.My, sp.Mz)).Kind) >= sp.Size);
    }

    [Fact]
    public void The_foundry_level_builds_its_spans_and_machines_across_the_floor_seam()
    {
        var w = SimWorld.CreateScenario(C, TestContent.ScenariosFloor, "08_heavy_foundry");
        var st = w.Network.Structures().Single(s => s.Kind == StructureKind.Station && s.Owner == 0).Id;
        Assert.Equal(2, w.Network.Spans(st).Count());
        Assert.True(w.Network.SameFloor(st, (0, 0, 1), (2, 0, 3)));
        Assert.False(w.Network.SameFloor(st, (0, 0, 0), (0, 0, 1)));
        var press = Enumerable.Range(0, w.Network.MachineIdLimit).Where(w.Network.IsMachineAlive).Select(w.Network.GetMachineInfo).Single(m => m.Structure == st && m.Turn == 1);
        // The turned long assembler covers z 15, 16 and 17: it crosses the module seam at z 16 on the joined floor.
        var cells = C.Machines[press.Type].Cells(press.Turn).Select(c => (press.X + c.Dx, press.Z + c.Dz)).ToArray();
        Assert.Equal(new[] { (3, 15), (3, 16), (3, 17) }, cells);
        Assert.NotEqual(StationGrid.ModuleOfCell(3, 0, 15), StationGrid.ModuleOfCell(3, 0, 16));
    }

    [Fact]
    public void Spans_and_turns_are_part_of_the_content_hash_only_when_present()
    {
        // An explicit turn of 0 is the same content; a large module that is dropped (its modules stay) is not.
        Assert.Equal(C.Hash, ContentDb.FromJson(WithEdit(r => Foundry(r)["machines"]!.AsArray().Single(m => m!["id"]!.GetValue<string>() == "depot")!["turn"] = 0)).Hash);
        Assert.NotEqual(C.Hash, ContentDb.FromJson(WithEdit(r => Foundry(r)["spans"]!.AsArray().RemoveAt(0))).Hash);
    }

    [Fact]
    public void A_footprint_across_a_module_seam_needs_a_large_module()
    {
        Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(WithEdit(r => Foundry(r).Remove("spans"))));
    }

    [Fact]
    public void Bad_spans_are_content_errors()
    {
        // A span over modules of two kinds.
        Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(WithEdit(r => Foundry(r)["modules"]!.AsArray()[5]!["kind"] = "cargo")));
        // A span past the modules the template has.
        Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(WithEdit(r => Foundry(r)["spans"]!.AsArray()[1]!["size"] = 4)));
        // Two spans over one module.
        Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(WithEdit(r => Foundry(r)["spans"]!.AsArray().Add(new JsonObject { ["at"] = new JsonArray(1, 0, 1), ["size"] = 2 }))));
        // A turn on a one-cell machine.
        Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(WithEdit(r => Foundry(r)["machines"]!.AsArray().Single(m => m!["id"]!.GetValue<string>() == "depot")!["turn"] = 1)));
        // A belt that touches nothing of the machine it claims to feed.
        Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(WithEdit(r => Foundry(r)["belts"]!.AsArray().Single(b => b!["from"]!.GetValue<string>() == "press")!["at"] = new JsonArray(5, 0, 18))));
    }
}
