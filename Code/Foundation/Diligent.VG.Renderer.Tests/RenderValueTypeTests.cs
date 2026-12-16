using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Xunit;

namespace Diligent.VG.Renderer.Tests;

/// The renderer's value types: the defaults a `new` loads, and the upload layouts the vertex and
/// uniform declarations describe.
///
/// These are the Beef's field initialisers, which in C# only run for `new` and not for `default`.
/// Every one of them is a value a caller relies on without setting it, so each is checked here:
/// the Beef had no suite of its own for them because a Beef struct cannot be had any other way.
public class RenderValueTypeTests
{
    /// A slice is INVALID until Prepare fills it, so a zeroed one draws nothing.
    [Fact]
    public void ASliceStartsInvalidAndEmpty()
    {
        VGRenderSlice slice = new VGRenderSlice();

        Assert.False(slice.IsValid);
        Assert.Equal(0u, slice.VertexByteOffset);
        Assert.Equal(0u, slice.IndexByteOffset);
        Assert.Equal(0u, slice.BoxVertexByteOffset);
        Assert.Equal(0u, slice.UniformByteOffset);
        Assert.Equal(0, slice.DrawCommandStart);
        Assert.Equal(0, slice.DrawCommandCount);
        Assert.Equal(0, slice.LayerStart);
        Assert.Equal(0, slice.LayerCount);

        // And `default` agrees here, because every default is the zero: a slice is the one value
        // type in the module where the two cannot drift apart.
        Assert.False(default(VGRenderSlice).IsValid);
    }

    [Fact]
    public void StatsStartAtNothingCounted()
    {
        VGRenderStats stats = new VGRenderStats();

        Assert.Equal(0, stats.Drawn);
        Assert.Equal(0, stats.Skipped);
        Assert.Equal(0, stats.ClippedOut);
        Assert.Equal(0, stats.Layers);
    }

    /// A single sample pass with NO stencil attachment, which is the plain pass every host can
    /// run. A host that wants the quality pass says so.
    [Fact]
    public void ATargetConfigDefaultsToThePlainPass()
    {
        VGTargetConfig config = new VGTargetConfig();

        Assert.Equal(1u, config.SampleCount);
        Assert.Equal(TextureFormat.Undefined, config.DepthStencilFormat);
        Assert.Equal(VGBlendSpace.Linear, config.BlendSpace);
    }

    [Fact]
    public void AScissorRectStartsEmpty()
    {
        ScissorRect scissor = new ScissorRect();

        Assert.Equal(0, scissor.X);
        Assert.Equal(0, scissor.Y);
        Assert.Equal(0u, scissor.Width);
        Assert.Equal(0u, scissor.Height);
    }

    /// The identity projection and the distance field atlas parameters a 512 square coverage
    /// atlas has, so a caller that only sets the projection still gets a working block.
    [Fact]
    public void TheUniformsDefaultToAnIdentityProjectionAndA512Atlas()
    {
        VGUniforms uniforms = new VGUniforms();

        Assert.Equal(Float4x4.Identity(), uniforms.Projection);
        Assert.Equal(4.0f, uniforms.DistanceFieldPixelRange);
        Assert.Equal(512.0f, uniforms.DistanceFieldAtlasWidth);
        Assert.Equal(512.0f, uniforms.DistanceFieldAtlasHeight);
        Assert.Equal(0.0f, uniforms.BlendSpace); // linear, not encoded
    }

    [Fact]
    public void TheBlurUniformsDefaultToOneTexelOverTheWholeRegion()
    {
        VGBlurUniforms blur = new VGBlurUniforms();

        Assert.Equal(new Float2(0.0f, 0.0f), blur.Step);
        Assert.Equal(new Float2(1.0f, 1.0f), blur.Region);
        Assert.Equal(1.0f, blur.Sigma);
        Assert.Equal(0.0f, blur.Radius);
    }

    /// A blur pass reuses a VGUniforms sized slot, so its block must fit in one.
    [Fact]
    public void ABlurBlockFitsAUniformSlot() =>
        Assert.True(Marshal.SizeOf<VGBlurUniforms>() <= Marshal.SizeOf<VGUniforms>(),
            $"blur {Marshal.SizeOf<VGBlurUniforms>()}, uniforms {Marshal.SizeOf<VGUniforms>()}");

    /// The stride the vertex layout declares has to be the stride the struct has, or the GPU reads
    /// every vertex after the first from the wrong place.
    [Fact]
    public void TheRenderVertexIsTheStrideItDeclares()
    {
        Assert.Equal(VGRenderVertex.SizeInBytes, Marshal.SizeOf<VGRenderVertex>());

        // And it is VGVertex's own stride: the upload is a straight copy, not a repack.
        Assert.Equal(VGVertex.SizeInBytes, VGRenderVertex.SizeInBytes);
    }

    /// A fresh vertex is OPAQUE WHITE at full coverage, so a caller that sets only a position
    /// draws something rather than nothing.
    [Fact]
    public void AFreshRenderVertexIsOpaqueWhiteAtFullCoverage()
    {
        VGRenderVertex vertex = new VGRenderVertex();

        Assert.Equal(new Color(1, 1, 1, 1), vertex.Color);
        Assert.Equal(1.0f, vertex.Coverage);
        Assert.Equal(new Float2(0, 0), vertex.Position);
        Assert.Equal(new Float2(0, 0), vertex.TexCoord);
        Assert.Equal(new Float2(0, 0), vertex.Effect);
    }

    /// The renderer copies the batch's vertices as bytes, so both layouts must be the same one.
    [Fact]
    public void AVertexIsARenderVertexByteForByte()
    {
        VGVertex source = new VGVertex
        {
            Position = new Float2(3.0f, 4.0f),
            TexCoord = new Float2(5.0f, 6.0f),
            Color = new Color(0.1f, 0.2f, 0.3f, 0.4f),
            Coverage = 0.5f,
            Effect = new Float2(7.0f, 8.0f),
        };

        ReadOnlySpan<VGVertex> one = [source];
        VGRenderVertex copied = MemoryMarshal.Cast<VGVertex, VGRenderVertex>(one)[0];
        Assert.Equal(new VGRenderVertex(source), copied);
    }

    /// Every field crosses, the colour UNCONVERTED: the vertex shader does the single sRGB decode,
    /// and converting here as well would decode twice.
    [Fact]
    public void AVertexCrossesFieldForFieldWithItsColourUntouched()
    {
        VGVertex source = new VGVertex
        {
            Position = new Float2(3.0f, 4.0f),
            TexCoord = new Float2(0.25f, 0.75f),
            Color = new Color(0.5f, 0.25f, 0.125f, 0.5f),
            Coverage = 0.5f,
            Effect = new Float2(-1.0f, 2.0f),
        };

        VGRenderVertex vertex = new VGRenderVertex(source);

        Assert.Equal(source.Position, vertex.Position);
        Assert.Equal(source.TexCoord, vertex.TexCoord);
        Assert.Equal(source.Color, vertex.Color);
        Assert.Equal(source.Coverage, vertex.Coverage);
        Assert.Equal(source.Effect, vertex.Effect);
    }

    /// The pipeline tables size themselves by this, so it has to be every kind: a count short by
    /// one leaves the last kind's pipelines unbuilt and its draws silently skipped.
    [Fact]
    public void ThePipelineCountCoversEveryKind()
    {
        Assert.Equal(PipelineKinds.Count, Enum.GetValues<PipelineKind>().Length);

        // Layer is last, which is what Count is written in terms of.
        Assert.Equal((int)PipelineKind.Unified, PipelineKinds.Count - 1);
    }

    /// None is the zero, so a command that names no stencil role is an ordinary colour draw.
    [Fact]
    public void AnUnsetStencilRoleIsAnOrdinaryDraw() =>
        Assert.Equal(StencilRole.None, default(StencilRole));

    /// A cached texture holds no handle and no bind groups until the cache fills it, and is not
    /// external: a texture the renderer made is a texture the renderer destroys.
    [Fact]
    public void ACachedTextureStartsEmptyAndOwned()
    {
        CachedTexture cached = new CachedTexture();

        Assert.Null(cached.Source);
        Assert.Equal(0ul, cached.SourceId);
        Assert.False(cached.GpuTexture.IsValid);
        Assert.False(cached.View.IsValid);
        Assert.Empty(cached.BindGroups);
        Assert.False(cached.External);
    }
}
