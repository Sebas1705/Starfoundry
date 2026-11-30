using System.Text.Json;

namespace Starfoundry.Sim;

/// <summary>One control point of the ore cloud curve (ADR 0063): at a noise value <paramref name="N"/> (0 to 1023) the loose rocks come at <paramref name="Rate"/> per sector, with these shares of medium and large rocks.</summary>
/// <param name="N">Noise value of the point; the curve is linear between points.</param>
/// <param name="Rate">Loose rocks per sector in thousandths, at resource density 100.</param>
/// <param name="MediumPermille">Share of medium rocks in thousandths (the rest of the loose rocks are small, but for the large ones).</param>
/// <param name="LargePermille">Share of large rocks in thousandths.</param>
public readonly record struct OreCurvePoint(int N, int Rate, int MediumPermille, int LargePermille);

/// <summary>
/// The ore clouds of ADR 0063, the optional <c>clouds</c> object of <c>world.scale</c> (it needs the rock scale of ADR 0054): a smooth three-dimensional noise field over the whole rock field. Where the noise is
/// low the loose rocks are few and small (a thin zone), where it is high they are many and bigger (a rich zone); no zone is empty. The clusters of ADR 0046 sit on top of it: their number and richness follow
/// the zone, and every system anchor gets a starter cluster a few kilometres away, so ore is always within reach of the start. The zone is not a cluster: it has no centre, no edge and no core, only a
/// density. Every length is in cells (1 cell is 1 m). Integer arithmetic only.
/// </summary>
/// <param name="LatticeCells">Side of the lattice of each of the three noise octaves, the coarse one first.</param>
/// <param name="OctaveWeights">Weight of each octave in the sum.</param>
/// <param name="ContrastPercent">Stretches the sum around its middle (100 leaves it; the sum of octaves is bell shaped, so a stretch is needed for wide thin and rich zones).</param>
/// <param name="Curve">Rate and size shares against the noise value, at least two points, noise values rising from 0 to 1023.</param>
/// <param name="ThinBelow">Noise values below this are a thin zone.</param>
/// <param name="RichFrom">Noise values from this are a rich zone; between the two is a medium zone.</param>
/// <param name="RegionCells">Side of the cubes that each favour one ore.</param>
/// <param name="RegionalOrePercent">Share of the loose rocks of a region that hold its ore.</param>
/// <param name="ParentNonePercent">Chance of no cluster parent in a super-sector, by zone (thin, medium, rich).</param>
/// <param name="ParentOnePercent">Chance of exactly one parent, by zone (the rest hold two).</param>
/// <param name="RichnessWeights">Weights of richness 1 to 5 of a parent, by zone.</param>
/// <param name="StarterDistanceMin">Nearest distance of a starter cluster centre from its anchor.</param>
/// <param name="StarterDistanceMax">Farthest distance of a starter cluster centre from its anchor.</param>
/// <param name="StarterRichness">Richness of the starter cluster, 1 to 5.</param>
/// <param name="ExclusionCells">No rock within this distance of a system anchor (replaces the exclusion of the rock scale, so the starter cluster is near).</param>
/// <param name="OreDistancePercent">Multiplies the distance at which each ore starts to appear (replaces the <c>ore_distance_percent</c> of the world scale).</param>
public sealed record OreCloudRules(int[] LatticeCells, int[] OctaveWeights, int ContrastPercent, OreCurvePoint[] Curve, int ThinBelow, int RichFrom, int RegionCells, int RegionalOrePercent,
    int[] ParentNonePercent, int[] ParentOnePercent, int[][] RichnessWeights, int StarterDistanceMin, int StarterDistanceMax, int StarterRichness, int ExclusionCells, int OreDistancePercent)
{
    private const ulong NoiseSalt = 0xC10D_0063_4E01_5E00UL;
    private const ulong RegionSalt = 0xC10D_0063_4E61_0000UL;

    /// <summary>The highest rate of the curve in thousandths: the bound the generator uses to size its candidate count.</summary>
    public int MaxRate => Curve.Max(p => p.Rate);

    /// <summary>The zone of a noise value: 0 thin, 1 medium, 2 rich.</summary>
    public int ZoneOf(int n) => n < ThinBelow ? 0 : n < RichFrom ? 1 : 2;

    private static ulong Hash(ulong seed, ulong salt, long a, long b, long c)
    {
        ulong s = new SplitMix64(seed ^ salt ^ ((ulong)a * 0x9E37_79B9_7F4A_7C15UL)).Next();
        s = new SplitMix64(s ^ ((ulong)b * 0xC2B2_AE3D_27D4_EB4FUL)).Next();
        s = new SplitMix64(s ^ ((ulong)c * 0x1656_67B1_9E37_79F9UL)).Next();
        return s;
    }

    private static long Smooth(long t) => t * t * (3 * 1024 - 2 * t) / (1024 * 1024);

    private static long Lerp(long a, long b, long t) => a + (b - a) * t / 1024;

    private static int Lattice(ulong seed, int octave, long ix, long iy, long iz) => (int)(Hash(seed ^ ((ulong)octave * 0xD6E8_FEB8_6659_FD93UL), NoiseSalt, ix, iy, iz) >> 54);

    /// <summary>The cloud noise at a point in cells, 0 to 1023: a pure function of the world seed and the point.</summary>
    public int NoiseAt(ulong seed, long x, long y, long z)
    {
        long acc = 0, wsum = 0;
        for (int o = 0; o < LatticeCells.Length; o++)
        {
            long L = LatticeCells[o];
            long ix = IntMath.FloorDiv(x, L), iy = IntMath.FloorDiv(y, L), iz = IntMath.FloorDiv(z, L);
            long tx = Smooth((x - ix * L) * 1024 / L), ty = Smooth((y - iy * L) * 1024 / L), tz = Smooth((z - iz * L) * 1024 / L);
            long c000 = Lattice(seed, o, ix, iy, iz), c100 = Lattice(seed, o, ix + 1, iy, iz), c010 = Lattice(seed, o, ix, iy + 1, iz), c110 = Lattice(seed, o, ix + 1, iy + 1, iz);
            long c001 = Lattice(seed, o, ix, iy, iz + 1), c101 = Lattice(seed, o, ix + 1, iy, iz + 1), c011 = Lattice(seed, o, ix, iy + 1, iz + 1), c111 = Lattice(seed, o, ix + 1, iy + 1, iz + 1);
            long v = Lerp(Lerp(Lerp(c000, c100, tx), Lerp(c010, c110, tx), ty), Lerp(Lerp(c001, c101, tx), Lerp(c011, c111, tx), ty), tz);
            acc += v * OctaveWeights[o];
            wsum += OctaveWeights[o];
        }
        long n = acc / wsum;
        n = 512 + (n - 512) * ContrastPercent / 100;
        return (int)Math.Clamp(n, 0, 1023);
    }

    /// <summary>The curve at a noise value: the rate and the medium and large shares, interpolated between the two points around it.</summary>
    public OreCurvePoint CurveAt(int n)
    {
        var c = Curve;
        if (n <= c[0].N) return c[0];
        for (int i = 1; i < c.Length; i++)
        {
            if (n > c[i].N) continue;
            long span = c[i].N - c[i - 1].N, t = n - c[i - 1].N;
            return new OreCurvePoint(n, (int)(c[i - 1].Rate + (long)(c[i].Rate - c[i - 1].Rate) * t / span),
                (int)(c[i - 1].MediumPermille + (long)(c[i].MediumPermille - c[i - 1].MediumPermille) * t / span),
                (int)(c[i - 1].LargePermille + (long)(c[i].LargePermille - c[i - 1].LargePermille) * t / span));
        }
        return c[^1];
    }

    /// <summary>A roll of 0 to 999,999 for the ore the region around a point favours: one value for every point of a cube of <see cref="RegionCells"/>.</summary>
    public int RegionRoll(ulong seed, long x, long y, long z) =>
        (int)(Hash(seed, RegionSalt, IntMath.FloorDiv(x, RegionCells), IntMath.FloorDiv(y, RegionCells), IntMath.FloorDiv(z, RegionCells)) % 1_000_000UL);

    /// <summary>The zone at a point (cells), given its noise value: the zone class, the loose-rock rate and the ore the region favours.</summary>
    public OreZone ZoneAt(FieldRules f, ulong seed, long x, long y, long z, int noise) =>
        new(ZoneOf(noise), noise, CurveAt(noise).Rate, SectorField.PickItem(f, RegionRoll(seed, x, y, z), IntMath.Length(x, y, z)));

    internal static OreCloudRules Load(JsonElement c, FieldRules field, RockScaleRules rocks)
    {
        ContentDb.RequireObjectInternal(c, "clouds", "lattice_cells", "octave_weights", "contrast_percent", "curve", "thin_below", "rich_from", "region_cells", "regional_ore_percent",
            "parents", "richness_weights", "starter", "ore_distance_percent");
        int[] lattice = Ints(c, "lattice_cells", 3, 1000, 4_000_000), weights = Ints(c, "octave_weights", 3, 1, 1000);
        for (int i = 1; i < 3; i++) if (lattice[i] > lattice[i - 1]) throw new InvalidDataException("'lattice_cells' in clouds must fall from the coarse octave to the fine one.");
        if (lattice[2] < rocks.SectorCells * 2) throw new InvalidDataException("the finest 'lattice_cells' in clouds must be at least two rock sectors.");
        int contrast = ContentDb.IntInternal(c, "contrast_percent", "clouds", 100, 1000);
        var curve = new List<OreCurvePoint>();
        foreach (var e in ContentDb.ArrayInternal(c, "curve"))
        {
            ContentDb.RequireObjectInternal(e, "clouds curve point", "n", "rate", "medium_permille", "large_permille");
            curve.Add(new OreCurvePoint(ContentDb.IntInternal(e, "n", "clouds curve", 0, 1023), ContentDb.IntInternal(e, "rate", "clouds curve", 1, 4000),
                ContentDb.IntInternal(e, "medium_permille", "clouds curve", 0, 1000), ContentDb.IntInternal(e, "large_permille", "clouds curve", 0, 1000)));
        }
        if (curve.Count < 2 || curve.Count > 16) throw new InvalidDataException("'curve' in clouds needs 2 to 16 points.");
        if (curve[0].N != 0 || curve[^1].N != 1023) throw new InvalidDataException("'curve' in clouds must start at noise 0 and end at 1023.");
        for (int i = 1; i < curve.Count; i++) if (curve[i].N <= curve[i - 1].N) throw new InvalidDataException("'curve' in clouds needs rising noise values.");
        if (curve.Any(p => p.MediumPermille + p.LargePermille > 1000)) throw new InvalidDataException("'medium_permille' and 'large_permille' of a clouds curve point must not pass 1000.");
        int thin = ContentDb.IntInternal(c, "thin_below", "clouds", 1, 1022), rich = ContentDb.IntInternal(c, "rich_from", "clouds", 2, 1023);
        if (thin >= rich) throw new InvalidDataException("'thin_below' in clouds must be under 'rich_from'.");

        var parents = c.GetProperty("parents");
        ContentDb.RequireObjectInternal(parents, "clouds parents", "none_percent", "one_percent");
        int[] none = Ints(parents, "none_percent", 3, 0, 100), one = Ints(parents, "one_percent", 3, 0, 100);
        for (int i = 0; i < 3; i++) if (none[i] + one[i] > 100) throw new InvalidDataException("'none_percent' and 'one_percent' in clouds parents must not pass 100 in any zone.");
        var rw = new List<int[]>();
        foreach (var e in ContentDb.ArrayInternal(c, "richness_weights"))
        {
            var row = new List<int>();
            if (e.ValueKind != JsonValueKind.Array) throw new InvalidDataException("'richness_weights' in clouds needs three arrays of five weights.");
            foreach (var v in e.EnumerateArray())
            {
                if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out int w) || w < 0 || w > 1000) throw new InvalidDataException("'richness_weights' in clouds needs integers from 0 to 1000.");
                row.Add(w);
            }
            if (row.Count != 5 || row.Sum() < 1) throw new InvalidDataException("'richness_weights' in clouds needs five weights with a positive sum per zone.");
            rw.Add(row.ToArray());
        }
        if (rw.Count != 3) throw new InvalidDataException("'richness_weights' in clouds needs three zones (thin, medium, rich).");

        var s = c.GetProperty("starter");
        ContentDb.RequireObjectInternal(s, "clouds starter", "distance_cells", "richness", "exclusion_cells");
        var (dMin, dMax) = ContentDb.RangeInternal(s, "distance_cells", "clouds starter", 1000, 200_000);
        int richness = ContentDb.IntInternal(s, "richness", "clouds starter", 1, 5), exclusion = ContentDb.IntInternal(s, "exclusion_cells", "clouds starter", 0, 400_000);
        var k = field.Clusters!;
        int starterReach = (int)((long)(k.RadiusBaseCells + k.RadiusPerRichnessCells * richness) * 12 / 10) + 1;
        int giant = ClusterRules.ReachCellsOf(k.RadiusOf(k.GiantMass.Max));
        if (dMax + starterReach > k.SuperCells / 2 || dMin <= starterReach + rocks.ZoneCells + 1000) throw new InvalidDataException("the starter cluster of 'clouds' reaches too far for a super-sector.");
        if (exclusion < giant + 2000) throw new InvalidDataException($"'exclusion_cells' in clouds starter must be at least {giant + 2000} (the biggest giant and a margin).");
        if (exclusion >= dMin) throw new InvalidDataException("'exclusion_cells' in clouds starter must be under the nearest starter distance.");
        if (exclusion > rocks.ExclusionCells) throw new InvalidDataException("'exclusion_cells' in clouds starter must not exceed the exclusion of the rock scale.");
        int regionCells = ContentDb.IntInternal(c, "region_cells", "clouds", 10_000, 4_000_000);
        return new OreCloudRules(lattice, weights, contrast, curve.ToArray(), thin, rich, regionCells, ContentDb.IntInternal(c, "regional_ore_percent", "clouds", 0, 100), none, one, rw.ToArray(),
            dMin, dMax, richness, exclusion, ContentDb.IntInternal(c, "ore_distance_percent", "clouds", 100, 100_000));
    }

    private static int[] Ints(JsonElement c, string name, int length, int min, int max)
    {
        var list = new List<int>();
        foreach (var e in ContentDb.ArrayInternal(c, name))
        {
            if (e.ValueKind != JsonValueKind.Number || !e.TryGetInt32(out int v) || v < min || v > max) throw new InvalidDataException($"'{name}' in clouds needs integers from {min} to {max}.");
            list.Add(v);
        }
        if (list.Count != length) throw new InvalidDataException($"'{name}' in clouds needs {length} values.");
        return list.ToArray();
    }

    /// <summary>
    /// The field of a world with ore clouds: the clusters carry the cloud rules, no rock lies within the starter exclusion of an anchor, and each ore starts at its own distance times
    /// <see cref="OreDistancePercent"/>. <paramref name="baseField"/> is the field of the content before any scale.
    /// </summary>
    internal FieldRules Apply(FieldRules scaled, FieldRules baseField)
    {
        var items = new FieldItemDef[scaled.Items.Length];
        for (int i = 0; i < items.Length; i++)
            items[i] = scaled.Items[i] with { MinDistanceCells = (int)Math.Min(1_000_000_000L, (long)baseField.Items[i].MinDistanceCells * OreDistancePercent / 100) };
        return scaled with { ExclusionCells = ExclusionCells, Items = items, Clusters = scaled.Clusters is { } c ? c with { Clouds = this } : null };
    }

    internal void MixInto(Action<long> mix)
    {
        mix(-3541);
        foreach (int v in LatticeCells) mix(v);
        foreach (int v in OctaveWeights) mix(v);
        mix(ContrastPercent);
        foreach (var p in Curve) { mix(p.N); mix(p.Rate); mix(p.MediumPermille); mix(p.LargePermille); }
        mix(ThinBelow); mix(RichFrom); mix(RegionCells); mix(RegionalOrePercent);
        foreach (int v in ParentNonePercent) mix(v);
        foreach (int v in ParentOnePercent) mix(v);
        foreach (var row in RichnessWeights) foreach (int v in row) mix(v);
        mix(StarterDistanceMin); mix(StarterDistanceMax); mix(StarterRichness); mix(ExclusionCells); mix(OreDistancePercent);
    }
}

/// <summary>What the clouds make of a place (ADR 0063): its zone, the loose-rock rate there and the ore its region favours.</summary>
/// <param name="Zone">0 thin, 1 medium, 2 rich.</param>
/// <param name="Noise">The cloud noise, 0 to 1023.</param>
/// <param name="RatePermille">Loose rocks per sector in thousandths at resource density 100.</param>
/// <param name="Item">The ore the region favours.</param>
public readonly record struct OreZone(int Zone, int Noise, int RatePermille, int Item);
