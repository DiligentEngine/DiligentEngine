using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.Tests;

/// Stencil then cover: the fills ear clipping cannot get right, and path clipping.
public class VGStencilTests
{
    private static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    /// Off by default, so a host that never gave the renderer a stencil attachment keeps every
    /// fill on the direct tessellator.
    [Fact]
    public void StencilFillsAreOffByDefault()
    {
        VGContext context = new VGContext();
        Assert.False(context.StencilFills);

        context.FillPath(SquareWithHole(), Color.Red);

        VGBatch batch = context.GetBatch();
        Assert.Equal(batch.Commands.Count, CountPhase(batch, VGFillPhase.Direct));
    }

    /// A hole emits the two passes: a colour masked winding pass, then a cover.
    [Fact]
    public void AHoleEmitsWriteAndCover()
    {
        VGContext context = new VGContext();
        context.SetStencilFills(true);

        context.FillPath(SquareWithHole(), Color.Red, FillRule.EvenOdd);

        VGBatch batch = context.GetBatch();
        Assert.Equal(1, CountPhase(batch, VGFillPhase.StencilWrite));
        Assert.Equal(1, CountPhase(batch, VGFillPhase.StencilCover));

        // The rule rides BOTH: the write accumulates and the cover resolves, and they must agree
        // about what inside means.
        foreach (VGCommand command in batch.Commands)
        {
            if (command.FillPhase != VGFillPhase.Direct)
            {
                Assert.Equal(FillRule.EvenOdd, command.FillRule);
            }
        }
    }

    /// A convex single contour keeps the direct path even with stencil on: the tessellator gets it
    /// right and the stencil would cost two extra passes.
    [Fact]
    public void AConvexContourKeepsTheDirectPath()
    {
        VGContext context = new VGContext();
        context.SetStencilFills(true);

        PathBuilder builder = new PathBuilder();
        AppendRect(builder, 0, 0, 100, 100);

        context.FillPath(builder.ToPath(), Color.Red);

        VGBatch batch = context.GetBatch();
        Assert.Equal(0, CountPhase(batch, VGFillPhase.StencilWrite));
        Assert.Equal(0, CountPhase(batch, VGFillPhase.StencilCover));
    }

    /// A self intersecting star turns more than one revolution. The sign of its turns alone would
    /// call it convex, so the revolution count is what catches it.
    [Fact]
    public void ASelfIntersectingStarGoesThroughTheStencil()
    {
        VGContext context = new VGContext();
        context.SetStencilFills(true);

        // A pentagram: five points visited in skipping order, so the outline crosses itself.
        PathBuilder builder = new PathBuilder();
        for (int i = 0; i < 5; i++)
        {
            float angle = -HalfPi + (((i * 2) % 5) * TwoPi / 5.0f);
            float x = Cos(angle) * 50.0f;
            float y = Sin(angle) * 50.0f;
            if (i == 0)
            {
                builder.MoveTo(x, y);
            }
            else
            {
                builder.LineTo(x, y);
            }
        }

        builder.Close();
        Path path = builder.ToPath();

        foreach (FillRule rule in new[] { FillRule.NonZero, FillRule.EvenOdd })
        {
            context.Clear();
            context.FillPath(path, Color.Red, rule);
            VGBatch batch = context.GetBatch();
            Assert.Equal(1, CountPhase(batch, VGFillPhase.StencilWrite));
            Assert.Equal(1, CountPhase(batch, VGFillPhase.StencilCover));
        }
    }

    /// A concave but simple contour is one revolution with turns both ways, which the sign test
    /// catches on its own.
    [Fact]
    public void AConcaveContourGoesThroughTheStencil()
    {
        VGContext context = new VGContext();
        context.SetStencilFills(true);

        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(100, 0);
        builder.LineTo(100, 50);
        builder.LineTo(50, 50);
        builder.LineTo(50, 100);
        builder.LineTo(0, 100);
        builder.Close();

        context.FillPath(builder.ToPath(), Color.Red);
        Assert.Equal(1, CountPhase(context.GetBatch(), VGFillPhase.StencilWrite));
    }

    /// The stencil passes are COLOUR MASKED, which the renderer knows from the phase. The winding
    /// fans carry white and the cover carries the real colour.
    [Fact]
    public void TheCoverCarriesTheColourAndTheWriteDoesNot()
    {
        VGContext context = new VGContext();
        context.SetStencilFills(true);

        context.FillPath(SquareWithHole(), new Color(1, 0, 0, 1), FillRule.EvenOdd);

        VGBatch batch = context.GetBatch();
        foreach (VGCommand command in batch.Commands)
        {
            if (command.FillPhase != VGFillPhase.StencilCover)
            {
                continue;
            }

            // The cover is exactly four corners.
            Assert.Equal(6, command.IndexCount);
            uint firstVertex = batch.Indices[command.StartIndex];
            Assert.Equal(1.0f, batch.Vertices[(int)firstVertex].Color.R);
            Assert.Equal(0.0f, batch.Vertices[(int)firstVertex].Color.G);
        }
    }

    /// The stencil path respects the transform, and a later ordinary draw recovers rather than
    /// being stuck on the stencil state.
    [Fact]
    public void AStencilFillRespectsTheTransformAndLaterDrawsRecover()
    {
        VGContext context = new VGContext();
        context.SetStencilFills(true);
        context.Translate(1000, 1000);

        context.FillPath(SquareWithHole(), Color.Red, FillRule.EvenOdd);

        VGBatch batch = context.GetBatch();
        foreach (VGVertex vertex in batch.Vertices)
        {
            Assert.True(vertex.Position.X > 900.0f, "moved by the translation");
        }

        context.FillRect(new Rectangle(0, 0, 10, 10), Color.Blue);
        VGBatch after = context.GetBatch();
        VGCommand last = after.Commands[^1];
        Assert.Equal(VGFillPhase.Direct, last.FillPhase);
        Assert.Equal(0, last.TextureIndex); // and back on the solid passthrough
    }

    // ---- path clipping ----

    /// A path clip emits the winding pass and then the apply that converts it to the mask;
    /// popping clears the mask over the same bounds.
    [Fact]
    public void APathClipEmitsWriteApplyThenClear()
    {
        VGContext context = new VGContext();
        context.SetStencilFills(true);

        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildCircle(new Float2(50, 50), 40, builder);

        context.PushClipPath(builder.ToPath());
        context.FillRect(new Rectangle(0, 0, 100, 100), Color.Red);
        context.PopClipPath();

        VGBatch batch = context.GetBatch();
        Assert.Equal(1, CountPhase(batch, VGFillPhase.StencilWrite));
        Assert.Equal(1, CountPhase(batch, VGFillPhase.ClipApply));
        Assert.Equal(1, CountPhase(batch, VGFillPhase.ClipClear));

        // The draw between them is marked as stencil clipped.
        bool sawClippedDraw = false;
        foreach (VGCommand command in batch.Commands)
        {
            if ((command.FillPhase == VGFillPhase.Direct)
                && (command.ClipMode == VGClipMode.Stencil))
            {
                sawClippedDraw = true;
            }
        }

        Assert.True(sawClippedDraw);
    }

    /// The clip's OWN geometry must not be clipped by whatever was already active, or the stencil
    /// it writes would be cut by the previous clip.
    [Fact]
    public void TheClipGeometryIsNotItselfClipped()
    {
        VGContext context = new VGContext();
        context.SetStencilFills(true);
        context.PushClipRect(new Rectangle(0, 0, 10, 10));

        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildCircle(new Float2(50, 50), 40, builder);
        context.PushClipPath(builder.ToPath());

        VGBatch batch = context.GetBatch();
        foreach (VGCommand command in batch.Commands)
        {
            if (command.FillPhase == VGFillPhase.StencilWrite)
            {
                Assert.Equal(VGClipMode.None, command.ClipMode);
            }
        }
    }

    /// WITHOUT stencil support it degrades to a scissor of the path's bounds: coarse, but
    /// contained. Too much is drawn rather than the wrong thing.
    [Fact]
    public void WithoutStencilSupportAClipPathBecomesAScissor()
    {
        VGContext context = new VGContext();

        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildCircle(new Float2(50, 50), 40, builder);

        context.PushClipPath(builder.ToPath());
        context.FillRect(new Rectangle(0, 0, 200, 200), Color.Red);

        VGBatch batch = context.GetBatch();
        Assert.Equal(0, CountPhase(batch, VGFillPhase.StencilWrite));
        Assert.Equal(VGClipMode.Scissor, batch.Commands[0].ClipMode);
        Assert.True(Near(batch.Commands[0].ClipRect.Width, 80.0f, 1.0f), "the circle's bounds");
    }

    /// Popping a clip that was never pushed is harmless.
    [Fact]
    public void PoppingAnInactiveClipPathIsHarmless()
    {
        VGContext context = new VGContext();
        context.SetStencilFills(true);
        context.PopClipPath();

        Assert.Empty(context.GetBatch().Commands);
    }

    /// A complex fill INSIDE a path clip keeps both stencil roles: the fill's own winding and
    /// cover, and the clip's mask.
    [Fact]
    public void AComplexFillInsideAClipKeepsBothRoles()
    {
        VGContext context = new VGContext();
        context.SetStencilFills(true);

        PathBuilder clipBuilder = new PathBuilder();
        ShapeBuilder.BuildCircle(new Float2(50, 50), 40, clipBuilder);

        context.PushClipPath(clipBuilder.ToPath());
        context.FillPath(SquareWithHole(), Color.Red, FillRule.EvenOdd);
        context.PopClipPath();

        VGBatch batch = context.GetBatch();
        Assert.Equal(1, CountPhase(batch, VGFillPhase.ClipApply));
        Assert.Equal(1, CountPhase(batch, VGFillPhase.ClipClear));

        // Two writes: the clip's and the fill's.
        Assert.Equal(2, CountPhase(batch, VGFillPhase.StencilWrite));
        Assert.Equal(1, CountPhase(batch, VGFillPhase.StencilCover));
    }

    /// Clips NEST: a clip path inside another writes its winding only inside the outer mask and
    /// applies over the OUTER's bounds, which zeroes the outer-only pixels; popping it clears the
    /// mask and rebuilds the outer.
    [Fact]
    public void AClipPathInsideAnotherIntersectsItAndPoppingRestoresTheOuter()
    {
        VGContext context = new VGContext();
        context.SetStencilFills(true);
        Path outer = Square(0, 0, 20, 20);
        Path inner = Square(10, 10, 30, 30);
        Path fill = Square(0, 0, 30, 30);

        context.PushClipPath(outer);
        context.PushClipPath(inner);
        context.FillPath(fill, Color.Red, FillRule.NonZero, false);
        context.PopClipPath();
        context.FillPath(fill, Color.Blue, FillRule.NonZero, false);
        context.PopClipPath();
        context.FillPath(fill, Color.Green, FillRule.NonZero, false);

        VGBatch batch = context.GetBatch();

        // The outer's write and apply; the inner's write (CLIPPED: only inside the outer mask) and
        // apply over the OUTER's bounds; red; the pop: clear, the outer's write and apply again;
        // blue; clear; green.
        Assert.Equal(11, batch.Commands.Count);
        Assert.Equal(VGFillPhase.StencilWrite, batch.Commands[0].FillPhase);
        Assert.Equal(VGClipMode.None, batch.Commands[0].ClipMode);
        Assert.Equal(VGFillPhase.ClipApply, batch.Commands[1].FillPhase);
        Assert.Equal(VGFillPhase.StencilWrite, batch.Commands[2].FillPhase);
        Assert.Equal(VGClipMode.Stencil, batch.Commands[2].ClipMode);
        Assert.Equal(VGFillPhase.ClipApply, batch.Commands[3].FillPhase);

        Rectangle apply = CommandBounds(batch, batch.Commands[3]);
        Assert.True(Near(apply.X, 0.0f) && Near(apply.Width, 20.0f), "over the outer's bounds");
        Assert.Equal(VGClipMode.Stencil, batch.Commands[4].ClipMode);
        Assert.Equal(VGFillPhase.ClipClear, batch.Commands[5].FillPhase);
        Assert.Equal(VGFillPhase.StencilWrite, batch.Commands[6].FillPhase);
        Assert.Equal(VGClipMode.None, batch.Commands[6].ClipMode);
        Assert.Equal(VGFillPhase.ClipApply, batch.Commands[7].FillPhase);
        Assert.Equal(VGClipMode.Stencil, batch.Commands[8].ClipMode);
        Assert.Equal(VGFillPhase.ClipClear, batch.Commands[9].FillPhase);
        Assert.Equal(VGClipMode.None, batch.Commands[10].ClipMode);
    }

    /// A clip rect inside a clip path applies both: the draw is stencil tested AND scissored, so a
    /// scrolled list inside a rounded panel keeps its corners.
    [Fact]
    public void AClipRectInsideAClipPathAppliesBoth()
    {
        VGContext context = new VGContext();
        context.SetStencilFills(true);
        Path clip = Square(0, 0, 40, 40);

        context.PushClipPath(clip);
        context.PushClipRect(new Rectangle(5, 5, 10, 10));
        context.FillPath(clip, Color.Red, FillRule.NonZero, false);
        context.PopClip();
        context.FillPath(clip, Color.Blue, FillRule.NonZero, false);
        context.PopClipPath();

        VGBatch batch = context.GetBatch();
        Assert.Equal(5, batch.Commands.Count);
        VGCommand red = batch.Commands[2];
        Assert.Equal(VGClipMode.Stencil, red.ClipMode);
        Assert.True(red.Scissored);
        Assert.True(Near(red.ClipRect.X, 5.0f) && Near(red.ClipRect.Width, 10.0f));
        VGCommand blue = batch.Commands[3];
        Assert.Equal(VGClipMode.Stencil, blue.ClipMode);
        Assert.False(blue.Scissored);
    }

    /// Without a stencil, a nested clip path's scissor is the intersection, and popping it goes
    /// back to the outer's rather than dropping every clip.
    [Fact]
    public void WithoutStencilANestedClipPathsScissorPopsBackToTheOuter()
    {
        VGContext context = new VGContext();
        Path outer = Square(0, 0, 20, 20);
        Path inner = Square(10, 10, 30, 30);
        Path fill = Square(0, 0, 30, 30);

        context.PushClipPath(outer);
        context.PushClipPath(inner);
        context.FillPath(fill, Color.Red, FillRule.NonZero, false);
        context.PopClipPath();
        context.FillPath(fill, Color.Blue, FillRule.NonZero, false);
        context.PopClipPath();
        context.FillPath(fill, Color.Green, FillRule.NonZero, false);

        VGBatch batch = context.GetBatch();
        Assert.Equal(3, batch.Commands.Count);
        Assert.Equal(VGClipMode.Scissor, batch.Commands[0].ClipMode);
        Assert.True(Near(batch.Commands[0].ClipRect.X, 10.0f)
            && Near(batch.Commands[0].ClipRect.Width, 10.0f), "the intersection");
        Assert.Equal(VGClipMode.Scissor, batch.Commands[1].ClipMode);
        Assert.True(Near(batch.Commands[1].ClipRect.X, 0.0f)
            && Near(batch.Commands[1].ClipRect.Width, 20.0f), "the outer again");
        Assert.Equal(VGClipMode.None, batch.Commands[2].ClipMode);
    }

    private static void AppendRect(PathBuilder builder, float x, float y, float w, float h,
        bool reversed = false)
    {
        builder.MoveTo(x, y);
        if (reversed)
        {
            builder.LineTo(x, y + h);
            builder.LineTo(x + w, y + h);
            builder.LineTo(x + w, y);
        }
        else
        {
            builder.LineTo(x + w, y);
            builder.LineTo(x + w, y + h);
            builder.LineTo(x, y + h);
        }

        builder.Close();
    }

    /// A square with a hole: two contours, which ear clipping cannot resolve under either rule.
    private static Path SquareWithHole()
    {
        PathBuilder builder = new PathBuilder();
        AppendRect(builder, 0, 0, 100, 100);
        AppendRect(builder, 25, 25, 50, 50, true);
        return builder.ToPath();
    }

    private static Path Square(float x0, float y0, float x1, float y1)
    {
        PathBuilder builder = new PathBuilder();
        AppendRect(builder, x0, y0, x1 - x0, y1 - y0);
        return builder.ToPath();
    }

    private static int CountPhase(VGBatch batch, VGFillPhase phase)
    {
        int count = 0;
        foreach (VGCommand command in batch.Commands)
        {
            if (command.FillPhase == phase)
            {
                count++;
            }
        }

        return count;
    }

    /// The device bounds of a command's vertices.
    private static Rectangle CommandBounds(VGBatch batch, VGCommand command)
    {
        Float2 min = new Float2(float.MaxValue, float.MaxValue);
        Float2 max = new Float2(-float.MaxValue, -float.MaxValue);
        for (int i = 0; i < command.IndexCount; i++)
        {
            Float2 p = batch.Vertices[(int)batch.Indices[command.StartIndex + i]].Position;
            min = new Float2(Min(min.X, p.X), Min(min.Y, p.Y));
            max = new Float2(Max(max.X, p.X), Max(max.Y, p.Y));
        }

        return new Rectangle(min.X, min.Y, max.X - min.X, max.Y - min.Y);
    }
}
