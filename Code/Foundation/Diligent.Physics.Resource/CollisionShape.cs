using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Physics.Resource;

/// The runtime product a collider binds, which hands its blob to the world as a cooked shape.
public sealed class CollisionShape
{
    public bool Convex { get; set; }

    public List<byte> Blob { get; } = [];

    /// The debug triangles, three vertices per triangle.
    public List<Float3> Outline { get; } = [];

    /// BORROWED: the shape lives as long as the resource does, and a body reads this only while it
    /// is being created.
    ///
    /// The Beef's span over its own List. C# has the same view through CollectionsMarshal, and
    /// it carries the same warning: it is the list's own storage, so it goes stale the moment the
    /// list grows.
    public Span<byte> Bytes => CollectionsMarshal.AsSpan(Blob);
}
