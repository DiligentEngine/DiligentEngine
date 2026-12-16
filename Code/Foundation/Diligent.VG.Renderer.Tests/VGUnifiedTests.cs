using System;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.RHI;
using Xunit;

namespace Diligent.VG.Renderer.Tests;

/// What the unified pipeline joins into one draw, and what still ends one. What it draws is the
/// backend suite's to check, which draws every scene of its own both ways.
public class VGUnifiedTests
{
    private static readonly Color Ink = Color.Red;

    /// Shapes, boxes, shadows, images of either alpha and rectangle clips, in turn.
    [Fact]
    public void AMixedRunIsOneDraw()
    {
        ImageData photo = Picture();
        ImageData icon = Picture();
        int draws = Draws(context =>
        {
            for (int i = 0; i < 5; i++)
            {
                context.DrawBox(new Rectangle(0, 0, 20, 20), default, Ink);
                context.FillRect(new Rectangle(30, 0, 20, 20), Ink);
                context.DrawImage(photo, new Rectangle(60, 0, 20, 20));
                context.PushClipRect(new Rectangle(i, 0, 50, 50));
                context.DrawImagePremultiplied(icon, new Rectangle(0, 0, 20, 20),
                    new Rectangle(0, 0, 1, 1), 1.0f);
                context.FillBoxShadow(new Rectangle(0, 0, 20, 20), default, 4.0f, Ink);
                context.PopClip();
            }
        });

        Assert.Equal(1, draws);
    }

    /// A draw has four textures; a fifth starts another, which can sample the first again.
    [Fact]
    public void AFifthTextureStartsAnotherDraw()
    {
        ImageData[] pictures = [Picture(), Picture(), Picture(), Picture(), Picture()];
        Assert.Equal(1, Draws(context => DrawEach(context, pictures.AsSpan(0, 4))));
        Assert.Equal(2, Draws(context =>
        {
            DrawEach(context, pictures);
            DrawEach(context, pictures.AsSpan(0, 1));
        }));
    }

    /// The blend is pipeline state, so it ends a draw, and what follows it starts a third.
    [Fact]
    public void ABlendModeHasADrawOfItsOwn()
    {
        Assert.Equal(3, Draws(context =>
        {
            context.FillRect(new Rectangle(0, 0, 20, 20), Ink);
            context.SetBlendMode(VGBlendMode.Additive);
            context.DrawBox(new Rectangle(0, 0, 20, 20), default, Ink);
            context.FillRect(new Rectangle(0, 0, 20, 20), Ink);
            context.SetBlendMode(VGBlendMode.Normal);
            context.FillRect(new Rectangle(0, 0, 20, 20), Ink);
        }));
    }

    /// Clipped to nothing, or off the target: left out and counted, as one draw each would be.
    [Fact]
    public void WhatIsClippedAwayIsCountedAndNotDrawn()
    {
        using RendererFixture fixture = new RendererFixture(false, true, true);
        VGContext context = Context();
        context.PushClipRect(new Rectangle(5000, 0, 50, 50));
        context.DrawBox(new Rectangle(5000, 0, 20, 20), default, Ink);
        context.PopClip();
        VGRenderDispatchTests.Dispatch(fixture, context.GetBatch());

        Assert.Equal(0, fixture.Renderer.LastRenderStats.Drawn);
        Assert.Equal(1, fixture.Renderer.LastRenderStats.ClippedOut);
    }

    /// An unchanged batch is uploaded once; one drawn anew is rebuilt, its old joins gone.
    [Fact]
    public void AnUnchangedBatchIsUploadedOnceAndAChangedOneAgain()
    {
        using RendererFixture fixture = new RendererFixture(false, true, true);
        VGContext context = Context();
        context.DrawBox(new Rectangle(0, 0, 20, 20), default, Ink);
        VGRenderDispatchTests.Dispatch(fixture, context.GetBatch());
        VGRenderDispatchTests.Dispatch(fixture, context.GetBatch());
        Assert.Equal(1UL, fixture.Renderer.GeometryUploadCount);

        context.SetBlendMode(VGBlendMode.Additive);
        context.DrawBox(new Rectangle(0, 0, 20, 20), default, Ink);
        VGRenderDispatchTests.Dispatch(fixture, context.GetBatch());
        Assert.Equal(2UL, fixture.Renderer.GeometryUploadCount);
        Assert.Equal(2, fixture.Renderer.LastRenderStats.Drawn);
    }

    /// More boxes than the records hold: the frame that overflows draws nothing, and the next has
    /// room.
    [Fact]
    public void RecordsGrowForTheNextFrame()
    {
        using RendererFixture fixture = new RendererFixture(false, true, true);
        VGContext context = Context();
        for (int i = 0; i < 3000; i++)
        {
            context.DrawBox(new Rectangle(0, 0, 20, 20), default, Ink);
        }

        VGRenderDispatchTests.Dispatch(fixture, context.GetBatch());
        Assert.Equal(0, fixture.Renderer.LastRenderStats.Drawn);
        VGRenderDispatchTests.Dispatch(fixture, context.GetBatch());
        Assert.Equal(1, fixture.Renderer.LastRenderStats.Drawn);
    }

    /// An external view registered again under the same image, or let go, takes the groups naming
    /// the old one with it.
    [Fact]
    public void AViewThatChangesIsDrawnWithAgain()
    {
        using RendererFixture fixture = new RendererFixture(false, true, true);
        ImageData picture = Picture();
        TextureHandle texture = fixture.Device.CreateTexture(
            TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 4, 4)).Value;
        TextureViewHandle first = fixture.Device.CreateTextureView(texture,
            new TextureViewDesc()).Value;
        TextureViewHandle second = fixture.Device.CreateTextureView(texture,
            new TextureViewDesc()).Value;

        VGContext context = Context();
        context.DrawImage(picture, new Rectangle(0, 0, 20, 20));
        fixture.Renderer.RegisterExternalTexture(picture, first);
        VGRenderDispatchTests.Dispatch(fixture, context.GetBatch());
        fixture.Renderer.RegisterExternalTexture(picture, second);
        fixture.Device.DestroyTextureView(ref first);
        VGRenderDispatchTests.Dispatch(fixture, context.GetBatch());
        Assert.Equal(1, fixture.Renderer.LastRenderStats.Drawn);

        fixture.Renderer.UnregisterExternalTexture(picture);
        fixture.Device.DestroyTextureView(ref second);
        fixture.Device.DestroyTexture(ref texture);
        VGRenderDispatchTests.Dispatch(fixture, context.GetBatch());
        Assert.Equal(1, fixture.Renderer.LastRenderStats.Drawn);
    }

    private static int Draws(Action<VGContext> record)
    {
        using RendererFixture fixture = new RendererFixture(false, true, true);
        VGContext context = Context();
        record(context);
        VGRenderDispatchTests.Dispatch(fixture, context.GetBatch());
        Assert.Equal(0, fixture.Renderer.LastRenderStats.Skipped);
        return fixture.Renderer.LastRenderStats.Drawn;
    }

    private static VGContext Context()
    {
        VGContext context = new VGContext();
        context.SetAnalyticBoxes(true);
        context.SetLayers(true);
        return context;
    }

    private static void DrawEach(VGContext context, ReadOnlySpan<ImageData> pictures)
    {
        foreach (ImageData picture in pictures)
        {
            context.DrawImage(picture, new Rectangle(0, 0, 20, 20));
        }
    }

    private static OwnedImageData Picture() => VGRenderDispatchTests.White();
}
