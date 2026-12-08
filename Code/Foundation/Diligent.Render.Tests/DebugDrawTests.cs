using System;
using Diligent.Core;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Render.Tests;

/// Accumulating the debug drawing.
public sealed class DebugDrawTests
{
    [Fact]
    public void AFreshAccumulatorHasNothingToDraw()
    {
        DebugDraw draw = new DebugDraw();
        Assert.False(draw.HasAnyDraws);
        Assert.Equal(0, draw.LineVertices.Length);
    }

    [Fact]
    public void ALineIsTwoVerticesOfOneColour()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawLine(new Float3(0, 0, 0), new Float3(1, 2, 3), new Color(1, 0, 0, 1));

        Assert.Equal(2, draw.LineVertices.Length);
        Assert.Equal(new Float3(0, 0, 0), draw.LineVertices[0].Position);
        Assert.Equal(new Float3(1, 2, 3), draw.LineVertices[1].Position);
        Assert.Equal(draw.LineVertices[1].Color, draw.LineVertices[0].Color);
        Assert.True(draw.HasAnyDraws);
    }

    /// The overlay work goes into ITS OWN list, since the two are drawn by different pipelines.
    [Fact]
    public void TheOverlayBucketIsSeparate()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawLine(new Float3(0, 0, 0), new Float3(1, 0, 0), new Color(1, 1, 1, 1));
        draw.DrawLineOverlay(new Float3(0, 0, 0), new Float3(0, 1, 0), new Color(1, 1, 1, 1));
        draw.DrawTriangle(new Float3(0, 0, 0), new Float3(1, 0, 0), new Float3(0, 1, 0),
            new Color(1, 1, 1, 1), true);

        Assert.Equal(2, draw.LineVertices.Length);
        Assert.Equal(2, draw.OverlayLineVertices.Length);
        Assert.Equal(0, draw.TriangleVertices.Length);
        Assert.Equal(3, draw.OverlayTriangleVertices.Length);
    }

    /// RED in the LOW byte, which is the opposite of the colour's own packing: a normalised byte
    /// vertex attribute reads the low byte as the first component.
    [Fact]
    public void TheColourPacksWithRedLowest()
    {
        uint packed = DebugDraw.PackColor(new Color(1.0f, 0.0f, 0.0f, 1.0f));
        Assert.Equal(255u, packed & 0xFF);
        Assert.Equal(0u, (packed >> 8) & 0xFF);
        Assert.Equal(0u, (packed >> 16) & 0xFF);
        Assert.Equal(255u, (packed >> 24) & 0xFF);
    }

    [Fact]
    public void TheColourClampsRatherThanWrapping()
    {
        uint packed = DebugDraw.PackColor(new Color(2.0f, -1.0f, 0.0f, 1.0f));
        Assert.Equal(255u, packed & 0xFF);
        Assert.Equal(0u, (packed >> 8) & 0xFF);
    }

    [Fact]
    public void AQuadIsTwoTriangles()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawQuad(new Float3(0, 0, 0), new Float3(1, 0, 0), new Float3(1, 1, 0),
            new Float3(0, 1, 0), new Color(1, 1, 1, 1));
        Assert.Equal(6, draw.TriangleVertices.Length);
    }

    [Fact]
    public void AWireBoxIsTwelveEdges()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawWireBox(new Float3(-1, -1, -1), new Float3(1, 1, 1), new Color(1, 1, 1, 1));
        Assert.Equal(24, draw.LineVertices.Length);
    }

    [Fact]
    public void AFilledBoxIsSixQuads()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawFilledBox(new Float3(-1, -1, -1), new Float3(1, 1, 1), new Color(1, 1, 1, 1));
        Assert.Equal(36, draw.TriangleVertices.Length);
    }

    /// The centre and half extent form is the same box as the corner form.
    [Fact]
    public void TheCentreFormMatchesTheCornerForm()
    {
        DebugDraw corners = new DebugDraw();
        corners.DrawWireBox(new Float3(1, 1, 1), new Float3(3, 3, 3), new Color(1, 1, 1, 1));

        DebugDraw centred = new DebugDraw();
        centred.DrawWireBoxCenter(new Float3(2, 2, 2), new Float3(1, 1, 1),
            new Color(1, 1, 1, 1));

        Assert.Equal(centred.LineVertices.Length, corners.LineVertices.Length);
        for (int i = 0; i < corners.LineVertices.Length; i++)
        {
            Assert.Equal(centred.LineVertices[i].Position, corners.LineVertices[i].Position);
        }
    }

    [Fact]
    public void ACircleIsOneSegmentPerStep()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawCircle(new Float3(0, 0, 0), new Float3(1, 0, 0), new Float3(0, 1, 0), 1.0f,
            new Color(1, 1, 1, 1), 8);
        Assert.Equal(16, draw.LineVertices.Length);
    }

    /// The circle closes: the last segment ends where the first began.
    [Fact]
    public void ACircleCloses()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawCircle(new Float3(0, 0, 0), new Float3(1, 0, 0), new Float3(0, 1, 0), 2.0f,
            new Color(1, 1, 1, 1), 12);

        Float3 first = draw.LineVertices[0].Position;
        Float3 last = draw.LineVertices[draw.LineVertices.Length - 1].Position;
        Assert.True(Length(last - first) < 0.001f);
    }

    /// The rows are the basis, this being the row vector convention, so the axes come off the rows
    /// and the origin off the last one.
    [Fact]
    public void TheAxesComeOffTheRows()
    {
        Float4x4 transform = Float4x4.Identity();
        transform.M[3][0] = 5.0f;

        DebugDraw draw = new DebugDraw();
        draw.DrawAxis(transform, 2.0f);

        Assert.Equal(6, draw.LineVertices.Length);
        Assert.Equal(new Float3(5, 0, 0), draw.LineVertices[0].Position);
        Assert.Equal(new Float3(7, 0, 0), draw.LineVertices[1].Position);
        Assert.Equal(new Float3(5, 2, 0), draw.LineVertices[3].Position);
        Assert.Equal(new Float3(5, 0, 2), draw.LineVertices[5].Position);
    }

    [Fact]
    public void TextGoesIntoTheSharedStore()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawScreenText(10, 20, "AB", new Color(1, 1, 1, 1));
        draw.DrawScreenText(10, 40, "C", new Color(1, 1, 1, 1));

        Assert.Equal(2, draw.Commands2D.Length);
        Assert.Equal(3, draw.TextChars.Length);
        Assert.Equal(0, draw.Commands2D[0].TextStart);
        Assert.Equal(2, draw.Commands2D[0].TextLength);
        Assert.Equal(2, draw.Commands2D[1].TextStart);
        Assert.Equal(1, draw.Commands2D[1].TextLength);
        Assert.Equal((byte)'C', draw.TextChars[2]);
    }

    [Fact]
    public void EmptyTextRecordsNothing()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawScreenText(0, 0, string.Empty, new Color(1, 1, 1, 1));
        draw.DrawText3D(new Float3(0, 0, 0), string.Empty, new Color(1, 1, 1, 1));

        Assert.Equal(0, draw.Commands2D.Length);
        Assert.Equal(0, draw.TextCommands3D.Length);
        Assert.False(draw.HasAnyDraws);
    }

    /// A NEGATIVE horizontal position is what tells the screen pass to right align, so a margin of
    /// nought must still come out negative rather than reading as a left aligned nought.
    [Fact]
    public void RightAlignedTextIsFlaggedByASignEvenAtZero()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawScreenTextRight(0.0f, 5.0f, "X", new Color(1, 1, 1, 1));
        Assert.True(draw.Commands2D[0].Position.X < 0.0f);
    }

    /// And the PASS resolves that encoding against the viewport, rather than drawing at the raw
    /// negative x, which put right-aligned text off the left edge over the tool status.
    [Fact]
    public void TheRightAlignedMarginResolvesAgainstTheViewportWidth()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawScreenText(12.0f, 12.0f, "status", new Color(1, 1, 1, 1));
        draw.DrawScreenTextRight(12.0f, 12.0f, "60 fps  16.7 ms", new Color(1, 1, 1, 1));
        Assert.Equal(2, draw.Commands2D.Length);
        Debug2DCommand left = draw.Commands2D[0];
        Debug2DCommand right = draw.Commands2D[1];
        Assert.Equal(12.0f, left.Position.X);
        Assert.True(right.Position.X < 0.0f, "the encoding is -(margin + 1)");
        Assert.Equal(15, right.TextLength);

        const float Glyph = DebugFont.CharWidth;

        // A left x passes straight through.
        Assert.Equal(12.0f,
            DebugDraw.ResolveScreenTextX(left.Position.X, left.TextLength, Glyph, 800));

        // A right one lands so the text ENDS twelve pixels in from the right edge.
        float x = DebugDraw.ResolveScreenTextX(right.Position.X, right.TextLength, Glyph, 800);
        Assert.True(Abs(x - (800.0f - 12.0f - (15.0f * Glyph))) < 0.001f);
        Assert.True(Abs(x + (15.0f * Glyph) - 788.0f) < 0.001f);

        // Scale widens the glyph cell, and the resolve follows it.
        float scaled = DebugDraw.ResolveScreenTextX(right.Position.X, right.TextLength,
            Glyph * 2.0f, 800);
        Assert.True(Abs(scaled - (800.0f - 12.0f - (15.0f * Glyph * 2.0f))) < 0.001f);
    }

    [Fact]
    public void ARectangleCarriesNoText()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawScreenRect(1, 2, 30, 40, new Color(1, 1, 1, 1));

        Assert.Equal(1, draw.Commands2D.Length);
        Assert.Equal(Debug2DKind.Rectangle, draw.Commands2D[0].Kind);
        Assert.Equal(new Float2(30, 40), draw.Commands2D[0].Size);
        Assert.Equal(0, draw.Commands2D[0].TextLength);
        Assert.Equal(0, draw.TextChars.Length);
    }

    /// DrawScreenLine records a line, drawn as a quad its thickness wide at any angle.
    [Fact]
    public void AScreenLineIsAQuadItsThicknessWide()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawScreenLine(10.0f, 20.0f, 50.0f, 20.0f, new Color(1, 0, 0, 1), 4.0f);
        Assert.Equal(1, draw.Commands2D.Length);
        Debug2DCommand line = draw.Commands2D[0];
        Assert.Equal(Debug2DKind.Line, line.Kind);
        Assert.True((line.Position.X == 10.0f) && (line.Size.X == 50.0f) && (line.Scale == 4.0f));

        // A horizontal line widens 2 px up and down along its whole length.
        Span<Float2> q = stackalloc Float2[4];
        DebugDraw.ScreenLineQuad(new Float2(10.0f, 20.0f), new Float2(50.0f, 20.0f), 4.0f, q);
        Assert.True((Abs(q[0].X - 10.0f) < 1e-4f) && (Abs(q[1].X - 50.0f) < 1e-4f));
        Assert.True(Abs(Abs(q[0].Y - q[3].Y) - 4.0f) < 1e-4f);
        Assert.True(Abs(Abs(q[1].Y - q[2].Y) - 4.0f) < 1e-4f);

        // A diagonal one widens across itself: each side's offset is perpendicular to the line.
        DebugDraw.ScreenLineQuad(new Float2(0.0f, 0.0f), new Float2(30.0f, 40.0f), 2.0f, q);
        float sideX = q[0].X - q[3].X;
        float sideY = q[0].Y - q[3].Y;
        Assert.True(Abs((sideX * 30.0f) + (sideY * 40.0f)) < 1e-3f);
        Assert.True(Abs(Sqrt((sideX * sideX) + (sideY * sideY)) - 2.0f) < 1e-4f);

        // A zero length line still has a width.
        DebugDraw.ScreenLineQuad(new Float2(5.0f, 5.0f), new Float2(5.0f, 5.0f), 2.0f, q);
        Assert.True(Abs(q[0].Y - q[3].Y) + Abs(q[0].X - q[3].X) > 0.0f);
    }

    /// A list carries one shader grid a frame, the last asked for, until cleared.
    [Fact]
    public void AListCarriesOneShaderGridTheLastAskedForUntilCleared()
    {
        DebugDraw draw = new DebugDraw();
        Assert.False(draw.GridPlane.HasValue);
        Assert.False(draw.HasAnyDraws);
        GridPlaneDesc grid = new GridPlaneDesc
        {
            Spacing = 1.0f,
        };
        draw.DrawGridPlane(grid);
        grid.Spacing = 10.0f;
        draw.DrawGridPlane(grid);
        Assert.True(draw.GridPlane.HasValue);
        Assert.Equal(10.0f, draw.GridPlane!.Value.Spacing);
        Assert.True(draw.HasAnyDraws);
        draw.Clear();
        Assert.False(draw.GridPlane.HasValue);
        Assert.False(draw.HasAnyDraws);
    }

    [Fact]
    public void ClearingDropsTheTextStoreToo()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawLine(new Float3(0, 0, 0), new Float3(1, 1, 1), new Color(1, 1, 1, 1));
        draw.DrawLineOverlay(new Float3(0, 0, 0), new Float3(1, 1, 1), new Color(1, 1, 1, 1));
        draw.DrawScreenText(0, 0, "hello", new Color(1, 1, 1, 1));
        draw.DrawText3D(new Float3(0, 0, 0), "world", new Color(1, 1, 1, 1));

        draw.Clear();

        Assert.False(draw.HasAnyDraws);
        Assert.Equal(0, draw.TextChars.Length);
        Assert.Equal(0, draw.TextCommands3D.Length);
        Assert.Equal(0, draw.OverlayLineVertices.Length);
    }

    /// The text store is shared between the two kinds of command, so their spans must not overlap.
    [Fact]
    public void TheTwoKindsOfTextShareTheStoreWithoutOverlapping()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawScreenText(0, 0, "ab", new Color(1, 1, 1, 1));
        draw.DrawText3D(new Float3(0, 0, 0), "cde", new Color(1, 1, 1, 1));

        Assert.Equal(5, draw.TextChars.Length);
        Assert.Equal(0, draw.Commands2D[0].TextStart);
        Assert.Equal(2, draw.TextCommands3D[0].TextStart);
        Assert.Equal(3, draw.TextCommands3D[0].TextLength);
    }

    /// The divide by w is the point: an inverse view projection is not affine, and Core's own
    /// transform would leave the corners at the wrong place entirely.
    [Fact]
    public void TheFrustumProjectionDividesByW()
    {
        Float4x4 m = Float4x4.Identity();
        m.M[0][3] = 0.0f;
        m.M[3][3] = 2.0f;

        Float3 projected = DebugDraw.ProjectPoint(m, new Float3(4, 6, 8));
        Assert.True(NearlyEqual(projected, new Float3(2, 3, 4)));
    }

    [Fact]
    public void ADegenerateWWouldNotDivide()
    {
        Float4x4 m = Float4x4.Identity();
        m.M[3][3] = 0.0f;

        Float3 projected = DebugDraw.ProjectPoint(m, new Float3(1, 2, 3));
        Assert.True(NearlyEqual(projected, new Float3(1, 2, 3)));
    }

    [Fact]
    public void AFrustumIsTwelveEdges()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawFrustum(Float4x4.Identity(), new Color(1, 1, 1, 1));
        Assert.Equal(24, draw.LineVertices.Length);
    }

    [Fact]
    public void AGridSpansItsSizeAboutTheCentre()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawGrid(new Float3(0, 0, 0), 4.0f, 2, new Color(1, 1, 1, 1));

        // Three lines each way, of two vertices.
        Assert.Equal(12, draw.LineVertices.Length);

        float minX = 1000.0f;
        float maxX = -1000.0f;
        foreach (DebugVertex vertex in draw.LineVertices)
        {
            minX = Min(minX, vertex.Position.X);
            maxX = Max(maxX, vertex.Position.X);
        }

        Assert.True(NearlyEqual(minX, -2.0f));
        Assert.True(NearlyEqual(maxX, 2.0f));
    }

    [Fact]
    public void ARayIsALineFromItsOrigin()
    {
        DebugDraw draw = new DebugDraw();
        draw.DrawRay(new Float3(1, 1, 1), new Float3(0, 2, 0), new Color(1, 1, 1, 1));

        Assert.Equal(new Float3(1, 1, 1), draw.LineVertices[0].Position);
        Assert.Equal(new Float3(1, 3, 1), draw.LineVertices[1].Position);
    }
}
