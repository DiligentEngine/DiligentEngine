using System;
using System.Collections.Generic;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Render.Tests;

/// The renderer registry, the jitter, and the draw emission.
public sealed class RendererRegistryTests
{
    /// A renderer's INDEX is its dispatch id, which is what a producer stamps onto its data.
    [Fact]
    public void RegisteringAssignsTheDispatchIds()
    {
        RendererRegistry registry = new RendererRegistry();
        TestRenderer meshes = new TestRenderer(RenderCategories.Opaque);
        TestRenderer sprites = new TestRenderer(RenderCategories.Transparent);

        registry.Register(meshes);
        registry.Register(sprites);

        Assert.Equal(0, meshes.RendererId);
        Assert.Equal(1, sprites.RendererId);
        Assert.Same(meshes, registry.ById(0));
        Assert.Same(sprites, registry.ById(1));
    }

    /// A plugin's renderer removed as it unloads: the others keep their ids, so data stamped with
    /// them still routes, and the next registration takes the freed id.
    [Fact]
    public void ARemovedRenderersIdIsFreedAndTheOthersKeepTheirs()
    {
        RendererRegistry registry = new RendererRegistry();
        TestRenderer meshes = new TestRenderer(RenderCategories.Opaque);
        TestRenderer plugin = new TestRenderer(RenderCategories.Transparent);
        TestRenderer after = new TestRenderer(RenderCategories.Transparent);
        registry.Register(meshes);
        registry.Register(plugin);
        registry.Register(after);
        ushort pluginId = plugin.RendererId;
        ushort afterId = after.RendererId;

        registry.Unregister(plugin);
        Assert.Null(registry.ById(pluginId));
        Assert.Same(after, registry.ById(afterId));
        Assert.Same(meshes, registry.ById(meshes.RendererId));
        Assert.Equal(2, registry.Count);

        // Not registered: nothing changes.
        registry.Unregister(plugin);
        Assert.Equal(2, registry.Count);

        TestRenderer reloaded = new TestRenderer(RenderCategories.Transparent);
        registry.Register(reloaded);
        Assert.Equal(pluginId, reloaded.RendererId);
        Assert.Same(reloaded, registry.ById(pluginId));
        Assert.Equal(3, registry.Count);
        TestRenderer fourth = new TestRenderer(RenderCategories.Opaque);
        registry.Register(fourth);
        Assert.Equal(3, fourth.RendererId);
    }

    /// Two renderers can share a CATEGORY and still be routed apart, which is exactly what the
    /// dispatch id is for.
    [Fact]
    public void TwoRenderersCanShareACategory()
    {
        RendererRegistry registry = new RendererRegistry();
        TestRenderer meshes = new TestRenderer(RenderCategories.Transparent);
        TestRenderer sprites = new TestRenderer(RenderCategories.Transparent);

        registry.Register(meshes);
        registry.Register(sprites);

        Assert.NotEqual(meshes.RendererId, sprites.RendererId);
        Assert.Equal(2, registry.Count);
    }

    [Fact]
    public void RegisteringTwiceRegistersOnce()
    {
        RendererRegistry registry = new RendererRegistry();
        TestRenderer renderer = new TestRenderer(RenderCategories.Opaque);

        registry.Register(renderer);
        registry.Register(renderer);
        registry.Register(null);

        Assert.Equal(1, registry.Count);
    }

    /// An unknown id answers nothing rather than reading past the end.
    [Fact]
    public void AnUnknownIdAnswersNothing()
    {
        RendererRegistry registry = new RendererRegistry();
        Assert.Null(registry.ById(0));
        Assert.Null(registry.ById(999));
    }

    /// The default render data routes to the FIRST registered renderer, so mesh data written before
    /// anything else existed needs no change.
    [Fact]
    public void TheDefaultDataRoutesToTheFirstRenderer()
    {
        RendererRegistry registry = new RendererRegistry();
        TestRenderer meshes = new TestRenderer(RenderCategories.Opaque);
        registry.Register(meshes);

        MeshRenderData data = new MeshRenderData();
        Assert.Same(meshes, registry.ById(data.RendererId));
    }

    /// The sequence is deterministic, within its range, and does not repeat quickly: a jitter that
    /// repeated would defeat the accumulation it exists to feed.
    [Fact]
    public void TheJitterSequenceIsSpreadAndDeterministic()
    {
        for (uint i = 0; i < 32; i++)
        {
            float value = TaaJitter.HaltonSeq(i, 2);
            Assert.True((value >= 0.0f) && (value < 1.0f));
            Assert.Equal(value, TaaJitter.HaltonSeq(i, 2));
        }

        // The first few terms of the base two sequence are the halves, then the quarters.
        Assert.True(Abs(TaaJitter.HaltonSeq(0, 2) - 0.5f) < 0.0001f);
        Assert.True(Abs(TaaJitter.HaltonSeq(1, 2) - 0.25f) < 0.0001f);
        Assert.True(Abs(TaaJitter.HaltonSeq(2, 2) - 0.75f) < 0.0001f);
    }

    /// The jitter is CENTRED and scaled to a single texel, so it samples within a pixel rather than
    /// smearing across several.
    [Fact]
    public void TheJitterStaysWithinOneTexel()
    {
        for (uint i = 0; i < 16; i++)
        {
            Diligent.Core.Float2 jitter = TaaJitter.HaltonJitter(i, 1920, 1080);
            Assert.True(Abs(jitter.X) <= (1.0f / 1920.0f) + 0.000001f);
            Assert.True(Abs(jitter.Y) <= (1.0f / 1080.0f) + 0.000001f);
        }
    }

    /// A degenerate extent does not divide by nothing.
    [Fact]
    public void AZeroSizedTargetStillJitters()
    {
        Diligent.Core.Float2 jitter = TaaJitter.HaltonJitter(3, 0, 0);
        Assert.True(Abs(jitter.X) <= 1.0f);
        Assert.True(Abs(jitter.Y) <= 1.0f);
    }

    /// Two successive frames jitter DIFFERENTLY, which is the whole point.
    [Fact]
    public void SuccessiveFramesJitterDifferently()
    {
        Diligent.Core.Float2 first = TaaJitter.HaltonJitter(0, 800, 600);
        Diligent.Core.Float2 second = TaaJitter.HaltonJitter(1, 800, 600);
        Assert.True((first.X != second.X) || (first.Y != second.Y));
    }

    /// A draw with no pipeline or no indices is SKIPPED rather than recorded: the path is indexed
    /// only, and recording it would be a draw of nothing.
    [Fact]
    public void AnIncompleteDrawIsNotEmitted()
    {
        RecordingRenderEncoder recorder = new RecordingRenderEncoder();

        DrawEmitState state = default;
        DrawEmitter.EmitDraw(recorder, default, ref state);
        Assert.Equal(0, recorder.DrawCount);
        Assert.Equal(0, recorder.PipelineCount);
    }

    /// A renderer that resolves nothing, for the routing tests.
    private sealed class TestRenderer : Renderer
    {
        private readonly ushort[] m_categories;

        public TestRenderer(ushort category) => m_categories = [category];

        public override ReadOnlySpan<ushort> SupportedCategories => m_categories;

        public override void Resolve(RenderRecordContext context, ReadOnlySpan<DrawItem> items,
            List<ResolvedDraw> outDraws)
        {
        }
    }
}
