using System;
using System.Globalization;
using Diligent.RHI;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Materials.Tests;

/// The pipeline key: what it distinguishes, and what the predefined layouts describe.
public class PipelineConfigTests
{
    [Fact]
    public void TheSameStateHashesAndComparesTheSame()
    {
        PipelineConfig a = PipelineConfig.ForOpaqueMesh("forward");
        PipelineConfig b = PipelineConfig.ForOpaqueMesh("forward");
        Assert.Equal(a, b);
        Assert.Equal(a.ContentHash, b.ContentHash);

        // And the 32 bit hash agrees with the 64 bit one, being folded down from it.
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void DifferentRenderStateIsADifferentPipeline()
    {
        PipelineConfig opaque = PipelineConfig.ForOpaqueMesh("forward");
        PipelineConfig transparent = PipelineConfig.ForTransparentMesh("forward");

        // Blend and depth both differ.
        Assert.NotEqual(opaque, transparent);
        Assert.NotEqual(opaque.ContentHash, transparent.ContentHash);
    }

    /// The shader name is part of the key: the same state on a different shader is a different
    /// pipeline.
    [Fact]
    public void TheShaderNameIsPartOfTheKey()
    {
        PipelineConfig forward = PipelineConfig.ForOpaqueMesh("forward");
        PipelineConfig unlit = PipelineConfig.ForOpaqueMesh("unlit");
        Assert.NotEqual(forward, unlit);
        Assert.NotEqual(forward.ContentHash, unlit.ContentHash);
    }

    /// And so are the shader FLAGS, which pick the permutation. This is the axis that is
    /// orthogonal to the fixed function state: same state, different code.
    [Fact]
    public void TheShaderFlagsAreOrthogonalToTheState()
    {
        PipelineConfig plain = PipelineConfig.ForOpaqueMesh("forward");
        PipelineConfig skinned = PipelineConfig.ForOpaqueMesh("forward", ShaderFlags.Skinned);
        Assert.NotEqual(plain, skinned);
        Assert.NotEqual(plain.ContentHash, skinned.ContentHash);

        // The state itself is identical: only the permutation differs.
        Assert.Equal(plain.BlendMode, skinned.BlendMode);
        Assert.Equal(plain.DepthMode, skinned.DepthMode);
    }

    /// The cache asks for the key on every lookup, many times a frame.
    [Fact]
    public void TheKeyIsMadeWithoutAllocating()
    {
        PipelineConfig config = PipelineConfig.ForOpaqueMesh("forward");
        ulong first = config.ContentHash;

        long before = GC.GetAllocatedBytesForCurrentThread();
        ulong second = config.ContentHash;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(first, second);
        Assert.Equal(0, allocated);
    }

    /// Every field that changes the pipeline has to change the key, or a cache serves the wrong
    /// one.
    [Fact]
    public void EveryStateFieldMovesTheKey()
    {
        PipelineConfig baseline = PipelineConfig.ForOpaqueMesh("forward");

        void Differs(PipelineConfig changed, string what)
        {
            Assert.True(baseline != changed,
                string.Create(CultureInfo.InvariantCulture, $"{what} compared equal"));
            Assert.True(baseline.ContentHash != changed.ContentHash,
                string.Create(CultureInfo.InvariantCulture, $"{what} hashed the same"));
        }

        PipelineConfig changed = baseline;
        changed.VertexLayout = VertexLayoutType.PositionOnly;
        Differs(changed, "vertex layout");

        changed = baseline;
        changed.Instanced = true;
        Differs(changed, "instancing");

        changed = baseline;
        changed.Topology = PrimitiveTopology.LineList;
        Differs(changed, "topology");

        changed = baseline;
        changed.CullMode = CullModeConfig.Front;
        Differs(changed, "cull mode");

        changed = baseline;
        changed.FrontFace = FrontFace.CW;
        Differs(changed, "front face");

        changed = baseline;
        changed.FillMode = FillMode.Wireframe;
        Differs(changed, "fill mode");

        changed = baseline;
        changed.ColorWriteMask = ColorWriteMask.Red;
        Differs(changed, "colour write mask");

        changed = baseline;

        // Anything but the convention's own: the baseline IS Depth.Nearer.
        changed.DepthCompare = Depth.Farther;
        Differs(changed, "depth compare");

        changed = baseline;
        changed.DepthFormat = TextureFormat.Depth16Unorm;
        Differs(changed, "depth format");

        changed = baseline;
        changed.DepthBias = 4;
        Differs(changed, "depth bias");

        changed = baseline;
        changed.SampleCount = 4;
        Differs(changed, "sample count");

        changed = baseline;
        changed.DepthOnly = true;
        Differs(changed, "depth only");

        changed = baseline;
        changed.WriteAuxTargets = false;
        Differs(changed, "aux target writes");

        changed = baseline;
        changed.CustomVertexStride = 24;
        Differs(changed, "custom stride");

        changed = baseline;
        changed.CustomAttributeCount = 3;
        Differs(changed, "custom attribute count");

        changed = baseline;
        changed.BlendMode = BlendMode.Additive;
        Differs(changed, "blend mode");

        changed = baseline;
        changed.DepthMode = DepthMode.Disabled;
        Differs(changed, "depth mode");

        changed = baseline;
        changed.DepthClamp = true;
        Differs(changed, "depth clamp");
    }

    /// The slope scale is part of the key like every other field: two configs differing only there
    /// are different pipelines, apart in the comparison and in the hash.
    [Fact]
    public void TheSlopeScaleIsPartOfTheKey()
    {
        PipelineConfig biased = PipelineConfig.ForOpaqueMesh("forward");
        biased.DepthBiasSlopeScale = 2.0f;
        PipelineConfig plain = PipelineConfig.ForOpaqueMesh("forward");

        // The comparison separates them, and so does the hash.
        Assert.NotEqual(plain, biased);
        Assert.NotEqual(plain.ContentHash, biased.ContentHash);
    }

    /// Only the ACTIVE colour formats matter: the slots past the target count are never read, and
    /// two configs differing only there describe the same pipeline.
    [Fact]
    public void OnlyTheActiveColourFormatsCount()
    {
        PipelineConfig a = PipelineConfig.ForOpaqueMesh("forward");
        PipelineConfig b = PipelineConfig.ForOpaqueMesh("forward");
        b.ColorFormats[3] = TextureFormat.RGBA16Float;

        // Slot three is past the one active target.
        Assert.Equal(a, b);
        Assert.Equal(a.ContentHash, b.ContentHash);

        // Once it IS active, it separates them.
        a.ColorTargetCount = 4;
        b.ColorTargetCount = 4;
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void ThePresetsDescribeWhatTheyAreFor()
    {
        PipelineConfig skybox = PipelineConfig.ForSkybox("sky");
        Assert.Equal(VertexLayoutType.PositionOnly, skybox.VertexLayout);

        // Drawn AT the far plane: only a cleared pixel passes.
        Assert.Equal(Depth.NearerOrEqual, skybox.DepthCompare);

        // Seen from the inside.
        Assert.Equal(CullModeConfig.Front, skybox.CullMode);
        Assert.Equal(DepthMode.ReadOnly, skybox.DepthMode);

        PipelineConfig sprites = PipelineConfig.ForSprites("sprite");
        Assert.Equal(VertexLayoutType.PositionUVColor, sprites.VertexLayout);
        Assert.Equal(BlendMode.AlphaBlend, sprites.BlendMode);

        // A quad has no meaningful facing.
        Assert.Equal(CullModeConfig.None, sprites.CullMode);

        PipelineConfig fullscreen = PipelineConfig.ForFullscreen("post");

        // The vertex stage makes its own triangle.
        Assert.Equal(VertexLayoutType.None, fullscreen.VertexLayout);
        Assert.Equal(DepthMode.Disabled, fullscreen.DepthMode);
        Assert.Equal(CullModeConfig.None, fullscreen.CullMode);
    }

    /// A DEFAULTED config is not a usable one, and this is the case that says so out loud.
    ///
    /// C# runs a struct's field initialisers only through a constructor, and nine of these fields
    /// have a non-zero default. The Beef's `.()` ran them, so the trap does not exist there; here
    /// `default` would quietly describe a pipeline with no vertex layout, no culling, depth
    /// disabled and no colour target.
    [Fact]
    public void ADefaultedConfigIsNotTheConstructedOne()
    {
        PipelineConfig constructed = new PipelineConfig();
        PipelineConfig defaulted = default;

        Assert.NotEqual(constructed, defaulted);
        Assert.Equal(VertexLayoutType.Mesh, constructed.VertexLayout);
        Assert.Equal(DepthMode.ReadWrite, constructed.DepthMode);
        Assert.Equal(CullModeConfig.Back, constructed.CullMode);
        Assert.Equal(1, constructed.ColorTargetCount);
        Assert.Equal(1, constructed.SampleCount);
        Assert.True(constructed.WriteAuxTargets);
        Assert.Equal(TextureFormat.BGRA8Unorm, constructed.ColorFormats[0]);

        // What `default` gives instead, so the difference is on the record.
        Assert.Equal(VertexLayoutType.None, defaulted.VertexLayout);
        Assert.Equal(0, defaulted.ColorTargetCount);
        Assert.False(defaulted.WriteAuxTargets);
    }
}
