using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Geometry;

/// The parallel skinning stream: 24 bytes, locations 6 and 7.
///
/// One per static vertex. A skinned mesh stores this ALONGSIDE the static stream rather than
/// interleaving with it, so the static stream stays byte identical to a static mesh's and the
/// static draw path works on both unchanged.
///
/// Sequential layout for the same reason as StaticMeshVertex: this is a GPU layout, not a record.
[StructLayout(LayoutKind.Sequential)]
public struct VertexSkinning
{
    /// Bone indices, uploaded as uint16x4 (packed uint32x2). 8 bytes.
    ///
    /// The Beef wrote `uint16[4]`, a value array held inline. A C# `ushort[]` would put a
    /// REFERENCE in the struct and break both the 24 byte size and the upload, so the inline
    /// array stands in; Core already declares the sizes.
    public Buffer4<ushort> Joints;

    /// Bone weights, summing to one. 16 bytes, 24 in all.
    public Float4 Weights;

    public VertexSkinning(Buffer4<ushort> joints, Float4 weights)
    {
        Joints = joints;
        Weights = weights;
    }

    /// The Beef's `.()`: unskinned, all weight on joint zero.
    ///
    /// `default` is NOT this: its weights are all zero, so the vertex collapses to the origin
    /// under any palette rather than following its first joint.
    public static VertexSkinning Create() => new VertexSkinning(
        default, new Float4(1.0f, 0.0f, 0.0f, 0.0f));
}
