using Starfoundry.Sim;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0066: a late wave never gets weaker: what does not fit under the enemy cap becomes hit points, and the heaviest types come first.</summary>
public class WaveStrengthTests
{
    private const ulong Seed = 20261204UL;
    private static readonly ContentDb C = TestContent.CoreFloor;

    private static SimWorld World(WorldRules? rules = null) =>
        SimWorld.CreateGalaxy(C, GameMode.Sandbox, Seed, threats: true, stationRules: false, structures: true, rules: rules);

    private static IReadOnlyList<EnemyInfo> SpawnWave(SimWorld w, int wave)
    {
        w.Network.ClearEnemies();
        w.Network.SetWaveNumber(0, wave);
        w.Network.ScheduleWave(0);
        w.Step(C.Threat!.WarningTicks);
        return w.Network.Enemies();
    }

    /// <summary>The hit points the content's wave table asks for, cap or no cap.</summary>
    private static long WantedHp(SimWorld w, int wave) => C.Waves.Sum(s =>
        (long)(wave < s.FromWave ? 0 : s.Base + s.PerWave * (wave - s.FromWave)) * w.Network.EnemyMaxHp(s.Enemy));

    [Fact]
    public void A_later_wave_is_never_weaker_than_an_earlier_one()
    {
        var w = World();
        long before = 0;
        for (int wave = 0; wave <= 90; wave++)
        {
            var enemies = SpawnWave(w, wave);
            long hp = enemies.Sum(e => (long)e.Hp);
            Assert.True(hp >= before, $"wave {wave} has {hp} hit points, the wave before had {before}");
            Assert.Equal(WantedHp(w, wave), hp);
            Assert.True(enemies.Count <= C.Threat!.MaxEnemies);
            before = hp;
        }
    }

    [Fact]
    public void A_legacy_world_still_loses_the_tail_of_a_capped_wave()
    {
        var w = World(new WorldRules().WithLegacyWaveStrength(true));
        long hp18 = SpawnWave(w, 18).Sum(e => (long)e.Hp);
        long hp60 = SpawnWave(w, 60).Sum(e => (long)e.Hp);
        Assert.True(hp60 < hp18);
        Assert.Equal(C.Threat!.MaxEnemies, w.Network.EnemyCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(9)]
    public void A_wave_under_the_cap_spawns_exactly_as_before(int wave)
    {
        var now = World();
        var before = World(new WorldRules().WithLegacyWaveStrength(true));
        var a = SpawnWave(now, wave);
        var b = SpawnWave(before, wave);
        Assert.True(a.Count < C.Threat!.MaxEnemies);
        Assert.Equal(b, a);
        Assert.Equal(before.Checksum(), now.Checksum());
    }

    [Fact]
    public void A_capped_wave_keeps_its_heaviest_enemies_and_makes_them_tougher()
    {
        var w = World();
        var enemies = SpawnWave(w, 60);
        Assert.Equal(C.Threat!.MaxEnemies, enemies.Count);
        int heaviest = C.Waves.Select(s => s.Enemy).Distinct().MaxBy(w.Network.EnemyMaxHp);
        long wanted = C.Waves.Where(s => s.Enemy == heaviest).Sum(s => (long)s.Base + s.PerWave * (60 - s.FromWave));
        Assert.Equal(Math.Min(wanted, C.Threat.MaxEnemies), enemies.Count(e => e.Type == heaviest));
        Assert.All(enemies, e => Assert.Equal(e.MaxHp, e.Hp));
        Assert.Contains(enemies, e => e.Hp > w.Network.EnemyMaxHp(e.Type));
        w.ValidateInvariants();
    }

    [Fact]
    public void A_very_late_wave_still_fits_the_cap_and_its_numbers()
    {
        var w = World();
        var enemies = SpawnWave(w, 5000);
        Assert.Equal(C.Threat!.MaxEnemies, enemies.Count);
        Assert.Equal(WantedHp(w, 5000), enemies.Sum(e => (long)e.Hp));
        w.ValidateInvariants();
    }

    [Fact]
    public void A_wave_forced_on_a_full_system_waits_for_room()
    {
        var w = World();
        SpawnWave(w, 60);
        long spawned = w.Network.WavesSpawned;
        w.Network.ScheduleWave(0);
        w.Step(C.Threat!.WarningTicks + 5);
        Assert.Equal(spawned, w.Network.WavesSpawned);
        w.Network.ClearEnemies();
        w.Step(2);
        Assert.Equal(spawned + 1, w.Network.WavesSpawned);
        w.ValidateInvariants();
    }
}
