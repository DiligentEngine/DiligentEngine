using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.Geometry;

/// A skinned mesh: the static stream, a parallel skinning stream, and a skeleton reference.
///
/// IS-A StaticMesh, and deliberately so. The static data is byte identical and in the same place,
/// so a SkinnedMesh passes anywhere a StaticMesh is expected and the static draw path just works;
/// the skinned path additionally binds the skinning stream.
public sealed class SkinnedMesh : StaticMesh
{
    /// Parallel to Vertices: one entry per static vertex.
    public List<VertexSkinning> Skinning = [];

    /// Index into the import skeleton list, or -1 for none.
    public int SkeletonIndex = -1;

    /// Per joint, the bind pose box of the vertices it moves (weight above zero); an invalid box
    /// for a joint that moves none. Derived from the streams by CalculateJointBounds, as Bounds is
    /// by CalculateBounds.
    public List<AABB> JointBounds = [];

    public override bool IsSkinned => true;

    public override ReadOnlySpan<VertexSkinning> SkinningStream =>
        CollectionsMarshal.AsSpan(Skinning);

    public static uint SkinningStride => (uint)Marshal.SizeOf<VertexSkinning>();

    /// The raw skinning stream for upload, empty when there is none.
    public ReadOnlySpan<byte> SkinningData =>
        MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(Skinning));

    public uint SkinningDataSize => (uint)Skinning.Count * SkinningStride;

    /// Recomputes JointBounds from the static and skinning streams; none when they differ in
    /// length, so the mesh culls by Bounds.
    public void CalculateJointBounds()
    {
        JointBounds.Clear();
        if (Skinning.Count != Vertices.Count)
        {
            return;
        }

        for (int i = 0; i < Vertices.Count; i++)
        {
            VertexSkinning skin = Skinning[i];
            for (int k = 0; k < 4; k++)
            {
                if (skin.Weights[k] <= 0.0f)
                {
                    continue;
                }

                int joint = skin.Joints[k];
                while (JointBounds.Count <= joint)
                {
                    JointBounds.Add(AABB.Empty());
                }

                AABB box = JointBounds[joint];
                box.Expand(Vertices[i].Position);
                JointBounds[joint] = box;
            }
        }
    }

    /// A skinned vertex is a weighted average of its joints' matrices applied to it, so it lies
    /// within the boxes of those joints, each carried by its joint's matrix: their union bounds
    /// the posed mesh.
    public override bool PosedBounds(ReadOnlySpan<Float4x4> palette, out AABB posed)
    {
        posed = Bounds;

        // A joint past the palette: the pose cannot be bounded from it.
        if ((JointBounds.Count == 0) || (palette.Length < JointBounds.Count))
        {
            return false;
        }

        AABB union = AABB.Empty();
        for (int j = 0; j < JointBounds.Count; j++)
        {
            if (!JointBounds[j].IsValid())
            {
                continue;
            }

            AABB moved = TransformAABB(JointBounds[j], palette[j]);
            union.Expand(moved.Min);
            union.Expand(moved.Max);
        }

        if (!union.IsValid())
        {
            return false;
        }

        posed = union;
        return true;
    }

    public override void ClearForReload()
    {
        base.ClearForReload();
        Skinning.Clear();
        JointBounds.Clear();
        SkeletonIndex = -1;
    }
}
