using Diligent.Core;
using Diligent.RHI;
using Xunit;

namespace Diligent.VG.Renderer.Tests;

/// What an unchanged batch does not do again: its upload, the scissor and the bind group.
public sealed class VGUploadSkipTests
{
    /// A window whose GUI did not change draws its last batch again: the slot's buffers hold it
    /// from the last frame that used the slot, so nothing is written. What changes the bytes (a
    /// Clear and a redraw, another extent) uploads, and a slice that differs forgets the ones
    /// after it, whose bytes it may write over.
    [Fact]
    public void ABatchTheSlotAlreadyHoldsIsNotUploadedAgain()
    {
        using RendererFixture fixture = new RendererFixture();
        VGRenderer renderer = fixture.Renderer;

        VGContext window = new VGContext();
        DrawWindow(window);
        VGContext popup = new VGContext();
        popup.FillRect(new Rectangle(0, 0, 10, 10), Color.Green);

        renderer.BeginFrame(0);
        VGRenderSlice first = renderer.Prepare(window.GetBatch(), 0, 800, 600);
        Assert.True(first.IsValid);
        Assert.Equal(1ul, renderer.GeometryUploadCount);
        renderer.BeginFrame(1); // the other slot holds nothing yet
        _ = renderer.Prepare(window.GetBatch(), 1, 800, 600);
        Assert.Equal(2ul, renderer.GeometryUploadCount);

        // The same batch in slot 0 again: already there, and the slice is the same.
        renderer.BeginFrame(0);
        VGRenderSlice again = renderer.Prepare(window.GetBatch(), 0, 800, 600);
        Assert.Equal(2ul, renderer.GeometryUploadCount);
        Assert.True(again.IsValid);
        Assert.Equal(first.VertexByteOffset, again.VertexByteOffset);
        Assert.Equal(first.IndexByteOffset, again.IndexByteOffset);
        Assert.Equal(first.DrawCommandCount, again.DrawCommandCount);

        // Another extent decides its layers' bounds: uploaded.
        renderer.BeginFrame(0);
        _ = renderer.Prepare(window.GetBatch(), 0, 640, 480);
        Assert.Equal(3ul, renderer.GeometryUploadCount);

        // Two slices in slot 1, both kept; then the first redrawn, which forgets the second.
        PrepareBoth(renderer, window, popup);
        Assert.Equal(4ul, renderer.GeometryUploadCount); // the window held, the popup written
        PrepareBoth(renderer, window, popup);
        Assert.Equal(4ul, renderer.GeometryUploadCount); // both held
        window.Clear();
        DrawWindow(window);
        PrepareBoth(renderer, window, popup);
        Assert.Equal(6ul, renderer.GeometryUploadCount); // a new revision, and the popup after it
    }

    [Fact]
    public void TheScissorIsSetOnlyWhereTheClipChanges()
    {
        using RendererFixture fixture = new RendererFixture(false, true);

        // Three unclipped shapes, then two inside one clip rect, then one unclipped again: three
        // scissors (the viewport, the clip, the viewport).
        VGContext context = new VGContext();
        context.FillRect(new Rectangle(0, 0, 8, 8), Color.Red);
        context.FillCircle(new Float2(20, 20), 4, Color.Blue);
        context.FillRect(new Rectangle(30, 0, 8, 8), Color.Green);
        context.PushClipRect(new Rectangle(0, 32, 32, 32));
        context.FillRect(new Rectangle(0, 32, 8, 8), Color.Red);
        context.FillCircle(new Float2(20, 50), 4, Color.Blue);
        context.PopClip();
        context.FillRect(new Rectangle(40, 40, 8, 8), Color.Green);

        Draw(fixture, context.GetBatch());
        Assert.True(fixture.Renderer.LastRenderStats.Drawn >= 3);
        Assert.Equal(3, fixture.Renderer.LastRenderStats.Scissors);
    }

    /// A box between two fills switches pipeline twice; the one texture stays bound throughout.
    [Fact]
    public void TheBindGroupSurvivesAPipelineSwitch()
    {
        using RendererFixture fixture = new RendererFixture(false, true);

        VGContext boxes = new VGContext();
        boxes.SetAnalyticBoxes(true);
        boxes.FillRect(new Rectangle(0, 0, 8, 8), Color.Red);
        boxes.DrawBox(new Rectangle(10, 10, 20, 20), new CornerRadii(4.0f), Color.Blue);
        boxes.FillRect(new Rectangle(40, 40, 8, 8), Color.Green);

        DeviceCounters before = fixture.Device.Counters();
        Draw(fixture, boxes.GetBatch());
        DeviceCounters after = fixture.Device.Counters();
        Assert.Equal(3, fixture.Renderer.LastRenderStats.Drawn);
        Assert.True(after.PipelineBinds - before.PipelineBinds >= 3);
        Assert.Equal(1ul, after.BindGroupBinds - before.BindGroupBinds);
    }

    private static void DrawWindow(VGContext context)
    {
        context.FillRect(new Rectangle(10, 10, 100, 50), Color.Red);
        context.FillCircle(new Float2(50, 50), 20, Color.Blue);
    }

    private static void PrepareBoth(VGRenderer renderer, VGContext window, VGContext popup)
    {
        renderer.BeginFrame(1);
        _ = renderer.Prepare(window.GetBatch(), 1, 800, 600);
        _ = renderer.Prepare(popup.GetBatch(), 1, 800, 600);
    }

    private static void Draw(RendererFixture fixture, VGBatch batch)
    {
        ICommandPool? pool = fixture.Device.CreateCommandPool(QueueType.Graphics).Value;
        ICommandEncoder? encoder = pool.CreateEncoder().Value;

        fixture.Renderer.BeginFrame(0);
        VGRenderSlice slice = fixture.Renderer.Prepare(batch, 0, 64, 64);
        Assert.True(slice.IsValid);
        IRenderPassEncoder pass = encoder.BeginRenderPass(new RenderPassDesc());
        fixture.Renderer.Render(pass, 64, 64, 0, slice);
        pass.End();

        pool.DestroyEncoder(ref encoder);
        fixture.Device.DestroyCommandPool(ref pool);
    }
}
