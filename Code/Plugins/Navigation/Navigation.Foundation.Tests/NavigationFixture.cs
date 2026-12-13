using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Navigation.Tests;

/// The geometry every navigation test bakes.
public static class NavigationFixture
{
    /// A ground quad on the horizontal plane, wound so BOTH triangles face up: Recast marks
    /// only an upward facing triangle walkable, so winding is the difference between a floor
    /// and nothing at all.
    public static void AddGround(List<Float3> verts, List<uint> indices, float minX, float maxX,
        float minZ, float maxZ) => AddFloor(verts, indices, minX, maxX, minZ, maxZ, 0.0f);

    /// A walkable floor raised to `y`, wound to face up.
    public static void AddFloor(List<Float3> verts, List<uint> indices, float minX, float maxX,
        float minZ, float maxZ, float y)
    {
        ArgumentNullException.ThrowIfNull(verts);
        ArgumentNullException.ThrowIfNull(indices);

        uint from = (uint)verts.Count;
        verts.Add(new Float3(minX, y, minZ));
        verts.Add(new Float3(maxX, y, minZ));
        verts.Add(new Float3(maxX, y, maxZ));
        verts.Add(new Float3(minX, y, maxZ));

        indices.Add(from + 0);
        indices.Add(from + 3);
        indices.Add(from + 2);
        indices.Add(from + 0);
        indices.Add(from + 2);
        indices.Add(from + 1);
    }

    /// A solid box: a top and four walls.
    ///
    /// The WINDING does not matter here. The box only has to rasterise as something tall, so
    /// the ground under its footprint stops being walkable and becomes a hole to route around.
    public static void AddBox(List<Float3> verts, List<uint> indices, float minX, float maxX,
        float minZ, float maxZ, float height)
    {
        Quad(verts, indices, new Float3(minX, height, minZ), new Float3(maxX, height, minZ),
            new Float3(maxX, height, maxZ), new Float3(minX, height, maxZ));
        Quad(verts, indices, new Float3(minX, 0, minZ), new Float3(maxX, 0, minZ),
            new Float3(maxX, height, minZ), new Float3(minX, height, minZ));
        Quad(verts, indices, new Float3(maxX, 0, maxZ), new Float3(minX, 0, maxZ),
            new Float3(minX, height, maxZ), new Float3(maxX, height, maxZ));
        Quad(verts, indices, new Float3(minX, 0, maxZ), new Float3(minX, 0, minZ),
            new Float3(minX, height, minZ), new Float3(minX, height, maxZ));
        Quad(verts, indices, new Float3(maxX, 0, minZ), new Float3(maxX, 0, maxZ),
            new Float3(maxX, height, maxZ), new Float3(maxX, height, minZ));
    }

    public static bool BytesEqual(List<byte> a, List<byte> b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);

        return a.Count == b.Count
            && System.Runtime.InteropServices.CollectionsMarshal.AsSpan(a)
                .SequenceEqual(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(b));
    }

    public static bool Finite(Float3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    /// The distance ignoring height, which is the one that matters for two agents passing.
    public static float DistXZ(Float3 a, Float3 b)
    {
        float dx = a.X - b.X;
        float dz = a.Z - b.Z;
        return MathF.Sqrt((dx * dx) + (dz * dz));
    }

    /// Bakes a ground, with an optional box in the middle of it.
    public static Result BakeGround(List<byte> outBlob, float extent = 10.0f,
        bool withBox = false, NavigationBakeStages? outStages = null)
    {
        List<Float3> verts = [];
        List<uint> indices = [];
        AddGround(verts, indices, -extent, extent, -extent, extent);
        if (withBox)
        {
            AddBox(verts, indices, -2, 2, -2, 2, 3.0f);
        }

        return NavigationMeshBuilder.BuildTiled(verts.ToArray(), indices.ToArray(),
            new NavigationBakeParams(), outBlob, outStages);
    }

    private static void Quad(List<Float3> verts, List<uint> indices, Float3 a, Float3 b,
        Float3 c, Float3 d)
    {
        uint from = (uint)verts.Count;
        verts.Add(a);
        verts.Add(b);
        verts.Add(c);
        verts.Add(d);
        indices.Add(from + 0);
        indices.Add(from + 1);
        indices.Add(from + 2);
        indices.Add(from + 0);
        indices.Add(from + 2);
        indices.Add(from + 3);
    }
}
