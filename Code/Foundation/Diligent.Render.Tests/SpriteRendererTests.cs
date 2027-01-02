namespace Diligent.Render.Tests;

using System.Collections.Generic;
using Diligent.RHI;
using Xunit;

/// The sprite renderer's view slots.
public sealed class SpriteRendererTests
{
    /// Every run of a view draws, however many the view resolves. Each Resolve took a view slot
    /// from a ring of eight a frame: transparent sprites interleaved with other renderers' draws
    /// resolve one run at a time, and past the eighth run of a frame the rest drew nothing.
    [Fact]
    public void EveryRunOfAViewDraws()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        if (!fixture.Ready)
        {
            return;
        }

        IDevice device = fixture.Device!;
        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = 4,
            Height = 4,
            Usage = TextureUsage.Sampled,
        };

        TextureHandle texture = device.CreateTexture(textureDesc).Value;
        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
        };

        TextureViewHandle textureView = device.CreateTextureView(texture, viewDesc).Value;
        try
        {
            // The renderer, and its bind group over the texture, go before the texture.
            using SpriteRenderer sprites = new SpriteRenderer(device, fixture.Shaders!, 2);
            Assert.True(sprites.Initialize().IsOk);
            SpriteRenderData sprite = new SpriteRenderData
            {
                Texture = textureView,
                Category = RenderCategories.Transparent,
            };

            DrawItem[] items = [new DrawItem(0, sprite)];
            RenderRecordContext context = new RenderRecordContext();
            List<ResolvedDraw> draws = [];
            const uint Runs = 12;
            sprites.PrepareFrame(Runs, 0);
            for (uint run = 0; run < Runs; run++)
            {
                sprites.Resolve(context, items, draws);
            }

            sprites.FinishFrame();
            Assert.Equal((int)Runs, draws.Count);

            // One view, one slot.
            Assert.Equal(1u, sprites.ViewSlotsUsed);
        }
        finally
        {
            device.DestroyTextureView(ref textureView);
            device.DestroyTexture(ref texture);
        }
    }

    /// A sprite samples with its texture's own sampler (nearest for pixel art), and sprites of
    /// one texture but different samplers draw apart; one with none takes the renderer's.
    [Fact]
    public void ASpriteSamplesWithItsTexturesOwnSampler()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        if (!fixture.Ready)
        {
            return;
        }

        IDevice device = fixture.Device!;
        TextureHandle texture = device.CreateTexture(new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = 4,
            Height = 4,
            Usage = TextureUsage.Sampled,
        }).Value;
        TextureViewHandle textureView = device.CreateTextureView(texture, new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
        }).Value;
        SamplerHandle nearest = device.CreateSampler(new SamplerDesc
        {
            MinFilter = FilterMode.Nearest,
            MagFilter = FilterMode.Nearest,
        }).Value;
        try
        {
            using SpriteRenderer sprites = new SpriteRenderer(device, fixture.Shaders!, 2);
            Assert.True(sprites.Initialize().IsOk);
            SpriteRenderData Sprite(SamplerHandle sampler) => new SpriteRenderData
            {
                Texture = textureView,
                Sampler = sampler,
                Category = RenderCategories.Transparent,
            };

            DrawItem[] items =
            [
                new DrawItem(0, Sprite(nearest)),
                new DrawItem(0, Sprite(nearest)),
                new DrawItem(0, Sprite(SamplerHandle.Invalid)),
            ];
            RenderRecordContext context = new RenderRecordContext();
            List<ResolvedDraw> draws = [];
            sprites.PrepareFrame((uint)items.Length, 0);
            sprites.Resolve(context, items, draws);
            sprites.FinishFrame();

            // The two nearest sprites draw as one run, the third apart, each with its own group.
            Assert.Equal(2, draws.Count);
            Assert.Equal(2u, draws[0].InstanceCount);
            Assert.Equal(1u, draws[1].InstanceCount);
            Assert.NotEqual(draws[0].DrawSet, draws[1].DrawSet);
        }
        finally
        {
            device.DestroySampler(ref nearest);
            device.DestroyTextureView(ref textureView);
            device.DestroyTexture(ref texture);
        }
    }
}
