using System;
using Diligent.RHI;

namespace Diligent.Materials;

/// The predefined vertex layouts, as concrete RHI attributes and strides.
///
/// ONE place that says what a mesh vertex looks like. A renderer, a pipeline builder and a
/// geometry cook all read it here, so a layout change is one edit rather than three that have to
/// agree.
///
/// The Beef held each set in a static fixed buffer and handed back a Span into it, which is a
/// mutable view of shared state that nothing stopped a caller writing through. These hand back
/// ReadOnlyMemory over `static readonly` arrays: read only for the same reason, and Memory rather
/// than Span because VertexBufferLayout STORES what it is given and a span cannot live in a
/// struct.
public static class VertexLayouts
{
    private static readonly VertexAttribute[] PositionOnlyAttributes =
    [
        new VertexAttribute(VertexFormat.Float32x3, 0, 0),
    ];

    private static readonly VertexAttribute[] PositionUVColorAttributes =
    [
        new VertexAttribute(VertexFormat.Float32x3, 0, 0),
        new VertexAttribute(VertexFormat.Float32x2, 12, 1),
        new VertexAttribute(VertexFormat.Float32x4, 20, 2),
    ];

    private static readonly VertexAttribute[] MeshNoTangentAttributes =
    [
        new VertexAttribute(VertexFormat.Float32x3, 0, 0),
        new VertexAttribute(VertexFormat.Float32x3, 12, 1),
        new VertexAttribute(VertexFormat.Float32x2, 24, 2),
    ];

    /// Position, normal, uv, a packed colour, and a tangent whose fourth component carries the
    /// handedness.
    private static readonly VertexAttribute[] MeshAttributes =
    [
        new VertexAttribute(VertexFormat.Float32x3, 0, 0),
        new VertexAttribute(VertexFormat.Float32x3, 12, 1),
        new VertexAttribute(VertexFormat.Float32x2, 24, 2),
        new VertexAttribute(VertexFormat.Unorm8x4, 32, 3),
        new VertexAttribute(VertexFormat.Float32x4, 36, 4),
    ];

    /// Position at location 0 and uv at location 2, the full mesh layout's locations, so a depth
    /// shader reads them by the same semantics from either stream.
    private static readonly VertexAttribute[] DepthStreamAttributes =
    [
        new VertexAttribute(VertexFormat.Float32x3, 0, 0),
        new VertexAttribute(VertexFormat.Float32x2, 12, 2),
    ];

    /// Joints packed as two uint32s, then weights, at locations SIX and SEVEN, where the shaders
    /// pin them.
    private static readonly VertexAttribute[] SkinningAttributes =
    [
        new VertexAttribute(VertexFormat.Uint32x2, 0, 6),
        new VertexAttribute(VertexFormat.Float32x4, 8, 7),
    ];

    public static uint Stride(VertexLayoutType layout) =>
        layout switch
        {
            VertexLayoutType.None => 0,
            VertexLayoutType.PositionOnly => 12,
            VertexLayoutType.PositionUVColor => 36,
            VertexLayoutType.MeshNoTangent => 32,
            VertexLayoutType.Mesh => 52,

            // A skinned mesh's buffer zero IS the static stream: the skinning data lives in a
            // SEPARATE buffer, which mirrors how a skinned mesh extends a static one in the
            // geometry module. So a skinned draw binds two vertex buffers.
            VertexLayoutType.SkinnedMesh => 52,

            VertexLayoutType.DepthStream => 20,

            // Custom: the caller supplies its own, so there is nothing predefined to report.
            _ => 0,
        };

    public static ReadOnlyMemory<VertexAttribute> Attributes(VertexLayoutType layout) =>
        layout switch
        {
            VertexLayoutType.PositionOnly => PositionOnlyAttributes,
            VertexLayoutType.PositionUVColor => PositionUVColorAttributes,
            VertexLayoutType.MeshNoTangent => MeshNoTangentAttributes,
            VertexLayoutType.Mesh or VertexLayoutType.SkinnedMesh => MeshAttributes,
            VertexLayoutType.DepthStream => DepthStreamAttributes,

            // None and Custom.
            _ => default,
        };

    public static VertexBufferLayout BufferLayout(VertexLayoutType layout) =>
        new VertexBufferLayout
        {
            Stride = Stride(layout),
            StepMode = VertexStepMode.Vertex,
            Attributes = Attributes(layout),
        };

    /// The skinning stream's stride. An instanced draw reads its per instance offsets from a
    /// storage buffer indexed by SV_InstanceID, not from an instance stepped stream: every such
    /// draw starts at instance nought, where SV_InstanceID counts from nought on every backend.
    public static uint SkinningStreamStride() => 24;

    public static ReadOnlyMemory<VertexAttribute> SkinningStreamAttributes() => SkinningAttributes;

    public static VertexBufferLayout SkinningStreamBufferLayout() =>
        new VertexBufferLayout
        {
            Stride = SkinningStreamStride(),
            StepMode = VertexStepMode.Vertex,
            Attributes = SkinningStreamAttributes(),
        };
}
