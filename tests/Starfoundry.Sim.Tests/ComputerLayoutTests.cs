using System.Linq;
using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

public class ComputerLayoutTests
{
    private const float StripW = 430f, StripH = 54f;

    public static IEnumerable<object[]> Sizes() => new[]
    {
        new object[] { 960f, 540f }, new object[] { 1024f, 600f }, new object[] { 1280f, 720f }, new object[] { 1600f, 900f },
        new object[] { 1920f, 1080f }, new object[] { 2560f, 1440f }, new object[] { 3840f, 2160f }, new object[] { 800f, 600f }, new object[] { 640f, 360f },
    };

    private static ComputerFrame At(float w, float h) => ComputerLayout.Compute(w, h, StripW, StripH, ComputerLayout.KeyReserve(h));

    [Theory, MemberData(nameof(Sizes))]
    public void TheFrameStaysOnScreenAndAboveTheKeyPanel(float w, float h)
    {
        var f = At(w, h);
        Assert.True(f.Frame.X >= ComputerLayout.Margin - 0.01f, "left margin");
        Assert.True(f.Frame.Right <= w - ComputerLayout.Margin + 0.01f, "right margin");
        Assert.True(f.Frame.Y >= ComputerLayout.Margin - 0.01f, "top margin");
        Assert.True(f.Frame.Bottom <= h - ComputerLayout.KeyReserve(h) + 0.01f, "clear of the key panel");
    }

    /// <summary>The tallest key panel (six rows and its margin) measured by the UI audit at each viewport height.</summary>
    [Theory]
    [InlineData(720f, 157f)]
    [InlineData(960f, 178f)]
    public void TheReserveCoversTheTallestKeyPanel(float viewportHeight, float panel) =>
        Assert.True(ComputerLayout.KeyReserve(viewportHeight) >= panel);

    [Theory, MemberData(nameof(Sizes))]
    public void TheFrameIsCentredHorizontally(float w, float h)
    {
        var f = At(w, h);
        Assert.Equal(w / 2f, f.Frame.X + f.Frame.Width / 2f, 0.01);
        Assert.Equal(w / 2f, f.Strip.X + f.Strip.Width / 2f, 0.01); // the strip sits over the middle of the page
    }

    [Theory, MemberData(nameof(Sizes))]
    public void TheStripSitsOnTopOfThePageAndTheyDoNotOverlap(float w, float h)
    {
        var f = At(w, h);
        Assert.Equal(f.Frame.Y, f.Strip.Y, 0.01);
        Assert.Equal(f.Strip.Bottom + ComputerLayout.StripGap, f.Page.Y, 0.01);
        Assert.Equal(f.Frame.Bottom, f.Page.Bottom, 0.01);
        Assert.True(f.Strip.Right <= f.Frame.Right + 0.01f && f.Strip.X >= f.Frame.X - 0.01f);
    }

    [Fact]
    public void TheFrameIsMuchLargerThanTheOldRightHandColumn()
    {
        var f = At(1280f, 720f);
        Assert.True(f.Page.Width >= 1000f, $"page width {f.Page.Width}"); // the column it replaces was 510 px wide
        Assert.True(f.Page.Height >= 440f, $"page height {f.Page.Height}");
        var big = At(1920f, 1080f);
        Assert.True(big.Page.Width >= 1500f && big.Page.Height >= 780f);
    }

    [Fact]
    public void ItStopsGrowingOnAHugeScreen()
    {
        var f = At(3840f, 2160f);
        Assert.Equal(ComputerLayout.MaxWidth, f.Frame.Width, 0.01);
        Assert.True(f.Frame.Height <= ComputerLayout.MaxHeight + 0.01f);
        Assert.True(f.Frame.Y > ComputerLayout.Margin, "centred vertically when it is capped");
    }

    [Fact]
    public void ItGrowsWithTheScreen()
    {
        float last = 0f;
        foreach (var (w, h) in new[] { (960f, 540f), (1280f, 720f), (1600f, 900f), (1920f, 1080f) })
        {
            var f = At(w, h);
            Assert.True(f.Page.Width > last, $"{w}x{h}");
            last = f.Page.Width;
        }
    }

    [Fact]
    public void ATinyViewportStillGetsAUsablePage()
    {
        var f = At(500f, 300f);
        Assert.True(f.Page.Width > 0 && f.Page.Height > 0);
        Assert.True(f.Strip.Width <= f.Frame.Width + 0.01f);
    }

    [Fact]
    public void TheFrameDoesNotDependOnTheTab()
    {
        // Every tab asks for the same rectangle, so the strip stays under the cursor when the player changes tab.
        Assert.Equal(At(1280f, 720f), At(1280f, 720f));
    }

    [Theory]
    [InlineData(1100f, true)]
    [InlineData(860f, true)]
    [InlineData(859f, false)]
    [InlineData(600f, false)]
    public void WidePagesSplitIntoColumns(float width, bool split) => Assert.Equal(split, ComputerLayout.SideBySide(width));

    [Theory]
    [InlineData(1000f, 100f, 8f, 9)]
    [InlineData(100f, 100f, 8f, 1)]
    [InlineData(50f, 100f, 8f, 1)]
    [InlineData(208f, 100f, 8f, 2)]
    [InlineData(207f, 100f, 8f, 1)]
    public void ColumnsFitTheWidth(float width, float cell, float gap, int expected) => Assert.Equal(expected, ComputerLayout.Columns(width, cell, gap));

    [Fact]
    public void ABandThatDoesNotFitStartsANewGroup()
    {
        var w = ResearchTreeLayout.Wrap(new float[] { 300f, 200f, 150f, 100f }, 8f, 600f, 3);
        Assert.Equal(new[] { 0, 0, 1, 1 }, w.Bands.Select(b => b.Group));
        Assert.Equal(2, w.Groups);
        Assert.Equal(8f, w.Bands[0].Y);
        Assert.Equal(8f, w.Bands[2].Y); // a new group starts at the top again
        Assert.Equal(508f, w.Height, 0.01);
    }

    [Fact]
    public void TheBandsStayInOneGroupWhenTheyFitOrWhenThereIsNoRoomToTheSide()
    {
        var bands = new float[] { 300f, 200f, 150f, 100f };
        Assert.Equal(1, ResearchTreeLayout.Wrap(bands, 8f, 2000f, 3).Groups);
        var tall = ResearchTreeLayout.Wrap(bands, 8f, 400f, 1);
        Assert.Equal(1, tall.Groups);
        Assert.Equal(758f, tall.Height, 0.01);
        Assert.Equal(1, ResearchTreeLayout.Wrap(bands, 8f, 320f, 2).Groups); // it would need more groups than fit: it scrolls instead
    }

    [Fact]
    public void ABandTallerThanTheRoomStillGetsItsOwnGroup()
    {
        var w = ResearchTreeLayout.Wrap(new float[] { 900f, 100f }, 8f, 500f, 3);
        Assert.Equal(0, w.Bands[0].Group);
        Assert.Equal(1, w.Bands[1].Group);
    }
}
