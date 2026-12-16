using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.RHI;
using Xunit;

namespace Diligent.VG.Renderer.Tests;

/// Dispatching a slice into a pass, and the cases where a command must be skipped rather than
/// drawn with the wrong pipeline.
public class VGRenderDispatchTests
{
    [Fact]
    public void AnOrdinaryBatchDispatches()
    {
        using RendererFixture fixture = new RendererFixture();
        VGBatch batch = new VGBatch();
        FillBatch(batch, White(), new VGCommand());
        Dispatch(fixture, batch);
    }

    /// An invalid slice draws nothing rather than dispatching a zero length range.
    [Fact]
    public void AnInvalidSliceDrawsNothing()
    {
        using RendererFixture fixture = new RendererFixture();

        ICommandPool? pool = fixture.Device.CreateCommandPool(QueueType.Graphics).Value;
        ICommandEncoder? encoder = pool.CreateEncoder().Value;

        IRenderPassEncoder pass = encoder.BeginRenderPass(new RenderPassDesc());
        fixture.Renderer.Render(pass, 800, 600, 0, new VGRenderSlice());
        pass.End();

        pool.DestroyEncoder(ref encoder);
        fixture.Device.DestroyCommandPool(ref pool);
    }

    /// Every blend mode and draw mode resolves to a pipeline. A blend variant is built on first
    /// use, so this is also what exercises that path.
    [Theory]
    [InlineData(VGBlendMode.Normal)]
    [InlineData(VGBlendMode.Additive)]
    [InlineData(VGBlendMode.Multiply)]
    [InlineData(VGBlendMode.Screen)]
    public void EveryModeResolvesToAPipeline(VGBlendMode blend)
    {
        using RendererFixture fixture = new RendererFixture(false, true);

        foreach (VGDrawMode draw in (ReadOnlySpan<VGDrawMode>)
        [
            VGDrawMode.Default,
            VGDrawMode.DistanceField,
            VGDrawMode.GradientRadial,
            VGDrawMode.GradientConic,
            VGDrawMode.BoxShadow,
        ])
        {
            VGCommand command = new VGCommand
            {
                BlendMode = blend,
                DrawMode = draw,
            };

            VGBatch batch = new VGBatch();
            FillBatch(batch, White(), command);
            Dispatch(fixture, batch);
            Assert.Equal(1, fixture.Renderer.LastRenderStats.Drawn);
        }
    }

    /// WITHOUT the optional shaders, a distance field or gradient command falls back to the
    /// default pipeline rather than being dropped: the text would look wrong, but it draws.
    [Fact]
    public void AMissingOptionalPipelineFallsBackToTheDefault()
    {
        using RendererFixture fixture = new RendererFixture();

        VGCommand command = new VGCommand
        {
            DrawMode = VGDrawMode.DistanceField,
        };

        VGBatch batch = new VGBatch();
        FillBatch(batch, White(), command);
        Dispatch(fixture, batch);
        Assert.Equal(1, fixture.Renderer.LastRenderStats.Drawn);
    }

    /// A box shadow with NO shadow shader is SKIPPED rather than falling back, which is where it
    /// differs from a distance field or a gradient.
    ///
    /// The fallback is wrong here in a way it is not there: the default shader has no notion of
    /// the distance operand the quadrant quads carry, so it would paint them as flat colour over
    /// everything around the box. A missing shadow is better than a black square.
    [Fact]
    public void ABoxShadowWithoutItsShaderIsSkipped()
    {
        using RendererFixture fixture = new RendererFixture();

        VGCommand command = new VGCommand
        {
            DrawMode = VGDrawMode.BoxShadow,
        };

        VGBatch batch = new VGBatch();
        FillBatch(batch, White(), command);
        Dispatch(fixture, batch);

        Assert.Equal(1, fixture.Renderer.LastRenderStats.Skipped);
        Assert.Equal(0, fixture.Renderer.LastRenderStats.Drawn);
    }

    /// WITH the shader it dispatches like anything else, in every blend mode.
    [Theory]
    [InlineData(VGBlendMode.Normal)]
    [InlineData(VGBlendMode.Additive)]
    [InlineData(VGBlendMode.Multiply)]
    [InlineData(VGBlendMode.Screen)]
    public void ABoxShadowWithItsShaderDraws(VGBlendMode blend)
    {
        using RendererFixture fixture = new RendererFixture(false, true);

        VGCommand command = new VGCommand
        {
            DrawMode = VGDrawMode.BoxShadow,
            BlendMode = blend,
        };

        VGBatch batch = new VGBatch();
        FillBatch(batch, White(), command);
        Dispatch(fixture, batch);

        Assert.Equal(1, fixture.Renderer.LastRenderStats.Drawn);
        Assert.Equal(0, fixture.Renderer.LastRenderStats.Skipped);
    }

    /// A box with NO box shaders is SKIPPED: its vertices are not VG vertices, so no other
    /// pipeline can read them.
    [Fact]
    public void ABoxWithoutItsShadersIsSkipped()
    {
        using RendererFixture fixture = new RendererFixture();

        VGBatch batch = new VGBatch();
        FillBoxBatch(batch, White(), new VGCommand());
        Dispatch(fixture, batch);

        Assert.Equal(1, fixture.Renderer.LastRenderStats.Skipped);
        Assert.Equal(0, fixture.Renderer.LastRenderStats.Drawn);
    }

    /// WITH them a box draws in every blend mode, plain and inside a clip path. Boxes are the last
    /// pipeline kind, so a variant table one kind short shows here.
    [Theory]
    [InlineData(VGBlendMode.Normal)]
    [InlineData(VGBlendMode.Additive)]
    [InlineData(VGBlendMode.Multiply)]
    [InlineData(VGBlendMode.Screen)]
    public void ABoxDrawsInEveryBlendModePlainAndClipped(VGBlendMode blend)
    {
        using RendererFixture fixture = new RendererFixture(true, true);

        foreach (bool clipped in (ReadOnlySpan<bool>)[false, true])
        {
            VGCommand command = new VGCommand
            {
                BlendMode = blend,
                ClipMode = clipped ? VGClipMode.Stencil : VGClipMode.None,
            };

            VGBatch batch = new VGBatch();
            FillBoxBatch(batch, White(), command);
            Dispatch(fixture, batch);

            Assert.Equal(1, fixture.Renderer.LastRenderStats.Drawn);
            Assert.Equal(0, fixture.Renderer.LastRenderStats.Skipped);
        }
    }

    /// A stencil phase command with NO stencil pipelines is skipped entirely. A context should not
    /// emit one, but a stale batch must not draw its winding fans as colour.
    [Theory]
    [InlineData(VGFillPhase.StencilWrite)]
    [InlineData(VGFillPhase.StencilCover)]
    [InlineData(VGFillPhase.ClipApply)]
    [InlineData(VGFillPhase.ClipClear)]
    public void AStencilCommandWithoutStencilSupportIsSkipped(VGFillPhase phase)
    {
        using RendererFixture fixture = new RendererFixture();

        VGCommand command = new VGCommand
        {
            FillPhase = phase,
        };

        VGBatch batch = new VGBatch();
        FillBatch(batch, White(), command);
        Dispatch(fixture, batch);

        Assert.Equal(1, fixture.Renderer.LastRenderStats.Skipped);
        Assert.Equal(0, fixture.Renderer.LastRenderStats.Drawn);
    }

    /// With a stencil attachment every phase and rule resolves.
    [Theory]
    [InlineData(VGFillPhase.Direct)]
    [InlineData(VGFillPhase.StencilWrite)]
    [InlineData(VGFillPhase.StencilCover)]
    [InlineData(VGFillPhase.ClipApply)]
    [InlineData(VGFillPhase.ClipClear)]
    public void EveryStencilPhaseResolvesWithAnAttachment(VGFillPhase phase)
    {
        using RendererFixture fixture = new RendererFixture(true, true);

        foreach (FillRule rule in (ReadOnlySpan<FillRule>)[FillRule.NonZero, FillRule.EvenOdd])
        {
            foreach (bool clipped in (ReadOnlySpan<bool>)[false, true])
            {
                VGCommand command = new VGCommand
                {
                    FillPhase = phase,
                    FillRule = rule,
                    ClipMode = clipped ? VGClipMode.Stencil : VGClipMode.None,
                };

                VGBatch batch = new VGBatch();
                FillBatch(batch, White(), command);
                Dispatch(fixture, batch);
                Assert.Equal(1, fixture.Renderer.LastRenderStats.Drawn);
            }
        }
    }

    /// A gradient cover keeps its own per pixel shader, so a complex shape and a simple one are
    /// shaded identically.
    [Theory]
    [InlineData(VGDrawMode.GradientRadial)]
    [InlineData(VGDrawMode.GradientConic)]
    public void AGradientCoverResolvesToItsOwnPipeline(VGDrawMode draw)
    {
        using RendererFixture fixture = new RendererFixture(true, true);

        VGCommand command = new VGCommand
        {
            FillPhase = VGFillPhase.StencilCover,
            DrawMode = draw,
        };

        VGBatch batch = new VGBatch();
        FillBatch(batch, White(), command);
        Dispatch(fixture, batch);
        Assert.Equal(1, fixture.Renderer.LastRenderStats.Drawn);
    }

    /// Every gradient spread resolves to its own sampler and therefore its own bind group, which
    /// the draw binds.
    [Theory]
    [InlineData(VGGradientSpread.Pad)]
    [InlineData(VGGradientSpread.Repeat)]
    [InlineData(VGGradientSpread.Reflect)]
    public void EverySpreadResolvesToABindGroup(VGGradientSpread spread)
    {
        using RendererFixture fixture = new RendererFixture();

        VGCommand command = new VGCommand
        {
            GradientSpread = spread,
        };

        VGBatch batch = new VGBatch();
        FillBatch(batch, White(), command);
        ulong binds = fixture.Device.Counters().BindGroupBinds;
        Dispatch(fixture, batch);
        Assert.True(fixture.Device.Counters().BindGroupBinds > binds,
            "the texture's group is bound");
    }

    /// A scissor clipped command, an empty clip, and an unclipped one all dispatch.
    [Fact]
    public void EveryClipModeDispatches()
    {
        using RendererFixture fixture = new RendererFixture();

        foreach (Rectangle clip in (ReadOnlySpan<Rectangle>)
            [new Rectangle(10, 10, 100, 100), new Rectangle(0, 0, 0, 0)])
        {
            VGCommand command = new VGCommand
            {
                ClipMode = VGClipMode.Scissor,
                ClipRect = clip,
            };

            VGBatch batch = new VGBatch();
            FillBatch(batch, White(), command);
            Dispatch(fixture, batch);
        }
    }

    /// A command with no indices contributes nothing and is skipped before any state is touched.
    [Fact]
    public void AnEmptyCommandIsSkipped()
    {
        using RendererFixture fixture = new RendererFixture();

        VGBatch batch = new VGBatch();
        FillBatch(batch, White(), new VGCommand());

        // A second command covering nothing.
        batch.Commands.Add(new VGCommand());

        Dispatch(fixture, batch);
        Assert.Equal(1, fixture.Renderer.LastRenderStats.Drawn);
    }

    /// The cache KEEPS its key, so two distinct images always have distinct entries.
    ///
    /// This replaces the Beef's two address-reuse cases, which cannot arise here. The Beef keyed
    /// on the image's raw address and never dereferenced it, so a deleted image and a new one the
    /// allocator put at the same address were the same key, and the stored instance id was what
    /// told them apart. A C# dictionary keyed by reference HOLDS the image, so a cached one is
    /// never collected and nothing is ever placed where it was. The id check stays for the one
    /// case that remains, an external key re-registered under a new identity, which
    /// ReRegisteringRebinds covers.
    [Fact]
    public void TwoDistinctImagesNeverShareACacheEntry()
    {
        using RendererFixture fixture = new RendererFixture();
        OwnedImageData first = White();
        OwnedImageData second = White();
        Assert.NotEqual(first.InstanceId, second.InstanceId);

        VGBatch batch = new VGBatch();
        FillBatch(batch, first, new VGCommand());
        fixture.Renderer.BeginFrame(0);
        fixture.Renderer.Prepare(batch, 0, 800, 600);
        Assert.Equal(1, fixture.Renderer.CachedTextureCount);
        uint afterFirst = fixture.LiveTextures;

        VGBatch other = new VGBatch();
        FillBatch(other, second, new VGCommand());
        fixture.Renderer.BeginFrame(1);
        fixture.Renderer.Prepare(other, 1, 800, 600);

        Assert.Equal(2, fixture.Renderer.CachedTextureCount); // its own entry
        Assert.Equal(afterFirst + 1, fixture.LiveTextures); // and its own texture
    }

    /// An asset browser's worth of thumbnails, enough that the cache grows well past any initial
    /// capacity: each image keeps one entry across frames, the same images next frame find theirs,
    /// and evicting one takes exactly its entry.
    [Fact]
    public void HundredsOfImagesKeepOneCacheEntryEachAcrossFramesAndEvictions()
    {
        using RendererFixture fixture = new RendererFixture();
        const int Images = 300;
        byte[] pixels = new byte[4 * 4 * 4];
        List<ImageData> images = [];
        for (int i = 0; i < Images; i++)
        {
            images.Add(new OwnedImageData(4, 4, PixelFormat.RGBA8, pixels,
                ImageColorSpace.Linear));
        }

        // One image first: the count then holds it and the batch's own sources.
        VGContext context = new VGContext();
        context.DrawImage(images[0], new Float2(0, 0));
        fixture.Renderer.BeginFrame(0);
        fixture.Renderer.Prepare(context.GetBatch(), 0, 100, 100);
        int baseline = fixture.Renderer.CachedTextureCount - 1;

        context.Clear();
        foreach (ImageData image in images)
        {
            context.DrawImage(image, new Float2(0, 0));
        }

        fixture.Renderer.BeginFrame(0);
        fixture.Renderer.Prepare(context.GetBatch(), 0, 100, 100);
        Assert.Equal(baseline + Images, fixture.Renderer.CachedTextureCount);

        // The same images next frame find their entries: nothing is added.
        fixture.Renderer.BeginFrame(0);
        fixture.Renderer.Prepare(context.GetBatch(), 0, 100, 100);
        Assert.Equal(baseline + Images, fixture.Renderer.CachedTextureCount);

        // Evicting one image takes exactly its entry; drawing them all again recreates only it.
        VGBatch eviction = new VGBatch();
        eviction.EvictedTextures.Add(images[Images / 2]);
        fixture.Renderer.BeginFrame(0);
        fixture.Renderer.Prepare(eviction, 0, 100, 100);
        Assert.Equal(baseline + Images - 1, fixture.Renderer.CachedTextureCount);
        fixture.Renderer.BeginFrame(0);
        fixture.Renderer.Prepare(context.GetBatch(), 0, 100, 100);
        Assert.Equal(baseline + Images, fixture.Renderer.CachedTextureCount);
    }

    /// A command under an empty clip (a collapsed panel) or one wholly off the target is not
    /// drawn: an empty scissor under a non empty viewport is a validation warning on D3D12.
    [Fact]
    public void ACommandUnderAClipThatLeavesNothingOfTheTargetIsNotDrawn()
    {
        using RendererFixture fixture = new RendererFixture();
        VGContext context = new VGContext();
        context.FillRect(new Rectangle(4, 4, 20, 20), new Color(1.0f, 0.0f, 0.0f, 1.0f));

        // An empty clip (a collapsed panel).
        context.PushClipRect(new Rectangle(10, 10, 0, 0));
        context.FillRect(new Rectangle(4, 4, 20, 20), new Color(0.0f, 1.0f, 0.0f, 1.0f));
        context.PopClip();

        // Wholly off the 64 x 64 target.
        context.PushClipRect(new Rectangle(200, 200, 30, 30));
        context.FillRect(new Rectangle(200, 200, 20, 20), new Color(0.0f, 0.0f, 1.0f, 1.0f));
        context.PopClip();

        // A clip with something in it.
        context.PushClipRect(new Rectangle(8, 8, 16, 16));
        context.FillRect(new Rectangle(4, 4, 20, 20), new Color(1.0f, 1.0f, 0.0f, 1.0f));
        context.PopClip();

        VGBatch batch = context.GetBatch();
        int live = 0;
        foreach (VGCommand command in batch.Commands)
        {
            live += (command.IndexCount > 0) ? 1 : 0;
        }

        fixture.Renderer.BeginFrame(0);
        VGRenderSlice slice = fixture.Renderer.Prepare(batch, 0, 64, 64);
        ICommandPool? pool = fixture.Device.CreateCommandPool(QueueType.Graphics).Value;
        ICommandEncoder? encoder = pool.CreateEncoder().Value;
        IRenderPassEncoder pass = encoder.BeginRenderPass(new RenderPassDesc());
        fixture.Renderer.Render(pass, 64, 64, 0, slice);
        pass.End();
        pool.DestroyEncoder(ref encoder);
        fixture.Device.DestroyCommandPool(ref pool);

        // Whatever the context kept of the two clipped out fills, none of it is drawn.
        VGRenderStats stats = fixture.Renderer.LastRenderStats;
        Assert.Equal(2, stats.Drawn);
        Assert.Equal(live - 2, stats.ClippedOut);
        Assert.Equal(0, stats.Skipped);
    }

    /// Draws that differ only in their pipeline keep the one bind group, and draws under one clip
    /// the one scissor.
    [Fact]
    public void APipelineSwitchKeepsTheBindGroupAndAClipIsSetOnce()
    {
        using RendererFixture fixture = new RendererFixture(withOptionalShaders: true);
        VGBatch batch = new VGBatch();
        OwnedImageData white = White();
        OwnedImageData other = White();
        for (int i = 0; i < 4; i++)
        {
            // Alternating: box, quad, box, quad.
            VGCommand command = new VGCommand
            {
                TextureIndex = 0,
                ClipMode = VGClipMode.Scissor,
                ClipRect = new Rectangle(0, 0, (i < 3) ? 50 : 60, 50),
            };

            if ((i % 2) == 0)
            {
                FillBoxBatch(batch, white, command);
            }
            else
            {
                FillBatch(batch, white, command);
            }
        }

        DeviceCounters before = fixture.Device.Counters();
        Dispatch(fixture, batch);
        DeviceCounters after = fixture.Device.Counters();
        Assert.Equal(4, fixture.Renderer.LastRenderStats.Drawn);
        Assert.Equal(1ul, after.BindGroupBinds - before.BindGroupBinds);
        Assert.Equal(2, fixture.Renderer.LastRenderStats.Scissors);

        // Another texture is another group.
        batch.Textures[1] = other;
        Span<VGCommand> commands = CollectionsMarshal.AsSpan(batch.Commands);
        commands[3].TextureIndex = 1;
        before = fixture.Device.Counters();
        Dispatch(fixture, batch);
        after = fixture.Device.Counters();
        Assert.Equal(2ul, after.BindGroupBinds - before.BindGroupBinds);
    }

    internal static OwnedImageData White() =>
        new OwnedImageData(1, 1, PixelFormat.RGBA8, new byte[] { 255, 255, 255, 255 },
            ImageColorSpace.Linear);

    /// Runs a prepared batch through a real pass encoder. What is being checked is that every
    /// command resolves to something drawable and nothing faults on the way.
    internal static void Dispatch(RendererFixture fixture, VGBatch batch)
    {
        fixture.Renderer.BeginFrame(0);
        VGRenderSlice slice = fixture.Renderer.Prepare(batch, 0, 800, 600);

        ICommandPool? pool = fixture.Device.CreateCommandPool(QueueType.Graphics).Value;
        ICommandEncoder? encoder = pool.CreateEncoder().Value;

        IRenderPassEncoder pass = encoder.BeginRenderPass(new RenderPassDesc());
        fixture.Renderer.Render(pass, 800, 600, 0, slice);
        pass.End();

        pool.DestroyEncoder(ref encoder);
        fixture.Device.DestroyCommandPool(ref pool);
    }

    /// One quad, with a caller supplied command.
    private static void FillBatch(VGBatch batch, ImageData white, VGCommand command)
    {
        batch.Textures.Add(white);
        batch.Vertices.Add(VGVertex.Solid(new Float2(0, 0), Color.Red));
        batch.Vertices.Add(VGVertex.Solid(new Float2(10, 0), Color.Red));
        batch.Vertices.Add(VGVertex.Solid(new Float2(10, 10), Color.Red));
        batch.Vertices.Add(VGVertex.Solid(new Float2(0, 10), Color.Red));
        foreach (uint index in (ReadOnlySpan<uint>)[0, 1, 2, 0, 2, 3])
        {
            batch.Indices.Add(index);
        }

        VGCommand withGeometry = command;
        withGeometry.StartIndex = 0;
        withGeometry.IndexCount = 6;
        batch.Commands.Add(withGeometry);
    }

    /// One analytic box: six box vertices and the Box command drawing them.
    private static void FillBoxBatch(VGBatch batch, ImageData white, VGCommand command)
    {
        batch.Textures.Add(white);
        for (int i = 0; i < 6; i++)
        {
            batch.BoxVertices.Add(new VGBoxVertex());
        }

        VGCommand withGeometry = command;
        withGeometry.DrawMode = VGDrawMode.Box;
        withGeometry.StartIndex = 0;
        withGeometry.IndexCount = 6;
        batch.Commands.Add(withGeometry);
    }
}
