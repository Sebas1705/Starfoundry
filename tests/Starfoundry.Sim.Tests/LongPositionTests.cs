using Starfoundry.Sim;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0055: positions and velocities are 64-bit in the simulation, and nothing that fits 32 bits changes (encoding, hash, results).</summary>
public class LongPositionTests
{
    [Fact]
    public void Position_types_hold_values_beyond_32_bits()
    {
        const long far = 40_000_000_000L; // 8 Gm bubbles in cells, 4 x 8 Gm of frame
        var sys = new StarSystem(0, "x", far, -far, far / 2, 0, System.Array.Empty<int>());
        Assert.Equal(far, sys.X);
        Assert.Equal(-far, sys.Y);
        var info = new PlayerInfo(0, 0, -1, -1, false, 0, X: far * 240, Y: -far * 240, Z: 1, VelX: 80_000_000_000L);
        Assert.Equal(far * 240, info.X);
        Assert.Equal(80_000_000_000L, info.VelX);
        var shot = new ShotEvent(ShotKind.Ship, far, 0, 0, far + 1, 0, 0);
        Assert.Equal(far + 1, shot.ToX);
    }

    [Fact]
    public void ISqrt_is_exact_at_the_top_of_the_bubble_range()
    {
        // 3 x (1.5e9 m)^2 = 6.75e18, the largest square of a bubble (design section 5), is taken in metres and fits long.
        long d2 = 3L * 1_500_000_000L * 1_500_000_000L;
        long r = IntMath.ISqrt(d2);
        Assert.True(r * r <= d2 && (r + 1) * (r + 1) > d2);
        Assert.Equal(2_598_076_211L, r);
    }

    [Fact]
    public void The_log_still_stores_a_hand_position_in_32_bits_and_refuses_one_that_does_not_fit()
    {
        Assert.True(CommandCodec.IsWellFormed(new DropItems(ContainerRef.Person, 0, 1, int.MaxValue, int.MinValue, 5)));
        Assert.False(CommandCodec.IsWellFormed(new DropItems(ContainerRef.Person, 0, 1, int.MaxValue + 1L, 0, 0)));
        Assert.True(CommandCodec.IsWellFormed(new PickUp(1, false, 1, 2, 3)));
        Assert.False(CommandCodec.IsWellFormed(new PickUp(1, false, 0, long.MinValue, 0)));
    }
}
