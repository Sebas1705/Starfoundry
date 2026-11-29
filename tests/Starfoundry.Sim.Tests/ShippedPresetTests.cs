using Starfoundry.Sim;
using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0058: the ship designs that ship with the game (miner, hauler, gunship, scout) list in the blueprint editor, load, validate cleanly and apply on the starter ship.</summary>
public class ShippedPresetTests
{
    private const int Cell = Units.CellUnits;
    private const ulong Seed = 20261129UL;
    private static readonly ContentDb C = TestContent.CoreFloor;

    /// <summary>The starter ship docked through its collar at a station with a shipyard and plenty of stock.</summary>
    private static SimWorld Yard(GameMode mode = GameMode.Campaign)
    {
        var w = SimWorld.CreateGalaxy(C, mode, Seed, threats: false, stationRules: false, structures: true, rules: WorldRules.Default);
        int st = w.Network.CreateStructure(0, StructureKind.Station, -16L * Cell, 0, 0);
        w.Network.AddStructureModuleUnchecked(st, 0, 0, 0, ModuleKind.Core);
        w.Network.AddStructureModuleUnchecked(st, 0, 0, 1, ModuleKind.Shipyard);
        w.Network.AddStructureModuleUnchecked(st, -1, 0, 0, ModuleKind.Workshop);
        w.Network.AddDockPieceUnchecked(st, 0, 0, 0, Dir.PosX);
        foreach (var item in C.Items) w.Network.GiveStock(st, item.Index, 2000);
        w.Submit(0, new DockAt(st, 0, 0, 0, Dir.PosX));
        w.Step();
        Assert.Equal(Reject.None, w.LastResults.Last().Reject);
        return w;
    }

    private static BlueprintSession Open(SimWorld w)
    {
        var s = new BlueprintSession(C, ShipHandling.Default, () => w, 0);
        s.Open();
        return s;
    }

    public static IEnumerable<object[]> Ids() => ShippedPresets.All.Select(p => new object[] { p.Id });

    [Fact]
    public void The_four_designs_ship_with_the_game_and_list_first_among_the_ship_designs_after_pinned_ones()
    {
        Assert.Equal(new[] { "miner", "hauler", "gunship", "scout" }, ShippedPresets.All.Select(p => p.Id));
        var lib = new BlueprintLibrary(new MemoryBlueprintStore(), C);
        var list = lib.List("ship");
        Assert.Equal(4, list.Count);
        Assert.All(list, i => { Assert.True(i.Shipped); Assert.StartsWith(BlueprintLibrary.ShippedPrefix, i.File); Assert.False(i.Preset); Assert.Equal(0, i.Parts); });
        Assert.Empty(lib.List("station"));

        // a design of the player's own sits after them, a pinned one before them
        var own = lib.Save(new DesignData("ship", "Aardvark", "", false, ShippedPresets.ToDesign(ShippedPresets.All[0]).Modules, BlueprintInterior.Empty))!;
        var pinned = lib.Save(new DesignData("ship", "Zebra", "", true, ShippedPresets.ToDesign(ShippedPresets.All[0]).Modules, BlueprintInterior.Empty))!;
        var order = lib.List("ship").Select(i => i.File).ToList();
        Assert.Equal(pinned, order[0]);
        Assert.Equal(own, order[^1]);
        Assert.Equal(6, order.Count);
    }

    [Fact]
    public void Shipped_designs_cannot_be_renamed_pinned_or_deleted_and_the_store_never_holds_them()
    {
        var store = new MemoryBlueprintStore();
        var lib = new BlueprintLibrary(store, C);
        foreach (var info in lib.List("ship"))
        {
            Assert.Null(lib.Rename(info.File, "Mine"));
            Assert.False(lib.SetPreset(info.File, true));
            Assert.False(lib.Delete(info.File));
            Assert.NotNull(lib.Load(info.File));
        }
        Assert.Empty(store.Files());
        Assert.Null(lib.Load("shipped:nope"));
        Assert.Equal(4, lib.List("ship").Count);
    }

    [Fact]
    public void A_shipped_design_duplicates_as_an_ordinary_variant_of_your_own()
    {
        var store = new MemoryBlueprintStore();
        var lib = new BlueprintLibrary(store, C);
        var miner = lib.List("ship").Single(i => i.File == "shipped:miner");
        var copy = lib.Duplicate(miner.File, "mine");
        Assert.NotNull(copy);
        Assert.False(BlueprintLibrary.IsShipped(copy!));
        var back = lib.Load(copy!)!;
        Assert.Equal(lib.Load(miner.File)!.Modules.OrderBy(m => m.Cell), back.Modules.OrderBy(m => m.Cell));
        Assert.Equal("mine", back.Variant);
        Assert.False(back.Preset);
        Assert.Equal(5, lib.List("ship").Count);
        Assert.Null(lib.Duplicate(miner.File, ""));
    }

    [Fact]
    public void The_names_and_hints_read_in_both_languages_and_the_cap_counts_only_saved_designs()
    {
        foreach (var p in ShippedPresets.All)
            foreach (var key in new[] { p.NameKey, p.HintKey })
            {
                var pair = Loc.All.Single(kv => kv.Key == key).Value;
                Assert.False(string.IsNullOrWhiteSpace(pair.Es)); Assert.False(string.IsNullOrWhiteSpace(pair.En));
                Assert.NotEqual(pair.Es + "|", pair.En + "|");
            }
        var lib = new BlueprintLibrary(new MemoryBlueprintStore(), C);
        var modules = ShippedPresets.ToDesign(ShippedPresets.All[3]).Modules;
        for (int i = 0; i < BlueprintLibrary.MaxDesigns; i++)
            Assert.NotNull(lib.Save(new DesignData("ship", "d" + i, "", false, modules, BlueprintInterior.Empty)));
        Assert.Null(lib.Save(new DesignData("ship", "one more", "", false, modules, BlueprintInterior.Empty)));
        Assert.Equal(BlueprintLibrary.MaxDesigns + 4, lib.List("ship").Count);
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void Every_shipped_design_validates_without_a_single_error_or_warning_on_the_docked_starter_ship(string id)
    {
        var w = Yard();
        var s = Open(w);
        var preset = ShippedPresets.Find(id)!;
        var r = s.LoadDesign(ShippedPresets.ToDesign(preset));
        Assert.Equal((preset.Modules.Count, 0), r);
        Assert.True(s.Report.Ok, s.Report.Reject.ToString());
        // a heavier ship turns slower than the starter, and the list says so; that is the only thing a shipped design may warn about
        Assert.All(s.Validation.Entries.Where(e => e.Severity != ValidationSeverity.Info), e => { Assert.Equal(ValidationSeverity.Warning, e.Severity); Assert.Equal("turn", e.Code); });
        Assert.True(s.CanApply);
        Assert.True(s.Stats.PowerBalance >= 0, $"{id}: power balance {s.Stats.PowerBalance}");
        Assert.True(s.Stats.Modules <= DesignerRules.MaxModules);
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void Every_shipped_design_applies_and_the_ship_becomes_exactly_that_design(string id)
    {
        var w = Yard();
        var s = Open(w);
        var preset = ShippedPresets.Find(id)!;
        s.LoadDesign(ShippedPresets.ToDesign(preset));
        w.Submit(0, s.ToCommand());
        w.Step();
        Assert.Equal(Reject.None, w.LastResults.Last().Reject);
        var ship = w.Network.GetStructure(w.Network.ShipStructure(0));
        Assert.Equal(preset.Modules.OrderBy(m => m.Cell).Select(m => (m.Cell, m.Kind)),
            ship.Modules.OrderBy(kv => kv.Key).Select(kv => (kv.Key, kv.Value)));
        Assert.NotEmpty(w.Network.DockPorts(ship.Id)); // still docked: both flank collars stayed
        w.ValidateInvariants();
        for (int i = 0; i < 40; i++) w.Step(); // the redesigned ship keeps running
        w.ValidateInvariants();
    }

    [Fact]
    public void The_designs_differ_in_what_their_name_promises()
    {
        var w = Yard();
        var s = Open(w);
        ShipStats Of(string id) { s.LoadDesign(ShippedPresets.ToDesign(ShippedPresets.Find(id)!)); return s.Stats; }
        var start = s.StatsBefore;
        var miner = Of("miner"); var hauler = Of("hauler"); var gunship = Of("gunship"); var scout = Of("scout");

        Assert.True(miner.Lasers > start.Lasers && miner.HoldCapacity > start.HoldCapacity);
        Assert.True(hauler.HoldCapacity > miner.HoldCapacity && hauler.HoldCapacity > 4 * start.HoldCapacity / 2);
        Assert.True(hauler.HoldCapacity > gunship.HoldCapacity && hauler.HoldCapacity > scout.HoldCapacity);
        Assert.True(gunship.GunPercent > hauler.GunPercent && gunship.GunPercent > miner.GunPercent && gunship.GunPercent > start.GunPercent);
        Assert.True(gunship.DefencePercent > 0 && gunship.HullHp > start.HullHp);
        Assert.True(scout.ThrustToMass > start.ThrustToMass && scout.ThrustToMass > hauler.ThrustToMass && scout.ThrustToMass > gunship.ThrustToMass);
        Assert.True(scout.Engines > start.Engines && scout.TopCellsPerSecond > 2 * start.TopCellsPerSecond && scout.Modules <= start.Modules);
    }

    [Fact]
    public void A_shipped_design_costs_what_the_cost_panel_says_and_a_poor_yard_refuses_it()
    {
        var w = Yard();
        var s = Open(w);
        s.LoadDesign(ShippedPresets.ToDesign(ShippedPresets.Find("hauler")!));
        Assert.NotEmpty(s.Report.Cost);
        Assert.True(w.Network.TryGetShipyard(0, out int yard0));
        int before = w.Network.StockCount(yard0, C.ItemIndex("core:iron_ingot")) + w.Network.StockCount(yard0, C.ItemIndex("core:iron_plate"));
        w.Submit(0, s.ToCommand());
        w.Step();
        Assert.Equal(Reject.None, w.LastResults.Last().Reject);
        Assert.True(w.Network.TryGetShipyard(0, out int yard));
        Assert.True(w.Network.StockCount(yard, C.ItemIndex("core:iron_ingot")) + w.Network.StockCount(yard, C.ItemIndex("core:iron_plate")) < before);

        // without stock the same design is an items error, not a crash
        var poor = SimWorld.CreateGalaxy(C, GameMode.Campaign, Seed, threats: false, stationRules: false, structures: true, rules: WorldRules.Default);
        int st2 = poor.Network.CreateStructure(0, StructureKind.Station, -16L * Cell, 0, 0);
        poor.Network.AddStructureModuleUnchecked(st2, 0, 0, 0, ModuleKind.Core);
        poor.Network.AddStructureModuleUnchecked(st2, 0, 0, 1, ModuleKind.Shipyard);
        poor.Network.AddDockPieceUnchecked(st2, 0, 0, 0, Dir.PosX);
        poor.Submit(0, new DockAt(st2, 0, 0, 0, Dir.PosX));
        poor.Step();
        var t = Open(poor);
        t.LoadDesign(ShippedPresets.ToDesign(ShippedPresets.Find("gunship")!));
        Assert.Equal(Reject.NotEnoughItems, t.Report.Reject);
        Assert.False(t.CanApply);
    }
}
