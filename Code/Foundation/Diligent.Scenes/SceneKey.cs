using System;
using System.Threading;

namespace Diligent.Scenes;

/// A scene's identity as a value: what a renderer's view, an input binding and the GUI's tiers
/// compare to tell scenes apart, without holding the scene. A reference would keep a scene alive
/// as long as anything kept the key (a pooled view, a stale binding), and with it every system of
/// the scene's, a reloaded game's code among them.
///
/// Each scene takes its own as it is made, and no key is given twice in a process, so a key kept
/// after its scene has gone matches no scene. None is no scene.
public readonly struct SceneKey : IEquatable<SceneKey>
{
    private static long s_last;

    public SceneKey(ulong value) => Value = value;

    public ulong Value { get; }

    public static SceneKey None => default;

    /// Whether this names a scene at all. NOT whether that scene is still alive.
    public bool IsAssigned => Value != 0;

    /// A key no scene has had.
    internal static SceneKey Next() => new SceneKey((ulong)Interlocked.Increment(ref s_last));

    public bool Equals(SceneKey other) => Value == other.Value;

    public override bool Equals(object? obj) => (obj is SceneKey other) && Equals(other);

    public override int GetHashCode() => Value.GetHashCode();

    public static bool operator ==(SceneKey a, SceneKey b) => a.Equals(b);

    public static bool operator !=(SceneKey a, SceneKey b) => !a.Equals(b);
}
