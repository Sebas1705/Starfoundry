using Starfoundry.Ui;
using Xunit;

namespace Starfoundry.Sim.Tests;

public class ComputerKeysTests
{
    [Fact]
    public void EveryComputerTabHasItsOwnDirectKeyWithNoConflict()
    {
        var keys = new HashSet<string>();
        foreach (var tab in ShipComputerTabs.All)
        {
            var action = InputActions.All.Single(a => a.Id == ShipComputerTabs.ActionId(tab));
            Assert.Single(action.Keys);
            Assert.True(keys.Add(action.Keys[0]), $"{tab}: {action.Keys[0]} is used twice");
            Assert.Equal(tab, ShipComputerTabs.FromAction(action.Id));
            Assert.True(KeyRules.IsRebindable(action), action.Id);
        }
        Assert.Equal(new[] { "B", "I", "M" }, new[] { ComputerTab.Build, ComputerTab.Inventory, ComputerTab.Map }.Select(t => InputActions.Primary(ShipComputerTabs.ActionId(t))));
    }

    [Fact]
    public void NoDefaultKeyIsSharedByTwoActionsThatCanBeActiveTogether()
    {
        foreach (var set in InputActions.ActiveSets())
        {
            var seen = new Dictionary<string, string>();
            foreach (var a in InputActions.All.Where(a => (a.Contexts & set) != 0))
                foreach (var k in a.Keys.Where(k => k != KeyRules.Unbound))
                    if (seen.TryGetValue(k, out var other) && other != a.Id) Assert.Fail($"{k} is used by {other} and {a.Id} in {set}");
                    else seen[k] = a.Id;
        }
    }

    [Fact]
    public void ADirectKeyOpensItsTabInEveryContextThatCanHoldTheComputer()
    {
        foreach (var set in InputActions.ActiveSets().Where(s => s != InputContext.Blueprint && s != InputContext.Menu))
            foreach (var tab in ShipComputerTabs.All)
                Assert.Equal(ShipComputerTabs.ActionId(tab), InputActions.Find(InputActions.Primary(ShipComputerTabs.ActionId(tab)), set)?.Id);
    }

    [Fact]
    public void TheKeyCapFallsBackToTheTabNumberWhenTheKeyIsCleared()
    {
        var ed = new KeyBindingEditor(live: true);
        try
        {
            Assert.Equal("I", ShipComputerTabs.KeyCap(ComputerTab.Inventory));
            ed.Clear("openInventory", 0);
            Assert.Equal(((int)ComputerTab.Inventory + 1).ToString(), ShipComputerTabs.KeyCap(ComputerTab.Inventory));
        }
        finally { ed.ResetAll(); InputActions.SetOverrides(null); }
    }

    [Fact]
    public void FromActionIgnoresOtherActions() => Assert.Null(ShipComputerTabs.FromAction("scan"));

    [Fact]
    public void EveryNewTextExistsInBothLanguages()
    {
        var before = Loc.Lang;
        try
        {
            foreach (var lang in new[] { Language.Es, Language.En })
            {
                Loc.Lang = lang;
                foreach (var tab in ShipComputerTabs.All)
                {
                    string id = ShipComputerTabs.ActionId(tab);
                    foreach (var key in new[] { $"act.{id}.name", $"act.{id}.hint", ShipComputerTabs.NameKey(tab) })
                        Assert.DoesNotContain("⟦", Loc.T(key));
                }
                Assert.DoesNotContain("⟦", Loc.T("computer.tab.number", "5"));
            }
        }
        finally { Loc.Lang = before; }
    }

    [Fact]
    public void TheSitRowOnlyShowsNextToTheSeat()
    {
        var walking = new KeyState { Standing = true, CanWalk = true };
        Assert.DoesNotContain("interact", KeyHints.For(walking).Last().Rows.Select(r => r.Id));
        Assert.DoesNotContain("interact", KeyHints.For(walking with { Interact = HintInteract.SitFar }).Last().Rows.Select(r => r.Id));
        Assert.Contains("interact", KeyHints.For(walking with { Interact = HintInteract.Sit }).Last().Rows.Select(r => r.Id));
    }

    [Fact]
    public void TheNoFuelTextsSayWhatHappensAndWhatToDo()
    {
        var before = Loc.Lang;
        try
        {
            foreach (var lang in new[] { Language.Es, Language.En })
            {
                Loc.Lang = lang;
                string toast = Loc.T("toast.powerOut", PowerFormat.Percent(150));
                Assert.Contains("15", toast);
                Assert.DoesNotContain("{0}", toast);
                Assert.DoesNotContain("⟦", toast);
            }
        }
        finally { Loc.Lang = before; }
    }

    [Fact]
    public void StandingUpAndDockingNeverShareAKeyInAnyContext()
    {
        var interact = InputActions.Get("interact");
        var dock = InputActions.Get("dock");
        Assert.DoesNotContain(interact.Keys, k => dock.Keys.Contains(k)); // default keys differ
        Assert.Equal(new[] { "F" }, interact.Keys);
        Assert.Equal(new[] { "U" }, dock.Keys);
        // Docked and seated: F is the interact action (it stands up), U is the dock action (it undocks), whatever else is active.
        var seatedDocked = InputActions.Active(false, false, false, true);
        Assert.Equal("interact", InputActions.Find("F", seatedDocked)!.Id);
        Assert.Equal("dock", InputActions.Find("U", seatedDocked)!.Id);
        var tool = InputActions.Active(false, true, false, true);
        Assert.Equal("interact", InputActions.Find("F", tool)!.Id);
        Assert.Equal("dock", InputActions.Find("U", tool)!.Id);
        // Walking, F sits down again and U is not bound (a standing pilot cannot undock).
        var walkingDocked = InputActions.Active(false, false, true, true);
        Assert.Equal("interact", InputActions.Find("F", walkingDocked)!.Id);
        Assert.Null(InputActions.Find("U", walkingDocked));
    }

    [Fact]
    public void RebindingTheDockKeyCannotTakeTheInteractKey()
    {
        var ed = new KeyBindingEditor(); // fresh defaults
        Assert.Equal(AssignKind.Conflict, ed.Preview("dock", 0, "F").Kind);
        Assert.Equal(AssignKind.Conflict, ed.Preview("interact", 0, "U").Kind);
    }

    [Fact]
    public void ARebindDockKeyStillWorksAndLeavesFStandingUp()
    {
        var ed = new KeyBindingEditor();
        Assert.Equal(AssignKind.Ok, ed.Assign("dock", 0, "L").Kind);
        Assert.Equal("L", ed.KeyAt("dock", 0));
        Assert.Equal("F", ed.KeyAt("interact", 0));
    }
}
