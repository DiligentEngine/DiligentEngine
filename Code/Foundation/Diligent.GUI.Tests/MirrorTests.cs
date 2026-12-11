using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;
using Xunit;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Tests;

// The parts a widget places or draws itself mirror in right to left: a part at the inline start
// moves to the other edge with its shape mirrored, and text aligned to its start goes with it.
// Each widget is drawn running left to right and right to left, and what it draws in each colour
// must cover, in right to left, the mirror of what it covers in left to right.

/// The mirroring helpers a widget places its parts with in right to left, and the widgets that
/// mirror their own parts.
///
/// ALL NINE CASES OF THE BEEF SUITE.
public class MirrorTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// What one colour covers.
    private struct Ink
    {
        public Ink(uint colour, Rect bounds)
        {
            Colour = colour;
            Bounds = bounds;
        }

        public uint Colour { get; set; }

        public Rect Bounds { get; set; }
    }

    private static uint Key(Color c)
    {
        static uint Q(float v) => (uint)((CoreMath.Clamp(v, 0.0f, 1.0f) * 255.0f) + 0.5f);
        return (Q(c.R) << 24) | (Q(c.G) << 16) | (Q(c.B) << 8) | Q(c.A);
    }

    private static void Cover(List<Ink> inks, Color colour, Float2 p)
    {
        if (colour.A <= 0.0f)
        {
            return;
        }

        uint key = Key(colour);
        for (int i = 0; i < inks.Count; i++)
        {
            if (inks[i].Colour == key)
            {
                Ink ink = inks[i];
                ink.Bounds = Rect.Merge(ink.Bounds, new Rect(p.X, p.Y, 0.0f, 0.0f));
                inks[i] = ink;
                return;
            }
        }

        inks.Add(new Ink(key, new Rect(p.X, p.Y, 0.0f, 0.0f)));
    }

    /// A widget `make` makes, drawn in a root running as `rightToLeft` says: what each colour
    /// covers, into `outInks`.
    private static void Drawn(Func<UIWidget> make, Float2 size, bool rightToLeft, List<Ink> outInks)
    {
        UIWidget widget = make();
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        root.SetLayoutDirection(
            rightToLeft ? Node.LayoutDirection.RightToLeft : Node.LayoutDirection.LeftToRight);

        widget.Size = size;
        root.AddChild(widget);

        // Styled by the default theme either way, so its colours are its theme's in both.
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, Theme.DefaultThemeCSS);
        styles.ApplyTree(root);
        _ = root.UpdateLayout();
        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas);
        widget.Draw(dc);

        // In the widget's own space: the root's layout places it at the other side too.
        Float2 at = widget.ConvertToRootSpace(new Float2(0.0f, 0.0f));
        foreach (VGVertex v in canvas.GetBatch().Vertices)
        {
            Cover(outInks, v.Color, new Float2(v.Position.X - at.X, v.Position.Y - at.Y));
        }

        foreach (VGBoxVertex v in canvas.GetBatch().BoxVertices)
        {
            Cover(outInks, v.Fill, new Float2(v.Position.X - at.X, v.Position.Y - at.Y));
        }

        root.RemoveChild(widget);
    }

    /// Every colour's ink in right to left is the mirror of its ink in left to right across the
    /// widget; and there is something mirrored to see (at least one ink not centred).
    private static void CheckMirrored(Func<UIWidget> make, Float2 size)
    {
        static bool Approx(float a, float b, float epsilon) =>
            CoreMath.Abs(a - b)
                < epsilon * (1.0f + CoreMath.Max(CoreMath.Abs(a), CoreMath.Abs(b)));

        List<Ink> ltr = [];
        Drawn(make, size, false, ltr);
        List<Ink> rtl = [];
        Drawn(make, size, true, rtl);
        Assert.Equal(ltr.Count, rtl.Count);
        Rect area = new Rect(0.0f, 0.0f, size.X, size.Y);
        bool asymmetric = false;
        foreach (Ink a in ltr)
        {
            Ink? b = null;
            foreach (Ink c in rtl)
            {
                if (c.Colour == a.Colour)
                {
                    b = c;
                }
            }

            Assert.True(b.HasValue, $"colour {a.Colour:X} not drawn in right to left");
            Rect mirrored = Rect.MirroredIn(a.Bounds, area, true);
            Assert.True(
                Approx(b.Value.Bounds.X, mirrored.X, 0.02f),
                $"colour {a.Colour:X}: x {b.Value.Bounds.X}, expected {mirrored.X}");

            Assert.True(
                Approx(b.Value.Bounds.Width, mirrored.Width, 0.02f),
                $"colour {a.Colour:X}: width {b.Value.Bounds.Width}, expected {mirrored.Width}");

            Assert.True(Near(b.Value.Bounds.Y, a.Bounds.Y));
            Assert.True(Near(b.Value.Bounds.Height, a.Bounds.Height));
            if (CoreMath.Abs(a.Bounds.X - mirrored.X) > 1.0f)
            {
                asymmetric = true;
            }
        }

        Assert.True(asymmetric);
    }

    [Fact]
    public void TheHelpersPlaceAPartAsFarFromTheRightAsItWasFromTheLeft()
    {
        Rect area = new Rect(10.0f, 0.0f, 100.0f, 20.0f);
        Assert.True(Near(Rect.MirroredX(15.0f, area, true), 105.0f));
        Assert.True(Near(Rect.MirroredX(15.0f, area, false), 15.0f));
        Rect part = Rect.MirroredIn(new Rect(12.0f, 2.0f, 20.0f, 10.0f), area, true);
        Assert.True(Near(part.X, 88.0f));
        Assert.True(Near(part.Y, 2.0f));
        Assert.True(Near(part.Width, 20.0f));
    }

    [Fact]
    public void AProgressBarFillsAndAHorizontalScrollbarsThumbRunsFromTheInlineStart()
    {
        CheckMirrored(
            () => new ProgressBar
            {
                Value = 0.3,
            },
            new Float2(200.0f, 10.0f));

        CheckMirrored(
            () => new ScrollBar
            {
                Orientation = Orientation.Horizontal,
                Max = 100.0,
                Page = 20.0,
                Value = 10.0,
            },
            new Float2(200.0f, 12.0f));
    }

    [Fact]
    public void ASwitchIsOnAtItsInlineEndAClosedChevronPointsTowardIt()
    {
        CheckMirrored(
            () => new ToggleSwitch
            {
                Checked = true,
            },
            new Float2(120.0f, 24.0f));

        CheckMirrored(() => new Expander(), new Float2(200.0f, 24.0f));
    }

    [Fact]
    public void AHorizontalScrollbarPressedNearItsRightEndInRightToLeftGoesTowardItsStart()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 100.0f);
        root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        ScrollBar bar = new ScrollBar
        {
            Orientation = Orientation.Horizontal,
            Max = 100.0,
            Page = 10.0,
            Value = 50.0,
            Size = new Float2(200.0f, 12.0f),
        };

        root.AddChild(bar);
        _ = root.UpdateLayout();
        Float2 at = bar.ConvertToRootSpace(new Float2(195.0f, 6.0f));
        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectMouseDown(at, MouseButton.Left);
        _ = d.InjectMouseUp(at, MouseButton.Left);

        // The right end is its start.
        Assert.True(bar.Value < 50.0);
    }

    [Fact]
    public void AMenuItemsCheckLabelAndShortcutAndASubmenusArrow()
    {
        CheckMirrored(
            () => new MenuItem
            {
                Checkable = true,
                Checked = true,
                Shortcut = "Ctrl+S",
            },
            new Float2(200.0f, 24.0f));

        CheckMirrored(() => new MenuSubItem(), new Float2(200.0f, 24.0f));
    }

    [Fact]
    public void AComboBoxsArrowAtItsInlineEnd()
    {
        CheckMirrored(() => new ComboBox(), new Float2(160.0f, 24.0f));
    }

    [Fact]
    public void AWindowsGripIsAtItsBottomLeftInRightToLeftAndPullingItMovesTheLeftEdge()
    {
        SceneRoot root = SceneFixtures.NewScene(800.0f, 600.0f);
        root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        Window window = new Window
        {
            Position = new Float2(300.0f, 100.0f),
            Size = new Float2(300.0f, 200.0f),
        };

        root.AddChild(window);
        _ = root.UpdateLayout();
        Float2 at = window.ConvertToRootSpace(new Float2(0.0f, 0.0f));

        // In its bottom-left corner.
        Float2 grip = window.ConvertToRootSpace(new Float2(4.0f, 196.0f));
        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectMouseDown(grip, MouseButton.Left);
        _ = d.InjectMouseMove(new Float2(grip.X - 40.0f, grip.Y + 20.0f));
        _ = d.InjectMouseUp(new Float2(grip.X - 40.0f, grip.Y + 20.0f), MouseButton.Left);
        _ = root.UpdateLayout();
        Assert.True(Near(window.Size.X, 340.0f));
        Assert.True(Near(window.Size.Y, 220.0f));

        // The right edge stays where it was.
        Assert.True(Near(
            window.ConvertToRootSpace(new Float2(window.Size.X, 0.0f)).X, at.X + 300.0f));
    }

    [Fact]
    public void ANumberFieldsArrowsAndItsTextRoomAreAtItsInlineEnd()
    {
        CheckMirrored(
            () => new NumberField
            {
                Value = 42.0,
            },
            new Float2(120.0f, 24.0f));
    }

    [Fact]
    public void ATreeRowIsIndentedFromTheInlineStartItsArrowBeforeItsText()
    {
        CheckMirrored(
            () =>
            {
                TreeRowContent row = new TreeRowContent();
                row.Label.Text = "Node";
                row.Configure(32.0f, 16.0f, true, false);
                return row;
            },
            new Float2(200.0f, 20.0f));
    }
}
