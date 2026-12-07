using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Geometry;

/// The static vertex stream: 52 bytes, matching the Mesh vertex layout at locations 0..4.
///
/// The sequential layout is a HARD requirement, not a tidiness choice. The runtime is free to
/// reorder a struct's fields for packing, and this one is a GPU layout contract: the array is
/// uploaded to a vertex buffer verbatim and read by a shader that knows where each attribute
/// sits. C layout, declaration order, natural alignment, and the size is asserted in the tests.
///
/// Tangent.W is the TBN HANDEDNESS sign, +-1, following glTF: the shader's bitangent is
/// cross(N, T.xyz) * T.w, so normal maps on mirrored UV geometry light correctly.
[StructLayout(LayoutKind.Sequential)]
public struct StaticMeshVertex
{
    /// 12 bytes.
    public Float3 Position;

    /// 12 bytes.
    public Float3 Normal;

    /// 8 bytes.
    public Float2 TexCoord;

    /// Packed RGBA with R in the low byte, matching Unorm8x4. 4 bytes.
    public uint Color;

    /// 16 bytes: xyz = tangent, w = handedness. 52 in all.
    public Float4 Tangent;

    public StaticMeshVertex(Float3 position, Float3 normal, Float2 texCoord, uint color,
        Float4 tangent)
    {
        Position = position;
        Normal = normal;
        TexCoord = texCoord;
        Color = color;
        Tangent = tangent;
    }

    /// Float3 tangent convenience for the procedural builders: handedness defaults to +1.
    public StaticMeshVertex(Float3 position, Float3 normal, Float2 texCoord, uint color,
        Float3 tangent)
    {
        Position = position;
        Normal = normal;
        TexCoord = texCoord;
        Color = color;
        Tangent = new Float4(tangent.X, tangent.Y, tangent.Z, 1.0f);
    }

    /// The Beef's `.()`: a white, +Y facing vertex at the origin with a +X tangent.
    ///
    /// `default` is NOT this. It would be transparent black with a zero normal and a zero
    /// tangent, which is a vertex no shader can light. Every producer in the engine uses one of
    /// the two constructors, so this is here for a caller that wants a blank one.
    public static StaticMeshVertex Create() => new StaticMeshVertex(
        Float3.Zero, Float3.UnitY, Float2.Zero, 0xFFFFFFFF, new Float4(1.0f, 0.0f, 0.0f, 1.0f));
}
