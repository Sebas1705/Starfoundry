using Godot;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>The Statistics tab of the ship computer (ADR 0075): the tracker that records after every step and the page that shows it.</summary>
public partial class Play
{
    private readonly ProductionTracker _production = new();
    private StatsPanel _statsPage = null!;
    private ProductionReport? _auditStats; // --ui-audit: made-up figures, so the page is checked full
    private int _statsFrame;

    private void BuildStatsPage()
    {
        _statsPage = new StatsPanel(ItemName, i => _content.Items[i].Id, MachineName);
        _uiRoot.AddChild(_statsPage);
    }

    private void ShowStatsPage()
    {
        _statsPage.Visible = true;
        _statsFrame = 0;
    }

    private void RefreshStatsPage() => _statsPage.Show(_auditStats ?? _production.Report(_statsPage.Window));

    /// <summary>Places the page in the computer's frame and refreshes it.</summary>
    private void UpdateStatsPage(Rect2 page)
    {
        _statsPage.Position = page.Position;
        _statsPage.Size = page.Size;
        // every frame at first, so the lists find their height, then often enough for figures that change once a second
        if (_statsFrame++ < 4 || _statsFrame % 6 == 0) RefreshStatsPage();
    }

    private void StatsKey(string action, int slot)
    {
        if (action == "statsWindow") _statsPage.ToggleWindow();
        else _statsPage.Turn(slot == 0 ? -1 : 1);
        RefreshStatsPage();
    }
}
