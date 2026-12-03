using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// The distance rule of the HUD marks on the client (ADR 0064, addendum; <see cref="MarkReach"/>): marks nobody asked for stop at the horizon of their kind, and the ones the
/// player made on purpose (the destination chosen on the star map, a deposit picked by hand) have no limit.
/// </summary>
public partial class Play
{
    /// <summary>The deposit the player picked on purpose and the serial of its slot (a field rock slot is reused for another rock), or -1.</summary>
    private int _markedDeposit = -1, _markedSerial;

    /// <summary>True once the player has chosen the destination system himself; the star map selects one on its own when it opens, and that one gets no mark.</summary>
    private bool _systemChosenByPlayer;

    /// <summary>The player picked this deposit by key, click, the nav page or the autopilot.</summary>
    private void MarkDeposit(int deposit)
    {
        if (!Net.IsDeposit(deposit)) return;
        _markedDeposit = deposit;
        _markedSerial = Net.DepositSerial(deposit);
    }

    private bool IsMarkedDeposit(int deposit) => deposit >= 0 && deposit == _markedDeposit && Net.IsDeposit(deposit) && Net.DepositSerial(deposit) == _markedSerial;

    /// <summary>Whether a mark of a kind at <paramref name="distance"/> cells is drawn.</summary>
    private bool MarkInReach(MarkKind kind, double distance, bool playerMarked = false) =>
        MarkReach.Shows(kind, distance, playerMarked, Net.NavRangeCells(Player), Net.FieldRegionCells);

    /// <summary>The rock rule for a deposit, measured from the ship to the rock's surface.</summary>
    private bool DepositMarkInReach(int deposit) => MarkInReach(MarkKind.Rock, RockGap(deposit), IsMarkedDeposit(deposit));
}
