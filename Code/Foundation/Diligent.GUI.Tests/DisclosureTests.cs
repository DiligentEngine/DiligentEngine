using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// The disclosure chevron: which way it points, where it sits and how large it gets. An
/// expander's header and a tree's rows both draw it, so one pointing the wrong way is wrong in
/// two places.
///
/// NOT PORTED FROM A BEEF SUITE. The Beef draws this through ExpanderTests and TreeViewTests,
/// which build widgets.
///
/// WHAT IS ASSERTED, AND WHY NOT THE COORDINATES. The first write of this suite read the batch's
/// vertices as the chevron's three points and compared them with the numbers the function
/// computes. They do not match and should not: a filled path is tessellated with an
/// anti-aliasing skirt around it, so the vertices lie a fraction outside the triangle (6 came
/// back as 5.2197). The skirt is not the thing under test, so what is checked is what the
/// chevron MEANS, in relations that hold whatever the tessellator adds: which way it is longer,
/// that it is centred on the axis it is symmetric about, that right to left mirrors it, and that
/// it grows with the area up to the cap.
public class DisclosureTests
{
    private readonly record struct Bounds(float Left, float Top, float Right, float Bottom)
    {
        public float Width => Right - Left;

        public float Height => Bottom - Top;

        public float CentreX => (Left + Right) * 0.5f;

        public float CentreY => (Top + Bottom) * 0.5f;
    }

    /// What one draw put in the batch, as the box around it.
    private static Bounds Drawn(bool open, bool rightToLeft, Rect area)
    {
        VGContext vg = new VGContext();
        DrawContext ctx = new DrawContext(vg);
        Disclosure.Draw(ctx, area, open, new Color(1.0f, 1.0f, 1.0f, 1.0f), rightToLeft);

        List<VGVertex> vertices = vg.GetBatch().Vertices;
        Assert.NotEmpty(vertices);

        float left = vertices[0].Position.X;
        float top = vertices[0].Position.Y;
        float right = left;
        float bottom = top;
        foreach (VGVertex vertex in vertices)
        {
            left = MathF.Min(left, vertex.Position.X);
            top = MathF.Min(top, vertex.Position.Y);
            right = MathF.Max(right, vertex.Position.X);
            bottom = MathF.Max(bottom, vertex.Position.Y);
        }

        return new Bounds(left, top, right, bottom);
    }

    [Fact]
    public void ItSitsOnTheCentreOfTheAreaOnTheAxisItIsSymmetricAbout()
    {
        Rect area = new Rect(0.0f, 0.0f, 20.0f, 20.0f);

        // Open, the chevron is symmetric left to right, so its box is centred across. It is NOT
        // symmetric up and down, its point reaching further below the centre than its shoulders
        // reach above.
        Assert.Equal(10.0f, Drawn(open: true, rightToLeft: false, area).CentreX, 1);

        // Closed, the same the other way round: symmetric up and down, its point reaching across.
        Assert.Equal(10.0f, Drawn(open: false, rightToLeft: false, area).CentreY, 1);

        // And it stays on the centre wherever the area is.
        Bounds moved = Drawn(open: true, rightToLeft: false,
            new Rect(100.0f, 50.0f, 20.0f, 20.0f));
        Assert.Equal(110.0f, moved.CentreX, 1);
    }

    [Fact]
    public void ClosedItPointsAcrossAndOpenItPointsDown()
    {
        Rect area = new Rect(0.0f, 0.0f, 20.0f, 20.0f);
        Bounds open = Drawn(open: true, rightToLeft: false, area);
        Bounds closed = Drawn(open: false, rightToLeft: false, area);

        // Open it is wider than it is tall, closed it is taller than it is wide. That is the
        // whole of what open and closed mean here.
        Assert.True(open.Width > open.Height);
        Assert.True(closed.Height > closed.Width);

        // And the two are each other turned a quarter: the open one's width is the closed one's
        // height.
        Assert.Equal(open.Width, closed.Height, 3);
        Assert.Equal(open.Height, closed.Width, 3);
    }

    [Fact]
    public void ClosedItTurnsRoundInRightToLeft()
    {
        Rect area = new Rect(0.0f, 0.0f, 20.0f, 20.0f);
        Bounds ltr = Drawn(open: false, rightToLeft: false, area);
        Bounds rtl = Drawn(open: false, rightToLeft: true, area);

        // Mirrored about the area's centre: what reached right now reaches left by as much.
        Assert.Equal(20.0f - ltr.Right, rtl.Left, 3);
        Assert.Equal(20.0f - ltr.Left, rtl.Right, 3);
        Assert.Equal(ltr.Top, rtl.Top, 3);

        // Open, the direction makes no difference, a chevron pointing down being symmetric.
        Bounds openLtr = Drawn(open: true, rightToLeft: false, area);
        Bounds openRtl = Drawn(open: true, rightToLeft: true, area);
        Assert.Equal(openLtr.Left, openRtl.Left, 3);
        Assert.Equal(openLtr.Right, openRtl.Right, 3);
    }

    [Fact]
    public void ItGrowsWithTheAreaUpToTheCap()
    {
        // Half its size is 0.4 of the smaller side, capped at 4, so the cap binds from an area
        // 10 ACROSS onward: 10 times 0.4 is already 4. The first write of this case used 10 as
        // its small one and found it the same size as 20, which is why.
        Bounds small = Drawn(open: true, rightToLeft: false, new Rect(0.0f, 0.0f, 5.0f, 5.0f));
        Bounds atTheCap = Drawn(open: true, rightToLeft: false, new Rect(0.0f, 0.0f, 10.0f, 10.0f));
        Bounds large = Drawn(open: true, rightToLeft: false,
            new Rect(0.0f, 0.0f, 100.0f, 100.0f));

        Assert.True(small.Width < atTheCap.Width);

        // Past the cap the chevron is the same size, however much room it is given.
        Assert.Equal(atTheCap.Width, large.Width, 3);
        Assert.Equal(atTheCap.Height, large.Height, 3);

        // The difference between them is the geometry's and not the skirt's: 8 across at the cap
        // against 4 at half that area, so the gap is about 4.
        Assert.Equal(4.0f, atTheCap.Width - small.Width, 1);
    }
}
