using System;
using Diligent.Core.Serialization;

namespace Diligent.Core.Tests;

/// A type whose Serialize body is generated from its fields.
///
/// Nothing here describes the data: the field declarations are the description, which is the
/// whole point of the attribute.
///
/// Unversioned, so it writes exactly its fields and nothing else. That is what lets the format
/// test read the payload back by hand.
///
/// `partial` because a C# generator adds members to another part of the declaration, where Beef's
/// comptime could add them to any type at all.
[Serialized]
internal sealed partial class SerializableSample
{
    public int Id;
    public float Weight;
    public bool Enabled;
    public SampleKind Kind;
    public Float3 Position;
    public Guid Id2;
    public string Name = string.Empty;
}
