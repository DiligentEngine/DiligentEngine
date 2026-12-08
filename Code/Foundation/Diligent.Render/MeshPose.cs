using System;
using Diligent.Core;

namespace Diligent.Render;

/// A MeshScene object's pose this frame: its palette and last frame's (BORROWED from its animator
/// for the frame, as an item's are; an empty previous reuses the current), and how many bones each
/// holds.
///
/// The Beef held the two palettes as `Float4x4*`. They are `ReadOnlyMemory&lt;Float4x4&gt;` here,
/// as every other borrowed array in this port is, so an empty palette stands where the Beef read a
/// null pointer.
public struct MeshPose
{
    public ReadOnlyMemory<Float4x4> Current = default;
    public ReadOnlyMemory<Float4x4> Previous = default;
    public uint BoneCount = 0;

    public MeshPose()
    {
    }

    public MeshPose(ReadOnlyMemory<Float4x4> current, ReadOnlyMemory<Float4x4> previous,
        uint boneCount)
    {
        Current = current;
        Previous = previous;
        BoneCount = boneCount;
    }
}
