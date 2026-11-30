using System.Text.Json.Nodes;
using Starfoundry.Sim;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0054: the rock scale (rocks of tens of metres to 1.6 km, wider sectors and clusters), its legacy flag and log version 31.</summary>
public class RockScaleTests
{
    private const int Cell = Units.CellUnits;
    private const ulong Seed = 20261128UL;
    private static readonly ContentDb C = TestContent.CoreFloor;

    private static SimWorld World(WorldRules? rules = null, ulong seed = Seed, ContentDb? content = null) =>
        SimWorld.CreateGalaxy(content ?? C, GameMode.Sandbox, seed, threats: false, stationRules: false, structures: true, rules: rules);

    private static JsonObject Root() => JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "core.json")))!.AsObject();

    private static (FieldRules Old, FieldRules New, RockScaleRules Rocks) Fields()
    {
        var scaleOnly = C.World!.Scale!.Apply(C.World.Field!);
        var rocks = C.World.Scale.Rocks!;
        return (scaleOnly, rocks.Apply(scaleOnly), rocks);
    }

    private static List<FieldRock> Around(FieldRules f, Galaxy g, ClusterParent p, int dy = 0)
    {
        var list = new List<FieldRock>();
        int s = f.SectorCells;
        int sx = (int)Math.Floor(p.X / (double)s), sy = (int)Math.Floor(p.Y / (double)s), sz = (int)Math.Floor(p.Z / (double)s);
        for (int ax = -2; ax <= 2; ax++)
            for (int ay = -dy; ay <= dy; ay++)
                for (int az = -2; az <= 2; az++) ClusterField.Generate(f, f.Clusters!, g.Systems, Seed, sx + ax, sy + ay, sz + az, 100, list);
        return list;
    }

    // ---- the flag and the log -----------------------------------------------------------------------------------

    [Fact]
    public void The_flag_is_bit_6_of_the_third_flags_byte_roundtrips_and_hashes_as_default_rules()
    {
        var r = new WorldRules().WithLegacyRockScale(true);
        Assert.True(r.LegacyRockScale);
        Assert.False(WorldRules.Default.LegacyRockScale);
        Assert.Equal(r, WorldRules.Deserialize(r.Serialize()));
        Assert.True(r.HashesAsDefault);
        Assert.True(r.WithoutLegacyFlags().IsDefault);
        Assert.False(r.WithoutLegacyFlags().LegacyRockScale);
        Assert.True(r.WithLegacyWorldScale(true).LegacyRockScale);
        Assert.True(r.WithLegacyWorldScale(true).WithLegacyRockScale(false).LegacyWorldScale);
        Assert.True(r.Clamped().LegacyRockScale);
        Assert.NotEqual(r, WorldRules.Default);
        Assert.All(WorldRules.Presets, p => Assert.False(p.Rules.LegacyRockScale));
    }

    [Fact]
    public void Logs_of_versions_5_to_30_read_with_the_flag_on_and_a_new_log_is_version_31_without_it()
    {
        var fresh = new MemoryStream();
        CommandCodec.WriteLog(fresh, new List<LoggedCommand>(), C.Hash, GameMode.Sandbox, Seed, structures: true);
        var bytes = fresh.ToArray();
        Assert.Equal(38, bytes[4]);
        CommandCodec.ReadLog(new MemoryStream(bytes), out _, out _, out _, out _, out _, out _, out var current);
        Assert.False(current.LegacyRockScale);
        for (byte version = 8; version <= 30; version++)
        {
            var old = (byte[])bytes.Clone();
            old[4] = version;
            CommandCodec.ReadLog(new MemoryStream(old), out _, out _, out _, out _, out _, out _, out var rules);
            Assert.True(rules.LegacyRockScale, $"version {version}");
            Assert.True(rules.WithoutLegacyFlags().IsDefault && rules.HashesAsDefault, $"version {version}");
        }
    }

    [Fact]
    public void A_log_of_version_30_replays_byte_for_byte_in_the_legacy_rock_scale()
    {
        var recorded = World(new WorldRules().WithLegacyRockScale(true).WithLegacyMassHold(true).WithLegacyMassFlight(true).WithLegacyKineticDamage(true));
        Assert.Null(recorded.Network.RockScale);
        Assert.NotNull(recorded.Network.Scale); // the world scale of version 30 is still there
        recorded.Submit(0, new SetBoost(true));
        recorded.Submit(0, new SetThrust(0, 0, PlayerRules.ThrustScale));
        recorded.Step(900);
        using var ms = new MemoryStream();
        CommandCodec.WriteLog(ms, recorded.Log.ToList(), C.Hash, GameMode.Sandbox, Seed, threats: false, structures: true, rules: recorded.Network.Rules);
        var old = ms.ToArray();
        old[4] = 30;
        var log = CommandCodec.ReadLog(new MemoryStream(old), out _, out _, out _, out _, out _, out _, out var rules);
        Assert.True(rules.LegacyRockScale);
        Assert.False(rules.LegacyWorldScale);
        var replay = SimWorld.Replay(log, recorded.Tick, initial: World(rules));
        Assert.Equal(recorded.Checksum(), replay.Checksum());
        Assert.Null(replay.Network.RockScale);
    }

    [Fact]
    public void The_flag_changes_the_world_and_content_without_rocks_leaves_every_checksum_alone()
    {
        var legacy = World(new WorldRules().WithLegacyRockScale(true));
        var scaled = World();
        Assert.NotNull(scaled.Network.RockScale);
        Assert.NotEqual(legacy.Network.FieldSectorCells, scaled.Network.FieldSectorCells);

        // content without the block: the flag changes nothing at all
        var root = Root();
        root["world"]!["scale"]!.AsObject().Remove("rocks");
        root["world"]!["scale"]!.AsObject().Remove("bubbles"); // the bubbles of ADR 0056 need the rock scale
        root["world"]!["scale"]!.AsObject().Remove("clouds"); // and so do the ore clouds of ADR 0063
        var without = ContentDb.FromJson(root.ToJsonString());
        Assert.NotEqual(C.Hash, without.Hash);
        Assert.Null(without.World!.Scale!.Rocks);
        var a = World(content: without);
        var b = World(new WorldRules().WithLegacyRockScale(true), content: without);
        a.Step(300); b.Step(300);
        Assert.Null(a.Network.RockScale);
        Assert.Equal(a.Checksum(), b.Checksum());

        // the legacy world scale implies no rocks either (the rock scale lives inside the world scale)
        Assert.Null(World(new WorldRules().WithLegacyWorldScale(true)).Network.RockScale);
    }

    // ---- the content ---------------------------------------------------------------------------------------------

    [Fact]
    public void The_shipped_rock_block_has_the_agreed_numbers_and_is_validated()
    {
        var k = C.World!.Scale!.Rocks!;
        Assert.Equal((10_000, 40_000, 60_000, 25_000, 700), (k.SectorCells, k.LoadCells, k.KeepCells, k.ExclusionCells, k.MarginCells));
        Assert.Equal((4000, 2000, 3000), (k.ClusterRadiusBaseCells, k.ClusterRadiusPerRichnessCells, k.GiantMarginCells));
        Assert.Equal(new[] { 1500, 2500, 4000, 10000 }, k.ClassRadiusPercent);
        Assert.Equal((13_334, 3000, 400_000), (k.ScanRangePercent, k.ZoneCells, k.FarGlowCells));

        void Bad(Action<JsonObject> edit)
        {
            var root = Root();
            edit(root["world"]!["scale"]!["rocks"]!.AsObject());
            Assert.ThrowsAny<Exception>(() => ContentDb.FromJson(root.ToJsonString()));
        }
        Bad(o => o["warp"] = 1);                               // unknown key
        Bad(o => o["keep_cells"] = 40_100);                    // keep not beyond load
        Bad(o => o["sector_cells"] = 60_000);                  // a super-sector under two sectors
        Bad(o => o["margin_cells"] = 10);                      // under the reach of the biggest regular rock
        Bad(o => o["giant_margin_cells"] = 100);               // under the reach of the biggest giant
        Bad(o => o["exclusion_cells"] = 700_000);              // beyond the field radius
        Bad(o => o["load_cells"] = 300_000);                   // too wide for the field radius
        Bad(o => o["far_glow_cells"] = 1000);                  // the glow ends before the load radius
        Bad(o => o["class_radius_percent"] = new JsonArray(100, 200));
        Bad(o => o.Remove("zone_cells"));
    }

    // ---- the rocks -----------------------------------------------------------------------------------------------

    [Fact]
    public void Rock_radii_follow_the_class_bands_and_the_legacy_field_keeps_its_old_sizes()
    {
        var (oldF, newF, _) = Fields();
        var g = World().Network.Galaxy!;
        var bands = new List<int>[4] { new(), new(), new(), new() };
        foreach (var p in ClusterField.ParentsInBox(newF, newF.Clusters!, Seed, -300_000, 300_000, -2000, 2000, -300_000, 300_000).Take(40))
            foreach (var r in Around(newF, g, p)) bands[newF.Clusters!.ClassOf(r.Mass)].Add(r.Radius / Cell);
        Assert.True(bands[0].Count > 0 && bands[1].Count > 0 && bands[2].Count > 0, "every regular class occurs");
        Assert.InRange(bands[0].Min(), 25, 70); Assert.InRange(bands[0].Max(), 25, 70);
        Assert.InRange(bands[1].Min(), 70, 160); Assert.InRange(bands[1].Max(), 70, 160);
        Assert.InRange(bands[2].Min(), 160, 400); Assert.InRange(bands[2].Max(), 160, 400);
        if (bands[3].Count > 0) { Assert.InRange(bands[3].Min(), 600, 1700); Assert.InRange(bands[3].Max(), 600, 1700); }

        var olds = new List<FieldRock>();
        foreach (var p in ClusterField.ParentsInBox(oldF, oldF.Clusters!, Seed, -300_000, 300_000, -2000, 2000, -300_000, 300_000).Take(20)) olds.AddRange(Around(oldF, g, p));
        Assert.NotEmpty(olds);
        Assert.True(olds.Max(r => r.Radius) / Cell < 40, "legacy rocks stay a few metres across");
    }

    [Fact]
    public void Every_generated_rock_lies_inside_the_cruise_zone_of_its_cluster()
    {
        var (_, newF, rocks) = Fields();
        var g = World().Network.Galaxy!;
        int checkedRocks = 0;
        var parents = ClusterField.ParentsInBox(newF, newF.Clusters!, Seed, -250_000, 250_000, -2000, 2000, -250_000, 250_000);
        foreach (var p in parents.Take(30))
            foreach (var r in Around(newF, g, p, 1))
            {
                long reach = ClusterRules.ReachCellsOf(r.Radius);
                bool inside = parents.Any(q =>
                {
                    long ddx = r.X - q.X, ddy = r.Y - q.Y, ddz = r.Z - q.Z;
                    return IntMath.ISqrt(ddx * ddx + ddy * ddy + ddz * ddz) + reach <= q.Radius + rocks.ZoneCells;
                });
                Assert.True(inside, "a rock reaches out of every cluster zone");
                checkedRocks++;
            }
        Assert.True(checkedRocks > 100);
    }

    [Fact]
    public void Streaming_loads_within_the_cap_around_a_cluster_and_the_load_radius_is_40_km()
    {
        var w = World();
        Assert.Equal(40_000, w.Network.FieldLoadCells);
        Assert.Equal(10_000, w.Network.FieldSectorCells);
        var g = w.Network.Galaxy!;
        var (_, newF, _) = Fields();
        var p0 = ClusterField.ParentsInBox(newF, newF.Clusters!, Seed, -300_000, 300_000, -2000, 2000, -300_000, 300_000)
            .OrderBy(p => g.Systems.Min(s => Math.Abs(p.X - s.X) + Math.Abs(p.Z - s.Z))).First();
        int ship = w.Network.ShipStructure(0);
        var st = w.Network.GetStructure(ship);
        var pi = w.Network.GetPlayerInfo(0);
        w.Network.SetStructureOrigin(ship, p0.X * Cell - (pi.X - st.OriginX), p0.Y * Cell - (pi.Y - st.OriginY), p0.Z * Cell - (pi.Z - st.OriginZ));
        w.Step(30);
        Assert.True(w.Network.FieldLoadedRocks > 0, "rocks stream in around a cluster");
        Assert.True(w.Network.FieldLoadedRocks <= C.World!.Field!.MaxLoaded);
    }

    [Fact]
    public void The_scanner_reaches_forty_kilometres_with_the_rock_scale_and_three_hundred_metres_without_it()
    {
        long legacy = World(new WorldRules().WithLegacyRockScale(true)).Network.ScanRangeCells(0);
        long scaled = World().Network.ScanRangeCells(0);
        Assert.Equal(legacy * 13_334 / 100, scaled);
        Assert.InRange(scaled, 39_000, 41_000);
        Assert.Equal(300, legacy);
    }

    [Fact]
    public void The_size_class_ignores_the_rock_scale_so_words_and_models_stay_the_same()
    {
        var w = World();
        var (_, newF, _) = Fields();
        var g = w.Network.Galaxy!;
        var p = ClusterField.ParentsInBox(newF, newF.Clusters!, Seed, -300_000, 300_000, -2000, 2000, -300_000, 300_000).First();
        int ship = w.Network.ShipStructure(0);
        var st = w.Network.GetStructure(ship);
        var pi = w.Network.GetPlayerInfo(0);
        w.Network.SetStructureOrigin(ship, p.X * Cell - (pi.X - st.OriginX), p.Y * Cell - (pi.Y - st.OriginY), p.Z * Cell - (pi.Z - st.OriginZ));
        w.Step(30);
        int n = 0;
        for (int id = 0; id < w.Network.DepositCount; id++)
        {
            if (!w.Network.DepositIsFieldRock(id)) continue;
            // a class radius percent divided out leaves the size the model library was drawn for: under 4 times the reference rock
            Assert.InRange(w.Network.DepositNormalScalePermille(id), 1, 6000);
            Assert.True(w.Network.DepositRockScalePermille(id) >= w.Network.DepositNormalScalePermille(id));
            n++;
        }
        Assert.True(n > 0);
        Assert.NotNull(g);
    }
}
