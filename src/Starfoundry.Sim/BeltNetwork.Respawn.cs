namespace Starfoundry.Sim;

/// <summary>Fixed rules of losing a ship or a station (ADR 0068). Part of the simulation, so changing them changes states.</summary>
public static class DeathRules
{
    /// <summary>Percent of every item in the hold lost with the ship (rounded down per item).</summary>
    public const int HoldPenaltyPercent = 25;

    /// <summary>Ticks a rebuilt ship takes no damage and draws no fire.</summary>
    public const int ShieldTicks = 20 * Units.TicksPerSecond;

    /// <summary>Ticks without an enemy in the system before a ship that lost the parts it cannot do without is repaired in place.</summary>
    public const int StrandedTicks = 60 * Units.TicksPerSecond;

    /// <summary>Ticks a ship takes to be rebuilt when the content has no threat rules.</summary>
    public const int FallbackRespawnTicks = 5 * Units.TicksPerSecond;

    /// <summary>A rebuilt ship leaves with at least this much reactor fuel in its hold, so it can always fly and work.</summary>
    public const int FuelFloor = 10;

    /// <summary>Percent of what a station was built of and held that floats where its core stood.</summary>
    public const int SalvagePercent = 50;

    /// <summary>Cells of free space left between a rebuilt ship and the station it appears beside.</summary>
    public const int RespawnGapCells = 8;
}

/// <summary>A module the player's ship lost to damage and had no other of, to be put back when it is rebuilt. Part of the state.</summary>
internal readonly record struct LostPart(ModuleKind Kind, int Mx, int My, int Mz);

/// <summary>A ship that was rebuilt, or repaired where it drifted, during the last tick (toasts only, not state).</summary>
/// <param name="InPlace">The crippled ship was repaired where it was; nothing was lost with it.</param>
/// <param name="AtStation">The ship appeared beside one of the player's stations (else at a system anchor).</param>
/// <param name="ItemsPaid">Items taken from the hold for the modules that were put back.</param>
/// <param name="Modules">Modules put back.</param>
public readonly record struct RespawnEvent(int Player, bool InPlace, bool AtStation, int ItemsPaid, int Modules);

public sealed partial class BeltNetwork
{
    private readonly List<RespawnEvent> _respawns = new();

    /// <summary>Ships rebuilt or repaired during the last tick.</summary>
    public IReadOnlyList<RespawnEvent> Respawns => _respawns;

    /// <summary>
    /// True when a lost ship is rebuilt and a lost station leaves salvage (ADR 0068): structure worlds that are neither hardcore
    /// (<see cref="WorldRules.Hardcore"/>) nor recorded before it (<see cref="WorldRules.LegacyDeath"/>).
    /// </summary>
    public bool RespawnActive => StructureRules && !Rules.LegacyDeath && !Rules.Hardcore && Content?.Structures is not null;

    /// <summary>How long a ship takes to be rebuilt, in ticks.</summary>
    public int RespawnDelayTicks => Content?.Threat?.RespawnTicks ?? DeathRules.FallbackRespawnTicks;

    /// <summary>Ticks left in which the player's rebuilt ship takes no damage.</summary>
    public int RespawnShield(int player) => _players.TryGetValue(player, out var p) ? p.Shield : 0;

    /// <summary>Ticks left until a ship that lost the parts it cannot do without is repaired in place, or -1 when nothing is waiting.</summary>
    public int StrandedRepairRemaining(int player) =>
        _players.TryGetValue(player, out var p) && p.Stranded > 0 ? DeathRules.StrandedTicks - p.Stranded : -1;

    /// <summary>True while the player's ship can be neither damaged nor targeted: while it is rebuilt and shortly after.</summary>
    private bool IsOutOfPlay(Player p) => RespawnActive && (p.RespawnRemaining > 0 || p.Shield > 0);

    private bool IsOutOfPlay(Structure s) =>
        s.Kind == StructureKind.Ship && _players.TryGetValue(s.Owner, out var p) && p.ShipStructure == s.Id && IsOutOfPlay(p);

    private bool IsRebuilding(Player p) => RespawnActive && p.RespawnRemaining > 0;

    /// <summary>True while the player's lost ship is being rebuilt: it cannot fly, mine, jump or dock.</summary>
    public bool IsShipRebuilding(int player) => _players.TryGetValue(player, out var p) && IsRebuilding(p);

    /// <summary>Kinds that stand in for each other: losing the only module of a group is what is remembered.</summary>
    private static int PartGroup(ModuleKind kind) =>
        kind == ModuleKind.Cockpit ? 1
        : kind == ModuleKind.Engine ? 2
        : ModuleKindIds.IsReactor(kind) ? 3
        : kind == ModuleKind.Cargo ? 4
        : ModuleKindIds.IsMiningLaser(kind) ? 5
        : ModuleKindIds.IsGun(kind) ? 6
        : kind == ModuleKind.Dock ? 7
        : 0;

    /// <summary>The groups a ship cannot work without; a drifting ship that lost one is repaired in place.</summary>
    private static bool IsEssentialGroup(int group) => group is 2 or 3 or 4 or 5;

    private bool HasGroup(Structure s, int group)
    {
        foreach (var k in s.ModuleMap.Values) if (PartGroup(k) == group) return true;
        return false;
    }

    /// <summary>Remembers a module the player's ship lost to damage when no other of its group is left.</summary>
    private void RememberLostPart(Player p, Structure ship, (int Mx, int My, int Mz) key, ModuleKind kind)
    {
        int group = PartGroup(kind);
        if (group == 0 || HasGroup(ship, group)) return;
        p.Lost.RemoveAll(l => PartGroup(l.Kind) == group);
        p.Lost.Add(new LostPart(kind, key.Mx, key.My, key.Mz));
    }

    /// <summary>The ship lost its last cockpit in a world with respawn: it goes dark, drops part of its hold and is rebuilt after a delay.</summary>
    private void WreckShip(Player p)
    {
        AbortShipCraft(p);
        for (int i = 0; i < p.Hold.Length; i++)
        {
            int gone = (int)((long)p.Hold[i] * DeathRules.HoldPenaltyPercent / 100);
            if (gone > 0) TakeFromHold(p, i, gone);
        }
        p.RespawnRemaining = RespawnDelayTicks;
        p.Hull = 0;
        p.Shield = 0;
        p.Stranded = 0;
        Halt(p);
        if (_structures.TryGetValue(p.ShipStructure, out var ship) && ship.DockedTo >= 0) ClearDock(ship);
        ShipsLost++;
        StructureVersion++;
    }

    private void TakeFromHold(Player p, int item, int count)
    {
        p.Hold[item] -= count;
        p.HoldTotal -= count;
        HoldOut += count;
    }

    private static void Halt(Player p)
    {
        p.ClearMotion();
        p.Boost = false;
        p.Cruise = false;
        ClearMining(p);
        p.JumpTarget = -1;
        p.JumpRemaining = 0;
    }

    /// <summary>The first thing of a tick: rebuilding ships count down and come back, shields run out and drifting ships are repaired.</summary>
    private void StepRespawn()
    {
        _respawns.Clear();
        if (!RespawnActive) return;
        foreach (var p in _players.Values)
        {
            if (p.ShipStructure < 0 || !_structures.TryGetValue(p.ShipStructure, out var ship)) continue;
            if (p.RespawnRemaining > 0)
            {
                Halt(p);
                if (--p.RespawnRemaining == 0) Rebuild(p, ship);
                continue;
            }
            if (p.Shield > 0) p.Shield--;
            if (p.Lost.Count == 0) { p.Stranded = 0; continue; }

            p.Lost.RemoveAll(l => HasGroup(ship, PartGroup(l.Kind))); // rebuilt by hand
            bool crippled = p.Lost.Exists(l => IsEssentialGroup(PartGroup(l.Kind)));
            int system = Galaxy?.SystemAt(p.X, p.Y, p.Z) ?? -1;
            if (!crippled || _enemies.Exists(e => e.System == system)) { p.Stranded = 0; continue; }
            if (++p.Stranded < DeathRules.StrandedTicks) continue;
            p.Stranded = 0;
            var (modules, paid) = RestoreParts(p, ship, group => IsEssentialGroup(group));
            _respawns.Add(new RespawnEvent(p.Id, true, false, paid, modules));
        }
    }

    private void Rebuild(Player p, Structure ship)
    {
        if (ship.DockedTo >= 0) ClearDock(ship);
        // The cockpit, an engine and a reactor come back even when no record says where they were; the rest only where it was lost.
        foreach (var kind in new[] { ModuleKind.Cockpit, ModuleKind.Engine, ModuleKind.Reactor })
        {
            int group = PartGroup(kind);
            if (!HasGroup(ship, group) && !p.Lost.Exists(l => PartGroup(l.Kind) == group)) p.Lost.Add(new LostPart(kind, 0, 0, 0));
        }
        var (modules, paid) = RestoreParts(p, ship, _ => true);
        ship.ModuleDamage.Clear();
        EnsureRebuiltCollar(ship);
        ship.Attitude = Attitude.Identity;
        bool atStation = MoveToRespawnSpot(p, ship);
        if (Content!.FuelItem >= 0 && p.Hold[Content.FuelItem] < DeathRules.FuelFloor) AddToHold(p, Content.FuelItem, DeathRules.FuelFloor - p.Hold[Content.FuelItem]);
        Halt(p);
        p.Hull = ShipMaxHull;
        p.Shield = DeathRules.ShieldTicks;
        p.Stranded = 0;
        StructureVersion++;
        _respawns.Add(new RespawnEvent(p.Id, false, atStation, paid, modules));
    }

    private void EnsureRebuiltCollar(Structure ship)
    {
        if (DockPieceRules) EnsureDockModule(ship.Id);
    }

    /// <summary>Puts back the remembered parts of the wanted groups, in the order they were lost, and takes what the hold has of their cost.</summary>
    private (int Modules, int Paid) RestoreParts(Player p, Structure ship, Func<int, bool> wanted)
    {
        int modules = 0, paid = 0;
        foreach (var part in p.Lost.Where(l => wanted(PartGroup(l.Kind))).OrderBy(l => PartGroup(l.Kind)).ToList())
        {
            p.Lost.Remove(part);
            if (HasGroup(ship, PartGroup(part.Kind))) continue;
            var kind = part.Kind;
            // A mark 2 part comes back as the mark 2 only when the hold can pay all of it; else the plain part is fitted.
            if (PlainKind(kind) is var plain && plain != kind && !Rules.FreeBuild && Mode == GameMode.Campaign && !CanPay(p.Id, Content!.Structures!.ModuleCost(kind))) kind = plain;
            var cell = (part.Mx, part.My, part.Mz);
            if (ship.ModuleMap.ContainsKey(cell) || !TouchesOrEmpty(ship, cell)) cell = FreeCellBeside(ship, cell);
            AddStructureModuleUnchecked(ship.Id, cell.Item1, cell.Item2, cell.Item3, kind);
            modules++;
            if (Mode != GameMode.Campaign || Rules.FreeBuild) continue;
            foreach (var cost in Content!.Structures!.ModuleCost(kind))
            {
                int take = Math.Min(cost.Count, p.Hold[cost.Item]);
                if (take <= 0) continue;
                TakeFromHold(p, cost.Item, take);
                paid += take;
            }
        }
        return (modules, paid);
    }

    private static ModuleKind PlainKind(ModuleKind kind) => kind switch
    {
        ModuleKind.ReactorMk2 => ModuleKind.Reactor,
        ModuleKind.MiningLaserMk2 => ModuleKind.MiningLaser,
        ModuleKind.GunMk2 or ModuleKind.GunHeavy => ModuleKind.Gun,
        _ => kind,
    };

    private static bool TouchesOrEmpty(Structure s, (int Mx, int My, int Mz) cell)
    {
        if (s.ModuleMap.Count == 0) return true;
        foreach (var (dx, dy, dz) in FaceSteps)
            if (s.ModuleMap.ContainsKey((cell.Mx + dx, cell.My + dy, cell.Mz + dz))) return true;
        return false;
    }

    /// <summary>The free cell next to the structure nearest to the wanted one (ties in module order, then face order).</summary>
    private static (int Mx, int My, int Mz) FreeCellBeside(Structure s, (int Mx, int My, int Mz) wanted)
    {
        if (s.ModuleMap.Count == 0) return wanted;
        var best = wanted;
        long bestD = long.MaxValue;
        foreach (var key in s.ModuleMap.Keys)
            foreach (var (dx, dy, dz) in FaceSteps)
            {
                var c = (Mx: key.Mx + dx, My: key.My + dy, Mz: key.Mz + dz);
                if (s.ModuleMap.ContainsKey(c)) continue;
                long x = c.Mx - wanted.Mx, y = c.My - wanted.My, z = c.Mz - wanted.Mz;
                long d = x * x + y * y + z * z;
                if (d < bestD) { bestD = d; best = c; }
            }
        return best;
    }

    /// <summary>
    /// Takes the rebuilt ship beside the nearest of the player's stations, those of its own system first, or to the anchor of its system
    /// when it has none. The first place around the station (or the anchor) that overlaps no structure and no deposit rock is used.
    /// True when it is a station.
    /// </summary>
    private bool MoveToRespawnSpot(Player p, Structure ship)
    {
        long cu = Units.CellUnits;
        int system = Galaxy?.SystemAt(p.X, p.Y, p.Z) ?? -1;
        Structure? station = null;
        bool stationHere = false;
        Int128 best = 0;
        foreach (var s in _structures.Values)
        {
            if (s.Kind != StructureKind.Station || s.Owner != p.Id || s.ModuleMap.Count == 0) continue;
            bool here = Galaxy is null || Galaxy.SystemAt(s.OriginX, s.OriginY, s.OriginZ) == system;
            Int128 dx = s.OriginX - p.X, dy = s.OriginY - p.Y, dz = s.OriginZ - p.Z;
            Int128 d = dx * dx + dy * dy + dz * dz;
            if (station is null || (here && !stationHere) || (here == stationHere && d < best)) { station = s; stationHere = here; best = d; }
        }

        (long X, long Y, long Z) min, max;
        if (station is not null)
        {
            min = (long.MaxValue, long.MaxValue, long.MaxValue); max = (long.MinValue, long.MinValue, long.MinValue);
            foreach (var key in station.ModuleMap.Keys)
            {
                var (lo, hi) = ModuleWorldBounds(station, key);
                min = (Math.Min(min.X, lo.X), Math.Min(min.Y, lo.Y), Math.Min(min.Z, lo.Z));
                max = (Math.Max(max.X, hi.X), Math.Max(max.Y, hi.Y), Math.Max(max.Z, hi.Z));
            }
        }
        else if (Galaxy is not null)
        {
            var a = Galaxy.Systems[system < 0 ? 0 : system];
            min = max = (a.X * cu, a.Y * cu, a.Z * cu);
        }
        else return false; // no galaxy and no station: the ship is rebuilt where it is

        // The box of the ship about its own origin.
        (long X, long Y, long Z) lowest = (long.MaxValue, long.MaxValue, long.MaxValue), highest = (long.MinValue, long.MinValue, long.MinValue);
        foreach (var key in ship.ModuleMap.Keys)
        {
            var (lo, size) = ModuleBox(key);
            lowest = (Math.Min(lowest.X, lo.X), Math.Min(lowest.Y, lo.Y), Math.Min(lowest.Z, lo.Z));
            highest = (Math.Max(highest.X, lo.X + size.X), Math.Max(highest.Y, lo.Y + size.Y), Math.Max(highest.Z, lo.Z + size.Z));
        }

        var anchorSide = station is null ? (X: min.X, Y: min.Y, Z: min.Z) : (X: station.OriginX, Y: station.OriginY, Z: station.OriginZ);
        (long X, long Y, long Z) spot = anchorSide;
        bool found = false;
        for (int ring = 0; ring < 16 && !found; ring++)
        {
            long gap = (DeathRules.RespawnGapCells + ring * 16L) * cu;
            var candidates = new (long X, long Y, long Z)[]
            {
                (max.X + gap - lowest.X, anchorSide.Y, anchorSide.Z),
                (min.X - gap - highest.X, anchorSide.Y, anchorSide.Z),
                (anchorSide.X, anchorSide.Y, max.Z + gap - lowest.Z),
                (anchorSide.X, anchorSide.Y, min.Z - gap - highest.Z),
                (anchorSide.X, max.Y + gap - lowest.Y, anchorSide.Z),
                (anchorSide.X, min.Y - gap - highest.Y, anchorSide.Z),
            };
            foreach (var c in candidates)
            {
                if (!RespawnPoseFree(ship, c.X, c.Y, c.Z)) continue;
                spot = c; found = true; break;
            }
        }
        if (!found) spot = (anchorSide.X, max.Y + 512 * cu, anchorSide.Z);
        SetShipPosition(p, ClampToWorld(spot.X + StructureFlight.CockpitOffsetX), ClampToWorld(spot.Y + StructureFlight.CockpitOffsetY), ClampToWorld(spot.Z + StructureFlight.CockpitOffsetZ));
        DiscoverAt(p);
        return station is not null;
    }

    private bool RespawnPoseFree(Structure ship, long ox, long oy, long oz)
    {
        if (DockPoseOverlaps(ship, ox, oy, oz)) return false;
        foreach (var key in ship.ModuleMap.Keys)
        {
            var (lo, size) = ModuleBox(key);
            if (BoxTouchesDepositRock(ox + lo.X, oy + lo.Y, oz + lo.Z, ox + lo.X + size.X, oy + lo.Y + size.Y, oz + lo.Z + size.Z)) return false;
        }
        return true;
    }

    // ---- salvage ----------------------------------------------------------------------------------

    /// <summary>Half of what a station was built of (where building costs anything) and of everything it held, floating where its core stood.</summary>
    private void LeaveSalvage(Structure station, (int Mx, int My, int Mz) core)
    {
        if (Rules.LegacyFeel || Rules.LegacyInventory || Content?.Structures is not { } kinds) return;
        var total = new long[Content.Items.Count];
        void Add(ItemStack[] stacks, long times = 1) { foreach (var s in stacks) total[s.Item] += s.Count * times; }
        void AddCounts(int[] counts) { for (int i = 0; i < counts.Length && i < total.Length; i++) total[i] += counts[i]; }

        bool paid = Mode == GameMode.Campaign && !Rules.FreeBuild;
        if (paid) foreach (var kind in station.ModuleMap.Values) Add(kinds.ModuleCost(kind));
        if (station.Stock is { } stock) AddCounts(stock);
        foreach (var fuel in station.ReactorFuel.Values) total[fuel.Item] += fuel.Count;
        foreach (var m in _machines)
        {
            if (m is null || m.Structure != station.Id) continue;
            if (paid) Add(Content.Machines[m.Type].Cost);
            AddCounts(m.In);
            AddCounts(m.Out);
            if (m.Crafting && m.Recipe >= 0) Add(Content.Recipes[m.Recipe].Inputs);
        }
        foreach (var seg in _segs)
        {
            if (seg is null || seg.Structure != station.Id) continue;
            if (paid && Content.Belts[(int)seg.Tier] is { } belt) Add(belt.CostPerCell, seg.Length / Units.CellUnits);
            if (paid && seg.Bridge) Add(Content.BridgeCost, 1);
            if (paid && seg.Route == RouteMode.Filter) Add(Content.FilterCost, 1);
            for (int k = 0; k < seg.Count; k++) { int item = seg.Type[seg.Index(k)]; if (item < total.Length) total[item]++; }
        }

        var (x, y, z) = ModuleWorldCentre(station.Id, core.Mx, core.My, core.Mz);
        int placed = 0;
        for (int item = 0; item < total.Length; item++)
        {
            int count = (int)Math.Min(int.MaxValue / 4, total[item] * DeathRules.SalvagePercent / 100);
            if (count <= 0) continue;
            // The stacks lie in a small grid about the spot, so each can be seen and taken.
            long dx = (placed % 4 - 2) * 2L * Units.CellUnits, dz = (placed / 4 - 1) * 2L * Units.CellUnits;
            AddSalvageStack(item, count, x + dx, y, z + dz);
            placed++;
        }
    }

    private void AddSalvageStack(int item, int count, long x, long y, long z)
    {
        if (_pickups.Count >= FeelRules.MaxPickups)
        {
            // Salvage matters more than loose ore, and loose ore more than nothing: an ore pickup makes room, else the stack joins one of
            // its item, else the oldest stack that is no salvage goes.
            int victim = _pickups.FindIndex(k => !k.Dropped);
            if (victim < 0)
            {
                var same = _pickups.Find(k => k.Salvage && k.Item == item);
                if (same is not null) { same.Count = (int)Math.Min(int.MaxValue / 2, (long)same.Count + count); same.Life = FeelRules.DropLifeTicks; return; }
                victim = _pickups.FindIndex(k => !k.Salvage);
                if (victim < 0) victim = 0;
            }
            _pickups.RemoveAt(victim);
        }
        _pickups.Add(new OrePickup { Id = _nextPickupId++, Item = item, Count = count, Source = -1, Dropped = true, Salvage = true, Life = FeelRules.DropLifeTicks, X = x, Y = y, Z = z });
    }

    // ---- state ------------------------------------------------------------------------------------

    private static void MixRespawn(Player p, Action<long> mix)
    {
        if (p.Shield != 0) { mix(-3920); mix(p.Shield); } // mixed only when set: worlds that lost nothing hash as before
        if (p.Stranded != 0) { mix(-3921); mix(p.Stranded); }
        if (p.Lost.Count > 0)
        {
            mix(-3922); mix(p.Lost.Count);
            foreach (var l in p.Lost) { mix((int)l.Kind); mix(l.Mx); mix(l.My); mix(l.Mz); }
        }
    }

    private void ValidateRespawn()
    {
        static void Fail(string msg) => throw new InvalidOperationException(msg);
        foreach (var p in _players.Values)
        {
            if (!RespawnActive)
            {
                if (p.Shield != 0 || p.Stranded != 0 || p.Lost.Count != 0) Fail($"player {p.Id} has respawn state in a world without respawn");
                continue;
            }
            if (p.ShipLost) Fail($"player {p.Id} lost a ship for good in a world with respawn");
            if (p.RespawnRemaining < 0 || p.RespawnRemaining > RespawnDelayTicks) Fail($"player {p.Id} respawn time out of range");
            if (p.Shield < 0 || p.Shield > DeathRules.ShieldTicks) Fail($"player {p.Id} shield out of range");
            if (p.Stranded < 0 || p.Stranded >= DeathRules.StrandedTicks) Fail($"player {p.Id} stranded time out of range");
            if (p.Lost.Select(l => PartGroup(l.Kind)).Distinct().Count() != p.Lost.Count || p.Lost.Any(l => PartGroup(l.Kind) == 0)) Fail($"player {p.Id} has bad lost parts");
        }
    }
}
