using Starfoundry.Sim;
using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0070: a station works from its own storage; the ship's hold takes no part from a distance.</summary>
public class StationStorageTests
{
    private static readonly ContentDb C = TestContent.CoreFloor;
    private static readonly int Ore = C.ItemIndex("core:iron_ore");
    private static readonly int Ingot = C.ItemIndex("core:iron_ingot");
    private static readonly int Plate = C.ItemIndex("core:iron_plate");
    private static readonly int Hydrogen = C.ItemIndex("core:hydrogen");
    private static readonly int Carbon = C.ItemIndex("core:carbon");
    private static readonly int OrePort = C.MachineIndex("core:ore_unloader");

    /// <summary>The starter world with a station just ahead of the ship: a core and a reactor, nothing in its storage.</summary>
    private static SimWorld Make(out int station, long dx = -12, long dz = -4)
    {
        var w = SimWorld.CreateGalaxy(C, GameMode.Campaign, 20261121UL, threats: false, structures: true);
        w.Network.EnsurePlayer(0);
        var p = w.Network.GetPlayerInfo(0);
        w.Network.GiveItems(0, Plate, 60);
        w.Network.GiveItems(0, Ingot, 100);
        w.Network.GiveItems(0, Carbon, 20);
        w.Submit(0, new FoundStation((int)(p.X / Units.CellUnits + dx), (int)(p.Y / Units.CellUnits), (int)(p.Z / Units.CellUnits + dz)));
        w.Step();
        Assert.Equal(Reject.None, w.LastResults.Last().Reject);
        station = w.Network.Structures().Single(s => s.Kind == StructureKind.Station).Id;
        w.Network.AddStructureModuleUnchecked(station, 0, -1, 0, ModuleKind.Reactor);
        return w;
    }

    private static int PortWithBelt(SimWorld w, int station, int type, int z)
    {
        var net = w.Network;
        int port = net.AddMachine(0, 0, z, type, -1, 0, station);
        int belt = net.AddSegment(1, 0, z, 1, 0, 0, 4, BeltTier.Mk1, station);
        net.ConnectFromMachine(port, belt);
        return belt;
    }

    [Fact]
    public void A_port_takes_from_the_station_storage_and_never_from_the_hold()
    {
        var w = Make(out int st);
        var net = w.Network;
        net.GiveStock(st, Hydrogen, 20);
        int belt = PortWithBelt(w, st, OrePort, 2);
        net.GiveItems(0, Ore, 50);
        w.Step(600);
        Assert.Equal(50, net.HoldCount(0, Ore));
        Assert.Equal(0, net.CountOn(belt));
        net.GiveStock(st, Ore, 3);
        w.Step(600);
        Assert.Equal(0, net.StockCount(st, Ore));
        Assert.Equal(3, net.CountOn(belt));
        Assert.Equal(50, net.HoldCount(0, Ore));
        net.ValidateInvariants();
    }

    [Fact]
    public void A_depot_fills_the_storage_up_to_its_share_and_the_hold_stays_untouched()
    {
        var w = Make(out int st);
        var net = w.Network;
        int held = net.HoldCount(0, Ingot);
        Assert.True(net.StockAcceptsDelivery(st, Ingot));
        net.GiveStock(st, Ingot, net.StockItemCap(st));
        Assert.False(net.StockAcceptsDelivery(st, Ingot));
        Assert.True(net.StockAcceptsDelivery(st, Plate));
        net.GiveStock(st, Ore, net.StockCapacity(st) * PlayerRules.DepotHoldLimitPercent / 100);
        Assert.False(net.StockAcceptsDelivery(st, Plate)); // the last tenth stays free for the player
        Assert.Equal(held, net.HoldCount(0, Ingot));
    }

    [Fact]
    public void A_station_reactor_burns_storage_and_takes_hold_fuel_only_while_the_ship_is_docked()
    {
        var w = Make(out int st);
        var net = w.Network;
        net.GiveItems(0, Hydrogen, 10);
        int held = net.HoldCount(0, Hydrogen);
        net.AddMachine(0, 0, 2, C.MachineIndex("core:smelter"), -1, 0, st);
        w.Step(Units.TicksPerSecond * 5);
        Assert.False(net.PowerStatus(st).Burning);
        Assert.True(net.HoldCount(0, Hydrogen) >= held - 1); // only the ship's own reactor may have taken one
        net.GiveStock(st, Hydrogen, 3);
        w.Step(Units.TicksPerSecond);
        Assert.True(net.PowerStatus(st).Burning);
        Assert.True(net.StockCount(st, Hydrogen) < 3);
    }

    [Fact]
    public void Building_in_a_station_pays_storage_first_and_the_hold_only_when_the_ship_is_there()
    {
        var w = Make(out int st);
        var net = w.Network;
        var wall = C.Machines[C.MachineIndex("core:wall")].Cost;
        int item = wall[0].Item, price = wall[0].Count;
        Assert.True(net.HoldAtStation(0, st));
        net.GiveStock(st, item, price);
        int held = net.HoldCount(0, item);
        net.PayBuildAt(0, st, wall);
        Assert.Equal(0, net.StockCount(st, item));
        Assert.Equal(held, net.HoldCount(0, item));
        Assert.True(net.CanPayAt(0, st, wall)); // from the hold: the ship is at the station
        net.RefundAt(0, st, wall);
        Assert.Equal(price, net.StockCount(st, item));
        Assert.Equal(held, net.HoldCount(0, item));

        var far = Make(out int other);
        var n = far.Network;
        for (int i = 0; i < 400; i++) { far.Submit(0, new SetThrust(0, 0, 1000)); far.Step(5); }
        Assert.False(n.HoldAtStation(0, other));
        Assert.True(n.HoldCount(0, item) >= price);
        Assert.False(n.CanPayAt(0, other, wall));
        Assert.Equal(0, n.AvailableFor(0, other, item));
    }

    [Fact]
    public void A_new_station_can_be_built_up_from_the_hold_and_supplied_by_hand()
    {
        // No soft-lock: the storage starts empty, yet the ship that founded the station can pay for it, and move ore and fuel in by hand.
        var w = Make(out int st);
        var net = w.Network;
        Assert.Equal(0, net.StockTotal(st));
        Assert.True(net.CanPayAt(0, st, C.Machines[OrePort].Cost));
        net.GiveItems(0, Ore, 30);
        var move = new MoveItems(ContainerRef.Hold, Ore, ContainerRef.Stock(st), InventoryRules.AnySlot, 30);
        w.Submit(0, move);
        w.Step();
        Assert.Equal(Reject.None, w.LastResults.Last().Reject);
        Assert.Equal(30, net.StockCount(st, Ore));
    }

    [Fact]
    public void The_tips_say_why_a_station_stalls()
    {
        var w = Make(out int st);
        var net = w.Network;
        net.GiveItems(0, Hydrogen, 5);
        Assert.Equal("learn.stationFuel", new Tips(C).Next(net, 0)?.Key);
        net.GiveStock(st, Hydrogen, 5);
        PortWithBelt(w, st, OrePort, 2);
        net.GiveItems(0, Ore, Tips.PortTipOreCount * 2);
        var tips = new Tips(C);
        var seen = new List<string>();
        for (int i = 0; i < 12 && tips.Next(net, 0) is { } tip; i++) { seen.Add(tip.Key); w.Step(Units.TicksPerSecond * 60); }
        Assert.Contains("learn.unload", seen);
        foreach (var key in new[] { "learn.stationFuel", "learn.unload", "inv.stock.remote", "inv.tab.stockAway" }) Assert.True(Loc.Has(key), key);
    }

    [Fact]
    public void A_run_with_station_storage_replays_to_the_same_checksum()
    {
        var bot = new Starfoundry.Balance.StructureBot(C, 20261121UL, threats: true);
        bot.Run(30 * 60);
        var w = bot.World;
        Assert.True(w.Network.Structures().Any(s => s.Kind == StructureKind.Station && w.Network.StockTotal(s.Id) > 0));
        var again = SimWorld.CreateGalaxy(C, GameMode.Campaign, 20261121UL, threats: true, structures: true);
        again.Network.EnsurePlayer(0);
        var replayed = SimWorld.Replay(w.Log, w.Tick, initial: again);
        Assert.Equal(w.Checksum(), replayed.Checksum());
    }
}
