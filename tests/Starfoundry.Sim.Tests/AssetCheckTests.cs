using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

public class AssetCheckTests
{
    [Theory]
    [InlineData(true, true, AssetState.Ok)]
    [InlineData(true, false, AssetState.Ok)] // a packed build holds only the imported copy
    [InlineData(false, true, AssetState.NotImported)]
    [InlineData(false, false, AssetState.Missing)]
    public void AnAssetIsLoadableNotImportedOrMissing(bool loadable, bool source, AssetState expected) =>
        Assert.Equal(expected, AssetCheck.Model(loadable, source));

    [Fact]
    public void AnUnimportedAssetSaysHowToImportIt()
    {
        string text = AssetCheck.Failure("assets/models/ship.glb", AssetState.NotImported);
        Assert.Contains("not imported", text);
        Assert.Contains(AssetCheck.ImportCommand, text);
        Assert.Contains("missing", AssetCheck.Failure("x.glb", AssetState.Missing));
        Assert.Equal("", AssetCheck.Failure("x.glb", AssetState.Ok));
    }
}
