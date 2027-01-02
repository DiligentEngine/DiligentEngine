namespace Diligent.Core.Serialization;

using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

/// Serializable types that moved or were renamed. A type's stored identity is its qualified name
/// (<see cref="TypeId.Of"/>), so a move is a format change: without a rename, what was saved
/// before it is refused by the version envelope and unknown to a registry keyed by name.
/// Registered once at startup, before anything loads; read from any thread after that.
///
/// The Beef built both tables lazily, because its static initialisation order is not guaranteed.
/// C# runs a static initialiser before the first access to the type, so they are simply fields.
///
/// THREAD SAFE on the same terms as <see cref="SerializableRegistry"/>, and for the same reason:
/// the startup a rename is registered in is not one thread any more, so two modules declaring
/// their renames can land at once, and a plain dictionary taking two inserts corrupts its buckets
/// rather than losing one. Both tables are concurrent, so the reads these two answers are asked
/// for cost no lock, and the mutators take a gate so that a rename's two halves go in together
/// and a Clear cannot land between them.
public static class SerializableRenames
{
    /// Former id to current id.
    private static readonly ConcurrentDictionary<ulong, ulong> Ids =
        new ConcurrentDictionary<ulong, ulong>();

    /// Former qualified name to current, for stores that key by name (a settings file).
    private static readonly ConcurrentDictionary<string, string> Names =
        new ConcurrentDictionary<string, string>(StringComparer.Ordinal);

    /// Serializes the mutators: the tables do not need it, a rename spanning both of them does.
    private static readonly Lock Gate = new Lock();

    /// <paramref name="formerName"/> is what <paramref name="currentName"/> was called when data
    /// was saved under it.
    public static void Register(string formerName, string currentName)
    {
        lock (Gate)
        {
            Ids[TypeId.Of(formerName)] = TypeId.Of(currentName);
            Names[formerName] = currentName;
        }
    }

    /// Whether a stored <paramref name="storedId"/> is a former identity of
    /// <paramref name="currentId"/>.
    public static bool IsFormerId(ulong storedId, ulong currentId) =>
        Ids.TryGetValue(storedId, out ulong renamed) && renamed == currentId;

    /// The current name of a type stored as <paramref name="name"/>; false when it was never
    /// renamed.
    public static bool TryCurrentName(string name, [NotNullWhen(true)] out string? current) =>
        Names.TryGetValue(name, out current);

    /// Forgets every rename. For tests, which must not leak one into another.
    public static void Clear()
    {
        lock (Gate)
        {
            Ids.Clear();
            Names.Clear();
        }
    }
}
