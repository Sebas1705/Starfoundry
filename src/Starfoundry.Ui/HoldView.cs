using Starfoundry.Sim;

namespace Starfoundry.Ui;

/// <summary>
/// What the hold gauges show (ADR 0062). A count-limited hold reads in items; a mass-limited one reads in kilograms (the capacity is its item
/// capacity times the 25 kg lot), so the gauge, its text and the fill all speak the unit the limit is in.
/// </summary>
public readonly record struct HoldReading(int Used, int Capacity, bool Mass, bool Full, bool AtMiningLimit)
{
    /// <summary>The text of the gauge: <c>12/60</c> in items, <c>312/1500 kg</c> by mass.</summary>
    public string Text => Mass ? $"{Used}/{Capacity} kg" : $"{Used}/{Capacity}";

    /// <summary>How full the hold is, 0 to 1.</summary>
    public float Fraction => Capacity <= 0 ? 0f : Math.Clamp(Used / (float)Capacity, 0f, 1f);

    public static HoldReading Of(BeltNetwork net, int player)
    {
        if (!net.MassHold)
        {
            int used = net.HoldTotal(player), cap = net.HoldCapacity(player);
            return new HoldReading(used, cap, false, used >= cap, HudFormat.MiningLimitReached(used, cap));
        }
        long grams = net.HoldMassGrams(player), capGrams = net.HoldCapacityGrams(player);
        return new HoldReading((int)Math.Min(int.MaxValue, (grams + 999) / 1000), (int)Math.Min(int.MaxValue, capGrams / 1000),
            true, net.HoldFillPercent(player) >= 100, net.HoldAtMiningLimit(player));
    }
}
