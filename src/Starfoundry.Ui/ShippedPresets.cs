using Starfoundry.Sim;

namespace Starfoundry.Ui;

/// <summary>One ship design that ships with the game (ADR 0058): an id, and the modules around the starter ship's cockpit.</summary>
public sealed record ShippedPreset(string Id, IReadOnlyList<((int Mx, int My, int Mz) Cell, ModuleKind Kind)> Modules)
{
    /// <summary>The <see cref="Loc"/> key of the name.</summary>
    public string NameKey => "bp.shipped." + Id;

    /// <summary>The <see cref="Loc"/> key of the one-line description.</summary>
    public string HintKey => "bp.shipped." + Id + ".hint";

    /// <summary>The virtual file name the library lists it under.</summary>
    public string File => BlueprintLibrary.ShippedPrefix + Id;
}

/// <summary>
/// The ship designs that come with the game: a miner, a hauler, a gunship and a scout. Each is built on the starter ship's frame (the cockpit stays at the origin with both
/// flank collars free), uses only modules that need no research and adds nothing in front of the cockpit's view that the starter does not already have, so every one of them
/// applies on a docked starter ship and shows a clean validation list. They are data of the client: the simulation, the command log and the save game never see them.
/// </summary>
public static class ShippedPresets
{
    private static ShippedPreset P(string id, params ((int, int, int) Cell, ModuleKind Kind)[] modules) =>
        new(id, modules.Select(m => (((int Mx, int My, int Mz))m.Cell, m.Kind)).ToList());

    public static readonly IReadOnlyList<ShippedPreset> All = new[]
    {
        // Miner: three more holds and a second laser under the cockpit; the starter's gun stays as the only defence.
        P("miner",
            ((0, 0, 0), ModuleKind.Cockpit), ((0, 0, 1), ModuleKind.Hull), ((0, 0, 2), ModuleKind.Cargo), ((0, 0, 3), ModuleKind.Cargo),
            ((0, 1, 2), ModuleKind.Cargo), ((0, 1, 3), ModuleKind.Cargo), ((0, 0, 4), ModuleKind.Reactor), ((0, 0, 5), ModuleKind.Engine),
            ((0, 0, -1), ModuleKind.MiningLaser), ((0, -1, 0), ModuleKind.MiningLaser), ((0, 1, 0), ModuleKind.Gun)),

        // Hauler: the biggest hold, two engines to push it and a single laser so it can still open a rock.
        P("hauler",
            ((0, 0, 0), ModuleKind.Cockpit), ((0, 0, 1), ModuleKind.Hull), ((0, 0, 2), ModuleKind.Cargo), ((0, 0, 3), ModuleKind.Cargo),
            ((0, 1, 2), ModuleKind.Cargo), ((0, 1, 3), ModuleKind.Cargo), ((0, -1, 2), ModuleKind.Cargo), ((0, -1, 3), ModuleKind.Cargo),
            ((0, 0, 4), ModuleKind.Reactor), ((0, 0, 5), ModuleKind.Engine), ((0, 1, 5), ModuleKind.Engine),
            ((0, 0, -1), ModuleKind.MiningLaser), ((0, 1, 0), ModuleKind.Gun)),

        // Gunship: a heavy cannon in the nose, a mark 2 gun on top, a second reactor to feed them and an armoured defence module; little hold.
        P("gunship",
            ((0, 0, 0), ModuleKind.Cockpit), ((0, 0, 1), ModuleKind.Hull), ((0, 0, 2), ModuleKind.Cargo), ((0, 0, 3), ModuleKind.Reactor),
            ((0, 1, 3), ModuleKind.Reactor), ((0, 0, 4), ModuleKind.Engine), ((0, 1, 4), ModuleKind.Engine), ((0, 1, 2), ModuleKind.Defence),
            ((0, 0, -1), ModuleKind.GunHeavy), ((0, 1, 0), ModuleKind.GunMk2), ((0, -1, 0), ModuleKind.MiningLaser)),

        // Scout: no hull and one hold, three engines and a laser: light, quick to turn and cheap.
        P("scout",
            ((0, 0, 0), ModuleKind.Cockpit), ((0, 0, 1), ModuleKind.Cargo), ((0, 0, 2), ModuleKind.Reactor), ((0, 0, 3), ModuleKind.Engine),
            ((0, 1, 3), ModuleKind.Engine), ((0, -1, 3), ModuleKind.Engine), ((0, 0, -1), ModuleKind.MiningLaser)),
    };

    public static ShippedPreset? Find(string id) => All.FirstOrDefault(p => p.Id == id);

    /// <summary>The preset behind a library file name (<c>shipped:miner</c>), or null.</summary>
    public static ShippedPreset? FromFile(string file) =>
        file.StartsWith(BlueprintLibrary.ShippedPrefix, StringComparison.Ordinal) ? Find(file[BlueprintLibrary.ShippedPrefix.Length..]) : null;

    /// <summary>The preset as a design the editor can load: ship, unrotated, no interior, named in the current language.</summary>
    public static DesignData ToDesign(ShippedPreset p) =>
        new("ship", Loc.T(p.NameKey), "", false, p.Modules.Select(m => (m.Cell, m.Kind, 0)).ToList(), BlueprintInterior.Empty);
}
