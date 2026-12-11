using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Imaging;
using Xunit;

namespace Diligent.GUI.Testing.Tests;

/// What the tester's tests share.
internal static class TesterFixtures
{
    /// A root of a GUI of its own, `width` by `height`.
    public static SceneRoot NewRoot(float width, float height) =>
        new SceneRoot(new GUIContext())
        {
            Size = new Float2(width, height),
        };

    /// A new `T` with the id `id` at (`x`, `y`), `w` by `h`, under `parent`.
    public static T Add<T>(Node parent, string id, float x, float y, float w, float h)
        where T : UIWidget, new()
    {
        T node = new T
        {
            Id = id,
            Position = new Float2(x, y),
            Size = new Float2(w, h),
        };

        parent.AddChild(node);
        return node;
    }

    public static TimeSpan Seconds(double s) =>
        new TimeSpan((long)(s * TimeSpan.TicksPerSecond));

    /// doctest's Approx: within a relative epsilon (scaled by 1 plus the larger magnitude).
    public static bool Near(double a, double b, double epsilon = 1.2e-5) =>
        System.Math.Abs(a - b)
            < epsilon * (1.0 + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    /// A 100 by 100 RGBA8 picture of `shade` (opaque), the red of its first `changed` pixels `to`.
    public static Diligent.Imaging.Image Picture(byte shade, int changed, byte to)
    {
        byte[] rgba = new byte[100 * 100 * 4];
        for (int i = 0; i < rgba.Length; i++)
        {
            rgba[i] = ((i % 4) == 3) ? (byte)255 : shade;
        }

        for (int p = 0; p < changed; p++)
        {
            rgba[p * 4] = to;
        }

        return new Diligent.Imaging.Image(100, 100, PixelFormat.RGBA8, rgba);
    }
}

/// The tester: finders by selector and text, within a scope, hidden ones only when asked; a finder
/// expecting one that finds none or several fails with what it found and the tree; the user's
/// actions reach what they aim at, or fail when something covers it; the clock steps a frame after
/// each.
public class TesterTests
{
    [Fact]
    public void FindersBySelectorAndByTextWithinAScopeHiddenOnesOnlyWhenAsked()
    {
        using Bed bed = new Bed();
        Tester t = new Tester(bed.Root);
        Assert.Same(bed.Show, t.One(Finder.Selector("#show")));

        // The button, not its label part too.
        Assert.Same(bed.Show, t.One(Finder.Text("Show")));
        Assert.Same(bed.Show, t.One(Finder.TextContaining("Sho")));
        Assert.Same(
            bed.DialogOk, t.One(Finder.Text("OK").Within(Finder.Selector("#dialog"))));
        Assert.False(t.Exists(Finder.Text("Secret")));
        Assert.Same(bed.Secret, t.One(Finder.Text("Secret").IncludingHidden()));
        Assert.Empty(t.Failures);
        Assert.Equal(
            "text=OK within selector #dialog",
            Finder.Parse("text=OK").Within(Finder.Parse("#dialog")).Describe());
    }

    [Fact]
    public void ExpectingOneAndFindingSeveralOrNoneFailsNamingWhatItFoundWithTheTree()
    {
        using Bed bed = new Bed();
        Tester t = new Tester(bed.Root);
        List<string> seen = [];
        t.SetFailureHandler(seen.Add);
        Assert.Null(t.One(Finder.Text("OK")));
        string message = Assert.Single(seen);
        Assert.StartsWith("text=OK found 2 nodes, expected one", message, StringComparison.Ordinal);
        Assert.Contains("found: Button #ok", message, StringComparison.Ordinal);

        // The tree, with texts.
        Assert.Contains("Button #dialog-ok \"OK\"", message, StringComparison.Ordinal);
        Assert.Null(t.One(Finder.Selector("#nothing")));
        Assert.Equal(2, t.Failures.Count);
    }

    [Fact]
    public void ClicksReachWhatTheyAimAtAndFailWhenSomethingLiesOverIt()
    {
        using Bed bed = new Bed();
        Tester t = new Tester(bed.Root);
        Assert.True(t.Click(Finder.Text("Show")));
        Assert.Equal(1, bed.Clicks);
        uint most = 0;
        _ = bed.Show.AddEventListener(
            EventType.MouseClick,
            e => most = System.Math.Max(most, ((MouseEvent)e).ClickCount));

        // The click before is no part of it.
        t.Advance(TesterFixtures.Seconds(1.0));
        Assert.True(t.DoubleClick(Finder.Selector("#show")));
        Assert.Equal(2u, most);

        // A panel laid over the button: the click would land on it.
        Panel cover = TesterFixtures.Add<Panel>(bed.Root, "cover", 0.0f, 0.0f, 120.0f, 60.0f);
        t.Frame();
        int before = bed.Clicks;
        Assert.False(t.Click(Finder.Selector("#show")));
        Assert.Equal(before, bed.Clicks);
        Assert.NotEmpty(t.Failures);
        Assert.Contains(
            "covered at its middle by Panel #cover",
            t.Failures[^1],
            StringComparison.Ordinal);
    }

    [Fact]
    public void AimingAtANodeGivesItsMiddleAndWhatLiesThereWhenItIsNotTheNode()
    {
        using Bed bed = new Bed();
        Tester t = new Tester(bed.Root);
        Assert.True(Aiming.AimAt(bed.Root, bed.Show, out Float2 at, out Node? over));
        Assert.True(TesterFixtures.Near(at.X, 50.0));
        Assert.True(TesterFixtures.Near(at.Y, 25.0));

        // A part of it counts: its label, which the pointer passes through to the button.
        Assert.NotNull(bed.Show.TextPart);
        Assert.True(Aiming.AimAt(bed.Root, bed.Show.TextPart, out at, out over));
        Assert.Same(bed.Show, over);
        Panel cover = TesterFixtures.Add<Panel>(bed.Root, "cover", 0.0f, 0.0f, 120.0f, 60.0f);
        t.Frame();
        Assert.False(Aiming.AimAt(bed.Root, bed.Show, out at, out over));
        Assert.Same(cover, over);
    }

    [Fact]
    public void AimingSeesAnOpenPopupAsInputDoesWhatItHoldsIsReachedWhatItCoversIsNot()
    {
        using Bed bed = new Bed();
        Tester t = new Tester(bed.Root);

        // A popup over the field, holding a button of its own.
        Panel popup = new Panel
        {
            Position = new Float2(0.0f, 40.0f),
            Size = new Float2(200.0f, 60.0f),
        };

        Button inside = TesterFixtures.Add<Button>(popup, "inside", 0.0f, 0.0f, 200.0f, 60.0f);
        bed.Root.EventDispatcher.OpenPopup(bed.Show, popup, new PopupOptions());
        t.Frame();

        // In a popup over the root's nodes.
        Assert.True(Aiming.AimAt(bed.Root, inside, out Float2 at, out Node? over));

        // Under it.
        Assert.False(Aiming.AimAt(bed.Root, bed.Field, out at, out over));
        Assert.Same(inside, over);
        bed.Root.EventDispatcher.CloseAllPopups(PopupCloseReason.Code);
    }

    [Fact]
    public void TypingGoesToTheFocusKeysMoveItAndAHeldArrowRepeats()
    {
        using Bed bed = new Bed();
        Tester t = new Tester(bed.Root);
        Assert.True(t.Click(Finder.Selector("#field")));
        t.Type("hello");
        Assert.Equal("hello", bed.Field.Text);
        Assert.True(t.Press("tab"));
        Assert.NotSame(bed.Field, bed.Root.EventDispatcher.FocusNode);
        Assert.False(t.Press("no-such-key"));

        // A column of buttons: Down held for a second walks focus down several of them.
        using GUIContext context = new GUIContext();
        SceneRoot column = new SceneRoot(context)
        {
            Size = new Float2(200.0f, 600.0f),
        };

        List<Button> buttons = [];
        for (int i = 0; i < 12; i++)
        {
            buttons.Add(TesterFixtures.Add<Button>(
                column, "b" + (char)('a' + i), 10.0f, 10.0f + (40.0f * i), 80.0f, 30.0f));
        }

        Tester c = new Tester(column);
        column.EventDispatcher.FocusNode = buttons[0];
        c.HoldDirection(NavDirection.Down, TesterFixtures.Seconds(1.0));
        int at = 0;
        for (int i = 0; i < buttons.Count; i++)
        {
            if (ReferenceEquals(column.EventDispatcher.FocusNode, buttons[i]))
            {
                at = i;
            }
        }

        Assert.True(at >= 3);
    }

    [Fact]
    public void ADragPressesOnOneNodeMovesInStepsAndReleasesOverAnother()
    {
        using Bed bed = new Bed();
        Tester t = new Tester(bed.Root);
        int moves = 0;
        Float2 released = new Float2(0.0f, 0.0f);
        _ = bed.Show.AddEventListener(EventType.MouseMove, e => moves++);
        _ = bed.Show.AddEventListener(
            EventType.MouseUp, e => released = ((MouseEvent)e).Position);
        Assert.True(t.DragTo(Finder.Selector("#show"), Finder.Selector("#ok")));

        // The press captures the pointer: every step reaches it.
        Assert.True(moves >= 8);

        // Over the OK button's middle.
        Assert.True(TesterFixtures.Near(released.Y, 105.0));
    }

    [Fact]
    public void APictureMatchesItsReferenceWithinAToleranceOnAllButAShareOfItsPixels()
    {
        Diligent.Imaging.Image reference = TesterFixtures.Picture(100, 0, 0);

        // Every channel within 8.
        Assert.True(
            Pictures.CompareImages(TesterFixtures.Picture(108, 0, 0), reference).Matches);

        // Past it everywhere.
        Assert.False(
            Pictures.CompareImages(TesterFixtures.Picture(109, 0, 0), reference).Matches);

        // 10 of 10,000: within 0.1%.
        Assert.True(
            Pictures.CompareImages(TesterFixtures.Picture(100, 10, 200), reference).Matches);

        Diligent.Imaging.Image diff = new Diligent.Imaging.Image();

        // 11: past it.
        ImageComparison far = Pictures.CompareImages(
            TesterFixtures.Picture(100, 11, 200), reference, 8, 0.001, diff);
        Assert.False(far.Matches);
        Assert.Equal(11ul, far.Differing);
        Assert.Equal(100u, far.LargestDelta);

        // A differing pixel shows red, an equal one grey.
        Assert.Equal(255, diff.GetPixel(0, 0).R);
        Assert.Equal(diff.GetPixel(50, 50).R, diff.GetPixel(50, 50).G);
        Assert.False(Pictures.CompareImages(
            new Diligent.Imaging.Image(10, 10, PixelFormat.RGBA8), reference).SameSize);
    }

    [Fact]
    public void RightClicksHoverAndLeavePadPressesAndFileDropsReachWhatTheyAimAt()
    {
        using Bed bed = new Bed();
        Tester tester = new Tester(bed.Root);
        int menus = 0;
        _ = bed.Show.AddEventListener(EventType.ContextMenu, e => menus++);
        Assert.True(tester.RightClick(Finder.Text("Show")));
        Assert.Equal(1, menus);

        // A right click is not a click.
        Assert.Equal(0, bed.Clicks);

        Assert.True(tester.Hover(Finder.Selector("#ok")));
        Assert.True(bed.Ok.Hovered);
        tester.Leave();
        Assert.False(bed.Ok.Hovered);

        bed.Show.RequestFocus();

        // The pad's A activates the focus.
        tester.PadPress(PadButton.South);
        Assert.Equal(1, bed.Clicks);

        bed.Dialog.DropTypes = "files";
        List<string> dropped = [];
        _ = bed.Dialog.AddEventListener(EventType.Drop, e =>
        {
            dropped.Clear();
            Events.DroppedPaths(((DragEvent)e).Payload, dropped);
        });

        Assert.True(tester.DropFiles(Finder.Selector("#dialog"), ["/tmp/level.map"]));
        Assert.Equal("/tmp/level.map", Assert.Single(dropped));
    }

    [Fact]
    public void TwoFingersPinchTurnAndPanWhatTakesGestures()
    {
        using Bed bed = new Bed();
        Panel pad = TesterFixtures.Add<Panel>(bed.Root, "pad", 200.0f, 10.0f, 200.0f, 200.0f);

        // Its fingers its own.
        pad.TouchActions = 0;
        float scale = 0.0f;
        float rotation = 0.0f;
        Float2 moved = new Float2(0.0f, 0.0f);
        _ = pad.AddEventListener(EventType.GestureEnd, e =>
        {
            GestureEvent g = (GestureEvent)e;
            scale = g.Scale;
            rotation = g.Rotation;
            moved = g.Translation;
        });

        Tester tester = new Tester(bed.Root);
        Assert.True(tester.Pinch(Finder.Selector("#pad"), 60.0f, 120.0f));
        Assert.True(TesterFixtures.Near(scale, 2.0));
        Assert.True(tester.Rotate(Finder.Selector("#pad"), 0.5f));
        Assert.True(TesterFixtures.Near(rotation, 0.5, 0.01));
        Assert.True(tester.TwoFingerPan(Finder.Selector("#pad"), new Float2(30.0f, -10.0f)));
        Assert.True(TesterFixtures.Near(moved.X, 30.0));
        Assert.True(TesterFixtures.Near(moved.Y, -10.0));
    }

    [Fact]
    public void TheWheelAndAFingerScrollWhatTheyAreOverAndATapClicks()
    {
        using Bed bed = new Bed();
        Panel list = TesterFixtures.Add<Panel>(bed.Root, "list", 10.0f, 130.0f, 150.0f, 60.0f);
        list.EditLayoutStyle(style => style.OverflowY = Overflow.Scroll);
        _ = TesterFixtures.Add<Panel>(list, "tall", 0.0f, 0.0f, 150.0f, 600.0f);
        Tester tester = new Tester(bed.Root);

        // Toward the user: down.
        Assert.True(tester.Scroll(Finder.Selector("#list"), new Float2(0.0f, -3.0f)));
        float wheeled = list.ScrollOffset.Y;
        Assert.True(wheeled > 0.0f);

        // A finger up pans down.
        Assert.True(tester.Swipe(Finder.Selector("#list"), new Float2(0.0f, -40.0f)));
        Assert.True(list.ScrollOffset.Y > wheeled);

        Assert.True(tester.Tap(Finder.Text("Show")));
        Assert.Equal(1, bed.Clicks);
    }

    [Fact]
    public void AFailureIsHandedToTheCaptureWithANameSoAHostWithADeviceSavesTheScreen()
    {
        using Bed bed = new Bed();
        Tester tester = new Tester(bed.Root);
        List<string> captured = [];
        tester.SetFailureCapture(captured.Add);
        Assert.Null(tester.One(Finder.Text("Nowhere")));
        Assert.False(tester.Click(Finder.Text("Also nowhere")));
        Assert.Equal(2, captured.Count);
        Assert.Equal("failure-1", captured[0]);
        Assert.Equal("failure-2", captured[1]);
        Assert.Equal(2, tester.Failures.Count);
    }

    [Fact]
    public void ParseReadsTextTildeEqualsAsContainingAHiddenStepIsNamedAndTextOfReadsTheReflectedText()
    {
        using Bed bed = new Bed();
        Tester t = new Tester(bed.Root);
        Assert.Same(bed.Show, t.One(Finder.Parse("text~=Sho")));
        Assert.Same(bed.Field, t.One(Finder.Parse("#field")));
        Assert.Same(bed.Secret, t.One(Finder.Parse("text~=Secr").IncludingHidden()));
        Assert.Equal(
            "text~=Secr (hidden too)",
            Finder.Parse("text~=Secr").IncludingHidden().Describe());

        // A field's text is its reflected Text too; a panel shows none.
        bed.Field.Text = "typed";
        Assert.Same(bed.Field, t.One(Finder.Text("typed")));
        Assert.Equal("Show", Aiming.TextOf(bed.Show));
        Assert.Empty(Aiming.TextOf(bed.Dialog));

        // The dump marks what is hidden.
        Assert.Contains(
            "Label #secret \"Secret\" (hidden)", t.Dump(), StringComparison.Ordinal);
        Assert.Empty(t.Failures);
    }

    [Fact]
    public void AnEqualPictureMatchesWithAnAllGreyDiffAndOneNotRgba8IsNotTheSameSize()
    {
        Diligent.Imaging.Image reference = TesterFixtures.Picture(100, 0, 0);
        Diligent.Imaging.Image same = TesterFixtures.Picture(100, 0, 0);
        Diligent.Imaging.Image diff = new Diligent.Imaging.Image();
        ImageComparison equal = Pictures.CompareImages(same, reference, 8, 0.001, diff);
        Assert.True(equal.SameSize);
        Assert.True(equal.Matches);
        Assert.Equal(0ul, equal.Differing);
        Assert.Equal(0u, equal.LargestDelta);
        Assert.Equal(10000ul, equal.Pixels);
        Assert.Equal(100u, diff.Width);
        Assert.Equal(100u, diff.Height);

        // (100 + 100 + 100) / 9 + 40.
        Color32 grey = diff.GetPixel(0, 0);
        Assert.Equal(73, grey.R);
        Assert.Equal(73, grey.G);
        Assert.Equal(73, grey.B);
        Assert.Equal(255, grey.A);
        Diligent.Imaging.Image rgb = new Diligent.Imaging.Image(100, 100, PixelFormat.RGB8);
        Assert.False(Pictures.CompareImages(rgb, reference).SameSize);
        Assert.False(Pictures.CompareImages(rgb, reference).Matches);
    }

    [Fact]
    public void AdvanceRunsTheNearestWholeNumberOfFrames()
    {
        using GUIContext context = new GUIContext();
        FrameCountingRoot root = new FrameCountingRoot(context);
        Tester t = new Tester(root, null, new TimeSpan(TimeSpan.TicksPerSecond / 10));

        // The tester's first, so the tree is styled and laid out.
        Assert.Equal(1, root.Frames);

        // 2.6 frames: three.
        t.Advance(new TimeSpan(TimeSpan.TicksPerSecond * 26 / 100));
        Assert.Equal(4, root.Frames);

        // 1.2 frames: one.
        t.Advance(new TimeSpan(TimeSpan.TicksPerSecond * 12 / 100));
        Assert.Equal(5, root.Frames);

        // 0.2 of a frame: none.
        t.Advance(new TimeSpan(TimeSpan.TicksPerSecond / 50));
        Assert.Equal(5, root.Frames);
    }

    private sealed class FrameCountingRoot : SceneRoot
    {
        public FrameCountingRoot(GUIContext context)
            : base(context)
        {
        }

        public int Frames { get; private set; }

        public override void OnUpdate(TimeSpan elapsed) => Frames++;
    }

    /// A form: a "Show" button, a field, a dialog with its own "OK" beside the form's "OK", and a
    /// hidden "Secret" label.
    private sealed class Bed : IDisposable
    {
        public Bed()
        {
            Root = TesterFixtures.NewRoot(400.0f, 300.0f);
            Show = TesterFixtures.Add<Button>(Root, "show", 10.0f, 10.0f, 80.0f, 30.0f);
            Show.Text = "Show";
            Show.SetOnClick(() => Clicks++);
            Field = TesterFixtures.Add<TextField>(Root, "field", 10.0f, 50.0f, 150.0f, 30.0f);
            Ok = TesterFixtures.Add<Button>(Root, "ok", 10.0f, 90.0f, 80.0f, 30.0f);
            Ok.Text = "OK";
            Dialog = TesterFixtures.Add<Panel>(Root, "dialog", 200.0f, 10.0f, 180.0f, 150.0f);
            DialogOk = TesterFixtures.Add<Button>(
                Dialog, "dialog-ok", 10.0f, 10.0f, 80.0f, 30.0f);
            DialogOk.Text = "OK";
            Secret = TesterFixtures.Add<Label>(Root, "secret", 10.0f, 200.0f, 80.0f, 20.0f);
            Secret.Text = "Secret";
            Secret.Visible = false;
        }

        public SceneRoot Root { get; }

        public Button Show { get; }

        public TextField Field { get; }

        public Panel Dialog { get; }

        public Button Ok { get; }

        public Button DialogOk { get; }

        public Label Secret { get; }

        public int Clicks { get; private set; }

        public void Dispose() => Root.Context.Dispose();
    }
}
