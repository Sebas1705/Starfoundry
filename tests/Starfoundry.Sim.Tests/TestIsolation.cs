using System.Reflection;
using Starfoundry.Ui;
using Xunit;
using Xunit.Sdk;

[assembly: Starfoundry.Sim.Tests.IsolatedUiGlobals]

namespace Starfoundry.Sim.Tests;

/// <summary>
/// The interface language and the key overrides are process-wide in the game, and xunit runs test classes in parallel. Applied to the
/// whole assembly: every test gets its own copy at the defaults, so a test that switches to Spanish or rebinds a key cannot change what
/// another test reads at the same time.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class IsolatedUiGlobalsAttribute : BeforeAfterTestAttribute
{
    public override void Before(MethodInfo methodUnderTest) => UiGlobals.Isolate();

    public override void After(MethodInfo methodUnderTest) => UiGlobals.Release();
}

public class TestIsolationTests
{
    [Fact]
    public void EveryTestRunsOnItsOwnCopyOfTheInterfaceSettings()
    {
        Assert.True(UiGlobals.IsIsolated);
        Assert.Equal(Language.En, Loc.Lang);
        Assert.Equal("K", InputActions.Primary("scan"));
    }

    [Fact]
    public async Task TheCopyFollowsTheTestIntoItsTasksAndStaysOutOfOtherFlows()
    {
        Loc.Lang = Language.Es;
        InputActions.SetOverrides(new Dictionary<string, string[]> { ["scan"] = new[] { "L" } });
        Assert.Equal((Language.Es, "L"), await Task.Run(() => (Loc.Lang, InputActions.Primary("scan"))));
        Task<(Language, string)> elsewhere;
        using (ExecutionContext.SuppressFlow()) elsewhere = Task.Run(() => (Loc.Lang, InputActions.Primary("scan")));
        Assert.Equal((Language.En, "K"), await elsewhere);
    }
}
