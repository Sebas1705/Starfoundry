using Starfoundry.Sim;

namespace Starfoundry.Balance;

/// <summary>
/// Station storage (ADR 0070). The station's machines and reactors work from the station's own storage and the ship's hold is aboard the
/// ship, so the bot does what a player does: it unloads ore, ice and raw materials into the station when the ship is in reach (flying
/// there when a load is worth the trip), and loads fuel, jump carbon and parts for the ship back out of it.
/// </summary>
public sealed partial class StructureBot
{
    private bool _keepHold;

    /// <summary>The first line is wired from the ore port to a depot: from then on ore is worth more in the storage than in the workbench.</summary>
    private bool _factoryWired;

    private bool StationUp => _station >= 0 && Net.StructureExists(_station);

    private int Stored(string item) => Stored(Item(item));
    private int Stored(int item) => StationUp ? Net.StockCount(_station, item) : 0;

    /// <summary>What the player owns at home: the hold and the station's storage.</summary>
    private int Total(string item) => Total(Item(item));
    private int Total(int item) => Net.HoldCount(0, item) + Stored(item);

    private bool InStationReach => StationUp && Net.CheckReach(0, ContainerRef.Stock(_station)) == Reject.None;

    private bool StationHas(Func<MachineDef, bool> match)
    {
        if (!StationUp) return false;
        for (int id = 0; id < Net.MachineIdLimit; id++)
            if (Net.IsMachineAlive(id) && Net.GetMachineInfo(id) is var m && m.Structure == _station && match(_c.Machines[m.Type])) return true;
        return false;
    }

    private bool StationHasReactor => StationUp && Net.GetStructure(_station).Modules.Values.Any(ModuleKindIds.IsReactor);

    /// <summary>Carbon the ship keeps aboard (jumps are paid from the hold).</summary>
    private int CarbonKeep => Net.HasAbility(Ability.Jump) ? JumpCarbon * 2 + 15 : 0;

    /// <summary>What is worth unloading now: raw materials the station's ports take, and fuel for its reactors.</summary>
    private List<(int Item, int Count)> Surplus()
    {
        var list = new List<(int, int)>();
        if (!StationUp || _keepHold) return list;
        int room = Net.StockCapacity(_station) * 80 / 100 - Net.StockTotal(_station);
        void Add(string id, int keep, int storedTarget)
        {
            int item = Item(id);
            int n = Math.Min(Math.Min(Net.HoldCount(0, item) - keep, storedTarget - Stored(item)), room);
            if (n <= 0) return;
            list.Add((item, n));
            room -= n;
        }
        if (StationHasReactor) Add("core:hydrogen", 16, 40);
        // Ore stays aboard for the workbench until the station has a line that ends in a depot.
        if ((_factoryWired || _factoryUp) && StationHas(d => d.Role == MachineRole.Depot))
        {
            Add("core:iron_ore", 0, 160);
            Add("core:ice", 0, 120);
        }
        if (StationHas(d => d.Role == MachineRole.Lab) || StationHas(d => d.Unloader is { } u && u.Item == Item("core:carbon")))
            Add("core:carbon", CarbonKeep, 160);
        foreach (var raw in new[] { "core:quartz", "core:nickel_ore", "core:titanium_ore" })
            if (StationHas(d => d.Unloader is { } u && u.Item == Item(raw))) Add(raw, 0, 220);
        // A station whose ingot port (ammo, repairs) is starved gets the ingots the hold carries.
        if (Stored("core:iron_ingot") < 15 && StationHas(d => d.Unloader is { } u && u.Item == Item("core:iron_ingot"))) Add("core:iron_ingot", 20, 60);
        return list;
    }

    /// <summary>Called once a second: unload what the station can use, load what the ship needs.</summary>
    private void Logistics()
    {
        if (!StationUp || Net.CurrentSystem(0) != 0) return;
        var surplus = Surplus();
        if (surplus.Count > 0)
        {
            bool worthATrip = surplus.Sum(s => s.Count) >= 40
                || surplus.Any(s => Stored(s.Item) == 0 && s.Count >= 12 || s.Item == Item("core:ice") && Stored(s.Item) < 16 && s.Count >= 8)
                || (StationHasReactor && Stored("core:hydrogen") < 6 && surplus.Any(s => s.Item == Item("core:hydrogen") || s.Item == Item("core:ice") && s.Count >= 8));
            if (InStationReach || worthATrip && _gatherDepth == 0 && !_inExpedition && ReachStation())
                Unload();
        }
        // The ship takes fuel only out of what the station's reactors can spare.
        int aboard = Net.HoldCount(0, Item("core:hydrogen"));
        int spare = Stored("core:hydrogen") - (StationHasReactor ? 8 : 0);
        if (aboard < 8 && spare > 0 && (InStationReach || aboard < 4 && ReachStation()))
            Load("core:hydrogen", Math.Min(24, aboard + spare));
    }

    private void Unload()
    {
        if (!InStationReach) return;
        foreach (var (item, count) in Surplus())
        {
            Cmd(new MoveItems(ContainerRef.Hold, item, ContainerRef.Stock(_station), InventoryRules.AnySlot, count));
            Milestone("Ore and materials unloaded into the station");
        }
    }

    /// <summary>Loads from the station's storage until the hold has <paramref name="target"/> of the item, if the ship can reach it.</summary>
    private void Load(string id, int target)
    {
        int item = Item(id);
        int want = Math.Min(target - Net.HoldCount(0, item), Stored(item));
        if (want <= 0 || Net.CurrentSystem(0) != 0 || !ReachStation()) return;
        want = Math.Min(Math.Min(target - Net.HoldCount(0, item), Stored(item)), Net.HoldCapacity(0) - Net.HoldTotal(0));
        if (want > 0) Cmd(new MoveItems(ContainerRef.Stock(_station), item, ContainerRef.Hold, InventoryRules.AnySlot, want));
    }

    /// <summary>Before leaving home: fuel and jump carbon into the hold (the station's storage stays behind).</summary>
    private void BoardSupplies(int hydrogen, int carbon, string why)
    {
        _keepHold = true;
        try
        {
            Load("core:hydrogen", hydrogen);
            Load("core:carbon", carbon);
            if (Have("core:carbon") < carbon - 10) Gather(Item("core:carbon"), carbon, why, 0, () => Have("core:carbon") >= carbon);
        }
        finally { _keepHold = false; }
    }

    /// <summary>
    /// When the station stands too far from the mining spot for its storage to be in reach, builds a cargo module on the station's side that
    /// faces the ship (more storage, and from then on unloading takes no trip), as a player would. Only the -x side is free in the module plan;
    /// when that does not help, the bot flies over with each load.
    /// </summary>
    private void SettleBesideStation()
    {
        if (!StationUp || InStationReach || _homeMine is not { } home) return;
        var s = Net.GetStructure(_station);
        double dx = s.OriginX - ModX / 2 * (long)Cell - home.X, dy = s.OriginY + ModY / 2 * (long)Cell - home.Y, dz = s.OriginZ + ModZ / 2 * (long)Cell - home.Z;
        if (Math.Sqrt(dx * dx + dy * dy + dz * dz) > (InventoryRules.ReachCells - 1) * (double)Cell) return;
        Goal("a cargo module on the station, towards the mining spot");
        PlaceModule(_station, -1, 0, 0, ModuleKind.Cargo);
        ReturnHome();
    }

    /// <summary>Flies until the station's storage is in reach of the ship (docking when a free flight does not get there).</summary>
    private bool ReachStation()
    {
        if (InStationReach) return true;
        if (!StationUp || Net.CurrentSystem(0) != 0 || !Net.CanFly(0)) return false;
        _lastBuildTrip = Now;
        var s = Net.GetStructure(_station);
        var p = Net.GetPlayerInfo(0);
        var target = s.Modules.Keys
            .Select(k => (X: s.OriginX + (k.Mx * ModX + ModX / 2) * (long)Cell, Y: s.OriginY + (k.My * ModY + ModY / 2) * (long)Cell, Z: s.OriginZ + (k.Mz * ModZ + ModZ / 2) * (long)Cell))
            .OrderBy(c => (double)(c.X - p.X) * (c.X - p.X) + (double)(c.Y - p.Y) * (c.Y - p.Y) + (double)(c.Z - p.Z) * (c.Z - p.Z))
            .First();
        FlyTo(target.X, target.Y, target.Z, 6L * Cell, done: () => InStationReach);
        return InStationReach;
    }
}
