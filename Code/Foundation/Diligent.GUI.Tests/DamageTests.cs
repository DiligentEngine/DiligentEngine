using Diligent.Core;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// A root 400 by 300 with a red box at (20, 30), 50 by 40, and a blue one at (200, 200), 60 by 20.
internal sealed class DamageScreen
{
    public DamageScreen()
    {
        Root = SceneFixtures.NewScene(400.0f, 300.0f);
        Box = new UIWidget
        {
            Position = new Float2(20.0f, 30.0f),
            Size = new Float2(50.0f, 40.0f),
        };

        Box.SetBox(NodeBox.FilledBox(new Color(1.0f, 0.0f, 0.0f, 1.0f), new NodeBox()));
        Other = new UIWidget
        {
            Position = new Float2(200.0f, 200.0f),
            Size = new Float2(60.0f, 20.0f),
        };

        Other.SetBox(NodeBox.FilledBox(new Color(0.0f, 0.0f, 1.0f, 1.0f), new NodeBox()));
        Root.AddChild(Box);
        Root.AddChild(Other);
    }

    public SceneRoot Root { get; }

    public UIWidget Box { get; }

    public UIWidget Other { get; }

    /// A frame: laid out and drawn; the bounds of what it damaged.
    public Rect Frame()
    {
        _ = Root.UpdateLayout();
        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas);
        Root.DrawFrame(dc);
        return Root.LastDamageBounds;
    }
}

/// Damage: a frame notes the area it changed, in device pixels, for a host that presents part of a
/// frame: all of it at first, nothing when nothing changed, a box's area when it changes, both
/// places when a box moves, and where a box showed when it is removed or hidden.
///
/// ALL THREE CASES OF THE BEEF SUITE.
public class DamageTests
{
    private static bool Covers(Rect outer, Rect inner) =>
        (outer.X <= inner.X) && (outer.Y <= inner.Y)
        && (outer.Right >= inner.Right) && (outer.Bottom >= inner.Bottom);

    [Fact]
    public void AllAtFirstNothingWhenNothingChangedABoxsAreaWhenItChanges()
    {
        DamageScreen w = new DamageScreen();
        Rect first = w.Frame();
        Assert.True(Covers(first, new Rect(0.0f, 0.0f, 400.0f, 300.0f)));
        _ = w.Frame();
        Assert.Empty(w.Root.LastDamage);

        // A colour: its own box alone.
        w.Box.SetBox(NodeBox.FilledBox(new Color(0.0f, 1.0f, 0.0f, 1.0f), new NodeBox()));
        Rect changed = w.Frame();
        Assert.True(Covers(changed, new Rect(20.0f, 30.0f, 50.0f, 40.0f)));
        Assert.True(changed.Width <= 51.0f);
        Assert.True(changed.Height <= 41.0f);
    }

    [Fact]
    public void ABoxMovedDamagesWhereItWasAndWhereItIsOneRemovedOrHiddenWhereItWas()
    {
        DamageScreen w = new DamageScreen();
        _ = w.Frame();
        w.Box.Position = new Float2(120.0f, 30.0f);
        Rect moved = w.Frame();
        Assert.True(Covers(moved, new Rect(20.0f, 30.0f, 50.0f, 40.0f)));
        Assert.True(Covers(moved, new Rect(120.0f, 30.0f, 50.0f, 40.0f)));

        // The other box is not.
        Assert.False(Covers(moved, new Rect(200.0f, 200.0f, 60.0f, 20.0f)));

        w.Other.Visible = false;
        Rect hidden = w.Frame();
        Assert.True(Covers(hidden, new Rect(200.0f, 200.0f, 60.0f, 20.0f)));
        Assert.True(hidden.X >= 199.0f);

        w.Root.RemoveChild(w.Box);
        Rect removed = w.Frame();
        Assert.True(Covers(removed, new Rect(120.0f, 30.0f, 50.0f, 40.0f)));
    }

    [Fact]
    public void InDevicePixelsAtTheDisplaysScale()
    {
        DamageScreen w = new DamageScreen();
        w.Root.DisplayScale = 2.0f;
        _ = w.Frame();
        w.Box.SetBox(NodeBox.FilledBox(new Color(0.0f, 1.0f, 0.0f, 1.0f), new NodeBox()));
        Rect changed = w.Frame();
        Assert.True(Covers(changed, new Rect(40.0f, 60.0f, 100.0f, 80.0f)));
    }
}
