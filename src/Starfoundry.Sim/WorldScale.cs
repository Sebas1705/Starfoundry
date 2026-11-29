using System.Text.Json;

namespace Starfoundry.Sim;

/// <summary>
/// The cruise drive of the world scale (ADR 0053, stage 2 slice), the <c>cruise</c> object of <c>world.scale</c>. Speeds are in units per tick (240 units per metre, 30 ticks per second:
/// 8 units per tick is 1 m/s, so 24,000 is 3 km/s); the approach governor works on the same numbers, so it is exact integer maths.
/// </summary>
/// <param name="SpeedUnitsPerTick">Top cruise speed.</param>
/// <param name="SpinUpTicks">Ticks from rest to the top cruise speed.</param>
/// <param name="BrakeTicks">Ticks from the top cruise speed to rest.</param>
/// <param name="DropUnitsPerTick">Below this allowed speed the drive drops out to normal flight (the governor never lets cruise get this slow while it is engaged).</param>
/// <param name="ZoneSectors">A rock cluster is a zone out to its reach plus this many field sectors: cruise slows to boost speed at the edge.</param>
public sealed record CruiseRules(int SpeedUnitsPerTick, int SpinUpTicks, int BrakeTicks, int DropUnitsPerTick, int ZoneSectors)
{
    /// <summary>Acceleration of the spin-up, in thousandths of a unit per tick per tick.</summary>
    public long AccelMilli => (long)SpeedUnitsPerTick * 1000 / SpinUpTicks;

    /// <summary>Braking of the drive, in thousandths of a unit per tick per tick.</summary>
    public long BrakeMilli => (long)SpeedUnitsPerTick * 1000 / BrakeTicks;

    /// <summary>The deceleration the approach curve assumes: 70 percent of the drive's braking, so the ship can always follow it.</summary>
    public long CurveMilli => BrakeMilli * 70 / 100;

    internal void MixInto(Action<long> mix) { mix(-3503); mix(SpeedUnitsPerTick); mix(SpinUpTicks); mix(BrakeTicks); mix(DropUnitsPerTick); mix(ZoneSectors); }
}

/// <summary>
/// The world scale of ADR 0053, stage 2 slice: the optional <c>scale</c> object of the <c>world</c> section. A world that has it (and is not <see cref="WorldRules.LegacyWorldScale"/>) puts the
/// systems and the rock clusters kilometres apart with a void between them, moves the ore farther out, bounds the rock field to a radius around the system anchors, widens the navigation display
/// and gets the cruise drive. Every length is in cells (1 cell is 1 m). Content without it is hashed and played exactly as before.
/// </summary>
/// <param name="SpacingCells">System spacing of the wide galaxy (replaces <c>spacing_cells</c> of the world).</param>
/// <param name="SuperCells">Side of a cluster super-sector (replaces <c>super_cells</c> of the clusters), so one cluster in about a hundred kilometres.</param>
/// <param name="BackgroundPermille">Loose rocks per sector outside the clusters, in thousandths (replaces <c>background_permille</c>): 0 leaves the void empty and safe for cruise.</param>
/// <param name="OreDistancePercent">Multiplies every <c>min_distance_cells</c> of the field items (5000 is fifty times).</param>
/// <param name="FieldRadiusCells">Rocks exist only within this distance of a system anchor.</param>
/// <param name="NavRangePercent">Multiplies the navigation range of the ship, antennas included (37500 turns 400 m into 150 km).</param>
/// <param name="Cruise">The cruise drive.</param>
public sealed record WorldScaleRules(int SpacingCells, int SuperCells, int BackgroundPermille, int OreDistancePercent, int FieldRadiusCells, int NavRangePercent, CruiseRules Cruise)
{
    /// <summary>The rock scale of ADR 0054 (the optional <c>rocks</c> object), or null: rocks, sectors and clusters at their size of the first slice and a scan of 300 m. Applies to worlds that are not <see cref="WorldRules.LegacyRockScale"/>.</summary>
    public RockScaleRules? Rocks { get; init; }

    internal static WorldScaleRules Load(JsonElement s, int systemRadiusCells, FieldRules? field)
    {
        ContentDb.RequireObjectInternal(s, "scale", "spacing_cells", "super_cells", "background_permille", "ore_distance_percent", "field_radius_cells", "nav_range_percent", "cruise", "rocks");
        int spacing = ContentDb.IntInternal(s, "spacing_cells", "scale", 2 * systemRadiusCells, 400_000);
        int super = ContentDb.IntInternal(s, "super_cells", "scale", 400, 400_000);
        if (field?.Clusters is not null && super < field.SectorCells * 2) throw new InvalidDataException("'super_cells' in scale must be at least two field sectors.");
        int fieldRadius = ContentDb.IntInternal(s, "field_radius_cells", "scale", 1000, 4_000_000);
        if (field is not null && fieldRadius > field.WorldLimitCells) throw new InvalidDataException("'field_radius_cells' in scale must be within the world limit.");
        var c = s.GetProperty("cruise");
        ContentDb.RequireObjectInternal(c, "cruise", "speed_units_per_tick", "spin_up_ticks", "brake_ticks", "drop_units_per_tick", "zone_sectors");
        int speed = ContentDb.IntInternal(c, "speed_units_per_tick", "cruise", 100, 100_000), spin = ContentDb.IntInternal(c, "spin_up_ticks", "cruise", 1, 6000), brake = ContentDb.IntInternal(c, "brake_ticks", "cruise", 1, 6000);
        int drop = ContentDb.IntInternal(c, "drop_units_per_tick", "cruise", 1, speed), zone = ContentDb.IntInternal(c, "zone_sectors", "cruise", 0, 20);
        return new WorldScaleRules(spacing, super, ContentDb.IntInternal(s, "background_permille", "scale", 0, 5000), ContentDb.IntInternal(s, "ore_distance_percent", "scale", 100, 100_000),
            fieldRadius, ContentDb.IntInternal(s, "nav_range_percent", "scale", 100, 1_000_000), new CruiseRules(speed, spin, brake, drop, zone))
        {
            Rocks = s.TryGetProperty("rocks", out var rocks) && field?.Clusters is not null ? RockScaleRules.Load(rocks, field, fieldRadius, super) : null,
        };
    }

    /// <summary>The field of this world at the new scale: ore farther out, the clusters in a bigger super-sector with no loose rocks, and a radius around the anchors beyond which there is none.</summary>
    internal FieldRules Apply(FieldRules f)
    {
        var items = f.Items.Select(i => i with { MinDistanceCells = (int)Math.Min(1_000_000_000L, (long)i.MinDistanceCells * OreDistancePercent / 100) }).ToArray();
        return f with
        {
            Items = items, AnchorRadiusCells = FieldRadiusCells,
            Clusters = f.Clusters is { } c ? c with { SuperCells = SuperCells, BackgroundPermille = BackgroundPermille } : null,
        };
    }

    internal void MixInto(Action<long> mix)
    {
        mix(-3501);
        mix(SpacingCells); mix(SuperCells); mix(BackgroundPermille); mix(OreDistancePercent); mix(FieldRadiusCells); mix(NavRangePercent);
        Cruise.MixInto(mix);
        Rocks?.MixInto(mix); // only when the content has the rock scale (ADR 0054): the content of the first slice keeps its hash
    }
}

/// <summary>
/// The rock scale of ADR 0054 (rock size and field geometry of the world scale), the optional <c>rocks</c> object of <c>world.scale</c>: rocks from tens of metres to 1.6 km, sectors of 10 km,
/// clusters 6 to 14 km across loaded out to 40 km, and a scanner that reaches across the loaded field. The ore a rock holds does not change: only its size and the field around it. Every length
/// is in cells (1 cell is 1 m). Rock counts per sector do not change, so a sector costs what it did; the density per cubic kilometre falls with the cube of the scale, which is the point.
/// </summary>
/// <param name="SectorCells">Side of a field sector (replaces <c>sector_cells</c> of the field).</param>
/// <param name="LoadCells">Sectors within this distance of a ship are materialized (replaces <c>load_cells</c>).</param>
/// <param name="KeepCells">Sectors beyond this are forgotten (replaces <c>keep_cells</c>).</param>
/// <param name="ExclusionCells">No rock within this distance of a system anchor (replaces <c>exclusion_cells</c>).</param>
/// <param name="MarginCells">Replaces <c>margin_cells</c> of the field and of the clusters: regular rocks keep this far from the faces of their sector.</param>
/// <param name="ClusterRadiusBaseCells">Replaces <c>radius_base_cells</c> of the clusters.</param>
/// <param name="ClusterRadiusPerRichnessCells">Replaces <c>radius_per_richness_cells</c> of the clusters.</param>
/// <param name="GiantMarginCells">Replaces <c>giant_margin_cells</c> of the clusters.</param>
/// <param name="ClassRadiusPercent">Extra percent of the radius of small, medium and large rocks and of giants, on top of the size law (1500 is fifteen times).</param>
/// <param name="ScanRangePercent">Multiplies the range of the scanner, antennas included (13334 turns 300 m into 40 km).</param>
/// <param name="ZoneCells">A rock cluster is a zone for the cruise governor out to its reach plus this many cells (replaces the <c>zone_sectors</c> of the cruise drive).</param>
/// <param name="FarGlowCells">The client draws a glow for clusters out to this distance.</param>
public sealed record RockScaleRules(int SectorCells, int LoadCells, int KeepCells, int ExclusionCells, int MarginCells, int ClusterRadiusBaseCells, int ClusterRadiusPerRichnessCells,
    int GiantMarginCells, int[] ClassRadiusPercent, int ScanRangePercent, int ZoneCells, int FarGlowCells)
{
    internal static RockScaleRules Load(JsonElement r, FieldRules? field, int fieldRadiusCells, int superCells)
    {
        ContentDb.RequireObjectInternal(r, "rocks", "sector_cells", "load_cells", "keep_cells", "exclusion_cells", "margin_cells", "cluster_radius_base_cells", "cluster_radius_per_richness_cells",
            "giant_margin_cells", "class_radius_percent", "scan_range_percent", "zone_cells", "far_glow_cells");
        if (field?.Clusters is null) throw new InvalidDataException("'rocks' in scale needs a field with clusters.");
        int sector = ContentDb.IntInternal(r, "sector_cells", "rocks", 1000, 100_000), load = ContentDb.IntInternal(r, "load_cells", "rocks", 1000, 400_000), keep = ContentDb.IntInternal(r, "keep_cells", "rocks", 1000, 600_000);
        var pct = new List<int>();
        foreach (var e in ContentDb.ArrayInternal(r, "class_radius_percent"))
        {
            if (e.ValueKind != JsonValueKind.Number || !e.TryGetInt32(out int v) || v < 100 || v > 100_000) throw new InvalidDataException("'class_radius_percent' in rocks needs integers from 100 to 100000.");
            pct.Add(v);
        }
        if (pct.Count != 4) throw new InvalidDataException("'class_radius_percent' in rocks needs 4 values (small, medium, large, giant).");
        var rules = new RockScaleRules(sector, load, keep, ContentDb.IntInternal(r, "exclusion_cells", "rocks", 0, 400_000), ContentDb.IntInternal(r, "margin_cells", "rocks", 0, sector / 4),
            ContentDb.IntInternal(r, "cluster_radius_base_cells", "rocks", 10, 100_000), ContentDb.IntInternal(r, "cluster_radius_per_richness_cells", "rocks", 0, 50_000),
            ContentDb.IntInternal(r, "giant_margin_cells", "rocks", 0, sector / 3), pct.ToArray(), ContentDb.IntInternal(r, "scan_range_percent", "rocks", 100, 1_000_000),
            ContentDb.IntInternal(r, "zone_cells", "rocks", 0, 50_000), ContentDb.IntInternal(r, "far_glow_cells", "rocks", 1000, 1_000_000));
        rules.Validate(rules.Apply(field), fieldRadiusCells, superCells);
        return rules;
    }

    private void Validate(FieldRules scaled, int fieldRadiusCells, int superCells)
    {
        var c = scaled.Clusters!;
        if (KeepCells <= LoadCells + SectorCells / 4) throw new InvalidDataException("'keep_cells' in rocks must exceed 'load_cells' by more than a quarter of a sector.");
        if (superCells < SectorCells * 2) throw new InvalidDataException("'super_cells' in scale must be at least two rock sectors.");
        if (c.MaxReachCells > superCells) throw new InvalidDataException("clusters of 'rocks' reach farther than a super-sector, 'super_cells' in scale.");
        int largestRegular = Math.Max(c.LargeMass.Max, Math.Max(c.MediumMass.Max, c.SmallMass.Max));
        int need = ClusterRules.ReachCellsOf(c.RadiusOf(largestRegular));
        if (MarginCells < need) throw new InvalidDataException($"'margin_cells' in rocks must be at least {need} (the biggest regular rock).");
        int giant = ClusterRules.ReachCellsOf(c.RadiusOf(c.GiantMass.Max));
        if (c.GiantCandidates > 0 && GiantMarginCells < giant) throw new InvalidDataException($"'giant_margin_cells' in rocks must be at least {giant} (the biggest giant).");
        if (SectorCells - 2 * GiantMarginCells < 1 || SectorCells - 2 * MarginCells < 1) throw new InvalidDataException("the margins of 'rocks' leave no room in a sector.");
        if (ExclusionCells >= fieldRadiusCells) throw new InvalidDataException("'exclusion_cells' in rocks must be under 'field_radius_cells' of scale.");
        if (LoadCells * 2L >= fieldRadiusCells) throw new InvalidDataException("'load_cells' in rocks is too wide for 'field_radius_cells' of scale.");
        if (FarGlowCells < LoadCells) throw new InvalidDataException("'far_glow_cells' in rocks must reach beyond the load radius.");
    }

    /// <summary>The field of the rock scale: sector, load, keep and exclusion distances, the cluster size and margins, and the radius by class. Rock and ore counts are untouched.</summary>
    internal FieldRules Apply(FieldRules f) => f with
    {
        SectorCells = SectorCells, LoadCells = LoadCells, KeepCells = KeepCells, ExclusionCells = ExclusionCells, MarginCells = MarginCells,
        Clusters = f.Clusters is { } c ? c with
        {
            RadiusBaseCells = ClusterRadiusBaseCells, RadiusPerRichnessCells = ClusterRadiusPerRichnessCells, Margin = MarginCells, GiantMargin = GiantMarginCells, ClassRadiusPercent = ClassRadiusPercent,
        } : null,
    };

    internal void MixInto(Action<long> mix)
    {
        mix(-3511);
        mix(SectorCells); mix(LoadCells); mix(KeepCells); mix(ExclusionCells); mix(MarginCells); mix(ClusterRadiusBaseCells); mix(ClusterRadiusPerRichnessCells); mix(GiantMarginCells);
        foreach (int p in ClassRadiusPercent) mix(p);
        mix(ScanRangePercent); mix(ZoneCells); mix(FarGlowCells);
    }
}
