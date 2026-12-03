using System.Runtime.CompilerServices;

namespace Starfoundry.Ui;

/// <summary>
/// A process-wide setting (the language, the key overrides) that a caller may replace with a private copy for its own async flow.
/// The game only ever uses the shared value. The tests isolate every test, so tests running in parallel cannot see each other's changes.
/// </summary>
public sealed class Ambient<T>
{
    private T _shared;
    private readonly AsyncLocal<StrongBox<T>?> _own = new();

    public Ambient(T initial) => _shared = initial;

    public T Value
    {
        get => _own.Value is { } own ? own.Value! : _shared;
        set { if (_own.Value is { } own) own.Value = value; else _shared = value; }
    }

    public bool IsIsolated => _own.Value is not null;

    /// <summary>From here on this async flow (and what it starts) reads and writes its own copy, starting at <paramref name="start"/>.</summary>
    public void Isolate(T start) => _own.Value = new StrongBox<T>(start);

    /// <summary>Back to the shared value.</summary>
    public void Release() => _own.Value = null;
}

/// <summary>Isolates every global setting of the interface at once (see <see cref="Ambient{T}"/>).</summary>
public static class UiGlobals
{
    public static bool IsIsolated => Loc.Settings.IsIsolated && InputActions.Overrides.IsIsolated;

    /// <summary>A private copy of the settings at their defaults: English, no rebound keys.</summary>
    public static void Isolate()
    {
        Loc.Settings.Isolate(Language.En);
        InputActions.Overrides.Isolate(new Dictionary<string, string[]>());
    }

    public static void Release()
    {
        Loc.Settings.Release();
        InputActions.Overrides.Release();
    }
}
