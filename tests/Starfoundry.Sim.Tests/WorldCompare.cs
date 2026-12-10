using System.Collections;
using System.Reflection;
using Starfoundry.Sim;

namespace Starfoundry.Sim.Tests;

/// <summary>
/// A field by field comparison of two worlds that shares nothing with the state codec, so a field the codec drops or garbles shows up here.
/// The state a world does not save is listed here by name on purpose: adding to it must be a decision made twice.
/// </summary>
internal static class WorldCompare
{
    /// <summary>History and per-tick scratch of the command layer (the queue is saved in the command tail and compared apart).</summary>
    public static readonly string[] NotCompared = { "_log", "_queue", "_results", "_revealed" };

    private static readonly Type[] CreatedFrom = { typeof(ContentDb), typeof(Galaxy), typeof(WorldRules), typeof(ScenarioDef) };

    /// <summary>The path of the first difference, or null when the two worlds hold the same state.</summary>
    public static string? FirstDifference(SimWorld a, SimWorld b)
    {
        var seen = new HashSet<(object, object)>();
        return Compare(a, b, "world", seen) ?? Pending(a, b);
    }

    private static string? Pending(SimWorld a, SimWorld b) =>
        a.Pending.Select(p => p.ToString()).SequenceEqual(b.Pending.Select(p => p.ToString())) ? null : "pending commands";

    private static string? Compare(object? a, object? b, string path, HashSet<(object, object)> seen)
    {
        if (a is null || b is null) return a is null && b is null ? null : $"{path}: {a ?? "null"} != {b ?? "null"}";
        var t = a.GetType();
        if (t != b.GetType()) return $"{path}: {t} != {b.GetType()}";
        if (CreatedFrom.Contains(t)) return null;
        if (t.IsPrimitive || t.IsEnum || t == typeof(string)) return a.Equals(b) ? null : $"{path}: {a} != {b}";
        if (!t.IsValueType && !seen.Add((a, b))) return null;

        if (a is IDictionary da)
        {
            var db = (IDictionary)b;
            if (da.Count != db.Count) return $"{path}: {da.Count} entries != {db.Count}";
            foreach (DictionaryEntry e in da)
            {
                if (!db.Contains(e.Key)) return $"{path}: no key {e.Key}";
                if (Compare(e.Value, db[e.Key], $"{path}[{e.Key}]", seen) is { } d) return d;
            }
            return null;
        }
        if (a is IEnumerable ea && t.Assembly != typeof(SimWorld).Assembly)
        {
            var la = ea.Cast<object?>().ToList();
            var lb = ((IEnumerable)b).Cast<object?>().ToList();
            if (la.Count != lb.Count) return $"{path}: {la.Count} items != {lb.Count}";
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(HashSet<>))
                return la.All(x => lb.Contains(x)) ? null : $"{path}: other members";
            for (int i = 0; i < la.Count; i++)
                if (Compare(la[i], lb[i], $"{path}[{i}]", seen) is { } d) return d;
            return null;
        }
        for (var c = t; c is not null && c != typeof(object) && c != typeof(ValueType); c = c.BaseType)
            foreach (var f in c.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (c == typeof(SimWorld) && NotCompared.Contains(f.Name)) continue;
                if (Compare(f.GetValue(a), f.GetValue(b), $"{path}.{f.Name}", seen) is { } d) return d;
            }
        return null;
    }
}
