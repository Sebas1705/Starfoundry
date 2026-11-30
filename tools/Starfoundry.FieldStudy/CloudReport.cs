using Starfoundry.Sim;

/// <summary>
/// Density maps and statistics of the rock field (ADR 0063): at random points near the start anchor, the zone (thin, medium, rich), the rocks and the ores inside a
/// scanner sphere, and how often a sphere holds nothing. Run it with and without the ore clouds to compare. Section name: <c>clouds</c>.
/// </summary>
internal static class CloudReport
{
    public static void Run(ContentDb content, WorldRules rules, int seeds, int pointsPerSeed, long spreadCells, Action<string> p)
    {
        p($"## Rock density at random points ({seeds} seeds x {pointsPerSeed} points within {spreadCells / 1000} km of the start anchor, scan sphere of the field)");
        var zones = new int[3];
        var counts = new List<int>(); var kinds = new List<int>(); var ore = new List<long>();
        var perZone = new List<int>[] { new(), new(), new() };
        var map = new List<string>();
        bool clouds = false;
        long scanR = 0;
        for (int si = 0; si < seeds; si++)
        {
            ulong seed = 1000UL + (ulong)si * 7919UL;
            var world = SimWorld.CreateGalaxy(content, GameMode.Sandbox, seed, threats: false, stationRules: false, structures: true, rules: rules);
            var net = world.Network;
            var f = net.EffectiveField ?? throw new InvalidOperationException("no rock field");
            clouds = net.HasOreClouds;
            var galaxy = net.Galaxy!;
            long cu = Units.CellUnits, S = f.SectorCells;
            scanR = net.ScanRangeCells(0);
            int density = net.Rules.LegacyResources ? 100 : net.Rules.ResourceDensityPercent;
            var rng = new SplitMix64(seed * 31 + 7);
            var tmp = new List<FieldRock>();
            for (int k = 0; k < pointsPerSeed; k++)
            {
                long x, y, z;
                do { x = rng.Next(0, (int)(2 * spreadCells)) - spreadCells; y = rng.Next(0, (int)(2 * spreadCells)) - spreadCells; z = rng.Next(0, (int)(2 * spreadCells)) - spreadCells; }
                while (x * x + y * y + z * z > spreadCells * spreadCells);
                int zone = net.OreZoneAt(x * cu, y * cu, z * cu)?.Zone ?? 1;
                zones[zone]++;
                int n = 0; long amount = 0; var ks = new HashSet<int>();
                long lo = (x - scanR) / S - 1, hi = (x + scanR) / S + 1;
                long loY = (y - scanR) / S - 1, hiY = (y + scanR) / S + 1, loZ = (z - scanR) / S - 1, hiZ = (z + scanR) / S + 1;
                for (long cx = lo; cx <= hi; cx++) for (long cy = loY; cy <= hiY; cy++) for (long cz = loZ; cz <= hiZ; cz++)
                {
                    tmp.Clear();
                    ClusterField.Generate(f, f.Clusters!, galaxy.Systems, galaxy.Seed, (int)cx, (int)cy, (int)cz, density, tmp);
                    foreach (var r in tmp)
                    {
                        double dx = r.X - x, dy = r.Y - y, dz = r.Z - z;
                        if (dx * dx + dy * dy + dz * dz > (double)scanR * scanR) continue;
                        n++; amount += r.Amount; ks.Add(r.Item);
                    }
                }
                counts.Add(n); kinds.Add(ks.Count); ore.Add(amount); perZone[zone].Add(n);
            }
        }
        string[] names = { "thin", "medium", "rich" };
        if (clouds)
        {
            int total = zones.Sum();
            p($"- zone share of the volume: " + string.Join(", ", Enumerable.Range(0, 3).Select(i => $"{names[i]} {100.0 * zones[i] / total:F0}%")));
        }
        else p("- no ore clouds in this world: one rate everywhere");
        double Q(IList<int> v, int pc) { var s = v.OrderBy(a => a).ToList(); return s.Count == 0 ? 0 : s[Math.Min(s.Count - 1, s.Count * pc / 100)]; }
        p("| rocks inside the scan sphere | min | p1 | p10 | p50 | p90 | mean |");
        p("| --- | --- | --- | --- | --- | --- | --- |");
        void Row(string name, List<int> v) { if (v.Count > 0) p($"| {name} ({v.Count} points) | {v.Min()} | {Q(v, 1)} | {Q(v, 10)} | {Q(v, 50)} | {Q(v, 90)} | {v.Average():F0} |"); }
        Row("all", counts);
        if (clouds) for (int i = 0; i < 3; i++) Row(names[i] + " zone", perZone[i]);
        p($"- spheres with no rock: {100.0 * counts.Count(c => c == 0) / counts.Count:F1}%; with fewer than 5 rocks: {100.0 * counts.Count(c => c < 5) / counts.Count:F1}%; with fewer than 20: {100.0 * counts.Count(c => c < 20) / counts.Count:F1}%");
        p($"- distinct ores in a sphere: p10 {Q(kinds, 10)}, p50 {Q(kinds, 50)}, p90 {Q(kinds, 90)}; ore units in a sphere: p10 {ore.OrderBy(a => a).ElementAt(ore.Count / 10)}, p50 {ore.OrderBy(a => a).ElementAt(ore.Count / 2)}");
        p("");
    }
}
