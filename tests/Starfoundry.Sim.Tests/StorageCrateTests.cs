using System.Text.Json.Nodes;
using Starfoundry.Sim;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>
/// ADR 0057: the storage crate, a machine that keeps any items up to a capacity. Covers the content rules, hand moves in and out, the capacity, a belt that ends at
/// it, removal, the rules flag (format 4), the log version gate and the replay of a log with a crate.
/// </summary>
public class StorageCrateTests
{
    private const int Cell = Units.CellUnits;
    private const ulong Seed = 20261129UL;
    private static readonly ContentDb C = TestContent.CoreFloor;

    private static (SimWorld W, int Station) Make(ContentDb? content = null, WorldRules? rules = null)
    {
        var c = content ?? C;
        var w = SimWorld.CreateGalaxy(c, GameMode.Sandbox, Seed, threats: false, stationRules: false, structures: true, rules: rules ?? WorldRules.Default);
        w.Network.EnsurePlayer(0);
        int st = w.Network.CreateStructure(0, StructureKind.Station, -18L * Cell, 0, 0);
        w.Network.AddStructureModuleUnchecked(st, 0, 0, 0, ModuleKind.Core);
        w.Network.AddStructureModuleUnchecked(st, 1, 0, 0, ModuleKind.Workshop);
        w.Network.AddStructureModuleUnchecked(st, 0, 1, 0, ModuleKind.Reactor);
        w.Network.AddDockPieceUnchecked(st, 0, 0, 0, Dir.NegX);
        foreach (var item in c.Items) w.Network.GiveStock(st, item.Index, 2000);
        return (w, st);
    }

    private static Reject Run(SimWorld w, Command c)
    {
        w.Submit(0, c);
        w.Step();
        return w.LastResults.Last().Reject;
    }

    private static DesignModule[] Modules(SimWorld w, int st) =>
        w.Network.GetStructure(st).Modules.Select(kv => new DesignModule(kv.Key.Mx, kv.Key.My, kv.Key.Mz, kv.Value)).ToArray();

    private static BlueprintMachine M(int x, int z, int type, int recipe = -1) => new(x, 0, z, type, recipe);

    private static readonly BlueprintBelt[] NoBelts = Array.Empty<BlueprintBelt>();
    private static readonly BlueprintLink[] NoLinks = Array.Empty<BlueprintLink>();

    private static Reject Apply(SimWorld w, int st, BlueprintInterior it) => Run(w, new ApplyBlueprint(st, Modules(w, st), it));

    private static int PlaceCrate(SimWorld w, int st, ContentDb? content = null)
    {
        var c = content ?? C;
        Assert.Equal(Reject.None, Apply(w, st, new BlueprintInterior(new[] { M(10, 2, c.MachineIndex("core:storage_crate")) }, NoBelts, NoLinks)));
        return w.Network.MachineCount - 1;
    }

    private static Reject Move(SimWorld w, ContainerRef from, int fromSlot, ContainerRef to, int count) =>
        Run(w, new MoveItems(from, fromSlot, to, InventoryRules.AnySlot, count));

    private static ContentDb Edited(Action<JsonObject> edit)
    {
        var root = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "core.json")))!.AsObject();
        edit(root);
        return ContentDb.FromJson(root.ToJsonString());
    }

    private static JsonObject MachineJson(JsonObject root, string id) =>
        root["machines"]!.AsArray().First(m => m!["id"]!.GetValue<string>() == id)!.AsObject();

    // ---- content --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_shipped_crate_is_a_storage_machine_with_a_capacity_no_recipe_and_no_unlock_gate_and_the_legacy_fixture_has_none()
    {
        int crate = C.MachineIndex("core:storage_crate");
        var def = C.Machines[crate];
        Assert.Equal(MachineRole.Storage, def.Role);
        Assert.Equal(200, def.Storage!.Capacity);
        Assert.False(C.MachineGated[crate]);
        Assert.DoesNotContain(C.Recipes, r => r.Machine == crate);
        Assert.DoesNotContain(TestContent.Core.Machines, m => m.Role == MachineRole.Storage);
    }

    [Fact]
    public void A_storage_machine_needs_valid_storage_data_and_no_other_role_may_carry_it()
    {
        Assert.Throws<InvalidDataException>(() => Edited(r => MachineJson(r, "core:storage_crate").Remove("storage")));
        Assert.Throws<InvalidDataException>(() => Edited(r => MachineJson(r, "core:storage_crate")["storage"]!["capacity"] = 0));
        Assert.Throws<InvalidDataException>(() => Edited(r => MachineJson(r, "core:storage_crate")["storage"]!["capacity"] = ContentDb.MaxStorageCapacity + 1));
        Assert.Throws<InvalidDataException>(() => Edited(r => MachineJson(r, "core:wall")["storage"] = new JsonObject { ["capacity"] = 5 }));
        var bigger = Edited(r => MachineJson(r, "core:storage_crate")["storage"]!["capacity"] = 300);
        Assert.Equal(300, bigger.Machines[bigger.MachineIndex("core:storage_crate")].Storage!.Capacity);
        Assert.NotEqual(C.Hash, bigger.Hash);
    }

    // ---- by hand --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_crate_takes_any_item_by_hand_and_gives_it_back()
    {
        var (w, st) = Make();
        int crate = PlaceCrate(w, st);
        int ore = C.ItemIndex("core:iron_ore"), ingot = C.ItemIndex("core:iron_ingot");
        w.Network.GiveInventory(0, ore, 60);
        w.Network.GiveInventory(0, ingot, 40);
        Assert.Equal(Reject.None, Move(w, ContainerRef.Person, 0, ContainerRef.MachineOut(crate), 60));
        Assert.Equal(Reject.None, Move(w, ContainerRef.Person, 1, ContainerRef.MachineOut(crate), 40));
        Assert.Equal(100, w.Network.GetMachineInfo(crate).OutputItems);
        Assert.Equal(60, w.Network.MachineOutCount(crate, ore));
        w.Network.ValidateInvariants();

        Assert.Equal(Reject.None, Move(w, ContainerRef.MachineOut(crate), ore, ContainerRef.Person, 25));
        Assert.Equal(35, w.Network.MachineOutCount(crate, ore));
        Assert.Equal(25, w.Network.InventoryCount(0, ore));
        w.Network.ValidateInvariants();
        Assert.Equal(w.Network.Clone().Checksum(), w.Checksum());
    }

    [Fact]
    public void A_full_crate_refuses_more_and_no_other_machine_takes_items_into_its_output()
    {
        var small = Edited(r => MachineJson(r, "core:storage_crate")["storage"]!["capacity"] = 5);
        var (w, st) = Make(small);
        int crate = PlaceCrate(w, st, small);
        int ore = small.ItemIndex("core:iron_ore");
        w.Network.GiveInventory(0, ore, 8);
        Assert.Equal(Reject.NoRoom, Move(w, ContainerRef.Person, 0, ContainerRef.MachineOut(crate), 6)); // an exact count that does not fit is refused
        Assert.Equal(Reject.None, Move(w, ContainerRef.Person, 0, ContainerRef.MachineOut(crate), 5));
        Assert.Equal(Reject.NoRoom, Move(w, ContainerRef.Person, 0, ContainerRef.MachineOut(crate), 1));
        Assert.Equal(5, w.Network.GetMachineInfo(crate).OutputItems);
        w.Network.ValidateInvariants();

        Assert.Equal(Reject.None, Apply(w, st, new BlueprintInterior(new[] { M(10, 2, small.MachineIndex("core:storage_crate")), M(14, 2, small.MachineIndex("core:smelter")) }, NoBelts, NoLinks)));
        int smelter = w.Network.MachineCount - 1;
        Assert.Equal(Reject.WrongItem, Move(w, ContainerRef.Person, 0, ContainerRef.MachineOut(smelter), 1));
    }

    [Fact]
    public void Taking_a_crate_down_destroys_what_it_held_and_the_conservation_law_holds()
    {
        var (w, st) = Make();
        int crate = PlaceCrate(w, st);
        w.Network.GiveInventory(0, C.ItemIndex("core:iron_ore"), 30);
        Assert.Equal(Reject.None, Move(w, ContainerRef.Person, 0, ContainerRef.MachineOut(crate), 30));
        long destroyed = w.Network.Destroyed;
        Assert.Equal(Reject.None, Apply(w, st, new BlueprintInterior(Array.Empty<BlueprintMachine>(), NoBelts, NoLinks)));
        Assert.Equal(destroyed + 30, w.Network.Destroyed);
        w.Network.ValidateInvariants();
    }

    // ---- by belt --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_belt_that_ends_at_a_crate_fills_it_and_a_crate_feeds_no_belt()
    {
        var (w, st) = Make();
        int smelterType = C.MachineIndex("core:smelter"), crateType = C.MachineIndex("core:storage_crate");
        var bp = new BlueprintInterior(
            new[] { M(10, 2, smelterType, C.RecipeIndex("core:smelt_iron")), M(13, 2, crateType) },
            new[] { new BlueprintBelt(11, 0, 2, Dir.PosX, 2, BeltTier.Mk1) },
            new[] { new BlueprintLink(BlueprintLinkKind.MachineToBelt, 0, 0), new BlueprintLink(BlueprintLinkKind.BeltToMachine, 0, 1) });
        Assert.Equal(Reject.None, Apply(w, st, bp));
        int smelter = w.Network.MachineCount - 2, crate = w.Network.MachineCount - 1;
        w.Network.GiveInventory(0, C.ItemIndex("core:iron_ore"), 40);
        Assert.Equal(Reject.None, Move(w, ContainerRef.Person, 0, ContainerRef.MachineIn(smelter), 0));
        w.Step(Units.TicksPerSecond * 40);
        Assert.True(w.Network.MachineOutCount(crate, C.ItemIndex("core:iron_ingot")) > 0, "the belt brought ingots into the crate");
        w.Network.ValidateInvariants();

        var back = new BlueprintInterior(bp.Machines, bp.Belts, bp.Links.Append(new BlueprintLink(BlueprintLinkKind.MachineToBelt, 1, 0)).ToArray());
        Assert.Equal(Reject.WrongRole, Apply(w, st, back));
    }

    [Fact]
    public void The_inventory_view_lets_items_go_into_a_crates_output_only_when_it_is_storage()
    {
        var crate = ContainerRef.MachineOut(3);
        Assert.False(Starfoundry.Ui.InventoryView.CanDrop(ContainerRef.Person, crate));
        Assert.True(Starfoundry.Ui.InventoryView.CanDrop(ContainerRef.Person, crate, toIsStorage: true));
        Assert.True(Starfoundry.Ui.InventoryView.CanDrop(crate, ContainerRef.Person));
        Assert.Equal(new MoveItems(ContainerRef.Person, 2, crate, InventoryRules.AnySlot, 0), Starfoundry.Ui.InventoryView.QuickMove(ContainerRef.Person, 2, crate, otherIsStorage: true));
        Assert.Equal(new MoveItems(ContainerRef.Person, 2, ContainerRef.Hold, InventoryRules.AnySlot, 0), Starfoundry.Ui.InventoryView.QuickMove(ContainerRef.Person, 2, crate)); // an ordinary output still takes nothing
    }

    // ---- rules, log and replay ------------------------------------------------------------------------------------------------

    [Fact]
    public void The_flag_is_bit_0_of_the_fourth_flags_byte_off_by_default_roundtrips_and_hashes_as_default_rules()
    {
        Assert.False(WorldRules.Default.LegacyStorage);
        Assert.All(WorldRules.Presets, p => Assert.False(p.Rules.LegacyStorage));
        var legacy = new WorldRules().WithLegacyStorage(true);
        Assert.True(legacy.LegacyStorage && legacy.AnyLegacy && legacy.HashesAsDefault);
        Assert.Equal(legacy, WorldRules.Deserialize(legacy.Serialize()));
        Assert.True(WorldRules.Deserialize(legacy.Serialize()).LegacyStorage);
        Assert.False(legacy.WithoutLegacyFlags().LegacyStorage);
        Assert.Equal(legacy.Clamped(), legacy);
        Assert.NotEqual(legacy, new WorldRules());
        Assert.Equal(new WorldRules().Serialize(), new WorldRules().WithLegacyStorage(false).Serialize()); // a world without the flag keeps its older format
        Assert.Equal(4, legacy.Serialize()[0]);
        Assert.True(legacy.WithResourceDensity(DepositRules.MinDensity).LegacyStorage);
    }

    [Fact]
    public void A_world_read_from_a_log_older_than_version_33_refuses_the_crate_and_a_new_log_is_version_33()
    {
        var (w, st) = Make();
        PlaceCrate(w, st);
        using var ms = new MemoryStream();
        CommandCodec.WriteLog(ms, w.Log, C.Hash, GameMode.Sandbox, Seed, threats: false, structures: true, rules: w.Network.Rules);
        var bytes = ms.ToArray();
        Assert.Equal(41, bytes[4]);
        CommandCodec.ReadLog(new MemoryStream(bytes), out _, out _, out _, out _, out _, out _, out var current);
        Assert.False(current.LegacyStorage);
        var old = (byte[])bytes.Clone();
        old[4] = 32;
        CommandCodec.ReadLog(new MemoryStream(old), out _, out _, out _, out _, out _, out _, out var oldRules);
        Assert.True(oldRules.LegacyStorage);

        var (lw, lst) = Make(rules: oldRules);
        var bp = new BlueprintInterior(new[] { M(10, 2, C.MachineIndex("core:storage_crate")) }, NoBelts, NoLinks);
        Assert.Equal(Reject.NotPlaceable, Apply(lw, lst, bp));
        Assert.Equal(0, lw.Network.MachineCount);
    }

    [Fact]
    public void A_log_with_a_crate_replays_to_the_same_state()
    {
        var (w, st) = Make();
        int crate = PlaceCrate(w, st);
        w.Network.GiveInventory(0, C.ItemIndex("core:iron_ore"), 30);
        Assert.Equal(Reject.None, Move(w, ContainerRef.Person, 0, ContainerRef.MachineOut(crate), 12));
        w.Step(20);
        using var ms = new MemoryStream();
        CommandCodec.WriteLog(ms, w.Log, C.Hash, GameMode.Sandbox, Seed, threats: false, structures: true, rules: w.Network.Rules);
        var log = CommandCodec.ReadLog(new MemoryStream(ms.ToArray()), out _, out _, out _, out _, out _, out _, out _);
        var (prepared, _) = Make();
        prepared.Network.GiveInventory(0, C.ItemIndex("core:iron_ore"), 30);
        var replay = SimWorld.Replay(log, w.Tick, initial: prepared);
        Assert.Equal(w.Checksum(), replay.Checksum());
        replay.Network.ValidateInvariants();
    }
}
