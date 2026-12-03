using System.Linq;
using Starfoundry.Sim;
using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

/// <summary>The research tree is placed for the room it has, so it does not scroll, and its lines never run through a node.</summary>
public class ResearchTreeFitTests
{
    private static IReadOnlyList<ResearchEntry> Entries() => ResearchView.Build(TestContent.Core, new BeltNetwork(TestContent.Core), 0);

    /// <summary>The box the research panel gives the tree at the logical sizes of the game (1280x720 for 16:9, 1280x750 for 1024x600, 1280x960 for 4:3).</summary>
    private static (float Width, float Height) Room(float viewportWidth, float viewportHeight)
    {
        var page = ComputerLayout.Compute(viewportWidth, viewportHeight, 430f, 54f, ComputerLayout.KeyReserve(viewportHeight)).Page;
        return (page.Width - ComputerLayout.ResearchDetailWidth(page.Width) - 40f, page.Height - 126f); // paddings, the head, the rule and the delivery hint
    }

    [Theory]
    [InlineData(1280f, 720f)]
    [InlineData(1280f, 750f)]
    [InlineData(1280f, 960f)]
    [InlineData(1920f, 1080f)]
    [InlineData(2560f, 1080f)]
    public void TheWholeTreeFitsItsRoom(float w, float h)
    {
        var (width, height) = Room(w, h);
        var fit = ResearchTreeLayout.Fit(Entries(), width, height);
        Assert.True(fit.Fits, $"{fit.Width}x{fit.Height} in {width}x{height}");
        Assert.True(fit.Width <= width && fit.Height <= height);
        Assert.Equal(Entries().Count, fit.Nodes.Count);
    }

    [Fact]
    public void AnUnlimitedRoomKeepsOneColumnPerDepthAtFullSize()
    {
        var entries = Entries();
        var fit = ResearchTreeLayout.Fit(entries, 0f, 0f);
        Assert.Equal(ResearchTreeLayout.Styles[0], fit.Style);
        var plain = ResearchTreeLayout.Layout(entries).ToDictionary(s => s.Index);
        foreach (var n in fit.Nodes) Assert.Equal(plain[n.Slot.Index].Column, n.Slot.Column);
    }

    [Theory]
    [InlineData(690f, 366f)]
    [InlineData(760f, 600f)]
    [InlineData(1200f, 400f)]
    [InlineData(100f, 100f)]
    public void NodesStayApartAndRightOfWhatTheyRequire(float width, float height)
    {
        var entries = Entries();
        var fit = ResearchTreeLayout.Fit(entries, width, height);
        var byIndex = fit.Nodes.ToDictionary(n => n.Slot.Index);
        foreach (var e in entries)
            foreach (var r in e.Requires)
                Assert.True(byIndex[e.Index].X >= byIndex[r.Index].X + fit.Style.Node, $"{e.Id} is not right of its requirement");
        for (int i = 0; i < fit.Nodes.Count; i++)
        {
            var a = fit.Nodes[i];
            Assert.True(a.X >= 0f && a.Y >= 0f && a.X + fit.Style.Node <= fit.Width + 0.01f && a.Y + fit.Style.Node <= fit.Height + 0.01f);
            for (int j = i + 1; j < fit.Nodes.Count; j++)
            {
                var b = fit.Nodes[j];
                Assert.False(Math.Abs(a.X - b.X) < fit.Style.Node && Math.Abs(a.Y - b.Y) < fit.Style.Node, "two nodes overlap");
            }
        }
    }

    [Theory]
    [InlineData(690f, 366f)]
    [InlineData(760f, 600f)]
    [InlineData(0f, 0f)]
    [InlineData(100f, 100f)]
    public void NoLineRunsThroughANode(float width, float height)
    {
        var entries = Entries();
        var fit = ResearchTreeLayout.Fit(entries, width, height);
        var byIndex = fit.Nodes.ToDictionary(n => n.Slot.Index);
        float size = fit.Style.Node;
        foreach (var e in entries)
            foreach (var r in e.Requires)
            {
                var line = ResearchTreeLayout.Route(fit, byIndex[r.Index], byIndex[e.Index]);
                Assert.Equal(byIndex[r.Index].X + size, line[0].X, 0.01);
                Assert.Equal(byIndex[e.Index].X, line[^1].X, 0.01);
                for (int i = 1; i < line.Count; i++)
                {
                    var (p, q) = (line[i - 1], line[i]);
                    Assert.True(Math.Abs(p.X - q.X) < 0.01f || Math.Abs(p.Y - q.Y) < 0.01f, "a slanted piece");
                    foreach (var n in fit.Nodes)
                    {
                        bool crosses = Math.Max(p.X, q.X) > n.X + 0.01f && Math.Min(p.X, q.X) < n.X + size - 0.01f
                            && Math.Max(p.Y, q.Y) > n.Y + 0.01f && Math.Min(p.Y, q.Y) < n.Y + size - 0.01f;
                        Assert.False(crosses, $"the line {r.Index} to {e.Index} runs through node {n.Slot.Index}");
                    }
                }
            }
    }

    [Fact]
    public void ARoomTooSmallForAnyLookSaysSo() => Assert.False(ResearchTreeLayout.Fit(Entries(), 100f, 100f).Fits);

    [Fact]
    public void AnEmptyTreeFits() => Assert.True(ResearchTreeLayout.Fit(Array.Empty<ResearchEntry>(), 100f, 100f).Fits);
}

/// <summary>The module palette of the ship editors: tabs that each fit without scrolling, a search and a grid of tiles.</summary>
public class ModulePaletteTests
{
    private static IReadOnlyList<PaletteEntry> All(StructureKind kind) =>
        ModulePaletteModel.Entries(ShipDesignEditor.Catalogue(TestContent.Core, kind), k => ModuleKindIds.MaxSpan(kind, k));

    [Theory]
    [InlineData(StructureKind.Ship)]
    [InlineData(StructureKind.Station)]
    public void EveryTileIsOnExactlyOneTab(StructureKind kind)
    {
        var entries = All(kind);
        var shown = ModulePaletteModel.Groups(entries).SelectMany(g => ModulePaletteModel.Shown(entries, g, "", _ => "")).ToList();
        Assert.Equal(entries.Count, shown.Count);
        Assert.Equal(entries.Count, shown.Distinct().Count());
    }

    /// <summary>The room under the search and the tabs: the 3D plan at 1280x720 (279 wide) and the classic designer (340 wide).</summary>
    [Theory]
    [InlineData(StructureKind.Ship, 279f, 250f)]
    [InlineData(StructureKind.Station, 279f, 250f)]
    [InlineData(StructureKind.Ship, 340f, 200f)]
    public void NoTabNeedsScrolling(StructureKind kind, float width, float height)
    {
        var entries = All(kind);
        foreach (var g in ModulePaletteModel.Groups(entries))
        {
            int count = ModulePaletteModel.Shown(entries, g, "", _ => "").Count;
            var grid = ModulePaletteModel.Grid(width, count, height);
            Assert.True(ModulePaletteModel.Height(grid, count) <= height, $"{g}: {count} tiles need {ModulePaletteModel.Height(grid, count)}");
        }
    }

    [Fact]
    public void LargeSizesHaveTheirOwnTab()
    {
        var entries = All(StructureKind.Station);
        Assert.Contains(ModuleGroup.Large, ModulePaletteModel.Groups(entries));
        Assert.All(ModulePaletteModel.Shown(entries, ModuleGroup.Large, "", _ => ""), e => Assert.True(e.Size > 1));
        Assert.DoesNotContain(ModuleGroup.Large, ModulePaletteModel.Groups(ModulePaletteModel.Entries(ShipDesignEditor.Catalogue(TestContent.Core))));
    }

    [Theory]
    [InlineData("laser", "Láser de minería", true)]
    [InlineData("CANON", "Cañón pesado", true)]
    [InlineData("cañón pes", "Cañón pesado", true)]
    [InlineData("pesado canon", "Cañón pesado", true)]
    [InlineData("  ", "Casco", true)]
    [InlineData("casco", "Cañón", false)]
    [InlineData("laser mk3", "Láser de minería Mk2", false)]
    public void TheSearchIgnoresCaseAndAccents(string query, string name, bool match) => Assert.Equal(match, ModulePaletteModel.Matches(query, name));

    [Fact]
    public void ASearchLooksThroughEveryTab()
    {
        var entries = All(StructureKind.Ship);
        var found = ModulePaletteModel.Shown(entries, ModuleGroup.Systems, "mk2", e => e.Kind.ToString());
        Assert.Contains(new PaletteEntry(ModuleKind.ReactorMk2), found);
        Assert.Contains(new PaletteEntry(ModuleKind.GunMk2), found);
        Assert.DoesNotContain(new PaletteEntry(ModuleKind.Gun), found);
    }

    [Theory]
    [InlineData(208f, 2, false)]
    [InlineData(279f, 2, true)]
    [InlineData(340f, 2, true)]
    [InlineData(400f, 3, true)]
    [InlineData(150f, 1, true)]
    public void TheGridFitsTheWidth(float width, int columns, bool costs)
    {
        var grid = ModulePaletteModel.Grid(width);
        Assert.Equal(columns, grid.Columns);
        Assert.Equal(costs, grid.ShowCosts);
        Assert.True(grid.Columns * grid.TileWidth + (grid.Columns - 1) * ModulePaletteModel.Gap <= width + 0.01f);
    }

    [Fact]
    public void CostIconsGiveWayWhenATabWouldNotFit()
    {
        Assert.True(ModulePaletteModel.Grid(279f, 8, 250f).ShowCosts);
        Assert.False(ModulePaletteModel.Grid(279f, 9, 250f).ShowCosts);
        Assert.True(ModulePaletteModel.Grid(279f, 30, 250f).ShowCosts); // it scrolls either way, so the costs stay
    }

    [Theory]
    [InlineData(500f, 290f, 3, 8, 33f)]
    [InlineData(500f, 900f, 3, 8, ComputerLayout.MaxCell)]
    [InlineData(200f, 200f, 12, 20, ComputerLayout.MinCell)]
    public void TheDesignerCellsFitTheGrid(float width, float height, int columns, int rows, float side) =>
        Assert.Equal(side, ComputerLayout.GridCell(width, height, columns, rows, 3f));
}
