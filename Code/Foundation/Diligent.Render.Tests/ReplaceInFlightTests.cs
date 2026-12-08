using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

namespace Diligent.Render.Tests;

/// Replacing GPU resources while frames in flight may use them: the renderer destroys what it
/// replaces at once, and the device keeps it until the GPU is done, so nothing waits for the GPU
/// (a wait inside a frame drops the frame on the web) and no pass keeps a retire list of its own.
/// And a cache keyed on view handles never hands back a group built over a destroyed view.
public sealed class ReplaceInFlightTests
{
    private static TextureViewHandle MakeView(IDevice device, out TextureHandle texture)
    {
        texture = device.CreateTexture(TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 4, 4, 1,
            "ReplaceInFlightTests.MakeView")).Value;
        return device.CreateTextureView(texture, new TextureViewDesc
        {
            Label = "ReplaceInFlightTests.MakeView",
        }).Value;
    }

    /// A group over an empty layout; the layout is left to the device's teardown.
    private static BindGroupHandle MakeBindGroup(IDevice device)
    {
        BindGroupLayoutHandle layout = device.CreateBindGroupLayout(new BindGroupLayoutDesc
        {
            Label = "ReplaceInFlightTests.MakeBindGroup",
        }).Value;

        return device.CreateBindGroup(new BindGroupDesc
        {
            Layout = layout,
            Label = "ReplaceInFlightTests.MakeBindGroup",
        }).Value;
    }

    [Fact]
    public void AUniformRingGrowsMidFrameWithoutWaitingForTheGpuAndItsOldBufferGoes()
    {
        using NullDevice device = new NullDevice();
        using DynamicUniformRing ring = new DynamicUniformRing(device, 2, 256,
            BufferUsage.Uniform | BufferUsage.CopyDst, "test.ring");
        Assert.True(ring.Reserve(4));
        BufferHandle first = ring.Buffer;
        Assert.True(first.IsValid);
        int waitsBefore = device.WaitCount;

        // A frame asked for more than the ring held.
        Assert.True(ring.Reserve(64));
        Assert.NotEqual(first, ring.Buffer);

        // Destroyed, the device keeping it for frames in flight.
        Assert.Null(device.Describe(first));

        // And never a wait for the GPU.
        Assert.Equal(waitsBefore, device.WaitCount);
    }

    [Fact]
    public void ABindGroupCacheNeverHandsBackAGroupBuiltOverADestroyedView()
    {
        using NullDevice device = new NullDevice();
        TextureViewHandle view = MakeView(device, out TextureHandle texture);
        BindGroupCache cache = new BindGroupCache();
        BindGroupInputs inputs = new BindGroupInputs(1);
        inputs.Set(0, view, 1);
        cache.Store(view, inputs, MakeBindGroup(device));
        Assert.True(cache.Find(view, inputs, out BindGroupHandle stale).IsValid);

        // The view goes and a new one is made in its slot, with the same generation as before.
        TextureViewHandle old = view;
        device.DestroyTextureView(ref view);
        device.DestroyTexture(ref texture);
        TextureViewHandle fresh = MakeView(device, out texture);
        Assert.Equal(old.Index, fresh.Index);
        BindGroupInputs freshInputs = new BindGroupInputs(1);
        freshInputs.Set(0, fresh, 1);

        // Another handle: no group for it.
        Assert.False(cache.Find(fresh, freshInputs, out stale).IsValid);
        Assert.False(stale.IsValid);
        cache.Release(group =>
        {
            BindGroupHandle doomed = group;
            device.DestroyBindGroup(ref doomed);
        });

        TextureViewHandle freshView = fresh;
        device.DestroyTextureView(ref freshView);
        device.DestroyTexture(ref texture);
    }

    [Fact]
    public void ACacheKeyedOnViewsDropsTheGroupsOfDestroyedViewsAndOnlyThose()
    {
        using NullDevice device = new NullDevice();
        TextureViewHandle kept = MakeView(device, out TextureHandle keptTexture);
        TextureViewHandle gone = MakeView(device, out TextureHandle goneTexture);
        Dictionary<TextureViewHandle, BindGroupHandle> groups = [];
        groups[kept] = MakeBindGroup(device);
        groups[gone] = MakeBindGroup(device);
        BindGroupHandle goneGroup = groups[gone];
        TextureViewHandle goneKey = gone;
        device.DestroyTextureView(ref gone);

        BindGroups.DropGroupsOfDestroyedViews(device, groups);
        Assert.Single(groups);
        Assert.True(groups.ContainsKey(kept));
        Assert.False(groups.ContainsKey(goneKey));

        // Its group destroyed.
        Assert.False(device.LayoutOf(goneGroup).IsValid);

        // Nothing more to drop.
        BindGroups.DropGroupsOfDestroyedViews(device, groups);
        Assert.Single(groups);

        // Through a copy of each handle, where the Beef destroyed through the iterator's ref: a
        // C# dictionary hands out no ref to a value, and the dictionary is dropped straight
        // after.
        foreach (BindGroupHandle value in groups.Values)
        {
            BindGroupHandle group = value;
            device.DestroyBindGroup(ref group);
        }

        device.DestroyTextureView(ref kept);
        device.DestroyTexture(ref keptTexture);
        device.DestroyTexture(ref goneTexture);
    }

    /// A quality level's shadows tier sizes the cascades and the atlas; a frame slot made at
    /// another size remakes its textures when it next prepares, the old ones destroyed (the
    /// device keeps them while frames in flight sample them).
    [Fact]
    public void ANewShadowResolutionRemakesEachSlotsTexturesDestroyingTheOld()
    {
        using NullDevice device = new NullDevice();
        using ShadowSystem shadows = new ShadowSystem(device, 2);
        Assert.True(ShadowSystem.Initialize().IsOk);

        // The sizes before the levels: 1024 cascades, a 2048 atlas of 512 tiles.
        TextureViewHandle cascades = shadows.PrepareFrame(0, 1);
        Assert.True(cascades.IsValid);
        Assert.Equal(1024u, device.Describe(device.TextureOf(cascades))!.Value.Width);
        TextureViewHandle atlas = shadows.PrepareAtlas(0);
        Assert.True(atlas.IsValid);
        Assert.Equal(2048u, device.Describe(device.TextureOf(atlas))!.Value.Width);
        Assert.Equal(16u, ShadowSystem.AtlasTileCapacity);
        ulong atlasGeneration = shadows.AtlasGeneration;

        // The same sizes again: nothing is remade.
        Assert.Equal(cascades, shadows.PrepareFrame(0, 1));
        Assert.Equal(atlas, shadows.PrepareAtlas(0));

        // Low: 512 cascades, a 1024 atlas of 256 tiles, still 16 of them.
        shadows.SetResolutions(512, 256);
        Assert.Equal(512u, shadows.Resolution);
        Assert.Equal(1024u, shadows.AtlasResolution);
        TextureViewHandle smaller = shadows.PrepareFrame(0, 1);
        Assert.True(smaller.IsValid);
        Assert.Equal(512u, device.Describe(device.TextureOf(smaller))!.Value.Width);
        TextureViewHandle smallerAtlas = shadows.PrepareAtlas(0);
        Assert.True(smallerAtlas.IsValid);
        Assert.Equal(1024u, device.Describe(device.TextureOf(smallerAtlas))!.Value.Width);
        Assert.Equal(16u, ShadowSystem.AtlasTileCapacity);

        // The cached static tiles redraw.
        Assert.NotEqual(atlasGeneration, shadows.AtlasGeneration);

        // Each old texture and its views destroyed.
        Assert.False(device.IsLive(cascades));
        Assert.False(device.IsLive(atlas));

        // Only the cascades change: the atlas, at the same tile, stays.
        ulong kept = shadows.AtlasGeneration;
        shadows.SetResolutions(768, 256);
        Assert.Equal(768u,
            device.Describe(device.TextureOf(shadows.PrepareFrame(0, 1)))!.Value.Width);
        Assert.Equal(smallerAtlas, shadows.PrepareAtlas(0));
        Assert.Equal(kept, shadows.AtlasGeneration);
    }

    /// Views of one frame drawing the sky at different sample counts each keep their pipeline.
    /// One cached pipeline was rebuilt for each view whose layout differed, destroying the one a
    /// view declared earlier in the frame still drew with when the graph ran (an editor viewport
    /// with MSAA beside a Game tab without).
    [Fact]
    public void ViewsOfOneFrameDrawingTheSkyAtDifferentSampleCountsEachKeepTheirPipeline()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        if (!fixture.Ready)
        {
            return;
        }

        IDevice device = fixture.Device!;
        using SkyPass sky = new SkyPass(device, fixture.Shaders!, 2);
        Assert.True(sky.Initialize().IsOk);
        TextureViewHandle envView = MakeView(device, out TextureHandle envTexture);
        ICommandPool? pool = null;
        ICommandEncoder? encoder = null;
        try
        {
            pool = device.CreateCommandPool(QueueType.Graphics).Value;
            encoder = pool.CreateEncoder().Value;

            using Diligent.RenderGraph.RenderGraph graph =
                new Diligent.RenderGraph.RenderGraph(device);
            graph.SetOutputSize(64, 64);
            StaleUses stale = new StaleUses();
            RhiLog.SetSink(stale.Take);
            try
            {
                ulong bindsBefore = device.Counters().PipelineBinds;
                uint[] counts = [4, 1];
                for (uint frame = 0; frame < 3; frame++)
                {
                    graph.BeginFrame((int)(frame % 2));
                    RGHandle env = graph.ImportTarget("env", envTexture, envView);
                    for (uint view = 0; view < 2; view++)
                    {
                        RGTextureDesc color = new RGTextureDesc(TextureFormat.RGBA16Float, 64, 64);
                        color.SampleCount = counts[view];
                        RGTextureDesc velocity = new RGTextureDesc(RenderFormats.GVelocity, 64, 64);
                        velocity.SampleCount = counts[view];
                        RGTextureDesc depth = new RGTextureDesc(TextureFormat.Depth32Float, 64, 64);
                        depth.SampleCount = counts[view];
                        sky.DeclareSky(graph, graph.CreateTransient("hdr", color),
                            graph.CreateTransient("velocity", velocity),
                            graph.CreateTransient("depth", depth), env, envView,
                            TextureFormat.RGBA16Float, TextureFormat.Depth32Float,
                            Float4x4.Identity(), Float4x4.Identity(), new Float2(0, 0),
                            new Float2(0, 0), new Float3(0, 0, 0), 1.0f, new Float3(0, 1, 0),
                            0.5f, new Float3(1, 1, 1), 1.0f, 0, 0, 64, 64, frame % 2, view, 1,
                            counts[view]);
                    }

                    Assert.True(graph.Execute(encoder).IsOk);
                    graph.EndFrame();
                    graph.Reset();
                }

                // Each view's sky drew, every frame.
                Assert.Equal(6ul, device.Counters().PipelineBinds - bindsBefore);
                Assert.Equal(0, stale.Count);
            }
            finally
            {
                RhiLog.SetSink(null);
            }
        }
        finally
        {
            if (encoder != null)
            {
                pool!.DestroyEncoder(ref encoder);
            }

            if (pool != null)
            {
                device.DestroyCommandPool(ref pool);
            }

            device.DestroyTextureView(ref envView);
            device.DestroyTexture(ref envTexture);
        }
    }

    private sealed class StaleUses
    {
        public int Count { get; private set; }

        public void Take(string line)
        {
            if (line.Contains("[RHI] stale", StringComparison.Ordinal))
            {
                Count++;
            }
        }
    }
}
