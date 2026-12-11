using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// A GUI of buttons, each with an id, 40 by 20.
internal sealed class KeyBed
{
    public SceneRoot Root { get; } = SceneFixtures.NewScene();

    public List<Button> Buttons { get; } = [];

    public EventDispatcher D => Root.EventDispatcher;

    /// The focused widget's id (empty: none, or not a widget).
    public string Focused => IdOf(D.FocusNode);

    public static string IdOf(Node? n) => (n is UIWidget w) ? w.Id : string.Empty;

    /// A new button `id`, the last child of `parent` (the root when null).
    public Button Add(string id, Node? parent = null)
    {
        Button b = new Button
        {
            Id = id,
            Size = new Float2(40.0f, 20.0f),
        };

        (parent ?? Root).AddChild(b);
        Buttons.Add(b);
        return b;
    }

    public void Tab(bool back = false) =>
        _ = D.InjectKeyDown((uint)KeyCode.Tab, back ? Events.KeyModShift : 0);
}

/// The keyboard: tab-index, focus groups (a tab strip's one stop), Tab captured by a widget, the
/// next key captured, access keys (a menu bar's) and type-ahead from text input (a combo box's); a
/// menu's moves rebound; a focused widget hidden gives the focus up.
///
/// ALL TWENTY ONE CASES OF THE BEEF SUITE.
public class KeyboardTests
{
    [Fact]
    public void TabIndexOrdersTabPositiveFirstLowestFirstThenTreeOrderNegativeIsSkipped()
    {
        KeyBed bed = new KeyBed();
        bed.Add("a").TabIndex = 2;
        _ = bed.Add("b");
        bed.Add("c").TabIndex = 1;
        bed.Add("d").TabIndex = -1;
        _ = bed.Add("e");
        List<Node> stops = [];
        bed.D.TabStops(stops);
        Assert.Equal(4, stops.Count);
        Assert.Equal("c", KeyBed.IdOf(stops[0]));
        Assert.Equal("a", KeyBed.IdOf(stops[1]));
        Assert.Equal("b", KeyBed.IdOf(stops[2]));
        Assert.Equal("e", KeyBed.IdOf(stops[3]));
        bed.Tab();
        Assert.Equal("c", bed.Focused);
        bed.Tab();
        Assert.Equal("a", bed.Focused);
        bed.Tab(true);
        Assert.Equal("c", bed.Focused);

        // Skipped by Tab, but still focusable another way; Tab from there goes on in the order.
        bed.D.FocusNode = bed.Buttons[3];
        Assert.Equal("d", bed.Focused);
        bed.Tab();

        // Not among the stops: Tab starts over.
        Assert.Equal("c", bed.Focused);
    }

    [Fact]
    public void AFocusGroupIsOneTabStopItsCheckedMemberFirstThenTheOneFocusedLastArrowsWrapInside()
    {
        KeyBed bed = new KeyBed();
        bed.Add("x").Position = new Float2(0.0f, 0.0f);
        Panel group = new Panel
        {
            FocusGroup = true,
            Position = new Float2(0.0f, 40.0f),
            Size = new Float2(200.0f, 20.0f),
        };

        bed.Root.AddChild(group);
        string[] ids = ["r0", "r1", "r2"];
        RadioButton[] radios = new RadioButton[3];
        for (int i = 0; i < 3; ++i)
        {
            radios[i] = new RadioButton
            {
                Id = ids[i],
                Position = new Float2(60.0f * i, 0.0f),
                Size = new Float2(50.0f, 20.0f),
            };

            group.AddChild(radios[i]);
        }

        radios[1].Checked = true;
        bed.Add("y").Position = new Float2(0.0f, 80.0f);

        List<Node> stops = [];
        bed.D.TabStops(stops);
        Assert.Equal(3, stops.Count);
        bed.Tab();
        Assert.Equal("x", bed.Focused);
        bed.Tab();

        // The checked one.
        Assert.Equal("r1", bed.Focused);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Right, 0);
        Assert.Equal("r2", bed.Focused);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Right, 0);

        // Wrapped inside the group.
        Assert.Equal("r0", bed.Focused);
        bed.Tab();

        // Out of the group in one step.
        Assert.Equal("y", bed.Focused);
        bed.Tab(true);

        // Back to the one focused there last.
        Assert.Equal("r0", bed.Focused);
    }

    [Fact]
    public void ABindingWhoseCommandNothingOnTheFocusPathHandlesLetsTheKeyGoOn()
    {
        KeyBed bed = new KeyBed();
        bed.Add("a").Position = new Float2(0.0f, 0.0f);
        bed.Add("b").Position = new Float2(0.0f, 40.0f);
        Assert.True(bed.Root.Context.Keymap.Bind("down", "nobody.handles"));
        bed.D.FocusNode = bed.Buttons[0];
        _ = bed.D.InjectKeyDown((uint)KeyCode.Down, 0);

        // Navigation had it.
        Assert.Equal("b", bed.Focused);
    }

    [Fact]
    public void AFocusedWidgetHiddenGivesUpTheFocusReturnDoesNotPressItTheScopesCommandsRun()
    {
        KeyBed bed = new KeyBed();
        Panel screen = new Panel();
        bed.Root.AddChild(screen);
        Button back = bed.Add("back", screen);
        int pressed = 0;
        back.SetOnClick(() => pressed++);
        int ran = 0;
        _ = bed.Root.Context.DefineCommand("test.back");
        Assert.True(bed.Root.Context.Keymap.Bind("escape", "test.back"));
        _ = bed.Root.OnCommand("test.back", (ref CommandEvent command) => ran++);
        back.RequestFocus();
        Assert.Equal("back", bed.Focused);

        // The screen hides with its button focused.
        screen.Displayed = false;
        _ = bed.D.InjectKeyDown((uint)KeyCode.Return);
        Assert.Equal(0, pressed);
        Assert.Null(bed.D.FocusNode);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.Equal(1, ran);

        // Hidden by `visibility` too, and found out by the tick as well as by a key.
        screen.Displayed = true;
        back.RequestFocus();
        Assert.Equal("back", bed.Focused);
        back.Visible = false;
        bed.D.Tick(0.016f);
        Assert.Null(bed.D.FocusNode);
    }

    [Fact]
    public void AltAndAButtonsAccessKeyFocusAndPressItItsLetterIsUnderlinedWhileAltIsHeld()
    {
        KeyBed bed = new KeyBed();
        Button other = bed.Add("other");
        Button apply = bed.Add("apply");
        apply.Text = "&Apply";
        other.Text = "Other";
        int clicks = 0;
        apply.SetOnClick(() => clicks++);
        Assert.Equal("Apply", apply.Text);
        Assert.Equal('a', (char)apply.Mnemonic);
        bed.D.FocusNode = other;
        _ = bed.D.InjectKeyDown((uint)KeyCode.A, Events.KeyModAlt);
        Assert.Equal(1, clicks);
        Assert.Equal("apply", bed.Focused);

        // Nothing marked Q.
        _ = bed.D.InjectKeyDown((uint)KeyCode.Q, Events.KeyModAlt);
        Assert.Equal(1, clicks);

        Assert.NotNull(apply.TextPart);
        Assert.False(bed.D.AreMnemonicsShown);
        _ = bed.D.InjectKeyDown((uint)KeyCode.LeftAlt, Events.KeyModAlt);
        Assert.True(bed.D.AreMnemonicsShown);
        _ = bed.D.InjectKeyUp((uint)KeyCode.LeftAlt, 0);
        Assert.False(bed.D.AreMnemonicsShown);
        bed.D.MnemonicsAlwaysShown = true;
        Assert.True(bed.D.AreMnemonicsShown);
    }

    [Fact]
    public void EscapeCancelsACaptureUnlessTheCallerTakesIt()
    {
        SceneRoot root = SceneFixtures.NewScene();
        EventDispatcher d = root.EventDispatcher;
        List<Keystroke> taken = [];
        int cancels = 0;
        d.CaptureNextKey(stroke => taken.Add(stroke), () => cancels++);
        _ = d.InjectKeyDown((uint)KeyCode.Escape, 0);
        Assert.Equal(1, cancels);
        Assert.Empty(taken);
        Assert.False(d.IsCapturingKey);
        d.CaptureNextKey(stroke => taken.Add(stroke), () => cancels++, true);
        _ = d.InjectKeyDown((uint)KeyCode.Escape, 0);
        Assert.Single(taken);
        Assert.Equal((uint)KeyCode.Escape, taken[0].Code);
        Assert.Equal(1, cancels);

        // A second capture replaces a waiting one, which is cancelled.
        d.CaptureNextKey(stroke => taken.Add(stroke), () => cancels++);
        d.CaptureNextKey(stroke => taken.Add(stroke));
        Assert.Equal(2, cancels);
    }

    [Fact]
    public void AnAmpersandMarksAnAccessKeyAndADoubledOneIsAnAmpersand()
    {
        Mnemonic m = new Mnemonic();
        Mnemonics.Parse("&File", m);
        Assert.Equal("File", m.Shown);
        Assert.Equal('f', (char)m.Key);
        Assert.Equal(0, m.Start);
        Assert.Equal(1, m.End);
        Mnemonics.Parse("E&xit", m);
        Assert.Equal("Exit", m.Shown);
        Assert.Equal('x', (char)m.Key);
        Assert.Equal(1, m.Start);
        Mnemonics.Parse("Save && Quit", m);
        Assert.Equal("Save & Quit", m.Shown);
        Assert.Equal(0u, m.Key);
    }

    [Fact]
    public void TypeAheadMatchesLettersInEitherCaseInLatinGreekAndCyrillic()
    {
        Assert.True(Mnemonics.StartsWithIgnoringCase("Banana", "ba"));

        // E acute, e acute.
        Assert.True(Mnemonics.StartsWithIgnoringCase("Éclair", "é"));

        // L with stroke.
        Assert.True(Mnemonics.StartsWithIgnoringCase("Łódź", "ł"));

        // Delta.
        Assert.True(Mnemonics.StartsWithIgnoringCase("Δέλτα", "δ"));

        // Cyrillic Gr.
        Assert.True(Mnemonics.StartsWithIgnoringCase(
            "Груша", "гр"));

        // Cyrillic Yo.
        Assert.True(Mnemonics.StartsWithIgnoringCase("Ёлка", "ё"));
        Assert.False(Mnemonics.StartsWithIgnoringCase("Apple", "b"));
        Assert.False(Mnemonics.StartsWithIgnoringCase("A", "ab"));
    }

    [Fact]
    public void ATabStripIsAFocusGroupOneStopTheSelectedTab()
    {
        KeyBed bed = new KeyBed();
        _ = bed.Add("before");
        TabBar bar = new TabBar();
        bed.Root.AddChild(bar);
        _ = bar.InsertTab(0, "One");
        _ = bar.InsertTab(1, "Two");
        _ = bar.InsertTab(2, "Three");
        bar.SelectedIndex = 2;
        List<Node> stops = [];
        bed.D.TabStops(stops);
        Assert.Equal(2, stops.Count);

        // The selected tab.
        Assert.True(stops[1].IsCurrentInGroup);
    }

    [Fact]
    public void AMenusMovesAreBindingsInTheMenuKeyContextReboundLikeAnyKey()
    {
        KeyBed bed = new KeyBed();
        bed.Root.Size = new Float2(600.0f, 400.0f);
        MenuBar bar = new MenuBar();
        bed.Root.AddChild(bar);
        Menu file = bar.AddMenu("File");
        _ = file.AddItem("Open", () => { });
        _ = file.AddItem("Save", () => { });
        Menu edit = bar.AddMenu("Edit");
        _ = edit.AddItem("Undo", () => { });
        _ = bed.Root.UpdateLayout();
        Keymap keys = bed.Root.Context.Keymap;
        string[] wasd = ["w", "s", "a", "d"];
        string[] moves = ["menu.up", "menu.down", "menu.left", "menu.right"];
        for (int i = 0; i < 4; ++i)
        {
            Assert.True(keys.Bind(wasd[i], moves[i], Keys.MenuKeyContext));
        }

        string Item() => (bed.D.FocusNode is MenuItem it) ? it.Text : string.Empty;

        bar.ButtonAt(0)!.RequestFocus();

        // Opens File.
        _ = bed.D.InjectKeyDown((uint)KeyCode.S, 0);
        Assert.True(file.IsOpen);
        Assert.Equal("Open", Item());
        _ = bed.D.InjectKeyDown((uint)KeyCode.S, 0);
        Assert.Equal("Save", Item());

        // Along the bar.
        _ = bed.D.InjectKeyDown((uint)KeyCode.D, 0);
        Assert.True(edit.IsOpen);
        Assert.Equal("Undo", Item());
        _ = bed.D.InjectKeyDown((uint)KeyCode.A, 0);
        Assert.True(file.IsOpen);
    }

    [Fact]
    public void AltAndAKeyOpenAMenuBarsMenuAndRunAnItemOfTheOpenMenu()
    {
        KeyBed bed = new KeyBed();
        bed.Root.Size = new Float2(600.0f, 400.0f);
        MenuBar bar = new MenuBar();
        bed.Root.AddChild(bar);
        int opened = 0;
        Menu file = bar.AddMenu("&File");
        _ = file.AddItem("&Open", () => ++opened);
        _ = file.AddItem("E&xit", () => { });
        _ = bar.AddMenu("&Edit");
        _ = bed.Root.UpdateLayout();
        _ = bed.D.InjectKeyDown((uint)KeyCode.F, Events.KeyModAlt);
        Assert.True(file.IsOpen);
        _ = bed.D.InjectKeyDown((uint)KeyCode.O, Events.KeyModAlt);
        Assert.Equal(1, opened);
        Assert.False(file.IsOpen);
    }

    [Fact]
    public void TypeAheadReadsTypedTextSoItFollowsTheLayoutAndAnIMEACyrillicListTypesAhead()
    {
        KeyBed bed = new KeyBed();
        ComboBox combo = new ComboBox
        {
            Size = new Float2(140.0f, 26.0f),

            // Apple, Pear, Watermelon in Russian.
            ItemsText = "Яблоко|Груша"
                + "|Арбуз",
        };

        combo.SelectedIndex = 0;
        bed.Root.AddChild(combo);
        combo.RequestFocus();

        // It asks for typed text.
        Assert.True(bed.D.WantsTextInput);

        // A Russian layout's key types a Cyrillic letter; its key code is a Latin letter's.
        _ = bed.D.InjectKeyDown((uint)KeyCode.U, 0);
        _ = bed.D.InjectText("г");
        Assert.Equal(1, combo.SelectedIndex);

        // A binding of a bare letter does not take it from under the type-ahead.
        int ran = 0;
        _ = bed.Root.OnCommand("jump", (ref CommandEvent command) => ++ran);
        Assert.True(bed.Root.Context.Keymap.Bind("f", "jump"));
        _ = bed.D.InjectKeyDown((uint)KeyCode.F, 0);
        _ = bed.D.InjectText("а");
        Assert.Equal(0, ran);
        Assert.Equal(2, combo.SelectedIndex);
    }

    [Fact]
    public void AWidgetThatCapturesTabTakesTabAndShiftTabAsKeysCtrlTabMovesFocusFromIt()
    {
        KeyBed bed = new KeyBed();
        _ = bed.Add("a");
        TextArea editor = new TextArea
        {
            Id = "editor",
            Size = new Float2(200.0f, 80.0f),
            TabCaptures = true,
        };

        bed.Root.AddChild(editor);
        _ = bed.Add("b");
        bed.D.FocusNode = editor;
        bed.Tab();
        Assert.Equal("editor", bed.Focused);

        // It typed a tab.
        Assert.Equal("\t", editor.Text);
        bed.Tab(true);

        // Its key, though it does nothing with it.
        Assert.Equal("editor", bed.Focused);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Tab, Events.KeyModCtrl);
        Assert.Equal("b", bed.Focused);
        bed.D.FocusNode = editor;
        _ = bed.D.InjectKeyDown(
            (uint)KeyCode.Tab, Events.KeyModCtrl | Events.KeyModShift);

        Assert.Equal("a", bed.Focused);

        // Without it, Tab moves on as ever.
        editor.TabCaptures = false;
        bed.D.FocusNode = editor;
        bed.Tab();
        Assert.Equal("b", bed.Focused);
        Assert.Equal("\t", editor.Text);
    }

    [Fact]
    public void CaptureNextKeyTakesTheNextKeyBeforeBindingsAndWidgetsWithItsModifiersAndDropsItsText()
    {
        KeyBed bed = new KeyBed();
        TextField field = new TextField
        {
            Size = new Float2(200.0f, 24.0f),
        };

        bed.Root.AddChild(field);
        bed.D.FocusNode = field;
        int quits = 0;
        _ = bed.Root.OnCommand("quit", (ref CommandEvent command) => ++quits);
        Assert.True(bed.Root.Context.Keymap.Bind("ctrl-q", "quit"));

        List<Keystroke> taken = [];
        int cancels = 0;
        bed.D.CaptureNextKey(stroke => taken.Add(stroke), () => ++cancels);
        Assert.True(bed.D.IsCapturingKey);

        // Waits: maybe Ctrl and something.
        _ = bed.D.InjectKeyDown((uint)KeyCode.LeftCtrl, Events.KeyModCtrl);
        Assert.Empty(taken);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Q, Events.KeyModCtrl);
        Assert.Single(taken);
        Assert.Equal(Keys.ParseKeystroke("ctrl-q")!.Value, taken[0]);

        // The binding never saw it.
        Assert.Equal(0, quits);
        Assert.False(bed.D.IsCapturingKey);

        // A plain key's text is dropped; the field gets nothing.
        bed.D.CaptureNextKey(stroke => taken.Add(stroke));
        _ = bed.D.InjectKeyDown((uint)KeyCode.W, 0);
        _ = bed.D.InjectText("w");
        Assert.Equal(2, taken.Count);
        Assert.Empty(field.Text);

        // The capture over: as ever.
        _ = bed.D.InjectKeyDown((uint)KeyCode.E, 0);
        _ = bed.D.InjectText("e");
        Assert.Equal("e", field.Text);

        // A modifier alone, taken as it is released.
        bed.D.CaptureNextKey(stroke => taken.Add(stroke));
        _ = bed.D.InjectKeyDown((uint)KeyCode.LeftShift, Events.KeyModShift);
        _ = bed.D.InjectKeyUp((uint)KeyCode.LeftShift, 0);
        Assert.Equal(3, taken.Count);
        Assert.Equal(Keys.ParseKeystroke("leftshift")!.Value, taken[2]);

        // A pad button.
        bed.D.CaptureNextKey(stroke => taken.Add(stroke));
        bed.D.InjectPadButton(PadButton.North);
        Assert.Equal(4, taken.Count);
        Assert.Equal(Keys.ParseKeystroke("pad-north")!.Value, taken[3]);
        Assert.Equal(0, cancels);
    }

    [Fact]
    public void TabIndexComesFromASheetAndFromMarkup()
    {
        KeyBed bed = new KeyBed();
        Button a = bed.Add("a");
        Button b = bed.Add("b");
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, "#a { tab-index: -1; } #b { tab-index: 3; }");
        styles.ApplyTree(bed.Root);
        Assert.Equal(-1, a.TabIndex);
        Assert.Equal(3, b.TabIndex);

        Node? tree = MarkupFixtures.Load("<Panel><Button id=\"x\" tab-index=\"5\"/></Panel>");
        Assert.NotNull(tree);
        Assert.Equal(1, tree.ChildCount);
        Assert.Equal(5, tree.GetChildAt(0)!.TabIndex);
    }

    [Fact]
    public void AnOpenMenuTypesAheadRunsALetterThatIsOneItemsAccessKeyAndRunsTheFocusByMenuActivate()
    {
        KeyBed bed = new KeyBed();
        bed.Root.Size = new Float2(600.0f, 400.0f);
        MenuBar bar = new MenuBar();
        bed.Root.AddChild(bar);
        Menu file = bar.AddMenu("File");
        int saved = 0;
        int deleted = 0;
        _ = file.AddItem("Open", () => { });
        _ = file.AddItem("Save", () => ++saved);
        _ = file.AddItem("Save All", () => { });
        _ = file.AddItem("Settings", () => { });
        _ = file.AddItem("&Delete", () => ++deleted);
        _ = bed.Root.UpdateLayout();
        string Item() => (bed.D.FocusNode is MenuItem it) ? it.Text : string.Empty;

        bar.ButtonAt(0)!.RequestFocus();

        // Opens File at Open.
        _ = bed.D.InjectKeyDown((uint)KeyCode.Down, 0);
        Assert.True(file.IsOpen);
        Assert.Equal("Open", Item());

        // Its item asks for typed text.
        Assert.True(bed.D.WantsTextInput);

        // One letter again and again goes round the items starting with it; more letters narrow.
        _ = bed.D.InjectText("s");
        Assert.Equal("Save", Item());
        _ = bed.D.InjectText("s");
        Assert.Equal("Save All", Item());
        _ = bed.D.InjectText("s");
        Assert.Equal("Settings", Item());

        // A pause: a new prefix.
        bed.Root.Context.Update(SceneFixtures.Seconds(1.5));
        _ = bed.D.InjectText("o");
        Assert.Equal("Open", Item());

        // Type-ahead only moves.
        Assert.Equal(0, saved);

        // Return runs the focus: menu.activate, a binding in the menu context a game rebinds.
        Assert.True(bed.Root.Context.Keymap.Bind(
            "e", Keys.MenuActivateCommand, Keys.MenuKeyContext));

        bed.Root.Context.Update(SceneFixtures.Seconds(1.5));
        _ = bed.D.InjectText("sa");
        Assert.Equal("Save", Item());
        _ = bed.D.InjectKeyDown((uint)KeyCode.E, 0);
        Assert.Equal(1, saved);
        Assert.False(file.IsOpen);

        // A letter that is one item's access key runs it, without Alt.
        bar.ButtonAt(0)!.RequestFocus();
        _ = bed.D.InjectKeyDown((uint)KeyCode.Down, 0);
        Assert.True(file.IsOpen);
        _ = bed.D.InjectText("d");
        Assert.Equal(1, deleted);
        Assert.False(file.IsOpen);
    }

    [Fact]
    public void AFocusThatCapturesEveryKeyTakesTabEscapeAndBoundKeysItsReleaseChordFreesIt()
    {
        // A game in an editor's panel: while focused and capturing, the GUI acts on no key.
        KeyBed bed = new KeyBed();
        Button game = bed.Add("game");
        bed.Add("next").Position = new Float2(0.0f, 40.0f);
        int keys = 0;
        int saves = 0;
        int backs = 0;
        int released = 0;
        _ = game.AddEventListener(EventType.KeyDown, _ => keys++);
        _ = game.AddEventListener(EventType.Named, e =>
        {
            if (((NamedEvent)e).Name == "keysreleased")
            {
                released++;
            }
        });

        _ = bed.Root.Context.DefineCommand("save");
        Assert.True(bed.Root.Context.Keymap.Bind("ctrl-s", "save"));
        _ = bed.Root.OnCommand("save", (ref CommandEvent command) => saves++);
        _ = bed.Root.OnCommand(Keys.BackCommand, (ref CommandEvent command) => backs++);
        game.CapturesAllKeys = true;
        game.RequestFocus();

        bed.Tab();
        Assert.Equal("game", bed.Focused);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        _ = bed.D.InjectKeyDown((uint)KeyCode.S, Events.KeyModCtrl);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Down);
        Assert.Equal("game", bed.Focused);
        Assert.Equal(0, saves);
        Assert.Equal(0, backs);

        // Tab, Escape, Ctrl+S and Down all reached it.
        Assert.Equal(4, keys);

        // Shift+F1 releases it: the keys are the GUI's again.
        _ = bed.D.InjectKeyDown((uint)KeyCode.F1, Events.KeyModShift);
        Assert.Equal(1, released);
        Assert.False(game.CapturesAllKeys);
        _ = bed.D.InjectKeyDown((uint)KeyCode.S, Events.KeyModCtrl);
        Assert.Equal(1, saves);
        bed.Tab();
        Assert.Equal("next", bed.Focused);
    }

    /// A game in an editor's panel reads the pad itself; the editor's GUI must not act on it too.
    [Fact]
    public void AFocusThatCapturesEveryKeyTakesTheGamepadTooNoFocusMoveActivationOrScroll()
    {
        KeyBed bed = new KeyBed();
        Button game = bed.Add("game");
        bed.Add("below").Position = new Float2(0.0f, 40.0f);
        int clicks = 0;
        _ = game.AddEventListener(EventType.MouseClick, _ => clicks++);
        game.RequestFocus();

        // Held from before the capture.
        bed.D.PressDirection(NavDirection.Down);
        Assert.Equal("below", bed.Focused);
        game.RequestFocus();
        game.CapturesAllKeys = true;

        // The held direction would repeat.
        bed.D.Tick(1.0f);
        Assert.Equal("game", bed.Focused);
        bed.D.ReleaseDirection(NavDirection.Down);

        bed.D.PressDirection(NavDirection.Down);
        bed.D.Tick(1.0f);
        bed.D.InjectPadButton(PadButton.South);
        bed.D.ScrollStick = new Float2(0.0f, 1.0f);
        Assert.Equal("game", bed.Focused);
        Assert.Equal(0, clicks);
        Assert.Equal(new Float2(0.0f, 0.0f), bed.D.ScrollStick);

        // Released, the pad is the GUI's again.
        bed.D.ReleaseDirection(NavDirection.Down);
        game.CapturesAllKeys = false;
        bed.D.InjectPadButton(PadButton.South);
        Assert.Equal(1, clicks);
        bed.D.PressDirection(NavDirection.Down);
        Assert.Equal("below", bed.Focused);
    }

    [Fact]
    public void AFieldsLabelForMarksAnAccessKeyAndAltWithItFocusesTheField()
    {
        KeyBed bed = new KeyBed();
        Label label = new Label
        {
            Text = "&Name",
        };

        // A label for nothing shows its text as written.
        Assert.Equal("&Name", label.Text);
        label.For = "name";
        Assert.Equal("Name", label.Text);
        Assert.Equal('n', (char)label.Mnemonic);
        bed.Root.AddChild(label);
        TextField field = new TextField
        {
            Id = "name",
            Size = new Float2(120.0f, 20.0f),
        };

        bed.Root.AddChild(field);
        bed.Add("other").RequestFocus();

        _ = bed.D.InjectKeyDown((uint)KeyCode.N, Events.KeyModAlt);
        Assert.Same(field, bed.D.FocusNode);

        // Its text set again keeps its key; && is an ampersand.
        label.Text = "Size && &Weight";
        Assert.Equal("Size & Weight", label.Text);
        Assert.Equal('w', (char)label.Mnemonic);
    }

    /// A FocusLost handler that focuses elsewhere leaves no `:focus-within` behind: its request
    /// waits for the change under way and is applied after it, so the node being focused is told it
    /// gained the focus before it is told it lost it.
    [Fact]
    public void AFocusLostHandlerThatFocusesElsewhereLeavesNoFocusWithinBehind()
    {
        KeyBed bed = new KeyBed();
        Panel leftBox = new Panel();
        Panel midBox = new Panel();
        Panel rightBox = new Panel();
        bed.Root.AddChild(leftBox);
        bed.Root.AddChild(midBox);
        bed.Root.AddChild(rightBox);
        Button left = bed.Add("left", leftBox);
        Button mid = bed.Add("mid", midBox);
        Button right = bed.Add("right", rightBox);
        int midGained = 0;
        int midLost = 0;
        bool redirected = false;

        // Leaving `left` sends the focus to `right` instead, as a field that validates on blur
        // might.
        _ = left.AddEventListener(EventType.FocusLost, _ =>
        {
            if (!redirected)
            {
                redirected = true;
                bed.D.FocusNode = right;
            }
        });

        _ = mid.AddEventListener(EventType.FocusGained, _ => ++midGained);
        _ = mid.AddEventListener(EventType.FocusLost, _ => ++midLost);

        bed.D.FocusNode = left;
        bed.D.FocusNode = mid;
        Assert.True(bed.Focused == "right", "the handler's request, applied last");
        Assert.True(midGained == midLost, "told it lost what it was told it gained");
        Assert.False(leftBox.IsFocusWithin);
        Assert.False(midBox.IsFocusWithin);
        Assert.True(rightBox.IsFocusWithin);
        Assert.False(mid.IsFocused);
    }

    /// A node taken out of the tree while the focus settles is let go, never kept as the focus, and
    /// told it lost the focus while it still lives.
    [Fact]
    public void ANodeRemovedWhileTheFocusSettlesIsLetGo()
    {
        KeyBed bed = new KeyBed();
        Button first = bed.Add("first");
        Button second = new Button
        {
            Size = new Float2(40.0f, 20.0f),
        };

        bed.Root.AddChild(second);
        bool removed = false;

        // Leaving `first` takes `second`, the node being focused, out of the tree.
        _ = first.AddEventListener(EventType.FocusLost, _ =>
        {
            if (!removed)
            {
                removed = true;
                second.RemoveFromParent();
            }
        });

        bed.D.FocusNode = first;
        bed.D.FocusNode = second;
        Assert.True(removed);
        Assert.Null(bed.D.FocusNode);

        // Nothing freed is reached.
        bed.Tab();
        Assert.Equal("first", bed.Focused);
    }
}
