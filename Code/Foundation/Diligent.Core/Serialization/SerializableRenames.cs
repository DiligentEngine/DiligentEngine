using System;
using System.Collections.Generic;

namespace Diligent.Core.Serialization;

/// Serializable types that moved or were renamed. A type's stored identity is its qualified name
/// (<see cref="TypeId.Of"/>), so a move is a format change: without a rename, what was saved
/// before it is refused by the version envelope and unknown to a registry keyed by name.
/// Registered once at startup, before anything loads; read from any thread after that.
///
/// The Beef built both tables lazily, because its static initialisation order is not guaranteed.
/// C# runs a static initialiser before the first access to the type, so they are simply fields.
public static class SerializableRenames
{
    /// Former id to current id.
    private static readonly Dictionary<ulong, ulong> Ids = [];

    /// Former qualified name to current, for stores that key by name (a settings file).
    private static readonly Dictionary<string, string> Names = new Dictionary<string, string>(
        StringComparer.Ordinal);

    /// <paramref name="formerName"/> is what <paramref name="currentName"/> was called when data
    /// was saved under it.
    public static void Register(string formerName, string currentName)
    {
        Ids[TypeId.Of(formerName)] = TypeId.Of(currentName);
        Names[formerName] = currentName;
    }

    /// Whether a stored <paramref name="storedId"/> is a former identity of
    /// <paramref name="currentId"/>.
    public static bool IsFormerId(ulong storedId, ulong currentId) =>
        Ids.TryGetValue(storedId, out ulong renamed) && renamed == currentId;

    /// The current name of a type stored as <paramref name="name"/>; false when it was never
    /// renamed.
    public static bool TryCurrentName(string name, out string? current) =>
        Names.TryGetValue(name, out current);

    /// Forgets every rename. For tests, which must not leak one into another.
    public static void Clear()
    {
        Ids.Clear();
        Names.Clear();
    }
}
