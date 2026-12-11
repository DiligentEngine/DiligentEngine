using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// Popups, the top layer: a popup stays in its owner's subtree yet draws and takes the pointer
/// above everything, unclipped; nesting comes from the tree; a press that closes an auto popup is
/// consumed; Escape reaches the focused widget first; a modal popup makes what is below it inert,
/// bindings included, while popups opened inside it work; focus comes back to what it was taken
/// from, or the nearest holder still there; placement flips, shrinks and clamps, and follows a
/// scrolled anchor; every close says why; a hint takes no pointer; input in another root closes this
/// one's light popups.
///
/// ALL TWENTY ONE CASES OF THE BEEF SUITE. The twenty first guarded against the dispatcher's
/// record of a popup's home being a strong reference, which would have made a cycle through the
/// root and leaked a GUI closed with a popup open. A cycle is collected here, so the case asks what
/// that weak record still buys: the identity of a home that has gone.
public class PopupTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// A new button at `at`, `size`, the last child of `parent`.
    private static Button NewButton(Node parent, Float2 at, Float2 size)
    {
        Button b = new Button
        {
            Position = at,
            Size = size,
        };

        parent.AddChild(b);
        return b;
    }

    /// A new button at `at`, 40 by 20.
    private static Button NewButton(Node parent, Float2 at) =>
        NewButton(parent, at, new Float2(40.0f, 20.0f));

    private static PopupPlacement Placement(PopupSide side, PopupAlign align, float gap,
        bool shrink) => new PopupPlacement
        {
            Side = side,
            Align = align,
            Gap = gap,
            Shrink = shrink,
        };

    [Fact]
    public void AnOpenPopupDrawsAfterTheWholeTreeAndTakesThePointerFirstUnclippedByItsOwner()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        EventDispatcher d = root.EventDispatcher;
        UIWidget owner = new UIWidget
        {
            Size = new Float2(50.0f, 50.0f),

            // A clipping owner (a scroller).
            ClipChildren = true,
        };

        root.AddChild(owner);

        // Over everything.
        Probe later = SceneFixtures.NewProbe(
            root, "later", new Float2(0.0f, 0.0f), new Float2(400.0f, 300.0f));

        Probe popup = SceneFixtures.NewProbe(
            null, "popup", new Float2(0.0f, 0.0f), new Float2(100.0f, 80.0f));

        d.OpenPopup(owner, popup, SceneFixtures.At(new Float2(40.0f, 40.0f)));
        Assert.Same(owner, popup.Parent);

        // In the root's space.
        Assert.True(NodeFixtures.Near(popup.Position.X, 40.0f));
        SceneFixtures.DrawRoot(root);
        Assert.Equal(2, SceneFixtures.DrawLog.Count);
        Assert.Equal("later", SceneFixtures.DrawLog[0]);

        // Last, over the later sibling.
        Assert.Equal("popup", SceneFixtures.DrawLog[1]);
        _ = later;

        // Outside its clipping owner, over the later sibling: the pointer finds it.
        int pressed = 0;
        _ = popup.AddEventListener(EventType.MouseDown, _ => pressed++);
        _ = d.InjectMouseDown(new Float2(120.0f, 100.0f), MouseButton.Left);
        Assert.Equal(1, pressed);

        // Its events reach its owner on their way up.
        int bubbled = 0;
        _ = owner.AddEventListener(EventType.MouseDown, _ => bubbled++);
        _ = d.InjectMouseUp(new Float2(120.0f, 100.0f), MouseButton.Left);
        _ = d.InjectMouseDown(new Float2(120.0f, 100.0f), MouseButton.Left);
        Assert.Equal(1, bubbled);
    }

    [Fact]
    public void NestingComesFromTheTreeOpeningAnotherClosesWhatDoesNotHoldItClosingTakesItsChildren()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        EventDispatcher d = root.EventDispatcher;
        Probe a = SceneFixtures.NewProbe(
            null, "a", new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));

        Probe item = SceneFixtures.NewProbe(
            a, "item", new Float2(0.0f, 0.0f), new Float2(100.0f, 20.0f));

        Probe b = SceneFixtures.NewProbe(
            null, "b", new Float2(0.0f, 0.0f), new Float2(80.0f, 80.0f));

        Probe c = SceneFixtures.NewProbe(
            null, "c", new Float2(0.0f, 0.0f), new Float2(80.0f, 80.0f));

        List<string> closed = [];
        PopupOptions Watch(PopupOptions o, string name)
        {
            o.OnClosed = reason => closed.Add(name + ":" + Events.PopupCloseReasonName(reason));
            return o;
        }

        d.OpenPopup(root, a, Watch(SceneFixtures.At(new Float2(10.0f, 10.0f)), "a"));

        // Inside a: a stays.
        d.OpenPopup(item, b, Watch(SceneFixtures.At(new Float2(110.0f, 10.0f)), "b"));
        Assert.Equal(2, d.PopupCount);

        // Holds neither: both go.
        d.OpenPopup(root, c, Watch(SceneFixtures.At(new Float2(200.0f, 150.0f)), "c"));
        Assert.Equal(2, closed.Count);

        // The inner first.
        Assert.Equal("b:replaced", closed[0]);
        Assert.Equal("a:replaced", closed[1]);
        Assert.Equal(1, d.PopupCount);

        closed.Clear();
        _ = d.ClosePopup(c);
        d.OpenPopup(root, a, Watch(SceneFixtures.At(new Float2(10.0f, 10.0f)), "a"));
        d.OpenPopup(item, b, Watch(SceneFixtures.At(new Float2(110.0f, 10.0f)), "b"));
        closed.Clear();
        Assert.True(d.ClosePopup(a));
        Assert.Equal(2, closed.Count);
        Assert.Equal("b:code", closed[0]);
        Assert.Equal("a:code", closed[1]);

        // A closed popup leaves the tree.
        Assert.Null(a.Parent);
    }

    [Fact]
    public void PlacementFlipsShrinksAndClampsAtEveryEdge()
    {
        Rect bounds = new Rect(0.0f, 0.0f, 400.0f, 300.0f);

        // Below fits.
        PlacedPopup p = PopupPlacing.PlacePopup(
            new Rect(10.0f, 10.0f, 50.0f, 20.0f), new Float2(100.0f, 80.0f), bounds,
            new PopupPlacement(), false);

        Assert.Equal(PopupSide.Below, p.Side);
        Assert.True(NodeFixtures.Near(p.Position.Y, 30.0f));

        // Near the bottom: flipped above.
        p = PopupPlacing.PlacePopup(
            new Rect(10.0f, 260.0f, 50.0f, 20.0f), new Float2(100.0f, 80.0f), bounds,
            new PopupPlacement(), false);

        Assert.Equal(PopupSide.Above, p.Side);
        Assert.True(NodeFixtures.Near(p.Position.Y, 180.0f));

        // Too tall for either side: the larger side, shrunk to it.
        p = PopupPlacing.PlacePopup(
            new Rect(10.0f, 100.0f, 50.0f, 20.0f), new Float2(100.0f, 400.0f), bounds,
            new PopupPlacement(), false);

        Assert.Equal(PopupSide.Below, p.Side);
        Assert.True(NodeFixtures.Near(p.Size.Y, 180.0f));
        Assert.True(p.Position.Y + p.Size.Y <= 300.0f + 0.01f);

        // Past the right edge: slid back in.
        p = PopupPlacing.PlacePopup(
            new Rect(380.0f, 10.0f, 20.0f, 20.0f), new Float2(100.0f, 50.0f), bounds,
            new PopupPlacement(), false);

        Assert.True(NodeFixtures.Near(p.Position.X, 300.0f));

        // A submenu at the right edge flips to its item's inline start; at the bottom it slides up.
        p = PopupPlacing.PlacePopup(
            new Rect(300.0f, 250.0f, 80.0f, 20.0f), new Float2(120.0f, 100.0f), bounds,
            Placement(PopupSide.InlineEnd, PopupAlign.Start, 0.0f, true), false);

        Assert.Equal(PopupSide.InlineStart, p.Side);
        Assert.True(NodeFixtures.Near(p.Position.X, 180.0f));
        Assert.True(NodeFixtures.Near(p.Position.Y, 200.0f));

        // Centred under its anchor, past the left edge: clamped to it.
        p = PopupPlacing.PlacePopup(
            new Rect(0.0f, 10.0f, 20.0f, 20.0f), new Float2(100.0f, 50.0f), bounds,
            Placement(PopupSide.Below, PopupAlign.Center, 4.0f, true), false);

        Assert.True(NodeFixtures.Near(p.Position.X, 0.0f));
        Assert.True(NodeFixtures.Near(p.Position.Y, 34.0f));
    }

    [Fact]
    public void InRightToLeftTheInlineSidesAndTheStartAlignmentMirror()
    {
        Rect bounds = new Rect(0.0f, 0.0f, 400.0f, 300.0f);

        // A dropdown's start is the right: the right edges line up.
        PlacedPopup p = PopupPlacing.PlacePopup(
            new Rect(200.0f, 10.0f, 150.0f, 20.0f), new Float2(100.0f, 80.0f), bounds,
            new PopupPlacement(), true);

        Assert.Equal(PopupSide.Below, p.Side);
        Assert.True(NodeFixtures.Near(p.Position.X, 250.0f));

        // End lines up the left edges; centred is the same either way.
        p = PopupPlacing.PlacePopup(
            new Rect(200.0f, 10.0f, 150.0f, 20.0f), new Float2(100.0f, 80.0f), bounds,
            Placement(PopupSide.Below, PopupAlign.End, 0.0f, true), true);

        Assert.True(NodeFixtures.Near(p.Position.X, 200.0f));
        p = PopupPlacing.PlacePopup(
            new Rect(200.0f, 10.0f, 150.0f, 20.0f), new Float2(100.0f, 80.0f), bounds,
            Placement(PopupSide.Below, PopupAlign.Center, 0.0f, true), true);

        Assert.True(NodeFixtures.Near(p.Position.X, 225.0f));

        // A submenu goes to its item's inline end, the left, its top with the item's.
        p = PopupPlacing.PlacePopup(
            new Rect(200.0f, 40.0f, 80.0f, 20.0f), new Float2(120.0f, 100.0f), bounds,
            Placement(PopupSide.InlineEnd, PopupAlign.Start, 0.0f, true), true);

        Assert.Equal(PopupSide.InlineEnd, p.Side);
        Assert.True(NodeFixtures.Near(p.Position.X, 80.0f));
        Assert.True(NodeFixtures.Near(p.Position.Y, 40.0f));

        // At the left edge it flips to the inline start, the right.
        p = PopupPlacing.PlacePopup(
            new Rect(20.0f, 40.0f, 80.0f, 20.0f), new Float2(120.0f, 100.0f), bounds,
            Placement(PopupSide.InlineEnd, PopupAlign.Start, 0.0f, true), true);

        Assert.Equal(PopupSide.InlineStart, p.Side);
        Assert.True(NodeFixtures.Near(p.Position.X, 100.0f));

        // A context menu at a point opens toward the left of it.
        p = PopupPlacing.PlaceAtPoint(
            new Float2(300.0f, 50.0f), new Float2(100.0f, 80.0f), bounds, true);

        Assert.True(NodeFixtures.Near(p.Position.X, 200.0f));
        Assert.True(NodeFixtures.Near(p.Position.Y, 50.0f));
    }

    [Fact]
    public void AHintNeverTakesThePointerAndClosesOnAnyPressOrKeyLeavingTheOthers()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        EventDispatcher d = root.EventDispatcher;
        Probe menu = SceneFixtures.NewProbe(
            null, "menu", new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));

        d.OpenPopup(root, menu, SceneFixtures.At(new Float2(0.0f, 0.0f)));
        Probe tip = SceneFixtures.NewProbe(
            null, "tip", new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));

        d.OpenPopup(root, tip, SceneFixtures.At(new Float2(0.0f, 0.0f), PopupKind.Hint));

        // A hint closes no one.
        Assert.True(d.IsPopupOpen(menu));
        int menuPresses = 0;
        _ = menu.AddEventListener(EventType.MouseDown, _ => menuPresses++);

        // Through the hint.
        _ = d.InjectMouseDown(new Float2(50.0f, 50.0f), MouseButton.Left);
        Assert.Equal(1, menuPresses);
        Assert.False(d.IsPopupOpen(tip));
        Assert.True(d.IsPopupOpen(menu));
    }

    [Fact]
    public void InputInAnotherRootOfTheGUIClosesThisRootsLightPopupsNotItsDialogs()
    {
        GUIContext gui = new GUIContext();
        SceneRoot a = new SceneRoot(gui)
        {
            Size = new Float2(200.0f, 200.0f),
        };

        SceneRoot b = new SceneRoot(gui)
        {
            Size = new Float2(200.0f, 200.0f),
        };

        Probe menu = SceneFixtures.NewProbe(
            null, "menu", new Float2(0.0f, 0.0f), new Float2(50.0f, 50.0f));

        a.EventDispatcher.OpenPopup(a, menu, SceneFixtures.At(new Float2(10.0f, 10.0f)));
        Probe dialog = SceneFixtures.NewProbe(
            null, "dialog", new Float2(0.0f, 0.0f), new Float2(50.0f, 50.0f));

        a.EventDispatcher.OpenPopup(
            a, dialog, SceneFixtures.At(new Float2(100.0f, 100.0f), PopupKind.Manual));

        Probe menu2 = SceneFixtures.NewProbe(
            null, "menu2", new Float2(0.0f, 0.0f), new Float2(50.0f, 50.0f));

        a.EventDispatcher.OpenPopup(a, menu2, SceneFixtures.At(new Float2(60.0f, 10.0f)));
        _ = b.EventDispatcher.InjectMouseDown(new Float2(5.0f, 5.0f), MouseButton.Left);

        // Above the dialog: closed; the dialog kept; the one below it kept.
        Assert.False(a.EventDispatcher.IsPopupOpen(menu2));
        Assert.True(a.EventDispatcher.IsPopupOpen(dialog));
        Assert.True(a.EventDispatcher.IsPopupOpen(menu));
    }

    [Fact]
    public void APopupWhoseOldParentHeldTheOnlyReferenceToItSurvivesTheMoveToItsOwner()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        Panel page = new Panel();
        root.AddChild(page);
        Node popup;
        {
            Panel made = new Panel
            {
                Size = new Float2(80.0f, 40.0f),
            };

            page.AddChild(made);
            popup = made;
        }

        Panel owner = new Panel();
        root.AddChild(owner);
        EventDispatcher d = root.EventDispatcher;
        d.OpenPopup(owner, popup, new PopupOptions());
        Assert.True(d.IsPopupOpen(popup));
        Assert.Same(owner, popup.Parent);
        Assert.Equal(0, page.ChildCount);
    }

    /// A host's style pass: the subtree restyled through ApplyNewSubtree, as GuiHost's does.
    private sealed class TestStylePass : IStylePass
    {
        public StyleManager? Styles { get; set; }

        public void StyleSubtree(Node node) => Styles!.ApplyNewSubtree(node);
    }

    private static PopupOptions CentredFit() => new PopupOptions
    {
        Centered = true,
        FitContent = true,
    };

    /// A dialog built from markup and opened in the same frame is measured by PlacePopups before the
    /// frame's own style pass has reached it. Without the GUI's style pass it measures at its
    /// markup's own sizes and is placed on those: it opens small in a corner, then resizes and
    /// re-centres in view once the pass arrives.
    [Fact]
    public void OneOpenedTheFrameItsMarkupWasBuiltIsStyledBeforeItIsMeasured()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(".wide { width: 200px; height: 100px; }", sheet);
        StyleManager styles = new StyleManager(sheet);
        TestStylePass pass = new TestStylePass
        {
            Styles = styles,
        };

        EventDispatcher d = root.EventDispatcher;

        Panel bare = new Panel();
        bare.AddClass("wide");
        d.OpenPopup(root, bare, CentredFit());

        // Nothing styled it before it was measured.
        Assert.False(Near(bare.Size.X, 200.0f));

        d.StylePass = pass;
        Panel popup = new Panel();
        popup.AddClass("wide");
        d.OpenPopup(root, popup, CentredFit());

        // Its sheet's size, as it opens; and centred at once.
        Assert.True(
            Near(popup.Size.X, 200.0f) && Near(popup.Size.Y, 100.0f), $"{popup.Size}");

        Assert.True(
            Near(popup.Position.X, 100.0f) && Near(popup.Position.Y, 100.0f),
            $"{popup.Position}");

        d.StylePass = null;
    }

    /// ApplyTree consumes the flag that says everything must be restyled (a new sheet, media or
    /// fonts). Styling a popup through it as the popup opens would swallow that, and the rest of the
    /// tree would never see the new sheet.
    [Fact]
    public void StylingOneAsItOpensLeavesARestyleOfEverythingForTheFramesOwnPass()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        Panel other = new Panel();
        other.AddClass("wide");
        root.AddChild(other);
        StyleManager styles = new StyleManager(new StyleSheet());

        // Everything clean, so only a pending restyle can reach `other`.
        styles.ApplyTree(root);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(".wide { width: 200px; }", sheet);
        styles.StyleSheet = sheet;

        Panel popup = new Panel();
        popup.AddClass("wide");

        // As the dispatcher's pass does while the popup opens.
        styles.ApplyNewSubtree(popup);
        root.EventDispatcher.OpenPopup(root, popup, CentredFit());

        // The frame's own pass, which must still reach the rest.
        styles.ApplyTree(root);
        Assert.True(Near(
            other.LayoutStyle.Width.Resolve(0.0f).GetValueOrDefault(-1.0f), 200.0f));
    }

    [Fact]
    public void OneSizedByItsContentGrowsWhenItsContentDoesATooltipWhoseFontArrivesLate()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        Panel popup = new Panel();
        Panel content = new Panel();
        content.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(20.0f);
            s.Height = LayoutLength.Px(10.0f);
        });

        popup.AddChild(content);
        EventDispatcher d = root.EventDispatcher;
        PopupOptions options = new PopupOptions
        {
            Kind = PopupKind.Hint,
            AnchorRect = new Rect(50.0f, 50.0f, 0.0f, 0.0f),
            HasAnchorRect = true,
            FitContent = true,
        };

        d.OpenPopup(root, popup, options);
        _ = root.UpdateLayout();
        Assert.True(NodeFixtures.Near(popup.Size.X, 20.0f));

        // What it shows grew.
        content.EditLayoutStyle(s => s.Width = LayoutLength.Px(150.0f));
        _ = root.UpdateLayout();
        Assert.True(NodeFixtures.Near(popup.Size.X, 150.0f));
    }

    [Fact]
    public void AnOpenPopupInheritsItsOwnersStylesWhereItIsInTheTree()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        UIWidget owner = new UIWidget();
        owner.AddClass("warm");
        root.AddChild(owner);
        Label popup = new Label();
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(
            styles, ".warm { color: #ff8000; } .warm > label { padding: 4px; }");

        root.EventDispatcher.OpenPopup(owner, popup, SceneFixtures.At(new Float2(10.0f, 10.0f)));
        styles.ApplyTree(root);
        Assert.True(Near(popup.TextColor.R, 1.0f));
        Assert.True(Near(popup.TextColor.G, 0x80 / 255.0f));

        // `.warm > label` matches it in place.
        Assert.True(Near(popup.Padding.Left, 4.0f));
    }

    [Fact]
    public void APressOutsideClosesThoseAboveTheOneItIsInAndIsConsumedWithItsRelease()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        EventDispatcher d = root.EventDispatcher;
        Button opener = NewButton(root, new Float2(300.0f, 250.0f));
        int clicks = 0;
        opener.SetOnClick(() => clicks++);
        Probe a = SceneFixtures.NewProbe(
            null, "a", new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));

        Probe inner = SceneFixtures.NewProbe(
            a, "inner", new Float2(0.0f, 0.0f), new Float2(100.0f, 20.0f));

        Probe b = SceneFixtures.NewProbe(
            null, "b", new Float2(0.0f, 0.0f), new Float2(50.0f, 50.0f));

        d.OpenPopup(opener, a, SceneFixtures.At(new Float2(10.0f, 10.0f)));
        d.OpenPopup(inner, b, SceneFixtures.At(new Float2(150.0f, 10.0f)));

        // A press in a closes b only, and goes on to a.
        int pressedA = 0;
        _ = a.AddEventListener(EventType.MouseDown, _ => pressedA++);
        _ = d.InjectMouseDown(new Float2(50.0f, 80.0f), MouseButton.Left);
        Assert.Equal(1, pressedA);
        Assert.False(d.IsPopupOpen(b));
        Assert.True(d.IsPopupOpen(a));
        _ = d.InjectMouseUp(new Float2(50.0f, 80.0f), MouseButton.Left);

        // The opener pressed again: a closes, and the press does nothing more (no reopening click).
        // The click in a, bubbling to its opener, is not a click on the opener.
        Assert.Equal(0, clicks);
        SceneFixtures.Click(d, new Float2(310.0f, 260.0f));
        Assert.False(d.IsPopupOpen(a));
        Assert.Equal(0, clicks);

        // Nothing open: an ordinary click.
        SceneFixtures.Click(d, new Float2(310.0f, 260.0f));
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void EscapeGoesToTheFocusedWidgetFirstUntakenItClosesTheTopmostAutoPopup()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        EventDispatcher d = root.EventDispatcher;
        Button taker = NewButton(root, new Float2(0.0f, 0.0f));
        bool take = true;
        _ = taker.AddEventListener(EventType.KeyDown, e =>
        {
            if (take)
            {
                e.Handled = true;
            }
        });

        d.FocusNode = taker;
        Probe popup = SceneFixtures.NewProbe(
            null, "popup", new Float2(0.0f, 0.0f), new Float2(50.0f, 50.0f));

        PopupCloseReason why = PopupCloseReason.Code;
        PopupOptions o = SceneFixtures.At(new Float2(100.0f, 100.0f));
        o.OnClosed = reason => why = reason;
        d.OpenPopup(root, popup, o);
        _ = d.InjectKeyDown((uint)KeyCode.Escape);

        // The focused widget took it.
        Assert.True(d.IsPopupOpen(popup));
        take = false;
        _ = d.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(d.IsPopupOpen(popup));
        Assert.Equal(PopupCloseReason.Escape, why);
    }

    [Fact]
    public void AModalMakesWhatIsBelowItInertBindingsTooWhilePopupsOpenedInItWork()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        EventDispatcher d = root.EventDispatcher;
        Button behind = NewButton(root, new Float2(0.0f, 0.0f));
        int behindClicks = 0;
        behind.SetOnClick(() => behindClicks++);
        int rootCommands = 0;
        _ = root.OnCommand("save", (ref CommandEvent command) => rootCommands++);
        Assert.True(root.Context.Keymap.Bind("ctrl-s", "save"));
        d.FocusNode = behind;

        UIWidget dialog = new UIWidget
        {
            Size = new Float2(200.0f, 150.0f),
            Position = new Float2(100.0f, 100.0f),
        };

        Button inside = NewButton(dialog, new Float2(10.0f, 10.0f));
        PopupOptions modal = new PopupOptions
        {
            Kind = PopupKind.Manual,
            Modal = true,
        };

        d.OpenPopup(root, dialog, modal);

        // Focus moved in.
        Assert.True(inside.IsFocused);

        SceneFixtures.Click(d, new Float2(10.0f, 10.0f));

        // Inert; and a dialog is not light-dismissed.
        Assert.Equal(0, behindClicks);
        Assert.True(d.IsPopupOpen(dialog));
        _ = d.InjectKeyDown((uint)KeyCode.S, Events.KeyModCtrl);

        // The root's binding does not reach past the modal.
        Assert.Equal(0, rootCommands);
        Assert.False(root.IsCommandAvailable("save"));

        // A list opened from inside the dialog stacks above it and takes presses; a press elsewhere
        // in the dialog closes it.
        Probe list = SceneFixtures.NewProbe(
            null, "list", new Float2(0.0f, 0.0f), new Float2(60.0f, 60.0f));

        PopupOptions drop = new PopupOptions
        {
            Anchor = inside,
        };

        d.OpenPopup(inside, list, drop);
        int listPresses = 0;
        _ = list.AddEventListener(EventType.MouseDown, _ => listPresses++);

        // In the list, below the button.
        SceneFixtures.Click(d, new Float2(130.0f, 140.0f));
        Assert.Equal(1, listPresses);

        // In the dialog, outside the list.
        SceneFixtures.Click(d, new Float2(250.0f, 200.0f));
        Assert.False(d.IsPopupOpen(list));
        Assert.True(d.IsPopupOpen(dialog));

        _ = d.ClosePopup(dialog);

        // Focus back.
        Assert.True(behind.IsFocused);
        _ = d.InjectKeyDown((uint)KeyCode.S, Events.KeyModCtrl);
        Assert.Equal(1, rootCommands);
    }

    [Fact]
    public void FocusComesBackToWhatItWasTakenFromElseTheNearestHolderStillThereAndEnabled()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        EventDispatcher d = root.EventDispatcher;
        Button holder = NewButton(root, new Float2(0.0f, 0.0f), new Float2(200.0f, 100.0f));
        Button start = NewButton(holder, new Float2(10.0f, 10.0f));
        UIWidget popup = new UIWidget
        {
            Size = new Float2(100.0f, 60.0f),
        };

        void OpenFocusing(Node p)
        {
            PopupOptions o = SceneFixtures.At(new Float2(250.0f, 150.0f));
            o.TakesFocus = true;
            d.OpenPopup(root, p, o);
        }

        Button field = NewButton(popup, new Float2(5.0f, 5.0f));

        d.FocusNode = start;
        OpenFocusing(popup);
        Assert.True(field.IsFocused);
        _ = d.ClosePopup(popup);
        Assert.True(start.IsFocused);

        OpenFocusing(popup);

        // What it came from is disabled meanwhile.
        start.Enabled = false;
        _ = d.ClosePopup(popup);

        // The nearest holder that can take it.
        Assert.True(holder.IsFocused);
        start.Enabled = true;

        d.FocusNode = start;
        OpenFocusing(popup);

        // Gone meanwhile.
        holder.RemoveChild(start);
        _ = d.ClosePopup(popup);
        Assert.True(holder.IsFocused);

        // Focus that moved out of the popup meanwhile is left where it went.
        d.FocusNode = holder;
        OpenFocusing(popup);
        Button elsewhere = NewButton(root, new Float2(300.0f, 0.0f));
        d.FocusNode = elsewhere;
        _ = d.ClosePopup(popup);
        Assert.True(elsewhere.IsFocused);
    }

    [Fact]
    public void OneOpenedInARightToLeftPartOfAPagePlacesItselfInThatDirection()
    {
        // The page runs left to right; a part of it right to left.
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        EventDispatcher d = root.EventDispatcher;
        UIWidget part = new UIWidget
        {
            Size = new Float2(400.0f, 300.0f),
        };

        part.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        root.AddChild(part);
        Button field = NewButton(part, new Float2(200.0f, 10.0f), new Float2(150.0f, 20.0f));
        _ = root.UpdateLayout();
        Float2 fieldAt = field.ConvertToRootSpace(new Float2(0.0f, 0.0f));

        // Below its anchor, the right edges lined up (a combo box's list).
        Probe list = SceneFixtures.NewProbe(
            null, "list", new Float2(0.0f, 0.0f), new Float2(100.0f, 80.0f));

        PopupOptions below = new PopupOptions
        {
            Anchor = field,
        };

        d.OpenPopup(field, list, below);
        _ = root.UpdateLayout();
        Float2 listAt = list.ConvertToRootSpace(new Float2(0.0f, 0.0f));
        Assert.True(Near(listAt.X + 100.0f, fieldAt.X + 150.0f));
        Assert.True(Near(listAt.Y, fieldAt.Y + 20.0f));
        _ = d.ClosePopup(list);

        // At a point, owned there: toward the left of it (a context menu).
        Probe menu = SceneFixtures.NewProbe(
            null, "menu", new Float2(0.0f, 0.0f), new Float2(100.0f, 80.0f));

        d.OpenPopup(part, menu, SceneFixtures.At(new Float2(300.0f, 50.0f)));
        _ = root.UpdateLayout();
        Assert.True(Near(menu.ConvertToRootSpace(new Float2(0.0f, 0.0f)).X, 200.0f));
    }

    [Fact]
    public void AnAnchoredPopupFollowsItsAnchorWhenWhatHoldsItScrolls()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        UIWidget scroller = new UIWidget
        {
            Size = new Float2(200.0f, 200.0f),
        };

        scroller.EditLayoutStyle(s =>
        {
            s.OverflowY = Overflow.Scroll;
            s.Direction = FlexDirection.Column;
        });

        root.AddChild(scroller);
        UIWidget filler = new UIWidget();
        filler.EditLayoutStyle(s => s.Height = LayoutLength.Px(100.0f));
        scroller.AddChild(filler);
        Button anchor = new Button();
        anchor.EditLayoutStyle(s => s.Height = LayoutLength.Px(20.0f));
        scroller.AddChild(anchor);
        UIWidget rest = new UIWidget();
        rest.EditLayoutStyle(s => s.Height = LayoutLength.Px(400.0f));
        scroller.AddChild(rest);
        _ = root.UpdateLayout();
        Probe popup = SceneFixtures.NewProbe(
            null, "popup", new Float2(0.0f, 0.0f), new Float2(80.0f, 40.0f));

        PopupOptions o = new PopupOptions
        {
            Anchor = anchor,
        };

        root.EventDispatcher.OpenPopup(anchor, popup, o);
        Assert.True(Near(popup.Position.Y, 120.0f));
        scroller.ScrollOffset = new Float2(0.0f, 50.0f);
        _ = root.UpdateLayout();
        Assert.True(Near(popup.Position.Y, 70.0f));
    }

    [Fact]
    public void OpeningAndClosingAreToggleEventsAtThePopupWhichReachItsOwner()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        EventDispatcher d = root.EventDispatcher;
        Button owner = NewButton(root, new Float2(0.0f, 0.0f));
        Probe popup = SceneFixtures.NewProbe(
            null, "popup", new Float2(0.0f, 0.0f), new Float2(50.0f, 50.0f));

        List<string> heard = [];
        _ = owner.AddEventListener(EventType.Toggle, e =>
        {
            ToggleEvent t = (ToggleEvent)e;
            heard.Add(t.Open ? "open" : Events.PopupCloseReasonName(t.Reason));
        });

        d.OpenPopup(owner, popup, SceneFixtures.At(new Float2(100.0f, 100.0f)));
        _ = d.InjectMouseDown(new Float2(350.0f, 250.0f), MouseButton.Left);
        Assert.Equal(2, heard.Count);
        Assert.Equal("open", heard[0]);
        Assert.Equal("outside-press", heard[1]);
    }

    [Fact]
    public void OnePlacedAgainstARectangleFollowsItWhenItsOwnerMovesIt()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        EventDispatcher d = root.EventDispatcher;
        Panel popup = new Panel
        {
            Size = new Float2(60.0f, 40.0f),
        };

        d.OpenPopup(root, popup, SceneFixtures.At(new Float2(50.0f, 50.0f), PopupKind.Manual));
        Assert.True(Near(popup.Position.X, 50.0f));

        // A code editor's caret, scrolled: its list goes with it.
        Assert.True(d.SetPopupAnchorRect(popup, new Rect(120.0f, 80.0f, 0.0f, 16.0f)));
        Assert.True(Near(popup.Position.X, 120.0f));

        // Below it.
        Assert.True(Near(popup.Position.Y, 96.0f));
        _ = d.ClosePopup(popup);

        // Not open.
        Assert.False(d.SetPopupAnchorRect(popup, new Rect(0.0f, 0.0f, 0.0f, 0.0f)));
    }

    /// Content above its owner, or the owner itself, is refused as its popup: the owner would be
    /// carried into its own popup, a loop every walk then follows for ever.
    ///
    /// THE BEEF ALSO ASKED THIS OF A SCRIPT'S `Popup`, which this port does not have.
    [Fact]
    public void ContentAboveItsOwnerIsRefusedSoTheOwnerIsNeverCarriedIntoItsOwnPopup()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        EventDispatcher d = root.EventDispatcher;
        Probe panel = SceneFixtures.NewProbe(
            root, "panel", new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));

        Button button = NewButton(panel, new Float2(10.0f, 10.0f));

        d.OpenPopup(button, panel, SceneFixtures.At(new Float2(10.0f, 30.0f)));
        Assert.False(d.IsPopupOpen(panel));
        Assert.Same(root, panel.Parent);
        Assert.Same(panel, button.Parent);
        d.OpenPopup(button, button, SceneFixtures.At(new Float2(10.0f, 30.0f)));
        Assert.False(d.IsPopupOpen(button));

        Assert.Same(root, panel.Parent);
        Assert.Same(panel, button.Parent);

        // A loop would never return from this.
        _ = root.UpdateLayout();
    }
    [Fact]
    public void APopupsRecordOfItsHomeIsWeakSoAHomeThatGoesLeavesItNowhereToReturnTo()
    {
        // WHY THE BEEF HAD THIS CASE: the dispatcher's entry held the home node, and a strong
        // reference there would have made a cycle through the root that owns the dispatcher, so a
        // GUI closed with a popup open would never have been freed. A cycle is collected in C#, so
        // that reason is gone; the entry is still a weak ElementRef, and what that buys now is
        // IDENTITY, which is what this case asks. The home is disposed under an open popup: its
        // record reads gone, and closing the popup puts it nowhere rather than reaching a node that
        // has been taken out of play.
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        Panel page = new Panel();
        root.AddChild(page);
        Panel popup = new Panel
        {
            Size = new Float2(100.0f, 80.0f),
        };

        page.AddChild(popup);
        EventDispatcher d = root.EventDispatcher;
        PopupOptions options = new PopupOptions
        {
            Kind = PopupKind.Manual,
            Modal = true,
            ReturnHome = true,
        };

        d.OpenPopup(root, popup, options);
        Assert.True(d.IsPopupOpen(popup));
        Assert.Same(root, popup.Parent);

        // The page the popup came from is taken out of play while the popup is open.
        page.Dispose();
        Assert.True(page.IsDisposed);
        Assert.True(d.IsPopupOpen(popup));

        // Closed: there is no home to go back to, so it goes nowhere, and nothing reaches the page.
        Assert.True(d.ClosePopup(popup));
        Assert.False(d.IsPopupOpen(popup));
        Assert.Null(popup.Parent);
    }
}
