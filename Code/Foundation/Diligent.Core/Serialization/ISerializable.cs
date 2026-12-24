using Diligent.Core.Reflection;

namespace Diligent.Core.Serialization;

/// A type that describes its own data.
///
/// Value and container types do not need this; they go through the non-intrusive
/// <see cref="Serializing"/> free functions. This is for the objects that are stored and loaded by
/// identity.
///
/// The body is usually generated: applying [Serializable] adds this interface and emits a
/// Serialize that walks the type's fields. Implementing it by hand is the opt-out, for a type
/// whose stored shape is not its field list.
///
/// The Beef marked Serialize `mut`, so that a VALUE type could implement it: a struct reading
/// itself back has to write its own fields. C# needs no marker for that, since an interface
/// implementation on a struct may mutate `this`. What it does need is for a caller holding a
/// struct to reach it through a generic constraint rather than through this interface, which
/// would box the struct and read into the box; Serializing's generic Serialize is where that
/// happens.
[NeedsAccessors]
public interface ISerializable
{
    /// Describes this object's data once, running in whichever direction ar is set to.
    void Serialize(ISerializer ar);

    /// The file this object was made from, when it names one (an asset's copy under the project's
    /// sources): a content database keeps it on the object's record, so finding what was made
    /// from a file reads no payload. Empty for everything else.
    string SourceName() => string.Empty;
}
