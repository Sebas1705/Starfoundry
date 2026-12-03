namespace Starfoundry.Ui;

public enum AssetState
{
    Ok,
    /// <summary>The source file is there but Godot has not imported it yet: a fresh checkout or worktree.</summary>
    NotImported,
    Missing,
}

/// <summary>What the self-check says about an asset that Godot has to import before it can load it (docs/release.md). Engine-free so it is tested.</summary>
public static class AssetCheck
{
    /// <summary>The command that imports every asset of a checkout once, without opening a window.</summary>
    public const string ImportCommand = "godot --headless --path game --import";

    /// <param name="loadable">The engine can load the resource (it is imported, or it is in the pack).</param>
    /// <param name="sourceExists">The source file is readable.</param>
    public static AssetState Model(bool loadable, bool sourceExists) =>
        loadable ? AssetState.Ok : sourceExists ? AssetState.NotImported : AssetState.Missing;

    public static string Word(AssetState state) => state switch { AssetState.Ok => "ok", AssetState.NotImported => "NOT IMPORTED", _ => "MISSING" };

    public static string Failure(string path, AssetState state) => state switch
    {
        AssetState.Ok => "",
        AssetState.NotImported => $"{path} is there but not imported (fresh checkout or worktree): run `{ImportCommand}` once, then try again",
        _ => $"{path} is missing",
    };
}
