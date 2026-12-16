using System;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Diligent.Scenes.Resource;

/// A field naming a scene (a level's exit, the next course): its id, which a level load takes.
///
/// Not a Ref&lt;T&gt;: a scene is read once per load, whole, so nothing binds or caches it, and a
/// reference to one never loads it. It is an id reference ([IdReference]), so the inspector
/// offers scenes for it, an agent sets it by guid, and a pruned export keeps the scene it names
/// (from a reflected component). Stored as its guid alone.
///
/// No parameterless constructor, where the Beef declared one that set Id to Guid.Empty: an
/// all-zero Guid IS Guid.Empty, so `default(SceneRef)` and `new SceneRef()` name none alike. That
/// is worth saying only because elsewhere in this port the two differ, and a type whose zero is
/// not its default has to say so.
[IdReference(typeof(SceneDocument))]
[Reflect]
public struct SceneRef : IEquatable<SceneRef>, IReferenceId
{
    /// The scene's id; nil names none.
    public Guid Id;

    public SceneRef(Guid id) => Id = id;

    readonly Guid IReferenceId.ReferenceId => Id;

    void IReferenceId.Point(Guid id, ResourceManager? resources) => Id = id;

    /// Whether it names a scene.
    public readonly bool IsSet => Id != Guid.Empty;

    public void Serialize(ISerializer ar) => Serializing.Serialize(ar, ref Id);

    public readonly bool Equals(SceneRef other) => Id == other.Id;

    public override readonly bool Equals(object? obj) => (obj is SceneRef other) && Equals(other);

    public override readonly int GetHashCode() => Id.GetHashCode();

    public static bool operator ==(SceneRef a, SceneRef b) => a.Equals(b);

    public static bool operator !=(SceneRef a, SceneRef b) => !a.Equals(b);
}
