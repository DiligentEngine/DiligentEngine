using System.Collections.Generic;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// The renderer seam: the clip and culling test every node's draw asks, what a rect is in device
/// pixels, and the recording a frame does of what it drew and changed.
///
/// NOT PORTED FROM A BEEF SUITE. The Beef reaches DrawContext through DrawingTests and
/// CullingTests, which build a scene of nodes, so both sit inside the module's cycle. The
/// culling test and the device rect are arithmetic a node's draw depends on every frame, so they
/// are checked here against a VGContext directly.
public class DrawContextTests
{
    private sealed class CountingBaker : IPictureBaker
    {
        public ulong Generation => 1;

        public PictureRegion? AtlasRegion(Diligent.VG.SVG.SVGDocument document, uint width,
            uint height, bool mask) => null;

        public Diligent.Imaging.ImageData? Baked(Diligent.VG.SVG.SVGDocument document, uint width,
            uint height) => null;
    }

    [Fact]
    public void ItBorrowsTheContextAndCarriesTheScale()
    {
        VGContext vg = new VGContext();
        DrawContext ctx = new DrawContext(vg, 2.0f);

        Assert.Same(vg, ctx.VG);
        Assert.Equal(2.0f, ctx.DpiScale);

        // A scale of one unless told otherwise, culling on, no frame and no baker.
        DrawContext plain = new DrawContext(vg);
        Assert.Equal(1.0f, plain.DpiScale);
        Assert.True(plain.Culling);
        Assert.Equal(0u, plain.Frame);
        Assert.Null(plain.PictureBaker);

        plain.Frame = 9;
        IPictureBaker baker = new CountingBaker();
        plain.PictureBaker = baker;
        Assert.Equal(9u, plain.Frame);
        Assert.Same(baker, plain.PictureBaker);
    }

    [Fact]
    public void AClipDecidesWhatCanShowWithAMarginAroundIt()
    {
        VGContext vg = new VGContext();
        DrawContext ctx = new DrawContext(vg);

        // With no clip, everything can show and there are no bounds to report.
        Assert.True(ctx.IsVisible(new Rect(10000.0f, 10000.0f, 1.0f, 1.0f)));
        Assert.False(ctx.GetVisibleBounds(out Rect none));
        Assert.Equal(default, none);

        ctx.PushClip(new Rect(0.0f, 0.0f, 100.0f, 100.0f));

        Assert.True(ctx.IsVisible(new Rect(10.0f, 10.0f, 10.0f, 10.0f)));

        // The margin is 32, for what no ink box measures: a rect 20 past the clip still counts,
        // and one 200 past it does not.
        Assert.True(ctx.IsVisible(new Rect(120.0f, 10.0f, 10.0f, 10.0f)));
        Assert.False(ctx.IsVisible(new Rect(300.0f, 10.0f, 10.0f, 10.0f)));

        // And the bounds come back as the clip grown by that margin on each side.
        Assert.True(ctx.GetVisibleBounds(out Rect bounds));
        Assert.Equal(-32.0f, bounds.X);
        Assert.Equal(-32.0f, bounds.Y);
        Assert.Equal(164.0f, bounds.Width);
        Assert.Equal(164.0f, bounds.Height);

        ctx.PopClip();
        Assert.False(ctx.GetVisibleBounds(out _));
    }

    [Fact]
    public void CullingOffMakesEveryNodeDraw()
    {
        VGContext vg = new VGContext();
        DrawContext ctx = new DrawContext(vg);
        ctx.PushClip(new Rect(0.0f, 0.0f, 10.0f, 10.0f));

        Assert.False(ctx.IsVisible(new Rect(500.0f, 500.0f, 1.0f, 1.0f)));

        ctx.Culling = false;
        Assert.True(ctx.IsVisible(new Rect(500.0f, 500.0f, 1.0f, 1.0f)));

        // And there are no visible bounds to narrow to, so a node draws all its children.
        Assert.False(ctx.GetVisibleBounds(out _));
    }

    [Fact]
    public void ARectInDevicePixelsIsTheBoundsOfItsCorners()
    {
        VGContext vg = new VGContext();
        DrawContext ctx = new DrawContext(vg);

        // Untransformed, a rect is itself.
        Rect local = new Rect(10.0f, 20.0f, 30.0f, 40.0f);
        Rect same = ctx.DeviceRect(local);
        Assert.Equal(10.0f, same.X);
        Assert.Equal(20.0f, same.Y);
        Assert.Equal(30.0f, same.Width);
        Assert.Equal(40.0f, same.Height);

        // Under a scale it is the bounds of the four mapped corners. Scale and translate are
        // asserted apart, so that this says what DeviceRect does and not what order Transform2D
        // composes in, which is Transform2D's own test's business.
        Transform2D scale = Transform2D.Identity;
        scale.Scale(2.0f, 3.0f);
        ctx.ConcatTransform(scale);

        Rect scaled = ctx.DeviceRect(local);
        Assert.Equal(20.0f, scaled.X);
        Assert.Equal(60.0f, scaled.Y);
        Assert.Equal(60.0f, scaled.Width);
        Assert.Equal(120.0f, scaled.Height);

        VGContext moved = new VGContext();
        DrawContext shifted = new DrawContext(moved);
        Transform2D translate = Transform2D.Identity;
        translate.Translate(100.0f, 200.0f);
        shifted.ConcatTransform(translate);

        Rect offset = shifted.DeviceRect(local);
        Assert.Equal(110.0f, offset.X);
        Assert.Equal(220.0f, offset.Y);
        Assert.Equal(30.0f, offset.Width);
        Assert.Equal(40.0f, offset.Height);
    }

    [Fact]
    public void TheDeviceScaleIsTheRootOfTheAreaScale()
    {
        VGContext vg = new VGContext();
        DrawContext ctx = new DrawContext(vg);

        Assert.Equal(1.0f, ctx.DeviceScale, 5);

        // Twice as wide and twice as tall is four times the area, whose root is two.
        Transform2D transform = Transform2D.Identity;
        transform.Scale(2.0f, 2.0f);
        ctx.ConcatTransform(transform);
        Assert.Equal(2.0f, ctx.DeviceScale, 5);

        // And a non uniform scale is the root of the product, which is what a blur's sigma wants.
        VGContext other = new VGContext();
        DrawContext uneven = new DrawContext(other);
        Transform2D stretch = Transform2D.Identity;
        stretch.Scale(1.0f, 9.0f);
        uneven.ConcatTransform(stretch);
        Assert.Equal(3.0f, uneven.DeviceScale, 5);
    }

    [Fact]
    public void ItRecordsRedrawsAndDamageOnlyWhenAskedTo()
    {
        VGContext vg = new VGContext();
        DrawContext ctx = new DrawContext(vg);

        // Nothing is recorded by default, and recording into nothing is not an error: a node
        // calls these whether or not the overlay is on.
        Assert.False(ctx.RecordsRedraws);
        Assert.False(ctx.RecordsDamage);
        ctx.RecordRedraw(new Rect(0.0f, 0.0f, 1.0f, 1.0f));
        ctx.RecordDamage(new Rect(0.0f, 0.0f, 1.0f, 1.0f));

        List<Rect> redraws = [];
        List<Rect> damage = [];
        ctx.SetRedrawRecorder(redraws);
        ctx.SetDamageRecorder(damage);
        Assert.True(ctx.RecordsRedraws);
        Assert.True(ctx.RecordsDamage);

        ctx.RecordRedraw(new Rect(1.0f, 2.0f, 3.0f, 4.0f));
        ctx.RecordDamage(new Rect(5.0f, 6.0f, 7.0f, 8.0f));
        Assert.Single(redraws);
        Assert.Equal(new Rect(1.0f, 2.0f, 3.0f, 4.0f), redraws[0]);
        Assert.Single(damage);
        Assert.Equal(new Rect(5.0f, 6.0f, 7.0f, 8.0f), damage[0]);

        // And a recorder taken away stops it again, the list keeping what it had.
        ctx.SetRedrawRecorder(null);
        ctx.RecordRedraw(new Rect(9.0f, 9.0f, 9.0f, 9.0f));
        Assert.False(ctx.RecordsRedraws);
        Assert.Single(redraws);
    }

    [Fact]
    public void ItCountsWhatTheFrameDrewAndCulled()
    {
        VGContext vg = new VGContext();
        DrawContext ctx = new DrawContext(vg);

        Assert.Equal(0u, ctx.NodesDrawn);
        Assert.Equal(0u, ctx.NodesCulled);

        ctx.CountDrawn();
        ctx.CountDrawn();
        ctx.CountCulled();

        Assert.Equal(2u, ctx.NodesDrawn);
        Assert.Equal(1u, ctx.NodesCulled);
    }
}
