namespace Starfoundry.Sim;

/// <summary>
/// Real physics (ADR 0062): the hold is limited by mass, a ship accelerates with force over mass and a collision deals kinetic energy. Every rule
/// is off for content without a <c>physics</c> block and for worlds with the matching legacy flag, so those play and hash as before.
/// </summary>
public sealed partial class BeltNetwork
{
    /// <summary>True when the hold is limited by the mass of what it carries (kilograms) instead of the number of items. The classic belt-factory mode (no structures) keeps its item-count bag.</summary>
    public bool MassHold => !Rules.LegacyMassHold && StructureRules && Content?.Physics is not null;

    /// <summary>True when a ship's acceleration is its engine thrust over its loaded mass.</summary>
    public bool MassFlight => !Rules.LegacyMassFlight && Content?.Physics is not null;

    /// <summary>True when the damage of a collision follows the kinetic energy of the loaded ship.</summary>
    public bool KineticDamage => !Rules.LegacyKineticDamage && Content?.Physics is not null;

    /// <summary>Hold units one item takes: one in a count-limited hold, its mass in grams in a mass-limited one.</summary>
    private long ItemUnits(int item) => MassHold ? Content!.Physics!.ItemGrams(item) : 1;

    /// <summary>Hold capacity in hold units: items, or grams (the item capacity times the reference lot).</summary>
    private long HoldCapacityUnits(Player p) => MassHold ? HoldCapacityOf(p) * Content!.Physics!.ReferenceLotGrams : HoldCapacityOf(p);

    /// <summary>What the hold carries in hold units, without the craft in progress.</summary>
    private long HoldLoadUnits(Player p)
    {
        if (!MassHold) return p.HoldTotal;
        var ph = Content!.Physics!;
        long g = 0;
        for (int i = 0; i < p.Hold.Length; i++) if (p.Hold[i] > 0) g += p.Hold[i] * ph.ItemGrams(i);
        return g;
    }

    /// <summary>The outputs of the workbench craft in progress, in hold units.</summary>
    private long HoldReservedUnits(Player p)
    {
        if (!MassHold) return p.ShipReserved;
        if (p.ShipReserved == 0 || p.ShipRecipe < 0) return 0;
        long g = 0;
        foreach (var o in Content!.Recipes[p.ShipRecipe].Outputs) g += o.Count * Content.Physics!.ItemGrams(o.Item);
        return g;
    }

    /// <summary>Free hold units: capacity minus the load and the reserved outputs (may be negative after a redesign).</summary>
    private long HoldFreeUnits(Player p) => HoldCapacityUnits(p) - HoldLoadUnits(p) - HoldReservedUnits(p);

    /// <summary>How many of an item the hold still takes.</summary>
    private int HoldRoomFor(Player p, int item)
    {
        long free = HoldFreeUnits(p);
        if (free <= 0) return 0;
        return (int)Math.Min(int.MaxValue, free / ItemUnits(item));
    }

    /// <summary>True when the hold takes at least one more of the item.</summary>
    private bool HoldHasRoomFor(Player p, int item) => HoldFreeUnits(p) >= ItemUnits(item);

    /// <summary>True when the hold is at or above the mining limit percent of its capacity (the load counts, not the reserved outputs).</summary>
    private bool HoldAtMiningLimit(Player p) => HoldLoadUnits(p) * 100 >= HoldCapacityUnits(p) * PlayerRules.MiningHoldLimitPercent;

    /// <summary>The mass the player's hold carries, in grams (what the items weigh; the reference lot per item when the content has no physics block).</summary>
    public long HoldMassGrams(int player)
    {
        if (!_players.TryGetValue(player, out var p)) return 0;
        var ph = Content?.Physics;
        long g = 0;
        for (int i = 0; i < p.Hold.Length; i++) if (p.Hold[i] > 0) g += p.Hold[i] * (ph?.ItemGrams(i) ?? 25_000);
        return g;
    }

    /// <summary>The hold capacity in grams: its item capacity times the reference lot (25 kg).</summary>
    public long HoldCapacityGrams(int player) =>
        _players.TryGetValue(player, out var p) ? HoldCapacityOf(p) * (Content?.Physics?.ReferenceLotGrams ?? 25_000) : 0;

    /// <summary>True when the player's hold is at the mining limit (mass or count, as the world limits it).</summary>
    public bool HoldAtMiningLimit(int player) => _players.TryGetValue(player, out var p) && HoldAtMiningLimit(p);

    /// <summary>Hold fullness in percent of its capacity (mass or count, as the world limits it), 0 to 100 and above after a redesign.</summary>
    public int HoldFillPercent(int player)
    {
        if (!_players.TryGetValue(player, out var p)) return 0;
        long cap = Math.Max(1, HoldCapacityUnits(p));
        if (!MassHold) return (int)Math.Min(1000, p.HoldTotal * 100L / cap); // the count rule never counted the outputs a craft will add
        return (int)Math.Min(1000, (HoldLoadUnits(p) + HoldReservedUnits(p)) * 100 / cap);
    }

    /// <summary>The most of an item the player's hold can carry when it is empty (by mass or by count, as the world limits it).</summary>
    public int HoldMaxOf(int player, int item) =>
        _players.TryGetValue(player, out var p) ? (int)Math.Min(int.MaxValue, HoldCapacityUnits(p) / ItemUnits(item)) : 0;

    /// <summary>True when the hold would still fit its load after a recipe swaps its inputs for its outputs (the check of the bench panel).</summary>
    public bool HoldFitsCraft(int player, int recipe)
    {
        if (!_players.TryGetValue(player, out var p)) return true;
        var r = Content!.Recipes[recipe];
        long delta = CraftUnits(r.Outputs) - CraftUnits(r.Inputs);
        return HoldLoadUnits(p) + delta <= HoldCapacityUnits(p);
    }

    /// <summary>The mass of a recipe side (inputs or outputs) in hold units.</summary>
    private long CraftUnits(ItemStack[] stacks)
    {
        long u = 0;
        foreach (var s in stacks) u += s.Count * ItemUnits(s.Item);
        return u;
    }

    /// <summary>True when the hold of a redesigned ship (its module kinds) can still carry what the old one carries.</summary>
    internal bool HoldFitsDesign(int player, IEnumerable<ModuleKind> kinds)
    {
        if (!_players.TryGetValue(player, out var p)) return true;
        long capacity = HoldCapacityOfKinds(kinds) * (MassHold ? Content!.Physics!.ReferenceLotGrams : 1);
        return capacity >= HoldLoadUnits(p) + HoldReservedUnits(p);
    }

    // ---- ship mass ----------------------------------------------------------------------------------

    /// <summary>The empty mass of a structure in grams: its modules (0 without a physics block).</summary>
    public long StructureMassGrams(int structure)
    {
        var ph = Content?.Physics;
        if (ph is null || !_structures.TryGetValue(structure, out var s)) return 0;
        long g = 0;
        foreach (var k in s.ModuleMap.Values) g += ph.ModuleGrams(k);
        return g;
    }

    /// <summary>The loaded mass of a ship in grams: its modules plus what its pilot's hold carries (at least one gram).</summary>
    internal long LoadedMassGrams(Structure s, Player? pilot)
    {
        var ph = Content!.Physics!;
        long g = 0;
        foreach (var k in s.ModuleMap.Values) g += ph.ModuleGrams(k);
        if (pilot is not null && pilot.ShipStructure == s.Id)
            for (int i = 0; i < pilot.Hold.Length; i++) if (pilot.Hold[i] > 0) g += pilot.Hold[i] * ph.ItemGrams(i);
        return Math.Max(1, g);
    }

    /// <summary>The loaded mass of the player's ship in grams, or 0 without a ship or physics.</summary>
    public long ShipMassGrams(int player)
    {
        if (Content?.Physics is null || !_players.TryGetValue(player, out var p) || p.ShipStructure < 0 || !_structures.TryGetValue(p.ShipStructure, out var s)) return 0;
        return LoadedMassGrams(s, p);
    }

    /// <summary>How hard the player's ship hits compared with the 172.5 t reference ship at the same speed, in percent (100 without kinetic damage or without a ship).</summary>
    public int ImpactFactorPercent(int player)
    {
        if (!KineticDamage || !_players.TryGetValue(player, out var p) || p.ShipStructure < 0 || !_structures.TryGetValue(p.ShipStructure, out var s)) return 100;
        return (int)Math.Min(100_000, LoadedMassGrams(s, p) * 100 / Content!.Physics!.ReferenceShipGrams);
    }

    /// <summary>The engine thrust of the player's ship in newtons at the power it has now (engines, research, power satisfaction, boost and clouds), or 0.</summary>
    public long ShipThrustNewtons(int player)
    {
        if (Content?.Physics is not { } ph || !_players.TryGetValue(player, out var p) || p.ShipStructure < 0 || !_structures.TryGetValue(p.ShipStructure, out var s) || s.DockedTo >= 0) return 0;
        return ThrustNewtons(s, FlightPercent(s, p.ShipStructure), ph);
    }

    private long ThrustNewtons(Structure s, int percent, PhysicsContent ph) =>
        ph.ThrustNewtonsPer100Percent * percent * s.Satisfaction * (100 + _bonus[(int)BonusKind.EngineAccel]) / (100L * StructureFlight.PercentScale * PowerRules.FullSatisfaction);

    /// <summary>
    /// The acceleration limit in thousandths of a unit per tick per tick when thrust moves the loaded mass: a = F / m, with 1 m/s2 = 800/3 of those.
    /// The reference ship (172.5 t) with one engine gets the old 1,333.
    /// </summary>
    private long MassAccelRate(Structure s, Player? pilot, int percent)
    {
        var ph = Content!.Physics!;
        long force = ThrustNewtons(s, percent, ph);
        long mass = LoadedMassGrams(s, pilot);
        return (long)((Int128)force * 800 * 1000 / ((Int128)3 * mass));
    }
}
