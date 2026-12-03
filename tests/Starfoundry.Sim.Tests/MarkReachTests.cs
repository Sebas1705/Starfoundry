using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>ADR 0064, addendum: how far a HUD mark nobody asked for may reach.</summary>
public class MarkReachTests
{
    private const long Nav = 150_000, Region = 700_000, TenGigametres = 10_000_000_000;

    [Theory]
    [InlineData(MarkKind.Rock, Nav)]
    [InlineData(MarkKind.Home, Region)]
    [InlineData(MarkKind.Threat, Region)]
    public void EachKindHasItsHorizonAndItIsInclusive(MarkKind kind, long horizon)
    {
        Assert.Equal(horizon, MarkReach.Horizon(kind, Nav, Region));
        Assert.True(MarkReach.Shows(kind, 0, false, Nav, Region));
        Assert.True(MarkReach.Shows(kind, horizon, false, Nav, Region));
        Assert.False(MarkReach.Shows(kind, horizon + 1.0, false, Nav, Region));
        Assert.False(MarkReach.Shows(kind, TenGigametres, false, Nav, Region));
    }

    [Theory]
    [InlineData(MarkKind.Rock)]
    [InlineData(MarkKind.Home)]
    [InlineData(MarkKind.Threat)]
    public void WhatThePlayerMarkedHasNoLimit(MarkKind kind) => Assert.True(MarkReach.Shows(kind, TenGigametres, true, Nav, Region));

    [Fact]
    public void ABiggerAntennaWidensTheHomeMarksOnceItPassesTheRegion()
    {
        Assert.Equal(900_000, MarkReach.Horizon(MarkKind.Home, 900_000, Region));
        Assert.Equal(412_500, MarkReach.Horizon(MarkKind.Rock, 412_500, Region));
    }

    [Theory]
    [InlineData(MarkKind.Rock)]
    [InlineData(MarkKind.Home)]
    [InlineData(MarkKind.Threat)]
    public void AWorldWithoutSystemBubblesKeepsItsMarks(MarkKind kind)
    {
        Assert.True(MarkReach.Shows(kind, TenGigametres, false, 400, 0));
        Assert.True(MarkReach.Shows(kind, TenGigametres, false, long.MaxValue, 0));
    }

    [Fact]
    public void ADistanceThatIsNotANumberIsNotDrawn()
    {
        Assert.False(MarkReach.Shows(MarkKind.Rock, double.NaN, false, Nav, Region));
        Assert.False(MarkReach.Shows(MarkKind.Rock, double.NaN, false, Nav, 0));
        Assert.False(MarkReach.Shows(MarkKind.Rock, double.PositiveInfinity, false, Nav, Region));
    }

    [Fact]
    public void TheShippedWorldHidesAnythingASystemAway()
    {
        var w = SimWorld.CreateGalaxy(TestContent.CoreFloor, GameMode.Sandbox, 20261128UL, threats: false, stationRules: false, structures: true);
        var net = w.Network;
        long nav = net.NavRangeCells(0), region = net.FieldRegionCells;
        Assert.True(region > 0 && nav < long.MaxValue);
        var home = net.Galaxy!.Systems[0];
        foreach (var s in net.Galaxy.Systems)
        {
            if (s.Id == 0) continue;
            double d = Math.Sqrt(Math.Pow(s.X - home.X, 2) + Math.Pow(s.Y - home.Y, 2) + Math.Pow(s.Z - home.Z, 2));
            Assert.False(MarkReach.Shows(MarkKind.Home, d, false, nav, region), $"system {s.Id} at {d}");
            Assert.False(MarkReach.Shows(MarkKind.Rock, d, false, nav, region));
        }
    }
}
