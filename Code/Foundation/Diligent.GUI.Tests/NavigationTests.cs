using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

// Directional navigation: the geometric picker over grids and irregular layouts, focus scopes
// (pass, wrap, contain, focus memory, default focus), widgets that use the arrows and give them back
// at their ends, and activation by Return.

/// A GUI 400 by 400.
internal sealed class NavBed
{
    public SceneRoot Root { get; } = SceneFixtures.NewScene(400.0f, 400.0f);

    public EventDispatcher D => Root.EventDispatcher;

    /// The focused widget's id (empty: none, or not a widget).
    public string Focused => (D.FocusNode is UIWidget w) ? w.Id : string.Empty;

    /// A focusable button `id` at (x, y), `w` by `h`, the last child of `parent`.
    public static Button Cell(Node parent, string id, float x, float y, float w, float h)
    {
        Button b = new Button
        {
            Id = id,
            Position = new Float2(x, y),
            Size = new Float2(w, h),
        };

        parent.AddChild(b);
        return b;
    }

    /// A cell 40 by 20.
    public static Button Cell(Node parent, string id, float x, float y) =>
        Cell(parent, id, x, y, 40.0f, 20.0f);

    public void Key(KeyCode key) => _ = D.InjectKeyDown((uint)key);
}

/// Navigation: the picker, scopes, widgets keeping or giving back their arrows, Return.
///
/// ALL SEVENTEEN CASES OF THE BEEF SUITE.
public class NavigationTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    private static bool Near(double a, double b) =>
        System.Math.Abs(a - b)
            < 1.2e-5 * (1.0 + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    [Fact]
    public void AGridMovesByRowsAndColumnsAndStopsAtItsEdges()
    {
        NavBed bed = new NavBed();

        // a b c
        // d e f
        string[] ids = ["a", "b", "c", "d", "e", "f"];
        for (int i = 0; i < 6; ++i)
        {
            _ = NavBed.Cell(
                bed.Root, ids[i], 10.0f + (60.0f * (i % 3)), 10.0f + (40.0f * (i / 3)));
        }

        // Nothing focused: the first.
        bed.Key(KeyCode.Down);
        Assert.Equal("a", bed.Focused);
        bed.Key(KeyCode.Right);
        Assert.Equal("b", bed.Focused);
        bed.Key(KeyCode.Down);
        Assert.Equal("e", bed.Focused);
        bed.Key(KeyCode.Right);
        Assert.Equal("f", bed.Focused);

        // The edge.
        bed.Key(KeyCode.Right);
        Assert.Equal("f", bed.Focused);
        bed.Key(KeyCode.Up);
        Assert.Equal("c", bed.Focused);
    }

    [Fact]
    public void AnOverlappingNeighbourBeatsADiagonallyNearerOne()
    {
        NavBed bed = new NavBed();
        Button from = NavBed.Cell(bed.Root, "from", 100.0f, 100.0f);

        // Nearer, but off the row.
        _ = NavBed.Cell(bed.Root, "diagonal", 150.0f, 130.0f);

        // Farther, on the row.
        Button row = NavBed.Cell(bed.Root, "row", 260.0f, 100.0f);
        bed.D.FocusNode = from;
        bed.Key(KeyCode.Right);
        Assert.Equal("row", bed.Focused);

        // Irregular: with nothing on the row, the nearest beyond wins.
        row.Visible = false;
        bed.D.FocusNode = from;
        bed.Key(KeyCode.Right);
        Assert.Equal("diagonal", bed.Focused);
    }

    [Fact]
    public void HiddenDisabledAndClippedAwayWidgetsAreSkipped()
    {
        NavBed bed = new NavBed();
        Button from = NavBed.Cell(bed.Root, "from", 10.0f, 10.0f);
        Button hidden = NavBed.Cell(bed.Root, "hidden", 10.0f, 40.0f);
        Button disabled = NavBed.Cell(bed.Root, "disabled", 10.0f, 70.0f);
        UIWidget area = new UIWidget
        {
            Position = new Float2(0.0f, 100.0f),
            Size = new Float2(60.0f, 30.0f),
            ClipChildren = true,
        };

        bed.Root.AddChild(area);

        // Outside its parent's clip.
        _ = NavBed.Cell(area, "clipped", 10.0f, 200.0f);
        _ = NavBed.Cell(bed.Root, "target", 10.0f, 160.0f);
        hidden.Visible = false;
        disabled.Enabled = false;
        bed.D.FocusNode = from;
        bed.Key(KeyCode.Down);
        Assert.Equal("target", bed.Focused);
    }

    [Fact]
    public void ScopesPassWrapAndContainComingBackReturnsToTheRememberedWidget()
    {
        NavBed bed = new NavBed();

        // A column on the left.
        UIWidget menu = new UIWidget
        {
            Size = new Float2(100.0f, 200.0f),
        };

        bed.Root.AddChild(menu);
        menu.NavScope = NavScope.Wrap;
        _ = NavBed.Cell(menu, "one", 10.0f, 10.0f);
        Button two = NavBed.Cell(menu, "two", 10.0f, 40.0f);
        Button three = NavBed.Cell(menu, "three", 10.0f, 70.0f);

        // Outside the menu, to its right.
        _ = NavBed.Cell(bed.Root, "side", 200.0f, 40.0f);

        bed.D.FocusNode = three;

        // Wraps to the top, and back round.
        bed.Key(KeyCode.Down);
        Assert.Equal("one", bed.Focused);
        bed.Key(KeyCode.Up);
        Assert.Equal("three", bed.Focused);

        // A pass scope hands an edge on: Right finds nothing inside the menu, so the widget beside
        // it.
        menu.NavScope = NavScope.Pass;
        bed.D.FocusNode = two;
        bed.Key(KeyCode.Right);
        Assert.Equal("side", bed.Focused);

        // Back into the menu: the remembered widget, not the nearest.
        bed.Key(KeyCode.Left);
        Assert.Equal("two", bed.Focused);

        menu.NavScope = NavScope.Contain;

        // A dialog's edge.
        bed.Key(KeyCode.Right);
        Assert.Equal("two", bed.Focused);
    }

    [Fact]
    public void EnteringAScopeWithNoMemoryTakesItsDefaultFocus()
    {
        NavBed bed = new NavBed();
        Button start = NavBed.Cell(bed.Root, "start", 10.0f, 10.0f);
        UIWidget panel = new UIWidget
        {
            Position = new Float2(0.0f, 100.0f),
            Size = new Float2(300.0f, 100.0f),
        };

        panel.NavScope = NavScope.Pass;
        panel.DefaultFocusId = "ok";
        bed.Root.AddChild(panel);

        // Nearest from above.
        _ = NavBed.Cell(panel, "cancel", 10.0f, 10.0f);
        _ = NavBed.Cell(panel, "ok", 200.0f, 10.0f);
        bed.D.FocusNode = start;
        bed.Key(KeyCode.Down);
        Assert.Equal("ok", bed.Focused);
    }

    [Fact]
    public void AModalConfinesIt()
    {
        NavBed bed = new NavBed();
        _ = NavBed.Cell(bed.Root, "behind", 10.0f, 10.0f);
        UIWidget dialog = new UIWidget
        {
            Position = new Float2(100.0f, 100.0f),
            Size = new Float2(200.0f, 100.0f),
        };

        _ = NavBed.Cell(dialog, "yes", 10.0f, 10.0f);
        _ = NavBed.Cell(dialog, "no", 100.0f, 10.0f);
        PopupOptions modal = new PopupOptions
        {
            Kind = PopupKind.Manual,
            Modal = true,
        };

        bed.D.OpenPopup(bed.Root, dialog, modal);

        // Focus moves in: the modal's first.
        Assert.Equal("yes", bed.Focused);
        bed.Key(KeyCode.Right);
        Assert.Equal("no", bed.Focused);

        // The widget behind is out of reach.
        bed.Key(KeyCode.Up);
        Assert.Equal("no", bed.Focused);
    }

    [Fact]
    public void ASliderKeepsItsArrowsAtItsEndsAListGivesThemBack()
    {
        NavBed bed = new NavBed();
        Slider slider = new Slider
        {
            Position = new Float2(10.0f, 10.0f),
            Size = new Float2(100.0f, 20.0f),
        };

        bed.Root.AddChild(slider);
        _ = NavBed.Cell(bed.Root, "after", 200.0f, 10.0f);
        bed.D.FocusNode = slider;
        slider.Value = 0.9f;
        bed.Key(KeyCode.Right);
        Assert.True(Near(slider.Value, 0.95));
        bed.Key(KeyCode.Right);

        // At 1: still the slider's (holding to the end must not leave it).
        bed.Key(KeyCode.Right);
        Assert.True(Near(slider.Value, 1.0));
        Assert.Same(slider, bed.D.FocusNode);

        ListBox list = new ListBox
        {
            Position = new Float2(10.0f, 100.0f),
            Size = new Float2(100.0f, 80.0f),
        };

        list.AddItem("x");
        list.AddItem("y");
        bed.Root.AddChild(list);
        _ = NavBed.Cell(bed.Root, "below", 10.0f, 250.0f);
        bed.D.FocusNode = list;
        list.SelectedIndex = 0;
        bed.Key(KeyCode.Down);
        Assert.Equal(1, list.SelectedIndex);
        Assert.Same(list, bed.D.FocusNode);

        // At the end: given back.
        bed.Key(KeyCode.Down);
        Assert.Equal("below", bed.Focused);
    }

    [Fact]
    public void ReturnActivatesTheFocusedButtonAsAClickDoes()
    {
        NavBed bed = new NavBed();
        Button go = NavBed.Cell(bed.Root, "go", 10.0f, 10.0f);
        int clicks = 0;
        _ = go.AddEventListener(EventType.MouseClick, _ => clicks++);
        CheckBox check = new CheckBox
        {
            Position = new Float2(10.0f, 60.0f),
            Size = new Float2(20.0f, 20.0f),
        };

        bed.Root.AddChild(check);

        bed.D.FocusNode = go;
        bed.Key(KeyCode.Return);
        Assert.Equal(1, clicks);
        bed.D.FocusNode = check;
        bed.Key(KeyCode.Space);
        Assert.True(check.Checked);
    }

    [Fact]
    public void OverridesFromASheetAndNativeCodeComeFirst()
    {
        NavBed bed = new NavBed();
        Button a = NavBed.Cell(bed.Root, "a", 10.0f, 10.0f);
        Button b = NavBed.Cell(bed.Root, "b", 10.0f, 40.0f);
        _ = NavBed.Cell(bed.Root, "c", 300.0f, 300.0f);

        // A sheet: down from a goes to c (geometry would say b); right from b stops.
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(
            styles, "#a { nav-down: c; } #b { nav-right: none; nav-next: a; }");

        styles.ApplyTree(bed.Root);
        Assert.Equal("c", a.NavDown);
        bed.D.FocusNode = a;
        bed.Key(KeyCode.Down);
        Assert.Equal("c", bed.Focused);
        bed.D.FocusNode = b;
        bed.Key(KeyCode.Right);
        Assert.Equal("b", bed.Focused);

        // nav-next.
        bed.Key(KeyCode.Tab);
        Assert.Equal("a", bed.Focused);

        // An id that is not there, or auto: the picker as usual.
        a.NavDown = "nowhere";
        bed.D.FocusNode = a;
        bed.Key(KeyCode.Down);
        Assert.Equal("b", bed.Focused);

        // A scope's kind and default focus from a sheet.
        UIWidget panel = new UIWidget
        {
            Id = "panel",
        };

        bed.Root.AddChild(panel);
        StyleManager scopes = new StyleManager();
        WidgetFixtures.UseSheet(scopes, "#panel { nav-scope: contain; nav-default: c; }");
        scopes.ApplyTree(bed.Root);
        Assert.Equal(NavScope.Contain, panel.NavScope);
        Assert.Equal("c", panel.DefaultFocusId);
    }

    [Fact]
    public void AHeldDirectionRepeatsAfterADelayFasterTheLongerItIsHeld()
    {
        NavBed bed = new NavBed();
        Button[] cells = new Button[40];
        for (int i = 0; i < 40; ++i)
        {
            cells[i] = NavBed.Cell(
                bed.Root, $"c{i / 10}{i % 10}", 10.0f, 10.0f + (25.0f * i), 40.0f, 20.0f);
        }

        bed.D.FocusNode = cells[0];
        int Index()
        {
            for (int i = 0; i < 40; ++i)
            {
                if (bed.D.FocusNode == cells[i])
                {
                    return i;
                }
            }

            return -1;
        }

        // At once.
        bed.D.PressDirection(NavDirection.Down);
        Assert.Equal(1, Index());

        // Held: frames keep coming.
        Assert.True(bed.Root.NeedsFrame());

        // Not yet the delay.
        bed.Root.Context.Update(SceneFixtures.Seconds(0.39));
        Assert.Equal(1, Index());

        // Past it: the first repeat.
        bed.Root.Context.Update(SceneFixtures.Seconds(0.02));
        Assert.Equal(2, Index());

        // Over the first half second of repeats, slower; over a later half second, faster.
        bed.Root.Context.Update(SceneFixtures.Seconds(0.5));
        int early = Index() - 2;
        for (int i = 0; i < 20; ++i)
        {
            // A second more.
            bed.Root.Context.Update(SceneFixtures.Seconds(0.05));
        }

        int before = Index();
        bed.Root.Context.Update(SceneFixtures.Seconds(0.5));
        int late = Index() - before;
        Assert.True(late > early);
        bed.D.ReleaseDirection(NavDirection.Down);
        int released = Index();
        bed.Root.Context.Update(SceneFixtures.Seconds(1.0));
        Assert.Equal(released, Index());
    }

    [Fact]
    public void TheFocusRingShowsForTheKeyboardAndAGamepadNotAfterAClick()
    {
        NavBed bed = new NavBed();
        Button a = NavBed.Cell(bed.Root, "a", 10.0f, 10.0f);
        Button b = NavBed.Cell(bed.Root, "b", 10.0f, 40.0f);
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, "button:focus-visible { opacity: 0.5; }");

        // Click-to-focus.
        _ = bed.D.InjectMouseDown(new Float2(20.0f, 15.0f), MouseButton.Left);
        _ = bed.D.InjectMouseUp(new Float2(20.0f, 15.0f), MouseButton.Left);
        Assert.True(a.IsFocused);
        Assert.False(a.FocusVisible);
        styles.ApplyTree(bed.Root);
        Assert.True(Near(a.Alpha, 1.0f));

        bed.Key(KeyCode.Down);
        Assert.True(b.FocusVisible);
        styles.ApplyTree(bed.Root);
        Assert.True(Near(b.Alpha, 0.5f));

        // The pointer again.
        _ = bed.D.InjectMouseDown(new Float2(300.0f, 300.0f), MouseButton.Left);
        Assert.False(b.FocusVisible);
    }

    [Fact]
    public void FocusMovedIntoAScrollersHiddenPartScrollsItIntoView()
    {
        NavBed bed = new NavBed();
        ScrollView scroll = new ScrollView
        {
            Size = new Float2(200.0f, 100.0f),
        };

        bed.Root.AddChild(scroll);
        Button top = new Button
        {
            Id = "top",
            Position = new Float2(0.0f, 0.0f),
            Size = new Float2(60.0f, 30.0f),
        };

        Button far = new Button
        {
            Id = "far",
            Position = new Float2(0.0f, 300.0f),
            Size = new Float2(60.0f, 30.0f),
        };

        scroll.AddChild(top);
        scroll.AddChild(far);
        _ = bed.Root.UpdateLayout();
        bed.D.FocusNode = top;
        bed.Key(KeyCode.Down);
        Assert.Same(far, bed.D.FocusNode);
        Rect shown = far.ScreenBounds;
        Assert.True(shown.Y >= 0.0f);

        // Inside the 100-high viewport.
        Assert.True(shown.Y + shown.Height <= 100.0f + 0.5f);
    }

    [Fact]
    public void AHeldDPadDirectionReachesTheFocusedWidgetBeforeNavigation()
    {
        // The showcase's slider: the d-pad must change its value, not move focus away from it.
        NavBed bed = new NavBed();
        Slider slider = new Slider
        {
            Position = new Float2(10.0f, 10.0f),
            Size = new Float2(100.0f, 20.0f),
        };

        bed.Root.AddChild(slider);
        _ = NavBed.Cell(bed.Root, "after", 200.0f, 10.0f);
        bed.D.FocusNode = slider;
        slider.Value = 0.5f;
        bed.D.PressDirection(NavDirection.Right);
        Assert.True(Near(slider.Value, 0.55));
        Assert.Same(slider, bed.D.FocusNode);

        // A repeat steps it again.
        bed.Root.Context.Update(SceneFixtures.Seconds(0.45));
        Assert.True(Near(slider.Value, 0.6));
        bed.D.ReleaseDirection(NavDirection.Right);

        // Down is not the slider's: focus moves.
        bed.D.PressDirection(NavDirection.Down);
        bed.D.ReleaseDirection(NavDirection.Down);

        // Nothing below it: stays.
        Assert.Same(slider, bed.D.FocusNode);
        slider.Value = 1.0f;

        // At its end: still the slider's.
        bed.D.PressDirection(NavDirection.Right);
        Assert.Same(slider, bed.D.FocusNode);
        bed.D.ReleaseDirection(NavDirection.Right);
    }

    [Fact]
    public void AfterAClickOnTheBackdropAnArrowStartsFromTheGUIsEntry()
    {
        // The showcase at launch: Play focused, a click on the backdrop, then Down. Down from the
        // full-window backdrop found nothing below it (and Up found Quit); it must enter again.
        NavBed bed = new NavBed();
        UIWidget backdrop = new UIWidget
        {
            Size = new Float2(400.0f, 400.0f),
        };

        bed.Root.AddChild(backdrop);
        Button play = NavBed.Cell(bed.Root, "play", 100.0f, 100.0f);
        _ = NavBed.Cell(bed.Root, "quit", 100.0f, 160.0f);
        bed.D.FocusNode = play;

        // Before any pointer use, focus shows.
        Assert.True(play.FocusVisible);
        _ = bed.D.InjectMouseDown(new Float2(300.0f, 350.0f), MouseButton.Left);
        _ = bed.D.InjectMouseUp(new Float2(300.0f, 350.0f), MouseButton.Left);
        Assert.Null(bed.D.FocusNode);
        bed.Key(KeyCode.Down);
        Assert.Equal("play", bed.Focused);

        // Focus left on something that does not take focus (a program's doing) also enters.
        bed.D.FocusNode = backdrop;
        bed.Key(KeyCode.Down);
        Assert.Equal("play", bed.Focused);
    }

    [Fact]
    public void AWideWidgetAcrossTheRowAboveIsNotToTheRight()
    {
        // The showcase's settings: a text field (120..380) above a centred Back (200..300). Right
        // from Back has nothing to its right, so focus stays.
        NavBed bed = new NavBed();
        _ = NavBed.Cell(bed.Root, "field", 120.0f, 100.0f, 260.0f, 30.0f);
        Button back = NavBed.Cell(bed.Root, "back", 200.0f, 160.0f, 100.0f, 40.0f);
        bed.D.FocusNode = back;
        bed.Key(KeyCode.Right);
        Assert.Equal("back", bed.Focused);

        // Up is where the field is.
        bed.Key(KeyCode.Up);
        Assert.Equal("field", bed.Focused);

        // Neighbours overlapping a little still count: this overlaps back by 10.
        _ = NavBed.Cell(bed.Root, "beside", 290.0f, 160.0f, 60.0f, 40.0f);
        bed.D.FocusNode = back;
        bed.Key(KeyCode.Right);
        Assert.Equal("beside", bed.Focused);
    }

    [Fact]
    public void FocusingAPageLandsOnItsEntryAndTabStaysInADialog()
    {
        NavBed bed = new NavBed();
        UIWidget page = new UIWidget();
        page.NavScope = NavScope.Pass;
        page.DefaultFocusId = "second";
        bed.Root.AddChild(page);
        Button first = NavBed.Cell(page, "first", 10.0f, 10.0f);
        Button second = NavBed.Cell(page, "second", 10.0f, 40.0f);
        Assert.True(page.FocusElement());

        // Its default.
        Assert.Equal("second", bed.Focused);
        bed.D.FocusNode = first;
        Button elsewhere = NavBed.Cell(bed.Root, "elsewhere", 200.0f, 10.0f);
        bed.D.FocusNode = elsewhere;
        Assert.True(page.FocusElement());

        // What was last focused there.
        Assert.Equal("first", bed.Focused);

        page.NavScope = NavScope.Contain;
        bed.D.FocusNode = second;

        // Wraps inside the dialog, never reaching `elsewhere`.
        bed.Key(KeyCode.Tab);
        Assert.Equal("first", bed.Focused);
        bed.Key(KeyCode.Tab);
        Assert.Equal("second", bed.Focused);
    }

    /// A game script shows a box by taking its `hidden` class off and focuses a button in it in the
    /// same call: until the sheet applies, the box is hidden and nothing in it can take focus. The
    /// focus waits for the pass; one given meanwhile outranks it; a node the sheet still hides after
    /// the pass drops it; a node removed takes it with it.
    [Fact]
    public void FocusingAWidgetAClassStillHidesWaitsForTheSheetThenTakesIt()
    {
        NavBed bed = new NavBed();
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(".hidden { display: none; }", sheet);
        StyleManager styles = new StyleManager(sheet);
        UIWidget panel = new UIWidget();
        panel.AddClass("hidden");
        bed.Root.AddChild(panel);
        Button next = NavBed.Cell(panel, "next", 10.0f, 10.0f);
        Button other = NavBed.Cell(bed.Root, "other", 200.0f, 10.0f);
        styles.ApplyTree(bed.Root);
        Assert.False(next.IsTreeVisible);

        panel.RemoveClass("hidden");
        Assert.True(!next.FocusElement(), "not yet: the sheet has not shown it");
        Assert.Null(bed.D.FocusNode);
        styles.ApplyTree(bed.Root);
        Assert.True(bed.Focused == "next", "granted when the pass ends");

        // A focus given while one waits outranks it.
        panel.AddClass("hidden");
        styles.ApplyTree(bed.Root);
        panel.RemoveClass("hidden");
        Assert.False(next.FocusElement());
        bed.D.FocusNode = other;
        styles.ApplyTree(bed.Root);
        Assert.Equal("other", bed.Focused);

        // One the sheet still hides after the pass is dropped, not kept for a later showing.
        panel.AddClass("hidden");
        styles.ApplyTree(bed.Root);
        Assert.False(next.FocusElement());
        styles.ApplyTree(bed.Root);
        Assert.Null(bed.D.PendingFocus);
        panel.RemoveClass("hidden");
        styles.ApplyTree(bed.Root);
        Assert.Equal("other", bed.Focused);

        // A node removed while its focus waits takes nothing with it.
        panel.AddClass("hidden");
        styles.ApplyTree(bed.Root);
        panel.RemoveClass("hidden");
        Assert.False(next.FocusElement());
        bed.Root.RemoveChild(panel);
        Assert.Null(bed.D.PendingFocus);
        styles.ApplyTree(bed.Root);
        Assert.Equal("other", bed.Focused);
    }
}
