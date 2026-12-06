using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.Tests;

/// Analytic boxes (VGContext.DrawBox): one quad of box vertices per box, their fill and border
/// from one signed distance in the box shader.
public class VGBoxTests
{
    private static bool Near(float a, float b, float epsilon = 0.001f) => Abs(a - b) <= epsilon;

    /// The stride the box pipeline's vertex layout declares, and the shader's attribute offsets.
    [Fact]
    public void ABoxVertexIsAHundredAndThirtySixBytes()
    {
        Assert.Equal(VGBoxVertex.SizeInBytes, Unsafe.SizeOf<VGBoxVertex>());
        Assert.Equal(136, VGBoxVertex.SizeInBytes);
        Assert.Equal(24, OffsetOf(nameof(VGBoxVertex.Radii)));
        Assert.Equal(56, OffsetOf(nameof(VGBoxVertex.Fill)));
        Assert.Equal(72, OffsetOf(nameof(VGBoxVertex.BorderTop)));
        Assert.Equal(120, OffsetOf(nameof(VGBoxVertex.BorderLeft)));
    }

    /// Six box vertices to a box in a Box command, batched with the next box when nothing came
    /// between, and in draw order with other geometry when something did.
    [Fact]
    public void AnAnalyticBoxIsSixBoxVerticesBatchedWithTheNextBox()
    {
        VGContext context = new VGContext();
        context.SetAnalyticBoxes(true);
        context.DrawBox(new Rectangle(10, 20, 40, 30), new CornerRadii(6.0f), Color.Red,
            new BorderWidths(2.0f), Color.Blue);
        context.DrawBox(new Rectangle(60, 20, 10, 10), default, Color.Green);
        context.FillPath(Square(0, 0, 5, 5), Color.White, FillRule.NonZero, false);
        context.DrawBox(new Rectangle(80, 20, 10, 10), default, Color.Green);

        VGBatch batch = context.GetBatch();
        Assert.Equal(18, batch.BoxVertices.Count);
        Assert.Equal(3, batch.Commands.Count);
        Assert.Equal(VGDrawMode.Box, batch.Commands[0].DrawMode);
        Assert.Equal(0, batch.Commands[0].StartIndex);
        Assert.Equal(12, batch.Commands[0].IndexCount);
        Assert.NotEqual(VGDrawMode.Box, batch.Commands[1].DrawMode); // the path, in order
        Assert.Equal(VGDrawMode.Box, batch.Commands[2].DrawMode);
        Assert.Equal(12, batch.Commands[2].StartIndex);
        Assert.Equal(6, batch.Commands[2].IndexCount);

        // The first box: its size, radii and borders in every vertex, in device units (it snapped:
        // an identity transform keeps whole pixel edges), and its quad a pixel larger.
        VGBoxVertex v = batch.BoxVertices[0];
        Assert.True(Near(v.HalfSize.X, 20.0f));
        Assert.True(Near(v.HalfSize.Y, 15.0f));
        Assert.True(Near(v.Radii.X, 6.0f));
        Assert.True(Near(v.Borders.W, 2.0f));
        Assert.True(Near(v.Fill.R, 1.0f));
        Assert.True(Near(v.BorderTop.B, 1.0f), "one colour: every side's");
        Assert.True(Near(v.BorderLeft.B, 1.0f));

        Float2 min = new Float2(1.0e9f, 1.0e9f);
        Float2 max = new Float2(-1.0e9f, -1.0e9f);
        for (int i = 0; i < 6; i++)
        {
            Float2 p = batch.BoxVertices[i].Position;
            min = new Float2(Min(min.X, p.X), Min(min.Y, p.Y));
            max = new Float2(Max(max.X, p.X), Max(max.Y, p.Y));
        }

        Assert.True(Near(min.X, 9.0f));
        Assert.True(Near(max.X, 51.0f));
        Assert.True(Near(min.Y, 19.0f));
        Assert.True(Near(max.Y, 51.0f));
    }

    /// A box's radii are clamped to half its short side, and a scaled box snaps in device units.
    [Fact]
    public void ABoxsRadiiAreClampedAndAScaledBoxSnapsInDeviceUnits()
    {
        VGContext context = new VGContext();
        context.SetAnalyticBoxes(true);
        context.Scale(2.0f, 2.0f);
        context.DrawBox(new Rectangle(1.2f, 1.2f, 10, 6), new CornerRadii(20.0f), Color.Red,
            new BorderWidths(1.0f), Color.Blue);

        VGBatch batch = context.GetBatch();
        Assert.Equal(6, batch.BoxVertices.Count);
        VGBoxVertex v = batch.BoxVertices[0];
        Assert.True(Near(v.HalfSize.X, 10.0f), "2.4..22.4 in device units, snapped to 2..22");
        Assert.True(Near(v.HalfSize.Y, 6.0f));
        Assert.True(Near(v.Radii.X, 6.0f), "clamped to half the short side (3), doubled");
        Assert.True(Near(v.Borders.X, 2.0f), "a unit border, two device pixels");
    }

    /// A box's borders on a scaled canvas are whole device pixels, at least one: a game UI at a
    /// reference resolution keeps crisp borders rather than sub pixel blurs.
    [Fact]
    public void ABoxsBordersOnAScaledCanvasAreWholeDevicePixels()
    {
        VGContext context = new VGContext();
        context.SetAnalyticBoxes(true);
        context.Scale(0.48f, 0.48f);
        context.DrawBox(new Rectangle(100, 100, 200, 100), default, Color.Red,
            new BorderWidths(2.0f, 1.0f, 5.0f, 0.0f), Color.Blue);

        VGBatch batch = context.GetBatch();
        Assert.Equal(6, batch.BoxVertices.Count);
        VGBoxVertex v = batch.BoxVertices[0];
        Assert.True(Near(v.Borders.X, 1.0f), "2 x 0.48 = 0.96: one pixel");
        Assert.True(Near(v.Borders.Y, 1.0f), "1 x 0.48: still one, never thinner");
        Assert.True(Near(v.Borders.Z, 2.0f), "5 x 0.48 = 2.4: two");
        Assert.True(Near(v.Borders.W, 0.0f), "none stays none");
    }

    /// A box between pixels (a lifted card on a canvas at 0.78) and a fill laid against its inside
    /// (a bar's): the border's inner edge is snapped where it falls, so the fill, snapped on its
    /// own, starts on the same pixel and no strip of the box shows between them.
    [Fact]
    public void ABordersInnerEdgeSnapsWhereABoxAgainstItSnaps()
    {
        VGContext context = new VGContext();
        context.SetAnalyticBoxes(true);
        context.Scale(0.78f, 0.78f);

        // The box's top at 8.3 device pixels, snapped to 8.
        float y = 8.3f / 0.78f;
        context.DrawBox(new Rectangle(10, y, 100, 16), default, Color.Red,
            new BorderWidths(3.0f), Color.Blue);

        // The fill, at the inner edge.
        context.DrawBox(new Rectangle(13, y + 3.0f, 20, 10), default, Color.Green);

        VGBatch batch = context.GetBatch();
        Assert.Equal(12, batch.BoxVertices.Count);
        Assert.True(Near(batch.BoxVertices[0].Borders.X, 3.0f),
            "3 x 0.78 = 2.34 alone would round to 2; the inner edge falls at 10.64, so on 11");

        // The other sides from where theirs fall: the right edge at 85.8 (snapped to 86) has its
        // inner edge at 83.46, so on 83; the bottom at 20.78 (21), inner at 18.44 (18); the left
        // at 7.8 (8), inner at 10.14 (10).
        Assert.True(Near(batch.BoxVertices[0].Borders.Y, 3.0f), "right: 86 - 83");
        Assert.True(Near(batch.BoxVertices[0].Borders.Z, 3.0f), "bottom: 21 - 18");
        Assert.True(Near(batch.BoxVertices[0].Borders.W, 2.0f), "left: 10 - 8");

        float fillTop = 1.0e9f;
        for (int i = 6; i < 12; i++)
        {
            fillTop = Min(fillTop, batch.BoxVertices[i].Position.Y);
        }

        Assert.True(Near(fillTop + 1.0f, 8.0f + batch.BoxVertices[0].Borders.X),
            "one pixel of antialiasing margin");
    }

    /// Without analytic boxes, DrawBox tessellates its fill and border, and makes no box vertices
    /// a renderer without the box shaders could not draw.
    [Fact]
    public void WithoutAnalyticBoxesDrawBoxTessellates()
    {
        VGContext context = new VGContext();
        context.DrawBox(new Rectangle(10, 10, 40, 30), new CornerRadii(6.0f), Color.Red,
            new BorderWidths(2.0f), Color.Blue);

        VGBatch batch = context.GetBatch();
        Assert.Empty(batch.BoxVertices);
        Assert.NotEmpty(batch.Commands);
        foreach (VGCommand command in batch.Commands)
        {
            Assert.NotEqual(VGDrawMode.Box, command.DrawMode);
        }

        Assert.True(batch.Vertices.Count > 8, "the rounded fill and the ring");
    }

    /// With analytic boxes on, a rounded fill is one box, exact at its corners.
    [Fact]
    public void ARoundedFillIsABox()
    {
        VGContext context = new VGContext();
        context.SetAnalyticBoxes(true);
        context.FillRoundedRect(new Rectangle(10, 10, 40, 20), 6.0f, Color.Red);

        VGBatch batch = context.GetBatch();
        Assert.Equal(6, batch.BoxVertices.Count);
        Assert.Single(batch.Commands);
        Assert.Equal(VGDrawMode.Box, batch.Commands[0].DrawMode);
        Assert.Empty(batch.Vertices); // nothing tessellated
        Assert.True(Near(batch.BoxVertices[0].Radii.X, 6.0f));
        Assert.True(Near(batch.BoxVertices[0].Borders.X, 0.0f), "no border");
    }

    /// A stroke centred on a rounded rect is a box grown by half its width, its border the
    /// stroke's width, its corners grown with it, and no fill.
    [Fact]
    public void ARoundedStrokeIsABorderOnAGrownBox()
    {
        VGContext context = new VGContext();
        context.SetAnalyticBoxes(true);
        context.StrokeRoundedRect(new Rectangle(10, 10, 40, 20), 6.0f, Color.Blue, 2.0f);

        VGBatch batch = context.GetBatch();
        Assert.Equal(6, batch.BoxVertices.Count);
        VGBoxVertex v = batch.BoxVertices[0];
        Assert.True(Near(v.HalfSize.X, 21.0f), "grown by one on each side");
        Assert.True(Near(v.HalfSize.Y, 11.0f));
        Assert.True(Near(v.Radii.X, 7.0f), "the corner grown with it");
        Assert.True(Near(v.Borders.X, 2.0f));
        Assert.True(Near(v.Borders.W, 2.0f));
        Assert.True(Near(v.Fill.A, 0.0f), "no fill");
        Assert.True(Near(v.BorderTop.B, 1.0f));
    }

    /// A colour per side, analytic (four colours in every vertex) or tessellated (the ring filled
    /// once per side, clipped to that side's wedge).
    [Fact]
    public void ABoxTakesABorderColourPerSideAnalyticOrTessellated()
    {
        Color top = new Color(1.0f, 0.0f, 0.0f, 1.0f);
        Color right = new Color(0.0f, 1.0f, 0.0f, 1.0f);
        Color bottom = new Color(0.0f, 0.0f, 1.0f, 1.0f);
        Color left = new Color(1.0f, 1.0f, 0.0f, 1.0f);

        {
            VGContext context = new VGContext();
            context.SetAnalyticBoxes(true);
            context.DrawBox(new Rectangle(0, 0, 40, 40), default, default,
                new BorderWidths(4.0f), new BorderColors(top, right, bottom, left));
            VGBatch batch = context.GetBatch();
            Assert.Equal(6, batch.BoxVertices.Count);
            VGBoxVertex v = batch.BoxVertices[0];
            Assert.True(Near(v.BorderTop.R, 1.0f));
            Assert.True(Near(v.BorderTop.G, 0.0f));
            Assert.True(Near(v.BorderRight.G, 1.0f));
            Assert.True(Near(v.BorderRight.R, 0.0f));
            Assert.True(Near(v.BorderBottom.B, 1.0f));
            Assert.True(Near(v.BorderLeft.G, 1.0f));
            Assert.True(Near(v.BorderLeft.R, 1.0f));
        }

        {
            VGContext context = new VGContext();
            context.SetStencilFills(true);
            context.DrawBox(new Rectangle(0, 0, 40, 40), default, default,
                new BorderWidths(4.0f), new BorderColors(top, right, bottom, left));

            bool[] seen = new bool[4];
            foreach (VGVertex vertex in context.GetBatch().Vertices)
            {
                seen[0] |= vertex.Color == top;
                seen[1] |= vertex.Color == right;
                seen[2] |= vertex.Color == bottom;
                seen[3] |= vertex.Color == left;
            }

            Assert.True(seen[0] && seen[1] && seen[2] && seen[3], "every side's colour drawn");
        }
    }

    private static int OffsetOf(string field) => Marshal.OffsetOf<VGBoxVertex>(field).ToInt32();

    private static Path Square(float x0, float y0, float x1, float y1)
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(x0, y0);
        builder.LineTo(x1, y0);
        builder.LineTo(x1, y1);
        builder.LineTo(x0, y1);
        builder.Close();
        return builder.ToPath();
    }
}
