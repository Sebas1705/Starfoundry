using Starfoundry.Sim;
using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0059: a station module wears one of four wall skins, chosen from its kind and place; the skin is client only and rides in the own-skin bits of the neighbour mask.</summary>
public class StationSkinTests
{
    [Fact]
    public void The_skin_is_a_pure_function_of_kind_and_place()
    {
        foreach (var kind in Enum.GetValues<ModuleKind>())
            for (int x = -3; x <= 3; x++) for (int y = -1; y <= 2; y++) for (int z = -3; z <= 3; z++)
            {
                int a = HullProfile.StationSkinOf(kind, x, y, z);
                Assert.Equal(a, HullProfile.StationSkinOf(kind, x, y, z));
                Assert.InRange(a, 0, HullProfile.StationSkinCount - 1);
            }
    }

    [Fact]
    public void The_core_and_the_dock_are_always_panelled()
    {
        for (int x = -6; x <= 6; x++) for (int z = -6; z <= 6; z++)
        {
            Assert.Equal(HullProfile.StationPanelled, HullProfile.StationSkinOf(ModuleKind.Core, x, 0, z));
            Assert.Equal(HullProfile.StationPanelled, HullProfile.StationSkinOf(ModuleKind.Dock, x, 1, z));
        }
    }

    [Fact]
    public void All_four_skins_appear_and_panelled_is_the_most_common_without_taking_everything()
    {
        var counts = new int[HullProfile.StationSkinCount];
        for (int x = -10; x < 10; x++) for (int z = -10; z < 10; z++) counts[HullProfile.StationSkinOf(ModuleKind.Hull, x, 0, z)]++;
        Assert.All(counts, c => Assert.True(c > 40, string.Join(",", counts))); // out of 400: each one is common enough to be seen on any station
        Assert.True(counts[HullProfile.StationPanelled] > counts[HullProfile.StationRibbed] && counts[HullProfile.StationPanelled] < 200, string.Join(",", counts));
        // a different kind in the same place can wear a different skin
        bool differs = false;
        for (int x = 0; x < 20 && !differs; x++) differs = HullProfile.StationSkinOf(ModuleKind.Hull, x, 0, 0) != HullProfile.StationSkinOf(ModuleKind.Cargo, x, 0, 0);
        Assert.True(differs);
    }

    [Fact]
    public void The_skin_bits_round_trip_and_never_touch_the_neighbour_bits()
    {
        for (int skin = 0; skin < HullProfile.StationSkinCount; skin++)
        {
            int bits = HullProfile.StationSkinBits(skin);
            Assert.Equal(skin, HullProfile.StationSkinOfMask(bits));
            Assert.Equal(0, bits & ~HullProfile.SkinMask);
            Assert.Equal(skin, HullProfile.StationSkinOfMask(0x00FFFFFF | bits)); // the low 24 bits (the sides and corners) do not move it
        }
        Assert.Equal(0, HullProfile.StationSkinOfMask(0));
    }
}
