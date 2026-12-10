namespace Starfoundry.Sim;

/// <summary>
/// Where items come from and go to (ADR 0070). A machine, a drone bay or a reactor of a station works on the storage of that station;
/// the ship's hold is aboard the ship and is used only by the ship itself, or by a station the ship is at. Nothing moves between the
/// two at a distance.
/// </summary>
public sealed partial class BeltNetwork
{
    /// <summary>True for a station of a structure world: it keeps its own storage.</summary>
    public bool HasStorage(int structure) =>
        StructureRules && structure > 0 && _structures.TryGetValue(structure, out var s) && s.Kind == StructureKind.Station;

    /// <summary>True when the player's ship is at the station: docked at it, or within build range of it. Only then can the hold take part in work on it.</summary>
    public bool HoldAtStation(int player, int station)
    {
        if (!_players.TryGetValue(player, out var p) || p.ShipLost || p.RespawnRemaining > 0 || !_structures.TryGetValue(station, out var st)) return false;
        if (p.ShipStructure >= 0 && _structures.TryGetValue(p.ShipStructure, out var ship) && ship.DockedTo == station) return true;
        foreach (var key in st.ModuleMap.Keys)
        {
            var (wx, wy, wz) = WorldCentre(station, key.Mx * StationGrid.ModuleX + StationGrid.ModuleX / 2, key.My * StationGrid.ModuleY + StationGrid.ModuleY / 2, key.Mz * StationGrid.ModuleZ + StationGrid.ModuleZ / 2);
            if (WorldPointInRange(player, wx, wy, wz, PlayerRules.BuildRangeCells)) return true;
        }
        return false;
    }

    /// <summary>True when the player's ship is docked at the station: only then can the station's reactors take fuel from the hold or the person aboard.</summary>
    private bool ShipDockedAt(int player, int station) =>
        _players.TryGetValue(player, out var p) && p.ShipStructure >= 0 && _structures.TryGetValue(p.ShipStructure, out var ship) && ship.DockedTo == station;

    // ---- paying for work on a structure ---------------------------------------------------------------------

    /// <summary>What the player can spend on a structure: for a station its storage plus the hold when the ship is there; otherwise the hold.</summary>
    public int AvailableFor(int player, int structure, int item) =>
        HasStorage(structure) ? StockCount(structure, item) + (HoldAtStation(player, structure) ? HoldCount(player, item) : 0) : HoldCount(player, item);

    /// <summary>True if <see cref="AvailableFor"/> covers every stack of the cost, <paramref name="times"/> times over.</summary>
    public bool CanPayAt(int player, int structure, ItemStack[] cost, int times = 1)
    {
        foreach (var s in cost)
            if (AvailableFor(player, structure, s.Item) < (long)s.Count * times) return false;
        return true;
    }

    /// <summary>Like <see cref="CanPayAt"/> for building: always true when the world has free building.</summary>
    public bool CanPayBuildAt(int player, int structure, ItemStack[] cost, int times = 1) => Rules.FreeBuild || CanPayAt(player, structure, cost, times);

    /// <summary>Takes a building cost: from the station's storage first, then from the hold. Nothing when the world has free building.</summary>
    internal void PayBuildAt(int player, int structure, ItemStack[] cost, int times = 1)
    {
        if (Rules.FreeBuild) return;
        if (!CanPayAt(player, structure, cost, times)) throw new InvalidOperationException("The items are not at hand.");
        foreach (var s in cost)
        {
            int need = s.Count * times;
            if (HasStorage(structure))
            {
                int fromStock = Math.Min(need, StockCount(structure, s.Item));
                if (fromStock > 0) _structures[structure].Stock![s.Item] -= fromStock;
                need -= fromStock;
            }
            if (need > 0) Pay(player, new[] { new ItemStack(s.Item, need) });
        }
    }

    /// <summary>Gives back what removing something refunds: into the storage of the station it stood in (even above capacity), else into the hold.</summary>
    internal void RefundAt(int player, int structure, ItemStack[] cost, int times = 1)
    {
        if (cost.Length == 0 || Rules.FreeBuild) return;
        if (!HasStorage(structure)) { Refund(player, cost, times); return; }
        var s = _structures[structure];
        s.Stock ??= new int[Content!.Items.Count];
        foreach (var stack in cost) s.Stock[stack.Item] += stack.Count * times;
    }

    // ---- automatic deliveries -------------------------------------------------------------------------------

    /// <summary>The most of one item the automatic deliveries (depots, drones) fill a station's storage with: two fifths of it.</summary>
    public int StockItemCap(int station) => StockCapacity(station) * 2 / 5;

    /// <summary>True when a depot or a drone may put one more of the item into the station's storage: a few lots stay free, and one item never takes more than its share.</summary>
    public bool StockAcceptsDelivery(int station, int item)
    {
        long capacity = StockCapacity(station), used = StockTotal(station);
        return used + 1 <= capacity && used * 100 < capacity * PlayerRules.DepotHoldLimitPercent && StockCount(station, item) < StockItemCap(station);
    }

    private void DeliverToStock(int station, int item)
    {
        var s = _structures[station];
        s.Stock ??= new int[Content!.Items.Count];
        s.Stock[item]++;
    }
}
