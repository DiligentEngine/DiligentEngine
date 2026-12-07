using System;
using Diligent.RHI;
using Xunit;

namespace Diligent.Materials.Tests;

/// The predefined vertex layouts: the ONE place that says what a mesh vertex looks like.
public class VertexLayoutTests
{
    [Fact]
    public void TheStridesMatchTheAttributesTheyDescribe()
    {
        Assert.Equal(0u, VertexLayouts.Stride(VertexLayoutType.None));
        Assert.Equal(12u, VertexLayouts.Stride(VertexLayoutType.PositionOnly));
        Assert.Equal(36u, VertexLayouts.Stride(VertexLayoutType.PositionUVColor));
        Assert.Equal(32u, VertexLayouts.Stride(VertexLayoutType.MeshNoTangent));
        Assert.Equal(52u, VertexLayouts.Stride(VertexLayoutType.Mesh));

        // The static stream: the skinning data is a SEPARATE buffer.
        Assert.Equal(52u, VertexLayouts.Stride(VertexLayoutType.SkinnedMesh));

        // The caller supplies its own, so there is nothing predefined to report.
        Assert.Equal(0u, VertexLayouts.Stride(VertexLayoutType.Custom));

        Assert.Equal(20u, VertexLayouts.Stride(VertexLayoutType.DepthStream));
    }

    [Fact]
    public void TheMeshLayoutIsPositionNormalUvColourTangent()
    {
        ReadOnlySpan<VertexAttribute> attributes =
            VertexLayouts.Attributes(VertexLayoutType.Mesh).Span;
        Assert.Equal(5, attributes.Length);

        Assert.Equal(VertexFormat.Float32x3, attributes[0].Format);
        Assert.Equal(0u, attributes[0].Offset);
        Assert.Equal(VertexFormat.Float32x3, attributes[1].Format);
        Assert.Equal(12u, attributes[1].Offset);
        Assert.Equal(VertexFormat.Float32x2, attributes[2].Format);
        Assert.Equal(24u, attributes[2].Offset);
        Assert.Equal(VertexFormat.Unorm8x4, attributes[3].Format);
        Assert.Equal(32u, attributes[3].Offset);

        // The fourth component is the handedness, which is why the tangent is a float4.
        Assert.Equal(VertexFormat.Float32x4, attributes[4].Format);
        Assert.Equal(36u, attributes[4].Offset);

        for (int i = 0; i < attributes.Length; i++)
        {
            Assert.Equal((uint)i, attributes[i].ShaderLocation);
        }
    }

    /// Every attribute has to FIT the stride it is declared against, which is the check that
    /// catches a layout edited on one side only.
    [Fact]
    public void EveryAttributeFitsInsideItsStride()
    {
        VertexLayoutType[] layouts =
        [
            VertexLayoutType.PositionOnly, VertexLayoutType.PositionUVColor,
            VertexLayoutType.MeshNoTangent, VertexLayoutType.Mesh,
            VertexLayoutType.SkinnedMesh, VertexLayoutType.DepthStream,
        ];

        foreach (VertexLayoutType layout in layouts)
        {
            uint stride = VertexLayouts.Stride(layout);
            foreach (VertexAttribute attribute in VertexLayouts.Attributes(layout).Span)
            {
                Assert.True(attribute.Offset < stride, "an attribute past the end of a vertex");
            }
        }
    }

    [Fact]
    public void TheLayoutsWithNoVertexInputHaveNoAttributes()
    {
        Assert.True(VertexLayouts.Attributes(VertexLayoutType.None).IsEmpty);
        Assert.True(VertexLayouts.Attributes(VertexLayoutType.Custom).IsEmpty);
    }

    /// A skinned draw binds buffer zero as the static stream, so the two share attributes.
    [Fact]
    public void ASkinnedMeshSharesTheStaticStream()
    {
        ReadOnlyMemory<VertexAttribute> mesh = VertexLayouts.Attributes(VertexLayoutType.Mesh);
        ReadOnlyMemory<VertexAttribute> skinned =
            VertexLayouts.Attributes(VertexLayoutType.SkinnedMesh);

        // The same table, not a copy of it. The Beef compared the two spans' pointers; a
        // ReadOnlyMemory carries its array, offset and length, and comparing them says the same
        // thing without a pointer.
        Assert.Equal(mesh, skinned);
    }

    /// The skinning stream sits at locations six and seven, where the shaders pin them.
    [Fact]
    public void TheSkinningStreamSitsAtSixAndSeven()
    {
        VertexBufferLayout layout = VertexLayouts.SkinningStreamBufferLayout();
        Assert.Equal(24u, layout.Stride);

        // Joints are per vertex, not per instance.
        Assert.Equal(VertexStepMode.Vertex, layout.StepMode);
        Assert.Equal(2, layout.Attributes.Length);
        Assert.Equal(6u, layout.Attributes.Span[0].ShaderLocation);
        Assert.Equal(7u, layout.Attributes.Span[1].ShaderLocation);
    }

    [Fact]
    public void ABufferLayoutCarriesItsOwnStrideAndAttributes()
    {
        VertexBufferLayout layout = VertexLayouts.BufferLayout(VertexLayoutType.PositionUVColor);
        Assert.Equal(36u, layout.Stride);
        Assert.Equal(VertexStepMode.Vertex, layout.StepMode);
        Assert.Equal(3, layout.Attributes.Length);
    }

    /// The depth stream reads position and uv by the FULL mesh layout's locations, so one depth
    /// shader works from either stream.
    [Fact]
    public void TheDepthStreamKeepsTheMeshLocations()
    {
        ReadOnlySpan<VertexAttribute> depth =
            VertexLayouts.Attributes(VertexLayoutType.DepthStream).Span;
        ReadOnlySpan<VertexAttribute> mesh =
            VertexLayouts.Attributes(VertexLayoutType.Mesh).Span;

        Assert.Equal(2, depth.Length);
        Assert.Equal(mesh[0].ShaderLocation, depth[0].ShaderLocation);
        Assert.Equal(mesh[0].Format, depth[0].Format);
        Assert.Equal(mesh[2].ShaderLocation, depth[1].ShaderLocation);
        Assert.Equal(mesh[2].Format, depth[1].Format);
    }
}
