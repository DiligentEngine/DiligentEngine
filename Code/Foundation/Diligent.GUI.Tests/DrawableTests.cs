using Diligent.Core;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// Image content drawn into a rect: the tint state it keeps, and what a drawable that cannot tint
/// does when asked to.
///
/// NOT PORTED FROM A BEEF SUITE. The Beef reaches Drawable through ImageDrawableTests and
/// DrawingTests, which need a scene or a real image, so both sit inside the module's cycle. What
/// is here is the base class's own behaviour, which every drawable inherits.
public class DrawableTests
{
    /// A drawable that records what it was asked to do and nothing else.
    private sealed class Recording : Drawable
    {
        public int Draws { get; private set; }

        public Rect Last { get; private set; }

        public override void Draw(DrawContext ctx, Rect dest)
        {
            Draws++;
            Last = dest;
        }
    }

    /// And one that tints, as an image drawable does.
    private sealed class Tinting : Drawable
    {
        public Color Tint { get; private set; }

        public bool Tinted { get; private set; }

        public override void Draw(DrawContext ctx, Rect dest)
        {
        }

        public override void DrawTinted(DrawContext ctx, Rect dest, Color tint)
        {
            Tinted = true;
            Tint = tint;
        }
    }

    [Fact]
    public void ADrawableStartsWhiteAndKeepsItsTint()
    {
        Recording drawable = new Recording();

        // White, which is what the Beef's field initialiser gave: a drawable tints nothing until
        // something sets a colour.
        Assert.Equal(Color.White, drawable.Color);
        Assert.Equal(1.0f, drawable.Alpha);

        drawable.Color = new Color(1.0f, 0.0f, 0.0f, 1.0f);
        Assert.Equal(new Color(1.0f, 0.0f, 0.0f, 1.0f), drawable.Color);

        // Alpha reads and writes the colour's fourth channel rather than a field of its own.
        drawable.Alpha = 0.25f;
        Assert.Equal(0.25f, drawable.Alpha);
        Assert.Equal(0.25f, drawable.Color.A);
        Assert.Equal(1.0f, drawable.Color.R);
    }

    [Fact]
    public void ADrawableHasNoNaturalSizeUnlessItSaysSo()
    {
        Assert.Null(new Recording().IntrinsicSize);
    }

    [Fact]
    public void OneThatCannotTintDrawsAsItIs()
    {
        VGContext vg = new VGContext();
        DrawContext ctx = new DrawContext(vg);
        Rect dest = new Rect(1.0f, 2.0f, 3.0f, 4.0f);

        // The base DrawTinted throws the tint away and draws, which is what a drawable with no
        // tinting of its own should do rather than refuse.
        Recording plain = new Recording();
        plain.DrawTinted(ctx, dest, new Color(1.0f, 0.0f, 0.0f, 1.0f));
        Assert.Equal(1, plain.Draws);
        Assert.Equal(dest, plain.Last);

        // And one that can tint takes the colour instead of drawing plainly.
        Tinting tinting = new Tinting();
        tinting.DrawTinted(ctx, dest, new Color(0.0f, 1.0f, 0.0f, 0.5f));
        Assert.True(tinting.Tinted);
        Assert.Equal(new Color(0.0f, 1.0f, 0.0f, 0.5f), tinting.Tint);
    }
}
