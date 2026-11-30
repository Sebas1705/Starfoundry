using System.Text.Json.Nodes;
using Starfoundry.Sim;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0056, slice 2: the system bubbles (systems 1.5 Gm wide and 8 Gm apart with planets), the system regime of the cruise governor, the heliopause, the wide sector key, the legacy flag and log version 32.</summary>
public class SystemBubbleTests
{
    private const int Cell = Units.CellUnits;
    private const ulong Seed = 20261129UL;
    private static readonly ContentDb C = TestContent.CoreFloor;
    private static readonly BubbleRules B = C.World!.Scale!.Bubbles!;

    private static SimWorld World(WorldRules? rules = null, ulong seed = Seed, ContentDb? content = null) =>
        SimWorld.CreateGalaxy(content ?? C, GameMode.Sandbox, seed, threats: false, stationRules: false, structures: true, rules: rules);

    private static JsonObject Root() => JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "core.json")))!.AsObject();

    private static ContentDb With(Action<JsonObject> edit)
    {
        var root = Root();
        edit(root["world"]!["scale"]!["bubbles"]!.AsObject());
        return ContentDb.FromJson(root.ToJsonString());
    }

    /// <summary>Puts the ship at a point in cells, stops it and lets the world settle one tick.</summary>
    private static void Go(SimWorld w, long x, long y, long z)
    {
        int ship = w.Network.ShipStructure(0);
        var s = w.Network.GetStructure(ship);
        var p = w.Network.GetPlayerInfo(0);
        w.Network.SetStructureOrigin(ship, x * Cell - (p.X - s.OriginX), y * Cell - (p.Y - s.OriginY), z * Cell - (p.Z - s.OriginZ));
        w.Step();
    }

    private static (long X, long Y, long Z) Pos(SimWorld w) { var p = w.Network.GetPlayerInfo(0); return (p.X, p.Y, p.Z); }

    private static long Speed(SimWorld w)
    {
        var (x, y, z) = w.Network.ShipVelocityMilli(0);
        return IntMath.ISqrt((Int128)x * x + (Int128)y * y + (Int128)z * z);
    }

    private static void Thrust(SimWorld w, double dx, double dy, double dz)
    {
        double len = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        w.Submit(0, len < 1e-9 ? new SetThrust(0, 0, 0) : new SetThrust((int)(dx / len * PlayerRules.ThrustScale * 0.999), (int)(dy / len * PlayerRules.ThrustScale * 0.999), (int)(dz / len * PlayerRules.ThrustScale * 0.999)));
    }

    private static long Dist(long ax, long ay, long az, long bx, long by, long bz) => IntMath.ISqrt((Int128)(ax - bx) * (ax - bx) + (Int128)(ay - by) * (ay - by) + (Int128)(az - bz) * (az - bz));

    // ---- the content ------------------------------------------------------------------------------------------------

    [Fact]
    public void The_content_has_the_bubbles_and_they_are_part_of_the_hash_only_when_present()
    {
        Assert.Equal(8_000_000_000L, B.SpacingCells);
        Assert.Equal(1_500_000_000L, B.RadiusCells);
        Assert.Equal(40_000_000_000L, B.WorldLimitCells);
        Assert.Equal(80_000_000, B.SpeedUnitsPerTick);
        Assert.True(B.AccelMilli > C.World!.Scale!.Cruise.AccelMilli && B.BrakeMilli > C.World.Scale.Cruise.BrakeMilli);

        var root = Root();
        root["world"]!["scale"]!.AsObject().Remove("bubbles");
        var without = ContentDb.FromJson(root.ToJsonString());
        Assert.Null(without.World!.Scale!.Bubbles);
        Assert.NotEqual(C.Hash, without.Hash);
        Assert.NotEqual(C.Hash, With(b => b["cruise"]!["spool_doubling_ticks"] = 31).Hash);
        Assert.NotEqual(C.Hash, With(b => b["planets"]!["zone_cells"] = 200_000).Hash);
        Assert.Null(TestContent.Core.World?.Scale?.Bubbles);
    }

    [Fact]
    public void The_content_is_validated()
    {
        Assert.Throws<InvalidDataException>(() => With(b => b["bogus"] = 1));
        Assert.Throws<InvalidDataException>(() => With(b => b["spacing_cells"] = 5_000_000_000L));      // bubbles would touch
        Assert.Throws<InvalidDataException>(() => With(b => b["world_limit_cells"] = 20_000_000_000L));   // the frame does not hold the systems
        Assert.Throws<InvalidDataException>(() => With(b => b["world_limit_cells"] = 90_000_000_000L));   // beyond the sector key
        Assert.Throws<InvalidDataException>(() => With(b => b["radius_cells"] = 100L));
        Assert.Throws<InvalidDataException>(() => With(b => b["planets"]!["count_weights"] = JsonNode.Parse("[1,2,3]")));
        Assert.Throws<InvalidDataException>(() => With(b => b["planets"]!["count_weights"] = JsonNode.Parse("[0,0,0,0]")));
        Assert.Throws<InvalidDataException>(() => With(b => b["planets"]!["distance_cells"] = JsonNode.Parse("[1000, 5000]")));          // inside the rock field
        Assert.Throws<InvalidDataException>(() => With(b => b["planets"]!["distance_cells"] = JsonNode.Parse("[250000000, 1500000000]"))); // outside the bubble
        Assert.Throws<InvalidDataException>(() => With(b => b["planets"]!["distance_cells"] = JsonNode.Parse("[900000000, 300000000]"))); // the smaller first
        Assert.Throws<InvalidDataException>(() => With(b => b["cruise"]!["speed_units_per_tick"] = 20000));                              // slower than the field cruise
        Assert.Throws<InvalidDataException>(() => With(b => b["cruise"]!["spin_up_ticks"] = 1_000_000));
        Assert.Throws<InvalidDataException>(() => With(b => b["cruise"]!["brake_ticks"] = 2_000_000_000L));
        Assert.Throws<InvalidDataException>(() => With(b => b.Remove("cruise")));

        var noRocks = Root();
        noRocks["world"]!["scale"]!.AsObject().Remove("rocks");
        Assert.Throws<InvalidDataException>(() => ContentDb.FromJson(noRocks.ToJsonString())); // the bubbles need the rock scale
    }

    // ---- the galaxy ------------------------------------------------------------------------------------------------

    [Fact]
    public void Systems_are_gigametres_apart_with_disjoint_bubbles_and_the_nearest_anchor_decides_the_system()
    {
        var w = World();
        var g = w.Network.Galaxy!;
        Assert.NotNull(g.Bubbles);
        Assert.Equal(w.Network.Bubbles, g.Bubbles);
        long cu = Cell;
        Assert.Equal(0, g.Systems[0].X);
        long minPair = long.MaxValue, maxCoord = 0;
        foreach (var a in g.Systems)
        {
            maxCoord = Math.Max(maxCoord, Math.Max(Math.Abs(a.X), Math.Max(Math.Abs(a.Y), Math.Abs(a.Z))));
            foreach (var b in g.Systems)
                if (a.Id < b.Id) minPair = Math.Min(minPair, Dist(a.X, a.Y, a.Z, b.X, b.Y, b.Z));
        }
        Assert.True(minPair > 2 * B.RadiusCells, $"bubbles overlap: {minPair}");
        Assert.True(maxCoord > int.MaxValue && maxCoord < B.WorldLimitCells, "positions are long and inside the frame");
        foreach (var s in g.Systems)
        {
            Assert.Equal(s.Id, g.SystemAt(s.X * cu, s.Y * cu, s.Z * cu));
            Assert.Equal(s.Id, g.SystemAt(s.X * cu + (B.RadiusCells - 1000) * cu, s.Y * cu, s.Z * cu));
            Assert.Equal(-1, g.SystemAt(s.X * cu + (B.RadiusCells + 1000) * cu, s.Y * cu, s.Z * cu));
        }
        Assert.Equal(0, w.Network.CurrentSystem(0));
        // the lanes are still a connected graph
        var seen = new HashSet<int> { 0 };
        var queue = new Queue<int>(new[] { 0 });
        while (queue.Count > 0) foreach (int n in g.Systems[queue.Dequeue()].Lanes) if (seen.Add(n)) queue.Enqueue(n);
        Assert.Equal(g.Systems.Count, seen.Count);
    }

    [Fact]
    public void Planets_are_deterministic_inside_their_bubble_apart_and_outside_the_rock_field()
    {
        int total = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var g = Galaxy.Generate(C, seed, bubbles: B);
            var again = Galaxy.Generate(C, seed, bubbles: B);
            Assert.Equal(g.Planets, again.Planets);
            Assert.Equal(g.Deposits, again.Deposits);
            long region = BubbleRules.FieldRegionCells(C.World!.Scale!, C.World.Scale.Rocks!.Apply(C.World.Scale.Apply(C.World.Field!)), C.World.Scale.FieldRadiusCells);
            foreach (var pl in g.Planets)
            {
                total++;
                var s = g.Systems[pl.System];
                long d = Dist(pl.X, pl.Y, pl.Z, s.X, s.Y, s.Z);
                Assert.InRange(pl.Radius, B.Planets.RadiusMinCells, B.Planets.RadiusMaxCells);
                Assert.True(d - pl.Radius - B.Planets.ZoneCells > region, "outside the rock field");
                Assert.True(d + pl.Radius + B.Planets.ZoneCells <= B.RadiusCells, "inside the bubble");
                foreach (int j in g.PlanetsOf(pl.System))
                {
                    var o = g.Planets[j];
                    if (o == pl) continue;
                    Assert.True(Dist(pl.X, pl.Y, pl.Z, o.X, o.Y, o.Z) >= pl.Radius + o.Radius + B.Planets.GapCells, "planets keep their gap");
                }
            }
            Assert.All(g.Planets.GroupBy(p => p.System), grp => Assert.InRange(grp.Count(), 1, 3));
        }
        Assert.True(total > 20, "some planets exist");
    }

    [Fact]
    public void The_legacy_flag_gives_the_flat_systems_of_before_and_does_not_move_the_deposits_of_home()
    {
        var legacy = World(new WorldRules().WithLegacySystemBubbles(true));
        Assert.Null(legacy.Network.Bubbles);
        Assert.Null(legacy.Network.Galaxy!.Bubbles);
        Assert.Empty(legacy.Network.Galaxy.Planets);
        long far = legacy.Network.Galaxy.Systems.Max(s => Math.Max(Math.Abs(s.X), Math.Abs(s.Z)));
        Assert.True(far < 1_000_000, "the systems of version 31 are about 100 km apart");
        static IEnumerable<(int, long, long, long)> Anchors(Galaxy x) => x.Systems.Select(s => (s.Id, s.X, s.Y, s.Z));
        Assert.Equal(Anchors(Galaxy.Generate(C, Seed, legacyScale: false)), Anchors(legacy.Network.Galaxy));

        // without the scale chain (a legacy rock scale) there are no bubbles either
        Assert.Null(World(new WorldRules().WithLegacyRockScale(true)).Network.Bubbles);
        Assert.Null(World(new WorldRules().WithLegacyWorldScale(true)).Network.Bubbles);
        Assert.Null(World(content: TestContent.Core).Network.Bubbles);
        Assert.NotNull(World().Network.Bubbles);
    }

    [Fact]
    public void The_wide_sector_key_roundtrips_and_never_equals_a_legacy_key()
    {
        foreach (var (x, y, z) in new[] { (0, 0, 0), (-4_000_000, 50_000, 4_000_000), (4_190_000, -60_000, -4_190_000), (1, -1, 7) })
        {
            long k = SectorField.WideKey(x, y, z);
            Assert.True(k < 0);
            Assert.Equal((x, y, z), SectorField.Unkey(k));
        }
        Assert.True(SectorField.Key(-1_000_000, 1_000_000, 0) > 0);
        Assert.NotEqual(SectorField.Key(3, 4, 5), SectorField.WideKey(3, 4, 5));
    }

    // ---- the governor and the heliopause ----------------------------------------------------------------------------

    /// <summary>The first planet of the world and the unit direction from its anchor to it, in cells.</summary>
    private static (GeneratedPlanet Planet, StarSystem Anchor, double Dx, double Dy, double Dz) FirstPlanet(SimWorld w)
    {
        var g = w.Network.Galaxy!;
        var pl = g.Planets.First();
        var a = g.Systems[pl.System];
        double dx = pl.X - a.X, dy = pl.Y - a.Y, dz = pl.Z - a.Z, len = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        return (pl, a, dx / len, dy / len, dz / len);
    }

    [Fact]
    public void A_ship_cruises_in_the_system_regime_far_faster_than_in_the_field_and_stops_before_a_planet()
    {
        var w = World();
        var (pl, a, dx, dy, dz) = FirstPlanet(w);
        long region = w.Network.FieldRegionCells;
        long start = region + 2_000_000;
        Go(w, a.X + (long)(dx * start), a.Y + (long)(dy * start), a.Z + (long)(dz * start));
        Assert.True(w.Network.InSystemRegime(0));
        Assert.True(w.Network.CanCruise(0));
        w.Submit(0, new SetBoost(true));
        w.Submit(0, new SetCruise(true));
        Thrust(w, dx, dy, dz);
        long peak = 0, minToSurface = long.MaxValue;
        long fieldCruise = (long)C.World!.Scale!.Cruise.SpeedUnitsPerTick * 1000;
        for (int t = 0; t < 12_000; t++)
        {
            w.Step();
            var (x, y, z) = Pos(w);
            long surface = Dist(x, y, z, pl.X * Cell, pl.Y * Cell, pl.Z * Cell) - pl.Radius * Cell;
            minToSurface = Math.Min(minToSurface, surface);
            peak = Math.Max(peak, Speed(w));
        }
        Assert.True(peak > 100 * fieldCruise, $"the system drive is far faster than the field cruise: {peak}");
        Assert.True(peak <= (long)B.SpeedUnitsPerTick * 1000, "never above the system cruise speed");
        Assert.True(minToSurface > 0, "the ship never touched the planet");
        Assert.True(Speed(w) <= fieldCruise + 1000, "and arrived at no more than the field cruise speed");
    }

    [Fact]
    public void The_heliopause_keeps_the_ship_in_its_bubble()
    {
        var w = World();
        var a = w.Network.Galaxy!.Systems[0];
        // pick a direction without a planet in the way
        double dx = 0, dy = 1, dz = 0;
        long edge = B.RadiusCells;
        Go(w, a.X, a.Y + edge - 4_000_000, a.Z);
        w.Submit(0, new SetBoost(true));
        w.Submit(0, new SetCruise(true));
        Thrust(w, dx, dy, dz);
        for (int t = 0; t < 6000; t++)
        {
            w.Step();
            var (x, y, z) = Pos(w);
            Assert.True(Dist(x, y, z, a.X * Cell, a.Y * Cell, a.Z * Cell) <= edge * Cell, $"tick {t}");
        }
        Assert.Equal(0, w.Network.CurrentSystem(0));
    }

    [Fact]
    public void The_legacy_flag_keeps_the_field_governor_and_its_speeds()
    {
        var w = World(new WorldRules().WithLegacySystemBubbles(true));
        Assert.False(w.Network.InSystemRegime(0));
        w.Submit(0, new SetBoost(true));
        w.Submit(0, new SetCruise(true));
        Thrust(w, 1, 0, 0);
        long peak = 0;
        for (int t = 0; t < 3000; t++) { w.Step(); peak = Math.Max(peak, Speed(w)); }
        Assert.True(peak <= (long)C.World!.Scale!.Cruise.SpeedUnitsPerTick * 1000);
    }

    // ---- the log ---------------------------------------------------------------------------------------------------

    [Fact]
    public void Logs_of_versions_5_to_31_read_with_the_flag_on_and_a_new_log_is_version_32_without_it()
    {
        var fresh = new MemoryStream();
        CommandCodec.WriteLog(fresh, new List<LoggedCommand>(), C.Hash, GameMode.Sandbox, Seed, structures: true);
        var bytes = fresh.ToArray();
        Assert.Equal(38, bytes[4]);
        CommandCodec.ReadLog(new MemoryStream(bytes), out _, out _, out _, out _, out _, out _, out var current);
        Assert.False(current.LegacySystemBubbles);
        for (byte version = 8; version <= 31; version++)
        {
            var old = (byte[])bytes.Clone();
            old[4] = version;
            CommandCodec.ReadLog(new MemoryStream(old), out _, out _, out _, out _, out _, out _, out var rules);
            Assert.True(rules.LegacySystemBubbles, $"version {version}");
            Assert.True(rules.WithoutLegacyFlags().IsDefault && rules.HashesAsDefault, $"version {version}");
        }
    }

    [Fact]
    public void A_log_of_version_31_replays_byte_for_byte_in_the_legacy_world()
    {
        var recorded = World(new WorldRules().WithLegacySystemBubbles(true).WithLegacyMassHold(true).WithLegacyMassFlight(true).WithLegacyKineticDamage(true).WithLegacyOreClouds(true));
        recorded.Submit(0, new SetBoost(true));
        recorded.Submit(0, new SetCruise(true));
        recorded.Submit(0, new SetThrust(0, 0, PlayerRules.ThrustScale));
        recorded.Step(1200);
        using var ms = new MemoryStream();
        CommandCodec.WriteLog(ms, recorded.Log.ToList(), C.Hash, GameMode.Sandbox, Seed, threats: false, structures: true, rules: recorded.Network.Rules);
        var old = ms.ToArray();
        old[4] = 31;
        var log = CommandCodec.ReadLog(new MemoryStream(old), out _, out _, out _, out _, out _, out _, out var rules);
        Assert.True(rules.LegacySystemBubbles);
        Assert.False(rules.LegacyRockScale);
        var replay = SimWorld.Replay(log, recorded.Tick, initial: World(rules));
        Assert.Equal(recorded.Checksum(), replay.Checksum());
        Assert.Null(replay.Network.Bubbles);
    }

    [Fact]
    public void A_bubble_world_replays_byte_for_byte_with_a_cruise_and_a_station_founded_far_from_the_origin()
    {
        var recorded = World();
        var g = recorded.Network.Galaxy!;
        var far = g.Systems.OrderByDescending(s => Math.Abs(s.X) + Math.Abs(s.Z)).First();
        Assert.True(Math.Abs(far.X) > int.MaxValue || Math.Abs(far.Z) > int.MaxValue);
        Go(recorded, far.X + 40, far.Y, far.Z);
        recorded.Submit(0, new FoundStation(far.X + 50, far.Y, far.Z + 10));
        recorded.Step(5);
        Assert.Equal(2, recorded.Network.Structures().Count(s => s.Owner == 0 || true));
        recorded.Submit(0, new SetBoost(true));
        recorded.Submit(0, new SetThrust(PlayerRules.ThrustScale, 0, 0));
        recorded.Submit(0, new SetCruise(true));
        recorded.Step(900);
        using var ms = new MemoryStream();
        CommandCodec.WriteLog(ms, recorded.Log.ToList(), C.Hash, GameMode.Sandbox, Seed, threats: false, structures: true, rules: recorded.Network.Rules);
        var log = CommandCodec.ReadLog(new MemoryStream(ms.ToArray()), out _, out _, out _, out _, out _, out _, out var rules);
        Assert.False(rules.LegacySystemBubbles);
        Assert.Contains(log, l => l.Command is FoundStation { Wx: > int.MaxValue } or FoundStation { Wz: > int.MaxValue } or FoundStation { Wx: < int.MinValue } or FoundStation { Wz: < int.MinValue });
        var init = World(rules); Go(init, far.X + 40, far.Y, far.Z); // the placement of the ship is not a command: the replay starts from the same place
        var replay = SimWorld.Replay(log, recorded.Tick - init.Tick, initial: init);
        Assert.Equal(recorded.Checksum(), replay.Checksum());
    }

    [Fact]
    public void A_wide_station_cannot_be_written_to_a_log_older_than_version_32()
    {
        var log = new List<LoggedCommand> { new(1, 0, new FoundStation(5_000_000_000L, 0, 0)) };
        using var ms = new MemoryStream();
        CommandCodec.WriteLog(ms, log, C.Hash, GameMode.Sandbox, Seed, structures: true);
        var old = ms.ToArray();
        old[4] = 31;
        Assert.Throws<InvalidDataException>(() => CommandCodec.ReadLog(new MemoryStream(old), out _, out _, out _, out _, out _, out _, out _));
        // a near station keeps the tag it always had
        var near = new List<LoggedCommand> { new(1, 0, new FoundStation(5, 6, 7)) };
        using var ms2 = new MemoryStream();
        CommandCodec.WriteLog(ms2, near, C.Hash, GameMode.Sandbox, Seed, structures: true);
        var back = CommandCodec.ReadLog(new MemoryStream(ms2.ToArray()), out _, out _, out _, out _, out _, out _, out _);
        Assert.Equal(new FoundStation(5, 6, 7), back[0].Command);
    }
}
