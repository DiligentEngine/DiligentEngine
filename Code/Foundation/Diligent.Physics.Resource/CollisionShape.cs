using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Physics.Resource;

/// The runtime product a collider binds, which hands its blob to the world as a cooked shape.
public sealed class CollisionShape
{
    public bool Convex { get; set; }

    /// AN ARRAY where the Beef had a List, so a body's `ShapeDesc.Cooked` BORROWS it
    /// (`ReadOnlyMemory&lt;byte&gt;`, decision 33) instead of copying the blob every time a body is
    /// described. The factory assigns it once from the cooked record.
    public byte[] Blob { get; set; } = [];

    /// The debug triangles, three vertices per triangle.
    public List<Float3> Outline { get; } = [];

    /// BORROWED: the shape lives as long as the resource does, and a body reads this only while it
    /// is being created.
    public Span<byte> Bytes => Blob;
}
