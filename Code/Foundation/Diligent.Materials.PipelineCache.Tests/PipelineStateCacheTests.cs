using Diligent.RHI;
using Diligent.RHI.Null;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Materials.PipelineCache.Tests;

/// Building, caching, and rebuilding a pipeline when its shader is reloaded.
public class PipelineStateCacheTests
{
    [Fact]
    public void APipelineIsBuiltOnceAndServedThereafter()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        fixture.CookBothStages("forward");
        PipelineConfig config = PipelineConfig.ForOpaqueMesh("forward");

        RenderPipelineHandle first = fixture.Cache.GetPipeline(config, fixture.Layout);
        Assert.True(first.IsValid);
        Assert.Equal(1, fixture.Cache.Size);

        RenderPipelineHandle second = fixture.Cache.GetPipeline(config, fixture.Layout);
        Assert.Equal(first, second);
        Assert.Equal(1, fixture.Cache.Size);
    }

    /// The reload path: invalidating bumps the shader's version, and the next request
    /// notices on a single integer compare.
    [Fact]
    public void AReloadedShaderRebuildsAndDestroysTheStalePipeline()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        fixture.CookBothStages("forward");
        PipelineConfig config = PipelineConfig.ForOpaqueMesh("forward");

        RenderPipelineHandle original = fixture.Cache.GetPipeline(config, fixture.Layout);
        Assert.True(original.IsValid);
        uint live = ((NullDevice)fixture.Device).LiveRenderPipelineCount;

        _ = fixture.Shaders.InvalidateShader("forward");

        RenderPipelineHandle rebuilt = fixture.Cache.GetPipeline(config, fixture.Layout);
        Assert.True(rebuilt.IsValid);
        Assert.NotEqual(original, rebuilt);
        Assert.Equal(1, fixture.Cache.Size);

        // The stale one left the device's table; the device keeps it while a frame in flight
        // draws with it.
        Assert.Equal(live, ((NullDevice)fixture.Device).LiveRenderPipelineCount);
    }

    /// And once rebuilt it settles: a second request at the same version is a hit again,
    /// so polling does not rebuild every frame after a reload.
    [Fact]
    public void TheRebuiltPipelineIsThenCachedAgain()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        fixture.CookBothStages("forward");
        PipelineConfig config = PipelineConfig.ForOpaqueMesh("forward");

        _ = fixture.Cache.GetPipeline(config, fixture.Layout);
        _ = fixture.Shaders.InvalidateShader("forward");

        RenderPipelineHandle rebuilt = fixture.Cache.GetPipeline(config, fixture.Layout);
        ulong builds = fixture.Cache.BuildAttempts;
        Assert.Equal(rebuilt, fixture.Cache.GetPipeline(config, fixture.Layout));
        Assert.Equal(builds, fixture.Cache.BuildAttempts);
    }

    /// Invalidating a DIFFERENT shader leaves this one alone: the version is per shader,
    /// which is what keeps one reload from rebuilding the whole cache.
    [Fact]
    public void InvalidatingAnotherShaderDoesNotRebuildThisOne()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        fixture.CookBothStages("forward");
        fixture.CookBothStages("unlit");

        PipelineConfig config = PipelineConfig.ForOpaqueMesh("forward");
        RenderPipelineHandle original = fixture.Cache.GetPipeline(config, fixture.Layout);

        _ = fixture.Shaders.InvalidateShader("unlit");
        Assert.Equal(original, fixture.Cache.GetPipeline(config, fixture.Layout));
    }

    [Fact]
    public void DifferentRenderStateIsADifferentEntry()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        fixture.CookBothStages("forward");

        RenderPipelineHandle opaque = fixture.Cache.GetPipeline(
            PipelineConfig.ForOpaqueMesh("forward"), fixture.Layout);
        RenderPipelineHandle transparent = fixture.Cache.GetPipeline(
            PipelineConfig.ForTransparentMesh("forward"), fixture.Layout);

        Assert.True(opaque.IsValid);
        Assert.True(transparent.IsValid);
        Assert.NotEqual(opaque, transparent);
        Assert.Equal(2, fixture.Cache.Size);
    }

    /// The target format is part of the key too: the same material drawn into an HDR target
    /// and an LDR one needs two pipelines.
    [Fact]
    public void TheColourOverrideIsPartOfTheKey()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        fixture.CookBothStages("forward");
        PipelineConfig config = PipelineConfig.ForOpaqueMesh("forward");

        RenderPipelineHandle plain = fixture.Cache.GetPipeline(config, fixture.Layout);
        RenderPipelineHandle hdr = fixture.Cache.GetPipeline(config, fixture.Layout,
            TextureFormat.RGBA16Float);

        Assert.NotEqual(plain, hdr);
        Assert.Equal(2, fixture.Cache.Size);
    }

    /// A depth only config needs no fragment stage at all, so it builds against a shader
    /// that has only a vertex variant cooked.
    [Fact]
    public void ADepthOnlyConfigBuildsWithoutAFragmentShader()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();

        // Deliberately no fragment variant.
        fixture.Cook("shadow", Diligent.Shaders.ShaderStage.Vertex);

        PipelineConfig config = PipelineConfig.ForOpaqueMesh("shadow");
        config.DepthOnly = true;
        config.VertexLayout = VertexLayoutType.PositionOnly;

        Assert.True(fixture.Cache.GetPipeline(config, fixture.Layout).IsValid);
    }

    /// A shader with no vertex variant cannot produce a pipeline, and the failure is an
    /// invalid handle rather than a half built one.
    [Fact]
    public void AMissingVertexVariantFailsTheBuild()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        PipelineConfig config = PipelineConfig.ForOpaqueMesh("absent");

        Assert.False(fixture.Cache.GetPipeline(config, fixture.Layout).IsValid);

        // The entry is still recorded, so a later request after the shader arrives finds
        // it and rebuilds rather than retrying from nothing every draw.
        Assert.Equal(1, fixture.Cache.Size);
    }

    /// And a config that DOES want a fragment stage fails when only the vertex one exists,
    /// rather than quietly building a pipeline that writes nothing.
    [Fact]
    public void AMissingFragmentVariantFailsAColourBuild()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        fixture.Cook("half", Diligent.Shaders.ShaderStage.Vertex);

        Assert.False(fixture.Cache
            .GetPipeline(PipelineConfig.ForOpaqueMesh("half"), fixture.Layout).IsValid);
    }

    /// A failed entry rebuilds once its shader turns up, without needing the cache cleared.
    [Fact]
    public void AFailedEntryRecoversWhenTheShaderArrives()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        PipelineConfig config = PipelineConfig.ForOpaqueMesh("late");

        Assert.False(fixture.Cache.GetPipeline(config, fixture.Layout).IsValid);

        fixture.CookBothStages("late");

        // The version poll is what notices: cooking alone does not bump it, so the
        // invalidation is what a reload would do.
        _ = fixture.Shaders.InvalidateShader("late");

        Assert.True(fixture.Cache.GetPipeline(config, fixture.Layout).IsValid);
        Assert.Equal(1, fixture.Cache.Size);
    }

    /// Clearing destroys everything live, which is what shutdown wants.
    [Fact]
    public void ClearingEmptiesTheCache()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        fixture.CookBothStages("forward");

        _ = fixture.Cache.GetPipeline(PipelineConfig.ForOpaqueMesh("forward"), fixture.Layout);
        _ = fixture.Cache.GetPipeline(PipelineConfig.ForSkybox("forward"), fixture.Layout);
        Assert.Equal(2, fixture.Cache.Size);

        uint live = ((NullDevice)fixture.Device).LiveRenderPipelineCount;
        fixture.Cache.Clear();
        Assert.Equal(0, fixture.Cache.Size);
        Assert.Equal(live - 2, ((NullDevice)fixture.Device).LiveRenderPipelineCount);
    }

    /// Every vertex layout and every state preset has to reach a built pipeline, because a
    /// combination that silently fails is a draw that renders nothing.
    [Fact]
    public void EveryPresetBuilds()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        fixture.CookBothStages("s");

        PipelineConfig[] presets =
        [
            PipelineConfig.ForOpaqueMesh("s"),
            PipelineConfig.ForTransparentMesh("s"),
            PipelineConfig.ForSkybox("s"),
            PipelineConfig.ForSprites("s"),
            PipelineConfig.ForFullscreen("s"),
        ];

        foreach (PipelineConfig config in presets)
        {
            Assert.True(fixture.Cache.GetPipeline(config, fixture.Layout).IsValid);
        }

        Assert.Equal(5, fixture.Cache.Size);
    }

    /// A skinned draw binds two vertex buffers, and an instanced one only the mesh's (its
    /// offsets are a storage buffer), so the buffer assembly has to hold for each shape.
    [Fact]
    public void TheVertexStreamShapesAllBuild()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        fixture.CookBothStages("s");

        PipelineConfig skinned = PipelineConfig.ForOpaqueMesh("s");
        skinned.VertexLayout = VertexLayoutType.SkinnedMesh;
        skinned.Instanced = true;
        Assert.True(fixture.Cache.GetPipeline(skinned, fixture.Layout).IsValid,
            "mesh and skinning streams");

        PipelineConfig instanced = PipelineConfig.ForOpaqueMesh("s");
        instanced.Instanced = true;
        Assert.True(fixture.Cache.GetPipeline(instanced, fixture.Layout).IsValid);

        // No vertex input at all, so no buffers to assemble.
        Assert.True(fixture.Cache
            .GetPipeline(PipelineConfig.ForFullscreen("s"), fixture.Layout).IsValid);
    }

    /// A fragment stage writing NO colour is a real configuration: a masked shadow pass
    /// discards on alpha and writes only depth. Zero targets must be honoured exactly
    /// rather than falling back to one.
    [Fact]
    public void AZeroTargetFragmentStageIsHonoured()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        fixture.CookBothStages("masked_shadow");

        PipelineConfig config = PipelineConfig.ForOpaqueMesh("masked_shadow");
        config.ColorTargetCount = 0;

        Assert.True(fixture.Cache.GetPipeline(config, fixture.Layout).IsValid);
    }

    /// Multiple render targets: the G buffer shape builds, and the aux write flag is part
    /// of the key so a transparent draw over it gets its own pipeline.
    [Fact]
    public void TheMultiTargetShapeBuildsAndTheAuxFlagKeysIt()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        fixture.CookBothStages("gbuffer");

        PipelineConfig opaque = PipelineConfig.ForOpaqueMesh("gbuffer");
        opaque.ColorTargetCount = 3;
        opaque.ColorFormats[1] = TextureFormat.RGBA16Float;
        opaque.ColorFormats[2] = TextureFormat.RG16Float;

        PipelineConfig blended = opaque;
        blended.BlendMode = BlendMode.AlphaBlend;
        blended.WriteAuxTargets = false;

        Assert.True(fixture.Cache.GetPipeline(opaque, fixture.Layout).IsValid);
        Assert.True(fixture.Cache.GetPipeline(blended, fixture.Layout).IsValid);
        Assert.Equal(2, fixture.Cache.Size);
    }

    /// An additive material adds its colour weighted by its alpha, so a mesh particle under one
    /// fades with its tint's alpha rather than only darkening.
    [Fact]
    public void AnAdditiveMaterialWeightsItsColourByItsAlpha()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        fixture.CookBothStages("gbuffer");
        NullDevice device = (NullDevice)fixture.Device;

        PipelineConfig additive = PipelineConfig.ForOpaqueMesh("gbuffer");
        additive.BlendMode = BlendMode.Additive;
        NullRenderPipeline? pso =
            device.RenderPipelineOf(fixture.Cache.GetPipeline(additive, fixture.Layout));
        Assert.NotNull(pso);
        BlendState? blend = pso.ColorTargets[0].Blend;
        Assert.NotNull(blend);
        Assert.Equal(BlendFactor.SrcAlpha, blend.Value.Color.SrcFactor);
        Assert.Equal(BlendFactor.One, blend.Value.Color.DstFactor);
    }

    /// A depth-clamp config clamps where the device can, and clips where it cannot: asking
    /// for it without the feature is invalid.
    [Fact]
    public void ADepthClampConfigClampsWhereTheDeviceCanAndClipsWhereItCannot()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        fixture.CookBothStages("shadow");
        NullDevice device = (NullDevice)fixture.Device;

        PipelineConfig clipped = PipelineConfig.ForOpaqueMesh("shadow");
        clipped.DepthOnly = true;
        clipped.VertexLayout = VertexLayoutType.PositionOnly;
        PipelineConfig clamped = clipped;
        clamped.DepthClamp = true;
        Assert.NotEqual(clipped, clamped);
        Assert.NotEqual(clipped.ContentHash, clamped.ContentHash);

        DeviceFeatures features = device.Features;
        features.DepthClamp = true;
        device.Features = features;
        NullRenderPipeline? clampedPso =
            device.RenderPipelineOf(fixture.Cache.GetPipeline(clamped, fixture.Layout));
        Assert.NotNull(clampedPso);
        Assert.False(clampedPso.Primitive.DepthClipEnabled);
        NullRenderPipeline? clippedPso =
            device.RenderPipelineOf(fixture.Cache.GetPipeline(clipped, fixture.Layout));
        Assert.NotNull(clippedPso);
        Assert.True(clippedPso.Primitive.DepthClipEnabled);

        // Without the feature: a fresh cache builds the clamped config clipping.
        features.DepthClamp = false;
        device.Features = features;
        using PipelineStateCache unsupported =
            new PipelineStateCache(fixture.Shaders, fixture.Device);
        NullRenderPipeline? fallback =
            device.RenderPipelineOf(unsupported.GetPipeline(clamped, fixture.Layout));
        Assert.NotNull(fallback);
        Assert.True(fallback.Primitive.DepthClipEnabled);
        unsupported.Clear();
    }

    /// Configs apart in any field are apart (the hash left out the slope bias, so a shadow
    /// caster and the camera prepass shared one pipeline); a failed build waits for its shader
    /// to change rather than running again every draw; a pipeline a reload superseded is
    /// destroyed as its replacement is made (nothing freed it before shutdown).
    [Fact]
    public void ConfigsApartInAnyFieldAreApartAndAFailureWaitsForTheShader()
    {
        using PipelineCacheFixture fixture = new PipelineCacheFixture();
        fixture.CookBothStages("shadow");
        PipelineStateCache cache = fixture.Cache;

        PipelineConfig caster = PipelineConfig.ForOpaqueMesh("shadow");
        caster.DepthBiasSlopeScale = 1.5f;
        PipelineConfig prepass = caster;
        prepass.DepthBiasSlopeScale = 0.0f;
        RenderPipelineHandle a = cache.GetPipeline(caster, fixture.Layout);
        RenderPipelineHandle b = cache.GetPipeline(prepass, fixture.Layout);
        Assert.True(a.IsValid && b.IsValid);
        Assert.NotEqual(a, b);
        Assert.Equal(2, cache.Size);

        // A name held elsewhere finds the same entry: the name is matched, not where it lives.
        // The Beef's view pointed at other storage; a C# string of the same characters is the
        // same question asked a different way.
        PipelineConfig again = caster;
        again.ShaderName = new string(['s', 'h', 'a', 'd', 'o', 'w']);
        Assert.Equal(a, cache.GetPipeline(again, fixture.Layout));

        // A shader with no variants fails once, and is not built again on every draw after.
        PipelineConfig broken = PipelineConfig.ForOpaqueMesh("missing");
        Assert.False(cache.GetPipeline(broken, fixture.Layout).IsValid);
        ulong tried = cache.BuildAttempts;
        for (int draw = 0; draw < 10; draw++)
        {
            Assert.False(cache.GetPipeline(broken, fixture.Layout).IsValid);
        }

        Assert.Equal(tried, cache.BuildAttempts);
        _ = fixture.Shaders.InvalidateShader("missing"); // an edit: worth trying again
        _ = cache.GetPipeline(broken, fixture.Layout);
        Assert.Equal(tried + 1, cache.BuildAttempts);

        // A pipeline a reload superseded is destroyed as its replacement is made.
        uint before = ((NullDevice)fixture.Device).LiveRenderPipelineCount;
        _ = fixture.Shaders.InvalidateShader("shadow");
        Assert.NotEqual(a, cache.GetPipeline(caster, fixture.Layout));
        Assert.Equal(before, ((NullDevice)fixture.Device).LiveRenderPipelineCount);
    }
}
