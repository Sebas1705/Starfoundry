using Starfoundry.Sim;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0066: the first wave of a system comes after a longer grace and waits, up to a cap, for a loaded turret.</summary>
public class FirstWaveTests
{
    private const ulong Seed = 20261204UL;
    private static readonly ContentDb C = TestContent.CoreFloor;
    private static readonly int Smelter = C.MachineIndex("core:smelter");
    private static readonly int Turret = C.MachineIndex("core:turret");
    private static readonly int Hydrogen = C.ItemIndex("core:hydrogen");
    private static readonly ushort Ammo = (ushort)C.Machines[Turret].Turret!.AmmoItem;
    private static int Tps => Units.TicksPerSecond;

    /// <summary>A world with a loud ship: ten smelters, and reactors enough to keep a turret powered. No turret yet.</summary>
    private static SimWorld Loud(WorldRules? rules, out int ship)
    {
        var w = SimWorld.CreateGalaxy(C, GameMode.Sandbox, Seed, threats: true, stationRules: false, structures: true, rules: rules);
        var n = w.Network;
        n.EnsurePlayer(0);
        ship = n.CreateStructure(0, StructureKind.Ship, 0, 0, 0);
        n.AddStructureModuleUnchecked(ship, 0, 0, 0, ModuleKind.Cockpit);
        n.AddStructureModuleUnchecked(ship, 1, 0, 0, ModuleKind.Engine);
        n.AddStructureModuleUnchecked(ship, 2, 0, 0, ModuleKind.Workshop);
        n.AddStructureModuleUnchecked(ship, 3, 0, 0, ModuleKind.Cargo);
        for (int i = 0; i < 12; i++) n.AddStructureModuleUnchecked(ship, 4 + i, 0, 0, ModuleKind.Reactor);
        n.GiveItems(0, Hydrogen, 400);
        for (int i = 0; i < 10; i++) n.AddMachine(i, 5, 0, Smelter, -1, owner: 0, structure: ship);
        return w;
    }

    private static void AddLoadedTurret(SimWorld w, int ship)
    {
        var n = w.Network;
        int turret = n.AddMachine(8, 9, 0, Turret, -1, owner: 0, structure: ship);
        int belt = n.AddSegment(5, 9, 0, 1, 0, 0, 3, BeltTier.Mk2, ship);
        n.SetSource(belt, new[] { Ammo });
        n.ConnectToMachine(belt, turret);
        for (int i = 0; i < 20 * Tps && !n.HasLoadedTurret(0); i++) w.Step();
        Assert.True(n.HasLoadedTurret(0), "the turret never got its ammunition");
    }

    private static long WarningAt(SimWorld w, int max = 100_000)
    {
        for (int t = 0; t < max; t++)
        {
            w.Step();
            if (w.Network.GetSystemThreat(0).WarningRemaining >= 0) return w.Tick;
        }
        return -1;
    }

    [Fact]
    public void The_content_grace_is_eleven_and_a_half_minutes_and_the_hold_half_of_it()
    {
        Assert.Equal(690 * Tps, C.Threat!.FirstWaveGraceTicks);
        Assert.Equal(345 * Tps, Loud(null, out _).Network.FirstWaveHoldTicks);
        Assert.Equal(405 * Tps, Loud(WorldRules.Relaxed, out _).Network.FirstWaveHoldTicks);
        Assert.Equal(255 * Tps, Loud(WorldRules.Hard, out _).Network.FirstWaveHoldTicks);
        Assert.Equal(165 * Tps, Loud(WorldRules.Brutal, out _).Network.FirstWaveHoldTicks);
        Assert.Equal(0, Loud(new WorldRules { FirstWaveGraceSeconds = 0 }, out _).Network.FirstWaveHoldTicks);
        Assert.Equal(0, Loud(new WorldRules().WithLegacyFirstWave(true), out _).Network.FirstWaveHoldTicks);
    }

    [Fact]
    public void Without_a_loaded_turret_the_warning_is_held_for_the_cap_and_no_longer()
    {
        var w = Loud(null, out _);
        long at = WarningAt(w);
        Assert.InRange(at, 1035 * Tps, 1035 * Tps + 3);
        w.Network.ValidateInvariants();
    }

    [Fact]
    public void A_legacy_world_warns_when_the_grace_ends()
    {
        var w = Loud(new WorldRules().WithLegacyFirstWave(true), out _);
        long at = WarningAt(w);
        Assert.InRange(at, 690 * Tps, 690 * Tps + 3);
    }

    [Fact]
    public void A_loaded_turret_releases_a_held_warning_at_once()
    {
        var w = Loud(null, out int ship);
        w.Step(700 * Tps);
        Assert.Equal(-1, w.Network.GetSystemThreat(0).WarningRemaining);
        Assert.Equal(FirstWavePhase.Held, w.Network.GetFirstWave(0).Phase);
        AddLoadedTurret(w, ship);
        w.Step(2);
        Assert.True(w.Network.GetSystemThreat(0).WarningRemaining >= 0);
        Assert.Equal(FirstWavePhase.None, w.Network.GetFirstWave(0).Phase);
        w.Network.ValidateInvariants();
    }

    [Fact]
    public void A_loaded_turret_does_not_shorten_the_grace()
    {
        var w = Loud(null, out int ship);
        AddLoadedTurret(w, ship);
        long at = WarningAt(w);
        Assert.InRange(at, 690 * Tps, 690 * Tps + 20 * Tps);
    }

    [Fact]
    public void The_countdown_counts_down_to_the_wave_itself()
    {
        var w = Loud(null, out int ship);
        AddLoadedTurret(w, ship);
        w.Step(Tps);
        var first = w.Network.GetFirstWave(0);
        Assert.Equal(FirstWavePhase.Counting, first.Phase);
        w.Step(100 * Tps);
        var later = w.Network.GetFirstWave(0);
        Assert.Equal(first.TicksRemaining - 100 * Tps, later.TicksRemaining);
        w.Step(later.TicksRemaining - 1);
        Assert.Equal(0, w.Network.WavesSpawned);
        w.Step(3);
        Assert.Equal(1, w.Network.WavesSpawned);
    }

    [Fact]
    public void A_held_countdown_names_the_latest_moment_the_wave_can_arrive()
    {
        var w = Loud(null, out _);
        w.Step(700 * Tps);
        var held = w.Network.GetFirstWave(0);
        Assert.Equal(FirstWavePhase.Held, held.Phase);
        w.Step(held.TicksRemaining - 2);
        Assert.Equal(0, w.Network.WavesSpawned);
        w.Step(4);
        Assert.Equal(1, w.Network.WavesSpawned);
        Assert.Equal(FirstWavePhase.None, w.Network.GetFirstWave(0).Phase);
    }

    [Fact]
    public void A_quiet_system_has_no_countdown()
    {
        var w = SimWorld.CreateGalaxy(C, GameMode.Sandbox, Seed, threats: true, stationRules: false, structures: true);
        w.Step(10);
        Assert.Equal(default, w.Network.GetFirstWave(0));
    }

    [Fact]
    public void A_log_of_version_38_replays_byte_for_byte_without_the_hold()
    {
        var rules = new WorldRules().WithLegacyFirstWave(true).WithLegacyWaveStrength(true).WithLegacyDeath(true);
        var recorded = Loud(rules, out _);
        recorded.Submit(0, new SetThrust(0, 0, 0));
        recorded.Step(800 * Tps);
        Assert.Equal(1, recorded.Network.WavesSpawned);
        using var ms = new MemoryStream();
        CommandCodec.WriteLog(ms, recorded.Log.ToList(), C.Hash, GameMode.Sandbox, Seed, threats: true, structures: true, rules: recorded.Network.Rules);
        var old = ms.ToArray();
        old[4] = 38;
        var log = CommandCodec.ReadLog(new MemoryStream(old), out _, out _, out _, out _, out _, out _, out var read);
        Assert.True(read.LegacyFirstWave);
        Assert.True(read.LegacyWaveStrength);
        var replay = SimWorld.Replay(log, recorded.Tick, initial: Loud(read, out _));
        Assert.Equal(recorded.Checksum(), replay.Checksum());
    }

    [Fact]
    public void A_world_with_a_held_wave_replays_to_the_same_state()
    {
        var recorded = Loud(null, out _);
        recorded.Submit(0, new SetThrust(0, 0, 0));
        recorded.Step(1100 * Tps);
        Assert.Equal(1, recorded.Network.WavesSpawned);
        var replay = SimWorld.Replay(recorded.Log.ToList(), recorded.Tick, initial: Loud(null, out _));
        Assert.Equal(recorded.Checksum(), replay.Checksum());
        recorded.Network.ValidateInvariants();
    }
}
