using System;
using Diligent.Core.Reflection;

namespace Diligent.Core.Serialization;

/// Generates a Serialize body that walks the type's instance fields, and adds
/// <see cref="ISerializable"/>.
///
/// This is the default way to make a type serializable. The generator reads the fields that are
/// already declared, so the declaration IS the description and the two cannot drift, where a
/// hand-written field list or an external registration would.
///
/// A key is emitted for every field whatever the backend is. Binary ignores it and stays
/// positional; a text backend needs it. One shape serves both.
///
/// FIELD ORDER IS THE BINARY FORMAT. Fields are walked in declaration order, so inserting one in
/// the middle changes what old data means. Add at the end, and use
/// <see cref="DataVersion"/> plus a hand-written body when the shape has to change.
///
/// The opt-out is to implement <see cref="ISerializable"/> yourself and not apply this: for a
/// type whose stored shape is not its field list, a hand-written body still wins.
///
/// THE TYPE MUST BE `partial`. Beef's comptime could add members to any type; a C# generator adds
/// them to another part of the same declaration, and there is no part to add unless the type says
/// partial. The generator reports it rather than silently emitting nothing.
///
/// IT IS `Serialized`, NOT `Serializable`. `System.SerializableAttribute` exists and `using
/// System;` is in every file, so `[Serializable(3)]` would be an ambiguous name at all 286 sites
/// in the tree. The Beef had no such clash.
[NeedsAccessors]
[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Struct, Inherited = false, AllowMultiple = false)]
public sealed class SerializedAttribute : Attribute
{
    /// <paramref name="dataVersion"/> is the version this type's data is written with. Zero, the
    /// default, means unversioned and writes no envelope at all, so nothing can be checked when
    /// it is read back: a record whose layout has ever changed wants a real version.
    ///
    /// Any other value brackets the payload with its version chain, and ONE LAYOUT is supported
    /// per type: a payload stamped with a different version is REFUSED rather than migrated or
    /// guessed at. Bump this when the wire changes, and re-save what was written under the old
    /// one.
    ///
    /// <paramref name="minReadVersion"/> is the exception: the oldest version a LEGACY READER
    /// still decodes, for a layout that only grew at its end. The fields added since are
    /// <see cref="AppendedAttribute"/>, so data stored before them reads with those fields at
    /// their defaults.
    ///
    /// <paramref name="afterRead"/> has the body call the type's `AfterRead(uint readVersion)`
    /// once its fields are read: the one place a record brings data stored under an older rule in
    /// line with the current one (a material's colours typed as its template declares them), on
    /// every path that reads it. `readVersion` is the version the data was stored at (nought for
    /// an unversioned type, or data with no version recorded), so a change that a field's value
    /// alone cannot show (a project written before a system left the engine) is still known.
    public SerializedAttribute(
        uint dataVersion = 0, bool afterRead = false, uint minReadVersion = 0)
    {
        DataVersion = dataVersion;
        AfterRead = afterRead;
        MinReadVersion = minReadVersion;
    }

    /// The version this type's data is written with (nought: unversioned).
    public uint DataVersion { get; }

    public bool AfterRead { get; }

    public uint MinReadVersion { get; }
}
