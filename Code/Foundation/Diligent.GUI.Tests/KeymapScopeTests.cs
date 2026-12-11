using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// A screen in the key context "menu mode=main" holding a focused button, and the commands that ran,
/// by id.
internal sealed class KeymapBed
{
    public KeymapBed()
    {
        Root.AddChild(Screen);
        Screen.AddChild(Item);
        Screen.KeyContext = "menu mode=main";
        Item.TabFocusable = true;
        Item.Size = new Float2(40.0f, 20.0f);
        Root.EventDispatcher.FocusNode = Item;
    }

    public SceneRoot Root { get; } = SceneFixtures.NewScene();

    public UIWidget Screen { get; } = new UIWidget();

    public Button Item { get; } = new Button();

    public List<string> Ran { get; } = [];

    /// The root handles `id`, noting each run.
    public void Handle(string id) =>
        _ = Root.OnCommand(id, (ref CommandEvent command) => Ran.Add(id));

    public void Key(KeyCode key, uint mods = 0) =>
        _ = Root.EventDispatcher.InjectKeyDown((uint)key, mods);
}

/// Bindings: keystrokes and gamepad buttons bound to commands, scoped by context predicates over
/// the focus path (the deepest match winning, then the later binding), unbinding, chords, and the
/// order keys take (the widget, then bindings, then navigation; a text field keeping its own); `>`
/// for a context inside another; keystrokes and gamepad buttons parsed and named, and a command's
/// keys as a menu shows them (a text field's context menu among them).
///
/// TWELVE OF THE BEEF SUITE'S SEVENTEEN, each needing its KeymapBed, which builds a real scene.
/// The other five, which need none, are in KeymapTests.cs beside the EventsTests cases.
public class KeymapScopeTests
{
    private static bool ShortcutIs(Keymap keymap, string command, string expected)
    {
        StringBuilder text = new StringBuilder();
        keymap.ShortcutText(command, text);
        return text.ToString() == expected;
    }

    private static bool StrokeTextIs(string keys, string expected)
    {
        StringBuilder text = new StringBuilder();
        Keys.KeystrokeText(Keys.ParseKeystroke(keys)!.Value, text);
        return text.ToString() == expected;
    }

    [Fact]
    public void TheDeepestMatchingContextWinsThenTheLaterBinding()
    {
        KeymapBed bed = new KeymapBed();
        bed.Handle("quit");
        bed.Handle("back");
        bed.Handle("close");
        Keymap keys = bed.Root.Context.Keymap;

        // Everywhere, then in the menu: deeper.
        Assert.True(keys.Bind("escape", "quit"));
        Assert.True(keys.Bind("escape", "back", "menu"));
        bed.Key(KeyCode.Escape);
        Assert.Single(bed.Ran);
        Assert.Equal("back", bed.Ran[0]);

        // As deep, later: wins.
        Assert.True(keys.Bind("escape", "close", "mode == main"));
        bed.Key(KeyCode.Escape);
        Assert.Equal("close", bed.Ran[1]);

        // Focus outside the menu: only the context-free binding holds.
        Button outside = new Button
        {
            TabFocusable = true,
        };

        bed.Root.AddChild(outside);
        bed.Root.EventDispatcher.FocusNode = outside;
        bed.Key(KeyCode.Escape);
        Assert.Equal("quit", bed.Ran[2]);
    }

    [Fact]
    public void AnOuterNodesContextDoesNotOutrankTheFocusedOnes()
    {
        // The game screen declares "game"; the menu inside it declares "menu". Escape pauses in the
        // game and closes in the menu, whichever was bound later.
        KeymapBed bed = new KeymapBed();
        bed.Handle("pause");
        bed.Handle("close");
        UIWidget game = new UIWidget();
        bed.Root.RemoveChild(bed.Screen);
        bed.Root.AddChild(game);
        game.AddChild(bed.Screen);
        game.KeyContext = "game";
        bed.Root.EventDispatcher.FocusNode = bed.Item;
        Keymap keys = bed.Root.Context.Keymap;
        Assert.True(keys.Bind("escape", "close", "menu"));

        // Later, but outer.
        Assert.True(keys.Bind("escape", "pause", "game"));
        bed.Key(KeyCode.Escape);
        Assert.Single(bed.Ran);
        Assert.Equal("close", bed.Ran[0]);

        // "not in a menu" holds only outside it.
        Assert.True(keys.Bind("f1", "pause", "game && !menu"));
        bed.Key(KeyCode.F1);
        Assert.Single(bed.Ran);
        Button hud = new Button
        {
            TabFocusable = true,
        };

        game.AddChild(hud);
        bed.Root.EventDispatcher.FocusNode = hud;
        bed.Key(KeyCode.F1);
        Assert.Equal(2, bed.Ran.Count);
        Assert.Equal("pause", bed.Ran[1]);

        // Outside the menu: the game's binding.
        bed.Key(KeyCode.Escape);
        Assert.Equal(3, bed.Ran.Count);
        Assert.Equal("pause", bed.Ran[2]);
    }

    [Fact]
    public void ABindingToNothingUnbindsAKeyThere()
    {
        KeymapBed bed = new KeymapBed();
        bed.Handle("quit");
        Keymap keys = bed.Root.Context.Keymap;
        Assert.True(keys.Bind("escape", "quit"));

        // Not in the menu.
        Assert.True(keys.Bind("escape", "", "menu"));
        bed.Key(KeyCode.Escape);
        Assert.Empty(bed.Ran);
    }

    [Fact]
    public void AChordWaitsForItsNextKeystrokeAndLapses()
    {
        KeymapBed bed = new KeymapBed();
        bed.Handle("comment");
        bed.Handle("select-all");
        Keymap keys = bed.Root.Context.Keymap;
        Assert.True(keys.Bind("ctrl-x ctrl-c", "comment"));
        Assert.True(keys.Bind("ctrl-a", "select-all"));

        // Waits.
        bed.Key(KeyCode.X, Events.KeyModCtrl);
        Assert.Empty(bed.Ran);
        bed.Key(KeyCode.C, Events.KeyModCtrl);
        Assert.Single(bed.Ran);
        Assert.Equal("comment", bed.Ran[0]);

        bed.Key(KeyCode.X, Events.KeyModCtrl);

        // Too slow: dropped.
        bed.Root.Context.Update(SceneFixtures.Seconds(1.5));
        bed.Key(KeyCode.C, Events.KeyModCtrl);
        Assert.Single(bed.Ran);

        bed.Key(KeyCode.X, Events.KeyModCtrl);

        // Broken off: the keystroke alone.
        bed.Key(KeyCode.A, Events.KeyModCtrl);
        Assert.Equal(2, bed.Ran.Count);
        Assert.Equal("select-all", bed.Ran[1]);
    }

    [Fact]
    public void AGamepadsButtonsBindTooSouthActivatesWhenUnbound()
    {
        KeymapBed bed = new KeymapBed();
        bed.Handle("back");
        Assert.True(bed.Root.Context.Keymap.Bind("pad-east", "back"));
        int clicks = 0;
        _ = bed.Item.AddEventListener(EventType.MouseClick, _ => clicks++);
        EventDispatcher d = bed.Root.EventDispatcher;
        d.InjectPadButton(PadButton.East);
        Assert.Single(bed.Ran);
        d.InjectPadButton(PadButton.South);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void AChordCutShortRunsWhatItsFirstKeyBindsAloneTimedOutOrBrokenOff()
    {
        KeymapBed bed = new KeymapBed();
        bed.Handle("kill");
        bed.Handle("kill-all");
        bed.Handle("select-all");
        Keymap keys = bed.Root.Context.Keymap;
        Assert.True(keys.Bind("ctrl-k", "kill"));
        Assert.True(keys.Bind("ctrl-k ctrl-a", "kill-all"));
        Assert.True(keys.Bind("ctrl-a", "select-all"));

        // Waits: a chord may follow.
        bed.Key(KeyCode.K, Events.KeyModCtrl);
        Assert.Empty(bed.Ran);

        // None did.
        bed.Root.Context.Update(SceneFixtures.Seconds(1.5));
        Assert.Single(bed.Ran);
        Assert.Equal("kill", bed.Ran[0]);

        bed.Key(KeyCode.K, Events.KeyModCtrl);

        // Continues no binding: ctrl-k alone, then ctrl-z (unbound).
        bed.Key(KeyCode.Z, Events.KeyModCtrl);
        Assert.Equal(2, bed.Ran.Count);
        Assert.Equal("kill", bed.Ran[1]);
    }

    [Fact]
    public void ACommandsKeysAsTextAreThoseBoundWhereTheControlIs()
    {
        KeymapBed bed = new KeymapBed();
        Keymap keys = bed.Root.Context.Keymap;
        Assert.True(keys.Bind("ctrl-s", "save", "menu"));

        // Later, but elsewhere.
        Assert.True(keys.Bind("ctrl-shift-s", "save", "editor"));
        List<KeyContextLayer> here = [];
        SceneRoot.KeyContextsAt(bed.Item, here);
        StringBuilder text = new StringBuilder();
        keys.ShortcutText(
            "save", System.Runtime.InteropServices.CollectionsMarshal.AsSpan(here), text);

        Assert.Equal("Ctrl+S", text.ToString());
    }

    [Fact]
    public void AModifierKeyBindsAloneThoughPressingItSetsItsOwnModifier()
    {
        KeymapBed bed = new KeymapBed();
        bed.Handle("sprint");
        bed.Handle("zoom");
        Keymap keys = bed.Root.Context.Keymap;
        Assert.True(keys.Bind("leftshift", "sprint"));
        Assert.True(keys.Bind("ctrl-rightshift", "zoom"));

        // The platform reports Shift held as the key goes down.
        bed.Key(KeyCode.LeftShift, Events.KeyModShift);
        Assert.Single(bed.Ran);
        Assert.Equal("sprint", bed.Ran[0]);
        bed.Key(KeyCode.RightShift, Events.KeyModShift | Events.KeyModCtrl);
        Assert.Equal(2, bed.Ran.Count);
        Assert.Equal("zoom", bed.Ran[1]);
        bed.Key(KeyCode.Keypad5);

        // Unbound: Numpad 5 is not 5.
        Assert.Equal(2, bed.Ran.Count);
    }

    [Fact]
    public void AControlBoundToACommandShowsItsLabelAndKeysAndFollowsThem()
    {
        KeymapBed bed = new KeymapBed();
        Command save = bed.Root.Context.DefineCommand("save");
        save.Label = "Save";
        bed.Handle("save");
        Button button = new Button();
        bed.Screen.AddChild(button);
        button.Command = "save";
        Menu menu = new Menu();
        MenuItem item = menu.AddItem("", () => { });

        // In the tree, so its binding runs.
        bed.Screen.AddChild(menu);
        item.Command = "save";
        Assert.True(bed.Root.Context.Keymap.Bind("ctrl-s", "save"));

        // Bindings run once a frame.
        bed.Root.Context.Update(SceneFixtures.Frame);
        Assert.Equal("Save", button.Text);
        Assert.Equal("Save", item.Text);
        Assert.Equal("Ctrl+S", item.Shortcut);

        save.Label = "Save all";
        Assert.True(bed.Root.Context.Keymap.Bind("ctrl-shift-s", "save"));
        bed.Root.Context.Update(SceneFixtures.Frame);
        Assert.Equal("Save all", button.Text);
        Assert.Equal("Ctrl+Shift+S", item.Shortcut);

        // A control with its own text keeps it.
        Button own = new Button
        {
            Text = "Keep",
        };

        bed.Screen.AddChild(own);
        own.Command = "save";
        bed.Root.Context.Update(SceneFixtures.Frame);
        Assert.Equal("Keep", own.Text);
    }

    [Fact]
    public void ATextFieldKeepsItsKeysAndLeavesAShortcutToTheBindings()
    {
        KeymapBed bed = new KeymapBed();
        bed.Handle("save");
        Assert.True(bed.Root.Context.Keymap.Bind("ctrl-s", "save"));

        // The field's own: it keeps it.
        Assert.True(bed.Root.Context.Keymap.Bind("ctrl-a", "save"));
        TextField field = new TextField();
        bed.Screen.AddChild(field);
        bed.Root.EventDispatcher.FocusNode = field;
        field.Text = "hello";
        bed.Key(KeyCode.A, Events.KeyModCtrl);

        // select-all in the field.
        Assert.Empty(bed.Ran);
        _ = bed.Root.EventDispatcher.InjectKeyDown((uint)KeyCode.Unknown, Events.KeyModCtrl);
        Assert.Empty(bed.Ran);
    }

    [Fact]
    public void AGreaterThanHoldsForAContextInsideAnother()
    {
        KeyContextLayer outer = new KeyContextLayer();
        outer.Declare("menu");
        KeyContextLayer inner = new KeyContextLayer();
        inner.Set(outer);
        inner.Declare("textinput");
        KeyContextLayer elsewhere = new KeyContextLayer();
        elsewhere.Declare("textinput");
        KeyContextLayer[] nested = [outer, inner];
        KeyContextLayer[] alone = [elsewhere];
        ContextPredicate p = new ContextPredicate();
        Assert.True(p.Parse("menu > textinput"));
        Assert.True(p.Eval(nested, 1));

        // The menu itself, then a field in no menu.
        Assert.False(p.Eval(nested, 0));
        Assert.False(p.Eval(alone, 0));

        // `>` binds loosest.
        Assert.True(p.Parse("menu > textinput && !multiline || game"));
        Assert.True(p.Eval(nested, 1));
        Assert.False(p.Parse("menu >"));

        // A binding for fields inside a menu beats the fields' own.
        KeymapBed bed = new KeymapBed();
        bed.Handle("menu.field-escape");
        TextField field = new TextField
        {
            Size = new Float2(100.0f, 20.0f),
        };

        bed.Screen.AddChild(field);
        Assert.True(bed.Root.Context.Keymap.Bind(
            "ctrl-a", "menu.field-escape", "menu > textinput"));

        field.RequestFocus();
        bed.Key(KeyCode.A, Events.KeyModCtrl);
        Assert.Single(bed.Ran);
        Assert.Equal("menu.field-escape", bed.Ran[0]);
    }

    [Fact]
    public void ATextFieldsContextMenuShowsTheKeysBoundToItsCommands()
    {
        KeymapBed bed = new KeymapBed();
        TextField field = new TextField
        {
            Size = new Float2(100.0f, 20.0f),
        };

        bed.Screen.AddChild(field);
        field.RequestFocus();
        _ = bed.Root.EventDispatcher.InjectContextMenu();
        Menu? menu = field.ContextMenu;
        Assert.NotNull(menu);
        MenuItem? cut = menu.GetChildAt(0) as MenuItem;
        Assert.NotNull(cut);
        Assert.Equal("Ctrl+X", cut.Shortcut);
    }

    // The command `keys` run with no context held (empty: none).
    private static string Runs(Keymap keymap, string keys)
    {
        Keystroke[] stroke = [Keys.ParseKeystroke(keys)!.Value];
        StringBuilder command = new StringBuilder();
        return (keymap.Match(stroke, default, command) == KeymapMatch.Matched)
            ? command.ToString()
            : string.Empty;
    }

}
