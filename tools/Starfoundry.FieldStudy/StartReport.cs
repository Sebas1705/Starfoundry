using Starfoundry.Sim;

/// <summary>
/// What a fresh game shows near the start anchor (ADR 0063 diagnosis): for many seeds, the distance to the nearest rock and cluster, the rocks within the scanner
/// range and within 5, 20 and 50 km, and the ores in reach. Uses the field rules the world really runs with (<see cref="BeltNetwork.EffectiveField"/>), so the
/// scale, the rock scale and the bubbles are all applied. Section name: <c>start</c>.
/// </summary>
internal static class StartReport
{
    public static void Run(ContentDb content, WorldRules rules, int seeds, long radiusCells, Action<string> p)
    {
        p($"## Fresh game: what the start shows ({seeds} seeds, rocks within {radiusCells / 1000} km of the start anchor, density rule {rules.ResourceDensityPercent}%)");
        var rows = new List<Row>();
        for (int i = 0; i < seeds; i++)
        {
            ulong seed = 1000UL + (ulong)i * 7919UL;
            var world = SimWorld.CreateGalaxy(content, GameMode.Sandbox, seed, threats: false, stationRules: false, structures: true, rules: rules);
            rows.Add(Measure(world, seed, radiusCells));
        }
        var any = rows[0];
        p($"- field: sector {any.Sector} cells, scan range {any.Scan / 1000.0:F0} km, nav range {any.Nav / 1000.0:F0} km, exclusion {any.Exclusion / 1000.0:F0} km around an anchor");
        p("| measure | p10 | p50 | p90 | worst |");
        p("| --- | --- | --- | --- | --- |");
        void Line(string name, Func<Row, double> f, bool lowIsBad, string fmt = "F1")
        {
            var v = rows.Select(f).OrderBy(x => x).ToList();
            double q(int pc) => v[Math.Min(v.Count - 1, v.Count * pc / 100)];
            p($"| {name} | {q(10).ToString(fmt)} | {q(50).ToString(fmt)} | {q(90).ToString(fmt)} | {(lowIsBad ? v[0] : v[^1]).ToString(fmt)} |");
        }
        Line("nearest rock (km)", r => r.NearestRock / 1000.0, false);
        Line("nearest cluster centre (km)", r => r.NearestCluster / 1000.0, false);
        Line("nearest cluster edge (km)", r => r.NearestClusterEdge / 1000.0, false);
        Line("rocks within scan range", r => r.InScan, true, "F0");
        Line("rocks within 5 km", r => r.In5, true, "F0");
        Line("rocks within 20 km", r => r.In20, true, "F0");
        Line("rocks within 50 km", r => r.In50, true, "F0");
        Line("rocks within 100 km", r => r.In100, true, "F0");
        Line("ore within 50 km (units)", r => r.Ore50, true, "F0");
        Line("nearest rock with 1,000+ ore (km, capped at the radius)", r => r.NearestRich / 1000.0, false);
        Line("distinct ores within 50 km", r => r.Kinds50, true, "F0");
        Line("distinct ores within 100 km", r => r.Kinds100, true, "F0");
        Line("clusters within nav range", r => r.ClustersInNav, true, "F0");
        Line("sectors empty within 50 km (%)", r => r.EmptySectors50, false);
        int none = rows.Count(r => r.InScan == 0);
        p($"- seeds with no rock in scanner range at the start: {none} of {rows.Count}; none within 20 km: {rows.Count(r => r.In20 == 0)}; none within 50 km: {rows.Count(r => r.In50 == 0)}");
        p("");
    }

    private sealed record Row(int Sector, long Scan, long Nav, long Exclusion, double NearestRock, double NearestCluster, double NearestClusterEdge, int InScan, int In5, int In20, int In50, int In100,
        long Ore50, double NearestRich, int Kinds50, int Kinds100, int ClustersInNav, double EmptySectors50);

    private static Row Measure(SimWorld world, ulong seed, long radius)
    {
        var net = world.Network;
        var f = net.EffectiveField ?? throw new InvalidOperationException("no rock field");
        var galaxy = net.Galaxy!;
        var ship = net.GetPlayerInfo(0);
        long cu = Units.CellUnits, px = ship.X / cu, py = ship.Y / cu, pz = ship.Z / cu;
        long scan = net.ScanRangeCells(0), nav = net.NavRangeCells(0);
        long S = f.SectorCells;
        var tmp = new List<FieldRock>();
        double nearest = radius, nearestRich = radius; // capped at the search radius when nothing lies inside it
        int inScan = 0, i5 = 0, i20 = 0, i50 = 0, i100 = 0, sectors50 = 0, empty50 = 0;
        long ore50 = 0;
        var kinds50 = new HashSet<int>(); var kinds100 = new HashSet<int>();
        int density = net.Rules.LegacyResources ? 100 : net.Rules.ResourceDensityPercent;
        long lo = -radius / S - 1, hi = radius / S + 1;
        for (long cx = lo; cx <= hi; cx++) for (long cy = lo; cy <= hi; cy++) for (long cz = lo; cz <= hi; cz++)
        {
            tmp.Clear();
            ClusterField.Generate(f, f.Clusters!, galaxy.Systems, galaxy.Seed, (int)cx, (int)cy, (int)cz, density, tmp);
            double sectorDist = BoxDistance(cx * S, cy * S, cz * S, S, px, py, pz);
            if (sectorDist <= 50_000) { sectors50++; if (tmp.Count == 0) empty50++; }
            foreach (var r in tmp)
            {
                double d = Math.Sqrt(Sq(r.X - px) + Sq(r.Y - py) + Sq(r.Z - pz));
                if (d > radius) continue;
                nearest = Math.Min(nearest, d);
                if (r.Amount >= 1000) nearestRich = Math.Min(nearestRich, d);
                if (d <= scan) inScan++;
                if (d <= 5_000) i5++;
                if (d <= 20_000) i20++;
                if (d <= 50_000) { i50++; ore50 += r.Amount; kinds50.Add(r.Item); }
                if (d <= 100_000) { i100++; kinds100.Add(r.Item); }
            }
        }
        var parents = ClusterField.ParentsInBox(f, f.Clusters!, galaxy.Seed, px - 400_000, px + 400_000, py - 400_000, py + 400_000, pz - 400_000, pz + 400_000, density, galaxy.Systems);
        double nc = double.MaxValue, ne = double.MaxValue; int inNav = 0;
        foreach (var c in parents)
        {
            double d = Math.Sqrt(Sq(c.X - px) + Sq(c.Y - py) + Sq(c.Z - pz));
            // a cluster beyond the bounded field holds no rocks (ADR 0053): count only those within the field radius of an anchor
            bool inside = galaxy.Systems.Any(s => Sq(c.X - s.X) + Sq(c.Y - s.Y) + Sq(c.Z - s.Z) <= Sq((long)f.AnchorRadiusCells + c.Radius));
            if (!inside) continue;
            nc = Math.Min(nc, d); ne = Math.Min(ne, Math.Max(0, d - c.Radius));
            if (d <= nav) inNav++;
        }
        return new Row(f.SectorCells, scan, nav, f.ExclusionCells, nearest, nc, ne, inScan, i5, i20, i50, i100, ore50, nearestRich, kinds50.Count, kinds100.Count, inNav, sectors50 == 0 ? 0 : 100.0 * empty50 / sectors50);
    }

    private static double Sq(long v) => (double)v * v;

    private static double BoxDistance(long x, long y, long z, long s, long px, long py, long pz)
    {
        double dx = Math.Max(Math.Max(x - px, px - (x + s)), 0), dy = Math.Max(Math.Max(y - py, py - (y + s)), 0), dz = Math.Max(Math.Max(z - pz, pz - (z + s)), 0);
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}
