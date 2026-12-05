using System;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// ContentFit head on, rather than only indirectly through Input and the UI viewport.
///
/// The fixture throughout is a 16:9 region holding 4:3 content, so the aspect-preserving modes
/// have something real to do. A square-in-square fixture would let Letterbox and Stretch agree and
/// hide most of the behaviour.
public class ContentFitTests
{
    private const float RegionW = 1600.0f;
    private const float RegionH = 900.0f;    // 16:9
    private const float ContentW = 800.0f;
    private const float ContentH = 600.0f;   // 4:3

    private static ContentFit Fit(FitMode mode) => new ContentFit(
        new Rectangle(0.0f, 0.0f, RegionW, RegionH),
        new Float2(ContentW, ContentH),
        mode);

    [Fact]
    public void StretchFillsTheRegionAndSamplesEverything()
    {
        ContentFit f = Fit(FitMode.Stretch);
        Rectangle dst = f.DstRect();
        Rectangle src = f.SrcRect();

        Assert.True(NearlyEqual(dst.X, 0.0f) && NearlyEqual(dst.Y, 0.0f));
        Assert.True(NearlyEqual(dst.Width, RegionW) && NearlyEqual(dst.Height, RegionH));
        Assert.True(NearlyEqual(src.Width, ContentW) && NearlyEqual(src.Height, ContentH));

        // The scale differs per axis, which is exactly the distortion Stretch allows.
        Float2 s = f.Scale();
        Assert.True(NearlyEqual(s.X, ContentW / RegionW));
        Assert.True(NearlyEqual(s.Y, ContentH / RegionH));
        Assert.False(NearlyEqual(s.X, s.Y));
    }

    /// 4:3 content in a 16:9 region fits by height, leaving pillarbox bars either side.
    [Fact]
    public void LetterboxPreservesAspectAndCentres()
    {
        ContentFit f = Fit(FitMode.Letterbox);
        Rectangle dst = f.DstRect();

        // Height is the limiting axis: 900/600 = 1.5, against 1600/800 = 2.0.
        float expectedW = ContentW * 1.5f;   // 1200
        Assert.True(NearlyEqual(dst.Height, RegionH));
        Assert.True(NearlyEqual(dst.Width, expectedW));

        // Centred, so the bars are equal.
        Assert.True(NearlyEqual(dst.X, (RegionW - expectedW) * 0.5f));   // 200
        Assert.True(NearlyEqual(dst.Y, 0.0f));

        // Aspect is preserved.
        Assert.True(NearlyEqual(dst.Width / dst.Height, ContentW / ContentH, 1.0e-4f));

        // The whole content is sampled: the bars are empty region, not cropped content.
        Rectangle src = f.SrcRect();
        Assert.True(NearlyEqual(src.Width, ContentW) && NearlyEqual(src.Height, ContentH));

        // Both axes scale equally.
        Float2 s = f.Scale();
        Assert.True(NearlyEqual(s.X, s.Y, 1.0e-4f));
    }

    /// Crop fills the region and slices the source instead, which is the mirror image of Letterbox
    /// and the pair most easily swapped.
    [Fact]
    public void CropFillsTheRegionAndSlicesTheSource()
    {
        ContentFit f = Fit(FitMode.Crop);
        Rectangle dst = f.DstRect();
        Rectangle src = f.SrcRect();

        // The destination is the whole region: no bars.
        Assert.True(NearlyEqual(dst.Width, RegionW) && NearlyEqual(dst.Height, RegionH));
        Assert.True(NearlyEqual(dst.X, 0.0f) && NearlyEqual(dst.Y, 0.0f));

        // Width is the limiting axis now, so the source loses height.
        Assert.True(NearlyEqual(src.Width, ContentW));
        Assert.True(src.Height < ContentH);
        Assert.True(NearlyEqual(src.Height, RegionH / 2.0f));   // s = 1600/800 = 2

        // The slice is centred, so equal amounts are lost top and bottom.
        Assert.True(NearlyEqual(src.X, 0.0f));
        Assert.True(NearlyEqual(src.Y, (ContentH - src.Height) * 0.5f));

        Float2 s = f.Scale();
        Assert.True(NearlyEqual(s.X, s.Y, 1.0e-4f));
    }

    /// IntegerScale floors the letterbox scale, which is the whole reason it exists.
    [Fact]
    public void IntegerScaleFloorsTheScale()
    {
        // A region 2.5x the content in the limiting axis must scale by 2, not 2.5.
        ContentFit f = new ContentFit(
            new Rectangle(0.0f, 0.0f, 1000.0f, 500.0f),
            new Float2(320.0f, 200.0f),
            FitMode.IntegerScale);
        Rectangle dst = f.DstRect();

        // 1000/320 = 3.125, 500/200 = 2.5; the smaller is 2.5, floored to 2.
        Assert.True(NearlyEqual(dst.Width, 640.0f));
        Assert.True(NearlyEqual(dst.Height, 400.0f));
        Assert.True(NearlyEqual(dst.X, (1000.0f - 640.0f) * 0.5f));
        Assert.True(NearlyEqual(dst.Y, (500.0f - 400.0f) * 0.5f));

        // Letterbox on the same inputs would use the unfloored 2.5.
        ContentFit letter = f;
        letter.Mode = FitMode.Letterbox;
        Assert.True(NearlyEqual(letter.DstRect().Width, 800.0f));
    }

    /// A region smaller than the content would floor to zero, which would draw nothing. The scale
    /// clamps to 1 instead, overflowing the region rather than vanishing.
    [Fact]
    public void IntegerScaleNeverFloorsBelowOne()
    {
        ContentFit f = new ContentFit(
            new Rectangle(0.0f, 0.0f, 100.0f, 100.0f),
            new Float2(320.0f, 200.0f),
            FitMode.IntegerScale);
        Rectangle dst = f.DstRect();
        Assert.True(NearlyEqual(dst.Width, 320.0f));
        Assert.True(NearlyEqual(dst.Height, 200.0f));
    }

    /// The round trip is the contract input relies on: a point mapped into content space and back
    /// must land where it started.
    [Fact]
    public void ToContentAndFromContentRoundTrip()
    {
        ReadOnlySpan<FitMode> modes =
            [FitMode.Stretch, FitMode.Letterbox, FitMode.Crop, FitMode.IntegerScale];
        foreach (FitMode mode in modes)
        {
            ContentFit f = Fit(mode);
            Rectangle dst = f.DstRect();

            // Sample points inside the drawn area, including its corners.
            ReadOnlySpan<Float2> points =
            [
                new Float2(dst.X + 1.0f, dst.Y + 1.0f),
                new Float2(dst.X + (dst.Width * 0.5f), dst.Y + (dst.Height * 0.5f)),
                new Float2(dst.X + dst.Width - 1.0f, dst.Y + dst.Height - 1.0f),
            ];

            foreach (Float2 pt in points)
            {
                Assert.True(f.ToContent(pt, out Float2 content));
                Float2 back = f.FromContent(content);
                Assert.True(NearlyEqual(back, pt, 1.0e-2f));
            }
        }
    }

    /// The no-hit contract: a point on a letterbox bar is outside the content, and input must be
    /// told so rather than given a clamped or extrapolated coordinate.
    [Fact]
    public void ToContentRejectsPointsOnTheBars()
    {
        ContentFit f = Fit(FitMode.Letterbox);
        Rectangle dst = f.DstRect();

        // Inside the left bar.
        Assert.False(f.ToContent(new Float2(dst.X - 10.0f, RegionH * 0.5f), out _));

        // Inside the right bar.
        Assert.False(
            f.ToContent(new Float2(dst.X + dst.Width + 10.0f, RegionH * 0.5f), out _));

        // Outside the region entirely.
        Assert.False(f.ToContent(new Float2(-100.0f, -100.0f), out _));
        Assert.False(f.ToContent(new Float2(RegionW + 100.0f, RegionH + 100.0f), out _));

        // And a point on the content itself is accepted.
        Assert.True(f.ToContent(new Float2(dst.X + 1.0f, RegionH * 0.5f), out _));
    }

    /// Under Crop the destination is the whole region, so nothing inside the region is rejected.
    /// The centred slice means the content coordinate is offset, not zero.
    [Fact]
    public void CropAcceptsTheWholeRegionAndOffsetsTheContent()
    {
        ContentFit f = Fit(FitMode.Crop);

        Assert.True(f.ToContent(new Float2(0.0f, 0.0f), out Float2 content));

        // The top-left of the region maps to the top-left of the SLICE, which is inset.
        Assert.True(NearlyEqual(content.X, 0.0f));
        Assert.True(content.Y > 0.0f);
        Assert.True(NearlyEqual(content.Y, f.SrcRect().Y, 1.0e-3f));

        // A point outside the region is still rejected.
        Assert.False(f.ToContent(new Float2(-1.0f, 0.0f), out _));
    }

    /// The standard fixture is a wide region, so Crop only ever slices vertically and src.X stays
    /// zero. A tall region slices the other axis, which is the only way to exercise the horizontal
    /// offset in the source rect and in FromContent.
    [Fact]
    public void CropSlicesHorizontallyForATallRegion()
    {
        // A 2:3 region holding 4:3 content: height is the limiting axis now.
        ContentFit f = new ContentFit(
            new Rectangle(0.0f, 0.0f, 600.0f, 900.0f),
            new Float2(800.0f, 600.0f),
            FitMode.Crop);
        Rectangle src = f.SrcRect();

        // s = max(600/800, 900/600) = 1.5, so the visible width is 600/1.5 = 400.
        Assert.True(NearlyEqual(src.Width, 400.0f));
        Assert.True(NearlyEqual(src.Height, 600.0f));

        // The slice is centred horizontally: 200 lost from each side.
        Assert.True(NearlyEqual(src.X, 200.0f));
        Assert.True(NearlyEqual(src.Y, 0.0f));

        // The left edge of the region maps to the left edge of the slice, not to zero.
        Assert.True(f.ToContent(new Float2(0.0f, 450.0f), out Float2 content));
        Assert.True(NearlyEqual(content.X, 200.0f, 1.0e-3f));

        // And FromContent inverts that, which it cannot do if it ignores src.X.
        Float2 back = f.FromContent(content);
        Assert.True(NearlyEqual(back.X, 0.0f, 1.0e-2f));
        Assert.True(NearlyEqual(
            f.FromContent(new Float2(600.0f, 300.0f)).X, 600.0f, 1.0e-2f));
    }

    /// The centre of the region maps to the centre of the content in every mode. This is the
    /// invariant a mis-centred slice or destination breaks first.
    [Fact]
    public void RegionCentreMapsToContentCentre()
    {
        ReadOnlySpan<FitMode> modes =
            [FitMode.Stretch, FitMode.Letterbox, FitMode.Crop, FitMode.IntegerScale];
        foreach (FitMode mode in modes)
        {
            ContentFit f = Fit(mode);
            Assert.True(f.ToContent(
                new Float2(RegionW * 0.5f, RegionH * 0.5f), out Float2 content));
            Assert.True(NearlyEqual(
                content, new Float2(ContentW * 0.5f, ContentH * 0.5f), 1.0e-2f));
        }
    }

    /// Degenerate inputs return the region unchanged rather than dividing by zero.
    [Fact]
    public void DegenerateSizesAreHandled()
    {
        ContentFit noContent = new ContentFit(
            new Rectangle(0.0f, 0.0f, 100.0f, 100.0f),
            new Float2(0.0f, 0.0f),
            FitMode.Letterbox);
        Assert.True(NearlyEqual(noContent.DstRect().Width, 100.0f));
        Assert.True(NearlyEqual(noContent.SrcRect().Width, 0.0f));

        // Scale has no meaningful value, and must not be a NaN or an infinity.
        Float2 s = noContent.Scale();
        Assert.Equal(0.0f, s.X);

        ContentFit noRegion = new ContentFit(
            new Rectangle(0.0f, 0.0f, 0.0f, 0.0f),
            new Float2(320.0f, 200.0f),
            FitMode.Letterbox);
        Assert.False(noRegion.ToContent(new Float2(0.0f, 0.0f), out _));
    }

    /// The region is not assumed to start at the origin: an offset region has to shift the
    /// destination with it.
    [Fact]
    public void RegionOffsetIsRespected()
    {
        ContentFit f = new ContentFit(
            new Rectangle(50.0f, 30.0f, RegionW, RegionH),
            new Float2(ContentW, ContentH),
            FitMode.Letterbox);
        Rectangle dst = f.DstRect();

        Assert.True(NearlyEqual(dst.Y, 30.0f));
        Assert.True(NearlyEqual(dst.X, 50.0f + ((RegionW - dst.Width) * 0.5f)));

        // And the mapping follows the offset.
        Assert.True(f.ToContent(
            new Float2(50.0f + (RegionW * 0.5f), 30.0f + (RegionH * 0.5f)),
            out Float2 content));
        Assert.True(NearlyEqual(
            content, new Float2(ContentW * 0.5f, ContentH * 0.5f), 1.0e-2f));
    }

    // ---- Turned (the content presented in quarter turns: a landscape game on a portrait
    // screen) ----

    /// Near, relative to the size of what is compared, for the screen-sized values of the turned
    /// cases.
    private static bool Near(float a, float b, float relative = 1.0e-5f) =>
        Abs(a - b) <= relative * Max(1.0f, Max(Abs(a), Abs(b)));

    private static bool RectIs(Rectangle r, float x, float y, float w, float h) =>
        Near(r.X, x) && Near(r.Y, y) && Near(r.Width, w) && Near(r.Height, h);

    private static bool PointIs(Float2 p, float x, float y) => Near(p.X, x) && Near(p.Y, y);

    [Fact]
    public void UnturnedFitsAsItAlwaysDidAndTakesDeltas()
    {
        // 320x180 letterboxed into a 1280x1080 region at (100, 50): scale 4, bars of 180 above and
        // below.
        ContentFit fit = new ContentFit(
            new Rectangle(100.0f, 50.0f, 1280.0f, 1080.0f),
            new Float2(320.0f, 180.0f),
            FitMode.Letterbox);
        Assert.True(RectIs(fit.DstRect(), 100.0f, 50.0f + 180.0f, 1280.0f, 720.0f));
        Assert.True(RectIs(fit.SrcRect(), 0.0f, 0.0f, 320.0f, 180.0f));
        Assert.True(fit.ToContent(new Float2(100.0f + 640.0f, 50.0f + 540.0f), out Float2 c));
        Assert.True(PointIs(c, 160.0f, 90.0f));
        Assert.False(
            fit.ToContent(new Float2(100.0f + 640.0f, 50.0f + 90.0f), out _), "in a bar");
        Assert.True(PointIs(fit.FromContent(new Float2(0.0f, 0.0f)), 100.0f, 50.0f + 180.0f));
        Assert.True(PointIs(fit.Scale(), 0.25f, 0.25f));
        Assert.True(PointIs(fit.ToContentDelta(new Float2(8.0f, -4.0f)), 2.0f, -1.0f));

        // Crop: the whole region shows a centred slice of the content.
        ContentFit crop = new ContentFit(
            new Rectangle(0.0f, 0.0f, 100.0f, 100.0f),
            new Float2(200.0f, 100.0f),
            FitMode.Crop);
        Assert.True(RectIs(crop.DstRect(), 0.0f, 0.0f, 100.0f, 100.0f));
        Assert.True(RectIs(crop.SrcRect(), 50.0f, 0.0f, 100.0f, 100.0f));
    }

    [Fact]
    public void ALandscapeGameTurnedAQuarterFillsAPortraitScreen()
    {
        // 1920x1080 content on a 1080x1920 portrait region: the turned-back region is 1920x1080,
        // so it fits exactly whichever way it is turned a quarter.
        ReadOnlySpan<ContentRotation> quarters =
            [ContentRotation.Quarter, ContentRotation.ThreeQuarter];
        foreach (ContentRotation rotation in quarters)
        {
            ContentFit turned = new ContentFit(
                new Rectangle(0.0f, 0.0f, 1080.0f, 1920.0f),
                new Float2(1920.0f, 1080.0f),
                FitMode.Letterbox,
                rotation);
            Assert.True(RectIs(turned.DstRect(), 0.0f, 0.0f, 1080.0f, 1920.0f));
            Assert.True(RectIs(turned.SrcRect(), 0.0f, 0.0f, 1920.0f, 1080.0f));
            Assert.True(PointIs(turned.Scale(), 1.0f, 1.0f));
        }

        // Three quarters (the phone held upright, the game's top on the screen's left): the
        // content's top-left corner is the screen's bottom-left, its top-right the screen's
        // top-left.
        ContentFit fit = new ContentFit(
            new Rectangle(0.0f, 0.0f, 1080.0f, 1920.0f),
            new Float2(1920.0f, 1080.0f),
            FitMode.Letterbox,
            ContentRotation.ThreeQuarter);
        Assert.True(PointIs(fit.FromContent(new Float2(0.0f, 0.0f)), 0.0f, 1920.0f));
        Assert.True(PointIs(fit.FromContent(new Float2(1920.0f, 0.0f)), 0.0f, 0.0f));
        Assert.True(PointIs(fit.FromContent(new Float2(1920.0f, 1080.0f)), 1080.0f, 0.0f));
        Assert.True(
            fit.ToContent(new Float2(1.0f, 1919.0f), out Float2 c),
            "near the screen's bottom-left: the content's top-left");
        Assert.True(PointIs(c, 1.0f, 1.0f));

        // Moving a finger up the screen moves right across the content; right across the screen,
        // down.
        Assert.True(PointIs(fit.ToContentDelta(new Float2(0.0f, -10.0f)), 10.0f, 0.0f));
        Assert.True(PointIs(fit.ToContentDelta(new Float2(10.0f, 0.0f)), 0.0f, 10.0f));

        // A quarter: the content's top-left is the screen's top-right.
        ContentFit quarter = new ContentFit(
            new Rectangle(0.0f, 0.0f, 1080.0f, 1920.0f),
            new Float2(1920.0f, 1080.0f),
            FitMode.Letterbox,
            ContentRotation.Quarter);
        Assert.True(PointIs(quarter.FromContent(new Float2(0.0f, 0.0f)), 1080.0f, 0.0f));
        Assert.True(PointIs(quarter.ToContentDelta(new Float2(0.0f, 10.0f)), 10.0f, 0.0f));
    }

    [Fact]
    public void PointsRoundTripThroughEveryTurnAndMode()
    {
        // An offset region of another shape than the content: bars, crops and a floored scale in
        // every turn. A point of the content maps to the region and back to itself, inside the
        // drawn rectangle, which sits inside the region.
        Rectangle region = new Rectangle(30.0f, 20.0f, 700.0f, 1300.0f);
        ReadOnlySpan<ContentRotation> rotations =
        [
            ContentRotation.None, ContentRotation.Quarter,
            ContentRotation.Half, ContentRotation.ThreeQuarter,
        ];
        ReadOnlySpan<FitMode> modes =
            [FitMode.Stretch, FitMode.Letterbox, FitMode.Crop, FitMode.IntegerScale];

        foreach (ContentRotation rotation in rotations)
        {
            foreach (FitMode mode in modes)
            {
                ContentFit fit = new ContentFit(
                    region, new Float2(640.0f, 360.0f), mode, rotation);
                Rectangle src = fit.SrcRect();
                Rectangle dst = fit.DstRect();
                ReadOnlySpan<Float2> inside =
                [
                    new Float2(src.X + (src.Width * 0.5f), src.Y + (src.Height * 0.5f)),
                    new Float2(src.X + (src.Width * 0.2f), src.Y + (src.Height * 0.7f)),
                    new Float2(src.X + (src.Width * 0.9f), src.Y + (src.Height * 0.1f)),
                ];

                foreach (Float2 point in inside)
                {
                    Float2 there = fit.FromContent(point);
                    Assert.True(
                        fit.ToContent(there, out Float2 back), $"{rotation} {mode}: maps back");
                    Assert.True(
                        Near(back.X, point.X, 0.001f) && Near(back.Y, point.Y, 0.001f),
                        $"{rotation} {mode}: round trip");
                    Assert.True(
                        dst.Contains(there),
                        $"{rotation} {mode}: inside the drawn rectangle");

                    // The unclamped map agrees wherever the clamped one maps.
                    Float2 free = fit.ToContentUnclamped(there);
                    Assert.True(
                        Near(free.X, back.X) && Near(free.Y, back.Y),
                        $"{rotation} {mode}: unclamped agrees");
                }

                Assert.True(
                    (dst.X >= region.X - 0.01f) && (dst.Y >= region.Y - 0.01f)
                    && (dst.X + dst.Width <= region.X + region.Width + 0.01f)
                    && (dst.Y + dst.Height <= region.Y + region.Height + 0.01f),
                    $"{rotation} {mode}: inside the region");
            }
        }
    }

    [Fact]
    public void AHalfTurnAndTheBarsOfATurnedLetterbox()
    {
        // A half turn: the content's top-left is the region's bottom-right.
        ContentFit half = new ContentFit(
            new Rectangle(0.0f, 0.0f, 200.0f, 100.0f),
            new Float2(200.0f, 100.0f),
            FitMode.Stretch,
            ContentRotation.Half);
        Assert.True(PointIs(half.FromContent(new Float2(0.0f, 0.0f)), 200.0f, 100.0f));
        Assert.True(PointIs(half.ToContentDelta(new Float2(3.0f, 4.0f)), -3.0f, -4.0f));

        // 300x180 in a 1080x1920 portrait region turned a quarter: the turned-back region is
        // 1920x1080, the content letterboxed in it at scale 6, so there are bars along what is the
        // screen's top and bottom (the turned-back region's sides).
        ContentFit bars = new ContentFit(
            new Rectangle(0.0f, 0.0f, 1080.0f, 1920.0f),
            new Float2(300.0f, 180.0f),
            FitMode.Letterbox,
            ContentRotation.Quarter);
        Rectangle dst = bars.DstRect();
        Assert.True(Near(dst.Width, 1080.0f));
        Assert.True(Near(dst.Height, 1800.0f));   // 300 x 6
        Assert.True(Near(dst.Y, 60.0f));          // bars of 60 above and below
        Assert.False(bars.ToContent(new Float2(540.0f, 30.0f), out _), "in a bar");

        // Unclamped, the bar maps past the content's edge: turned a quarter, the screen's top is
        // the content's left.
        Float2 free = bars.ToContentUnclamped(new Float2(540.0f, 30.0f));
        Assert.True(free.X < 0.0f);
        Assert.True(Near(free.Y, 90.0f));
    }

    [Fact]
    public void AnOrientationTurnsOnlyAWindowOfTheOtherShape()
    {
        // Only a mismatched shape turns, and always three quarters (the game's top on the screen's
        // left); a square window or Any never turns.
        Assert.Equal(
            ContentRotation.ThreeQuarter,
            ContentFit.TurnFor(ScreenOrientation.Landscape, 1080.0f, 1920.0f));
        Assert.Equal(
            ContentRotation.None,
            ContentFit.TurnFor(ScreenOrientation.Landscape, 1920.0f, 1080.0f));
        Assert.Equal(
            ContentRotation.ThreeQuarter,
            ContentFit.TurnFor(ScreenOrientation.Portrait, 1920.0f, 1080.0f));
        Assert.Equal(
            ContentRotation.None,
            ContentFit.TurnFor(ScreenOrientation.Portrait, 1080.0f, 1920.0f));
        Assert.Equal(
            ContentRotation.None,
            ContentFit.TurnFor(ScreenOrientation.Landscape, 800.0f, 800.0f));
        Assert.Equal(
            ContentRotation.None,
            ContentFit.TurnFor(ScreenOrientation.Any, 1080.0f, 1920.0f));
        Assert.Equal(
            ContentRotation.None,
            ContentFit.TurnFor(ScreenOrientation.Any, 1920.0f, 1080.0f));
    }

    /// A window drawn turned into a swapchain image held another way (pre-rotation): its points and
    /// rectangles land in the turned space, and two turns add.
    [Fact]
    public void ASpacesPointsAndRectanglesTurnedAndTurnsAdded()
    {
        Float2 window = new Float2(2400.0f, 1080.0f);   // a phone held landscape

        // A quarter: the window's top-left lands at the turned space's top-right (it is 1080
        // wide).
        Assert.True(Near(
            ContentFit.TurnPoint(new Float2(0.0f, 0.0f), ContentRotation.Quarter, window).X,
            1080.0f));
        Assert.True(Near(
            ContentFit.TurnPoint(new Float2(0.0f, 0.0f), ContentRotation.Quarter, window).Y,
            0.0f));
        Assert.True(Near(
            ContentFit.TurnPoint(new Float2(2400.0f, 0.0f), ContentRotation.Quarter, window).Y,
            2400.0f));

        // Three quarters: the top-left lands at the bottom-left.
        Assert.True(Near(
            ContentFit.TurnPoint(new Float2(0.0f, 0.0f), ContentRotation.ThreeQuarter, window).X,
            0.0f));
        Assert.True(Near(
            ContentFit.TurnPoint(new Float2(0.0f, 0.0f), ContentRotation.ThreeQuarter, window).Y,
            2400.0f));

        // A half: the opposite corner.
        Assert.True(Near(
            ContentFit.TurnPoint(new Float2(0.0f, 0.0f), ContentRotation.Half, window).X,
            2400.0f));
        Assert.True(Near(
            ContentFit.TurnPoint(new Float2(0.0f, 0.0f), ContentRotation.Half, window).Y,
            1080.0f));

        // A safe area clear of a camera cutout on the window's left lands at the turned space's
        // top.
        Rectangle safe = new Rectangle(100.0f, 0.0f, 2300.0f, 1080.0f);
        Assert.True(RectIs(
            ContentFit.TurnRectangle(safe, ContentRotation.Quarter, window),
            0.0f, 100.0f, 1080.0f, 2300.0f));
        Assert.True(RectIs(
            ContentFit.TurnRectangle(safe, ContentRotation.None, window),
            100.0f, 0.0f, 2300.0f, 1080.0f));

        // A rectangle turned, then turned back by the inverse in the turned space, is where it
        // was.
        ReadOnlySpan<ContentRotation> turns =
        [
            ContentRotation.None, ContentRotation.Quarter,
            ContentRotation.Half, ContentRotation.ThreeQuarter,
        ];
        foreach (ContentRotation turn in turns)
        {
            Float2 turnedSize = ContentFit.TurnSwapsSides(turn)
                ? new Float2(window.Y, window.X)
                : window;
            Rectangle back = ContentFit.TurnRectangle(
                ContentFit.TurnRectangle(safe, turn, window),
                ContentFit.InverseTurn(turn),
                turnedSize);
            Assert.True(RectIs(back, safe.X, safe.Y, safe.Width, safe.Height));
        }

        // Turns add, a whole turn is none, and each has its inverse.
        Assert.Equal(
            ContentRotation.None,
            ContentFit.AddTurns(ContentRotation.Quarter, ContentRotation.ThreeQuarter));
        Assert.Equal(
            ContentRotation.Quarter,
            ContentFit.AddTurns(ContentRotation.ThreeQuarter, ContentRotation.Half));
        Assert.Equal(
            ContentRotation.Half,
            ContentFit.AddTurns(ContentRotation.None, ContentRotation.Half));
        Assert.Equal(
            ContentRotation.ThreeQuarter, ContentFit.InverseTurn(ContentRotation.Quarter));
        Assert.Equal(ContentRotation.None, ContentFit.InverseTurn(ContentRotation.None));
        Assert.True(ContentFit.TurnSwapsSides(ContentRotation.ThreeQuarter));
        Assert.False(ContentFit.TurnSwapsSides(ContentRotation.Half));
    }

    /// A fit in the window, its region and its turn turned with the window into the image, covers
    /// the window fit's rectangle turned: the scene drawn into the image lands where it shows in
    /// the window.
    [Fact]
    public void AFitTurnedWithItsWindowLandsOnTheWindowFitsRectangleTurned()
    {
        Float2 window = new Float2(2400.0f, 1080.0f);
        Rectangle safe = new Rectangle(100.0f, 0.0f, 2300.0f, 1080.0f);
        ReadOnlySpan<FitMode> modes = [FitMode.Stretch, FitMode.Letterbox, FitMode.Crop];
        ReadOnlySpan<ContentRotation> owns =
            [ContentRotation.None, ContentRotation.ThreeQuarter];
        ReadOnlySpan<ContentRotation> surfaces =
            [ContentRotation.Quarter, ContentRotation.Half, ContentRotation.ThreeQuarter];

        foreach (FitMode mode in modes)
        {
            foreach (ContentRotation own in owns)
            {
                foreach (ContentRotation surface in surfaces)
                {
                    ContentFit inWindow = new ContentFit(
                        safe, new Float2(1920.0f, 1080.0f), mode, own);
                    ContentFit inImage = new ContentFit(
                        ContentFit.TurnRectangle(safe, surface, window),
                        new Float2(1920.0f, 1080.0f),
                        mode,
                        ContentFit.AddTurns(own, surface));
                    Rectangle expected = ContentFit.TurnRectangle(
                        inWindow.DstRect(), surface, window);
                    Assert.True(RectIs(
                        inImage.DstRect(),
                        expected.X, expected.Y, expected.Width, expected.Height));

                    // A content point lands where the window shows it, turned.
                    Float2 shown = ContentFit.TurnPoint(
                        inWindow.FromContent(new Float2(400.0f, 300.0f)), surface, window);
                    Float2 put = inImage.FromContent(new Float2(400.0f, 300.0f));
                    Assert.True(Near(put.X, shown.X) && Near(put.Y, shown.Y));
                }
            }
        }
    }
}
