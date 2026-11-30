namespace Starfoundry.Ui;

/// <summary>Spanish and English text of the item hover card (ADR 0065), merged into <see cref="Loc"/>'s table.</summary>
public static partial class Loc
{
    private static readonly Dictionary<string, (string Es, string En)> ItemCardTable = new()
    {
        ["card.held"] = ("En la bodega", "In the hold"),
        ["card.thisPile"] = ("{0} en este montón", "{0} on this pile"),
        ["card.stacks"] = ("Pilas", "Stacks"),
        ["card.stackOf"] = ("de hasta {0} cada una", "of up to {0} each"),
        ["card.unitMass"] = ("Masa unitaria", "Unit mass"),
        ["card.totalMass"] = ("Masa total", "Total mass"),
        ["card.share"] = ("De la bodega", "Of the hold"),
        ["card.wouldTake"] = ("Ocuparía", "Would take"),
        ["card.shareOf"] = ("{0} de {1} lotes\n{2} de {3}", "{0} of {1} lots\n{2} of {3}"),
        ["card.pickUp"] = ("F para recoger", "F to pick up"),
    };
}
