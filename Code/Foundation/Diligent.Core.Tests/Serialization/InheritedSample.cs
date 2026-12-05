using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Core.Tests;

/// A three level chain, so the walk is tested against something deeper than one base.
///
/// Inheritance is how a family of stored types is described: a skinned mesh source IS a static
/// mesh source with a skin stream on the end. The generated body has to carry the whole chain or
/// the base half of the object silently disappears.
[Serialized]
internal partial class InheritedRoot
{
    public int RootId;
    public string RootName = string.Empty;
}

[Serialized]
internal partial class InheritedMiddle : InheritedRoot
{
    public float MiddleWeight;
}

[Serialized]
internal sealed partial class InheritedLeaf : InheritedMiddle
{
    public Float3 LeafPosition;
    public bool LeafEnabled;
}

/// Lists of values, which is how a cooked mesh stores its blobs and its parallel submesh tables.
/// A List is a reference type, so the generated body has to reach for the counted array path
/// rather than the object one.
[Serialized]
internal sealed partial class ListSample
{
    public int Head;
    public List<byte> Blob = [];
    public List<int> Counts = [];
    public List<float> Weights = [];
    public List<Float3> Points = [];
    public string Tail = string.Empty;
}
