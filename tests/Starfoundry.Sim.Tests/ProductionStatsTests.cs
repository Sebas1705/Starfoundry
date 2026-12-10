using Starfoundry.Sim;
using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

public class ProductionStatsTests
{
    private static readonly ContentDb C = TestContent.Core;
    private static readonly int Smelter = C.MachineIndex("core:smelter");
    private static readonly int Ore = C.ItemIndex("core:iron_ore");
    private static readonly int Ingot = C.ItemIndex("core:iron_ingot");
    private static readonly RecipeDef Smelt = C.Recipes.First(r => r.Machine == Smelter && r.Inputs.Any(i => i.Item == C.ItemIndex("core:iron_ore")));
    private const int Minute = 60 * Units.TicksPerSecond;

    private static SimWorld World() => new(C); // sandbox: no costs, locks or power

    private static int Ok(SimWorld w, Command c)
    {
        w.Submit(0, c);
        w.Step();
        var r = w.LastResults.Single();
        Assert.True(r.Ok, $"{c} was rejected: {r.Reject}");
        return r.CreatedMachines.Count > 0 ? r.CreatedMachines[0] : r.Created.Count > 0 ? r.Created[0] : -1;
    }

    /// <summary>A smelter fed ore by a source belt from the west, with nowhere for its ingots to go unless <paramref name="drain"/>.</summary>
    private static (SimWorld W, int Machine) Fed(bool drain)
    {
        var w = World();
        int m = Ok(w, new PlaceMachine(4, 0, 0, Smelter, Smelt.Index));
        int input = Ok(w, new PlaceSegment(0, 0, 0, Dir.PosX, 4, BeltTier.Mk1));
        Ok(w, new SetSource(input, new[] { (ushort)Ore }));
        Ok(w, new ConnectToMachine(input, m));
        if (drain)
        {
            int output = Ok(w, new PlaceSegment(5, 0, 0, Dir.PosX, 4, BeltTier.Mk1));
            Ok(w, new ConnectFromMachine(m, output));
            Ok(w, new SetSink(output));
        }
        return (w, m);
    }

    private static void Run(SimWorld w, ProductionTracker t, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            w.Step();
            t.Record(w.Network);
        }
    }

    [Fact]
    public void RatesAreWhatTheMachineMadeAndUsedPerMinute()
    {
        var (w, _) = Fed(drain: true);
        var t = new ProductionTracker();
        Run(w, t, Minute); // settle
        Run(w, t, 2 * Minute);
        var report = t.Report(StatsWindow.Minute);

        Assert.InRange(report.Ticks, Minute, Minute + ProductionTracker.TotalEvery);
        double nominal = MachineView.NominalPerMinute(Smelt.Outputs[0].Count, Smelt.TimeTicks);
        var ingot = report.Items.Single(r => r.Item == Ingot);
        Assert.InRange(ingot.Made, nominal * 0.9, nominal * 1.1);
        Assert.Equal(0, ingot.Used);
        var ore = report.Items.Single(r => r.Item == Ore);
        Assert.Equal(0, ore.Made);
        Assert.True(ore.Used > 0 && ore.Short);
        Assert.Equal(ore.Item, report.Items[0].Item); // what runs short is listed first
    }

    [Fact]
    public void ABlockedOutputAndAStarvedInputAreReportedWithTheirItem()
    {
        var (w, _) = Fed(drain: false);
        var t = new ProductionTracker();
        Run(w, t, 2 * Minute);
        var row = Assert.Single(t.Report(StatsWindow.Minute).Stalls);
        Assert.Equal((Smelter, StallState.OutputFull, Ingot, 1, 1), (row.Type, row.State, row.Item, row.Now, row.Total));
        Assert.Equal(1.0, row.Share, 3);

        var starved = World();
        int m = Ok(starved, new PlaceMachine(4, 0, 0, Smelter, Smelt.Index));
        Assert.Equal((StallState.NoBelt, Ore), ProductionTracker.Classify(starved.Network, starved.Network.GetMachineInfo(m)));
        int belt = Ok(starved, new PlaceSegment(0, 0, 0, Dir.PosX, 4, BeltTier.Mk1));
        Ok(starved, new ConnectToMachine(belt, m));
        Assert.Equal((StallState.MissingInput, Ore), ProductionTracker.Classify(starved.Network, starved.Network.GetMachineInfo(m)));
    }

    [Fact]
    public void AMachineWithNoRecipeIsOffAndACraftingOneIsWorking()
    {
        var w = World();
        int off = Ok(w, new PlaceMachine(4, 0, 0, Smelter, -1));
        Assert.Equal((StallState.Off, -1), ProductionTracker.Classify(w.Network, w.Network.GetMachineInfo(off)));

        var (fed, m) = Fed(drain: true);
        var t = new ProductionTracker();
        Run(fed, t, Minute);
        while (!fed.Network.GetMachineInfo(m).Crafting) fed.Step();
        Assert.Equal((StallState.Working, -1), ProductionTracker.Classify(fed.Network, fed.Network.GetMachineInfo(m)));
    }

    [Fact]
    public void TheShareOfTheWindowFollowsHowLongTheStallLasted()
    {
        var (w, m) = Fed(drain: false);
        var t = new ProductionTracker();
        Run(w, t, 5 * Minute); // blocked almost at once, for five minutes
        Ok(w, new SetRecipe(m, -1)); // and then switched off for half a minute
        t.Record(w.Network);
        Run(w, t, Minute / 2);

        var minute = t.Report(StatsWindow.Minute).Stalls;
        var off = minute.Single(r => r.State == StallState.Off);
        Assert.Equal(1, off.Now);
        Assert.InRange(off.Share, 0.45, 0.55);
        Assert.Equal(0, minute.Single(r => r.State == StallState.OutputFull).Now);
        Assert.InRange(t.Report(StatsWindow.FiveMinutes).Stalls.Single(r => r.State == StallState.Off).Share, 0.08, 0.12);
    }

    [Fact]
    public void AnotherWorldOrAJumpInTimeStartsTheHistoryAgain()
    {
        var (w, _) = Fed(drain: true);
        var t = new ProductionTracker();
        Run(w, t, Minute);
        w.Step();
        w.Step(); // two ticks without recording: as after a load
        t.Record(w.Network);
        Assert.Equal(0, t.Report(StatsWindow.Minute).Ticks);
        Assert.Empty(t.Report(StatsWindow.Minute).Items);

        var (other, _) = Fed(drain: true);
        Run(w, t, Minute);
        t.Record(other.Network);
        Assert.Equal(0, t.Report(StatsWindow.Minute).Ticks);
    }

    [Fact]
    public void NothingRecordedGivesAnEmptyReport() => Assert.Same(ProductionReport.Empty, new ProductionTracker().Report(StatsWindow.Minute));

    [Fact]
    public void UsedTotalsAreNotPartOfTheStateHashAndSurviveACopy()
    {
        var (w, _) = Fed(drain: true);
        w.Step(Minute);
        Assert.True(w.Network.UsedTotal(Ore) > 0);
        Assert.Equal(w.Network.UsedTotal(Ore), w.Network.Clone().UsedTotal(Ore));
        Assert.Equal(w.Network.Checksum(), w.Network.Clone().Checksum());
    }

    [Fact]
    public void BothListsTurnPagesTogetherAndAShortOneStaysOnItsLastPage()
    {
        Assert.Equal(1, ProductionView.Pages(0, 10, 0, 5));
        Assert.Equal(3, ProductionView.Pages(21, 10, 5, 5));
        Assert.Equal((20, 1), ProductionView.Slice(21, 10, 2));
        Assert.Equal((0, 5), ProductionView.Slice(5, 5, 2));
        Assert.Equal((0, 0), ProductionView.Slice(0, 5, 0));
        Assert.Equal(1, ProductionView.RowsFor(0f, ProductionView.ItemRow));
    }

    [Fact]
    public void FiguresReadInBothLanguages()
    {
        Assert.Equal("+12", ProductionView.Balance(12.2));
        Assert.Equal("0", ProductionView.Balance(0.01));
        Assert.Equal(1, ProductionView.Percent(0.001));
        Assert.Equal(100, ProductionView.Percent(1.0));
        Assert.Equal("45 s", ProductionView.Span(45 * Units.TicksPerSecond));
        Assert.StartsWith("1 min", ProductionView.Span(Minute));
        foreach (var state in Enum.GetValues<StallState>().Where(s => s != StallState.Working))
        {
            string key = ProductionView.ReasonKey(state);
            Assert.True(Loc.All.Any(p => p.Key == key && p.Value.Es.Length > 0 && p.Value.En.Length > 0), key);
        }
    }
}
