using System;
using System.Text;
using Xunit;

namespace Diligent.GUI.Tests;

/// Bindings without a scene: keystrokes and gamepad buttons parsed and named, context predicates
/// over a layer stack, the deepest match winning and then the later binding, unbinding, chords,
/// rebinding, and a command's keys as a menu shows them.
///
/// NINE CASES FROM TWO BEEF SUITES. Five are KeymapTests' own; the other four are the EventsTests
/// cases that were waiting on this file. Twelve of KeymapTests' seventeen stay, every one of them
/// needing its KeymapBed, which builds a real scene out of SceneRoot, UIWidget and Button; and
/// EventsTests.bf is down to one held case, for ActionManager.
public class KeymapTests
{
    private static bool ShortcutIs(Keymap keymap, ReadOnlySpan<char> command, string expected)
    {
        StringBuilder text = new StringBuilder();
        keymap.ShortcutText(command, text);
        return string.Equals(text.ToString(), expected, StringComparison.Ordinal);
    }

    private static bool StrokeTextIs(ReadOnlySpan<char> keys, string expected)
    {
        StringBuilder text = new StringBuilder();
        Keys.KeystrokeText(Keys.ParseKeystroke(keys)!.Value, text);
        return string.Equals(text.ToString(), expected, StringComparison.Ordinal);
    }

    private static Keystroke Stroke(ReadOnlySpan<char> keys) => Keys.ParseKeystroke(keys)!.Value;

    /// What `keys` runs with no context stack; empty when nothing.
    private static string Runs(Keymap keymap, ReadOnlySpan<char> keys)
    {
        Keystroke[] typed = [Stroke(keys)];
        StringBuilder command = new StringBuilder();
        return (keymap.Match(typed, default, command) == KeymapMatch.Matched)
            ? command.ToString()
            : string.Empty;
    }

    [Fact]
    public void KeystrokesChordsAndPredicatesParse()
    {
        Keystroke? s = Keys.ParseKeystroke("ctrl-shift-a");
        Assert.True(s.HasValue);
        Assert.Equal((uint)KeyCode.A, s!.Value.Code);
        Assert.Equal(Events.KeyModCtrl | Events.KeyModShift, s.Value.Modifiers);
        Assert.True(Keys.ParseKeystroke("pad-east")!.Value.Pad);
        Assert.Null(Keys.ParseKeystroke("hyper-a"));
        Assert.Null(Keys.ParseKeystroke("pad-turbo"));

        ContextPredicate p = new ContextPredicate();
        Assert.True(p.Parse("menu && (mode == main || !modal)"));

        KeyContextLayer layer = new KeyContextLayer();
        layer.Declare("menu mode=main");
        Assert.True(p.Eval(layer));

        layer.Declare("mode=settings modal");
        Assert.False(p.Eval(layer));

        Assert.False(p.Parse("menu &&"));

        // Malformed matches nothing.
        Assert.False(p.Eval(layer));

        Keymap keymap = new Keymap();
        Assert.False(keymap.Bind("ctrl-nonesuch", "x"));
        Assert.False(keymap.Bind("escape", "x", "(menu"));
    }

    [Fact]
    public void ACommandsKeysAsTextTheLatestBindingsFollowingARebinding()
    {
        Keymap keymap = new Keymap();
        Assert.True(ShortcutIs(keymap, "save", string.Empty));
        Assert.True(keymap.Bind("ctrl-s", "save"));
        Assert.True(ShortcutIs(keymap, "save", "Ctrl+S"));
        Assert.True(keymap.Bind("ctrl-k ctrl-shift-s", "save"));
        Assert.True(ShortcutIs(keymap, "save", "Ctrl+K Ctrl+Shift+S"));
        Assert.True(keymap.Bind("f12", "shot"));
        Assert.True(ShortcutIs(keymap, "shot", "F12"));
        Assert.True(keymap.Bind("pad-east", "back"));
        Assert.True(ShortcutIs(keymap, "back", "Pad East"));
        Assert.True(StrokeTextIs("alt-enter", "Alt+Enter"));
    }

    [Fact]
    public void TheWholeKeyboardHasNamesTheKeypadApartFromTheDigitsEachShownAsAMenuWritesIt()
    {
        Assert.Equal((uint)KeyCode.Keypad5, Keys.ParseKeystroke("numpad5")!.Value.Code);
        Assert.Equal((uint)KeyCode.Num5, Keys.ParseKeystroke("5")!.Value.Code);
        Assert.Equal((uint)KeyCode.F24, Keys.ParseKeystroke("f24")!.Value.Code);
        Assert.Equal((uint)KeyCode.F13, Keys.ParseKeystroke("f13")!.Value.Code);
        Assert.Null(Keys.ParseKeystroke("f25"));
        Assert.Equal((uint)KeyCode.Slash, Keys.ParseKeystroke("ctrl-slash")!.Value.Code);

        Assert.True(StrokeTextIs("ctrl-minus", "Ctrl+-"));
        Assert.True(StrokeTextIs("numpadenter", "Numpad Enter"));
        Assert.True(StrokeTextIs("f17", "F17"));
        Assert.True(StrokeTextIs("backslash", "\\"));

        // Every named key reads back from its own name.
        foreach (KeymapDetail.NamedKey key in KeymapDetail.KeyNames)
        {
            Keystroke? stroke = Keys.ParseKeystroke(key.Name);
            Assert.True(stroke.HasValue, $"{key.Name} does not parse");
            Assert.True((uint)key.Code == stroke!.Value.Code,
                $"{key.Name} reads as {stroke.Value.Code}");
        }
    }

    [Fact]
    public void AKeystrokesNameReadsBackAsTheSameKeystroke()
    {
        string[] names =
        [
            "ctrl-shift-s", "numpad5", "pad-north", "f24", "alt-f4", "leftshift", "ctrl-minus",
            "enter", "super-space", "7", "grave",
        ];

        foreach (string name in names)
        {
            Keystroke? stroke = Keys.ParseKeystroke(name);
            Assert.True(stroke.HasValue, $"{name} does not parse");

            StringBuilder written = new StringBuilder();
            Keys.KeystrokeName(stroke!.Value, written);
            Assert.True(string.Equals(written.ToString(), name, StringComparison.Ordinal),
                $"{name} is written {written}");
            Assert.Equal(stroke.Value, Keys.ParseKeystroke(written.ToString())!.Value);
        }

        StringBuilder unknown = new StringBuilder();
        Keys.KeystrokeName(new Keystroke((uint)KeyCode.Unknown, 0, false), unknown);
        Assert.Equal(0, unknown.Length);
    }

    [Fact]
    public void ARebindingReplacesTheCommandsKeysWhereItWasBoundABindAdds()
    {
        Keymap keymap = new Keymap();
        Assert.True(keymap.Bind("ctrl-s", "save"));
        Assert.True(keymap.Bind("ctrl-shift-s", "save-all"));

        // Another context's.
        Assert.True(keymap.Bind("ctrl-s", "menu.save", "menu"));

        // Rebound, the old key is free: it no longer saves, and the new one does.
        Assert.True(keymap.Rebind("f2", "save"));
        Assert.Equal("save", Runs(keymap, "f2"));
        Assert.Empty(Runs(keymap, "ctrl-s"));
        Assert.True(ShortcutIs(keymap, "save", "F2"));

        // Another command keeps its keys, and another context its own.
        Assert.Equal("save-all", Runs(keymap, "ctrl-shift-s"));
        Assert.True(ShortcutIs(keymap, "menu.save", "Ctrl+S"));

        // A bind adds: both keys work. Keys that do not parse change nothing.
        Assert.True(keymap.Bind("ctrl-s", "save"));
        Assert.Equal("save", Runs(keymap, "f2"));
        Assert.Equal("save", Runs(keymap, "ctrl-s"));
        Assert.False(keymap.Rebind("ctrl-nokey", "save"));
        Assert.Equal("save", Runs(keymap, "ctrl-s"));

        // Unbound, it has no keys there.
        Assert.Equal(2, keymap.UnbindCommand("save"));
        Assert.Empty(Runs(keymap, "f2"));
        Assert.True(ShortcutIs(keymap, "save", string.Empty));
    }

    /// From the Beef's EventsTests, which could not reach Keymap until now.
    [Fact]
    public void TheDeepestContextWinsThenTheLaterBindingAndAnEmptyCommandUnbinds()
    {
        KeyContextLayer game = new KeyContextLayer();
        game.Declare("game");
        KeyContextLayer menu = new KeyContextLayer();
        menu.Set(game);
        menu.Declare("menu mode=main");

        KeyContextLayer[] inMenu = [game, menu];
        KeyContextLayer[] inGame = [game];
        Keystroke[] escape = [Stroke("escape")];

        Keymap keymap = new Keymap();
        Assert.True(keymap.Bind("escape", "quit"));
        Assert.True(keymap.Bind("escape", "close", "menu"));

        // Later, but outer.
        Assert.True(keymap.Bind("escape", "pause", "game"));

        StringBuilder command = new StringBuilder();
        Assert.Equal(KeymapMatch.Matched, keymap.Match(escape, inMenu, command));
        Assert.Equal("close", command.ToString());
        Assert.Equal(KeymapMatch.Matched, keymap.Match(escape, inGame, command));
        Assert.Equal("pause", command.ToString());

        // No stack: only the context-free binding holds.
        Assert.Equal(KeymapMatch.Matched, keymap.Match(escape, default, command));
        Assert.Equal("quit", command.ToString());

        // As deep as the menu's and later: it unbinds.
        Assert.True(keymap.Bind("escape", string.Empty, "mode == main"));
        Assert.Equal(KeymapMatch.Matched, keymap.Match(escape, inMenu, command));
        Assert.Equal(0, command.Length);

        // An unbinding runs nothing.
        Assert.False(keymap.MatchWhole(escape, inMenu, command));

        Keystroke[] f1 = [Stroke("f1")];
        Assert.Equal(KeymapMatch.None, keymap.Match(f1, inMenu, command));
    }

    /// From the Beef's EventsTests, as above.
    [Fact]
    public void AChordWaitsForItsNextKeystrokeUnlessAContextualBindingIsWhole()
    {
        KeyContextLayer menu = new KeyContextLayer();
        menu.Declare("menu");
        KeyContextLayer[] inMenu = [menu];

        Keymap keymap = new Keymap();
        Assert.True(keymap.Bind("ctrl-x ctrl-c", "comment"));
        Assert.True(keymap.Bind("ctrl-k", "kill"));
        Assert.True(keymap.Bind("ctrl-k ctrl-a", "kill-all"));

        StringBuilder command = new StringBuilder();
        Keystroke[] ctrlX = [Stroke("ctrl-x")];
        Keystroke[] chord = [Stroke("ctrl-x"), Stroke("ctrl-c")];
        Keystroke[] ctrlK = [Stroke("ctrl-k")];
        Keystroke[] ctrlQ = [Stroke("ctrl-q")];

        Assert.Equal(KeymapMatch.Pending, keymap.Match(ctrlX, inMenu, command));
        Assert.Equal(KeymapMatch.Matched, keymap.Match(chord, inMenu, command));
        Assert.Equal("comment", command.ToString());
        Assert.Equal(KeymapMatch.None, keymap.Match(ctrlQ, inMenu, command));

        // A context-free whole match waits.
        Assert.Equal(KeymapMatch.Pending, keymap.Match(ctrlK, inMenu, command));

        // Cut short: what the first key binds alone.
        Assert.True(keymap.MatchWhole(ctrlK, inMenu, command));
        Assert.Equal("kill", command.ToString());
        Assert.False(keymap.MatchWhole(ctrlX, inMenu, command));

        // A contextual whole match wins.
        Assert.True(keymap.Bind("ctrl-k", "kill-line", "menu"));
        Assert.Equal(KeymapMatch.Matched, keymap.Match(ctrlK, inMenu, command));
        Assert.Equal("kill-line", command.ToString());
        Assert.Equal(4, keymap.BindingCount);
    }

    /// From the Beef's EventsTests, as above.
    [Fact]
    public void AShortcutShownIsTheOneBoundWhereTheControlIsAndFollowsRebinding()
    {
        KeyContextLayer menu = new KeyContextLayer();
        menu.Declare("menu");
        KeyContextLayer[] inMenu = [menu];

        Keymap keymap = new Keymap();
        Assert.True(keymap.Bind("ctrl-s", "save", "menu"));

        // Later, but elsewhere.
        Assert.True(keymap.Bind("ctrl-shift-s", "save", "editor"));

        StringBuilder text = new StringBuilder();
        keymap.ShortcutText("save", inMenu, text);
        Assert.Equal("Ctrl+S", text.ToString());

        // No stack: the latest.
        Assert.True(ShortcutIs(keymap, "save", "Ctrl+Shift+S"));

        // A read a binding follows.
        Computed<int> length = new Computed<int>(() =>
        {
            StringBuilder shown = new StringBuilder();
            keymap.ShortcutText("open", shown);
            return shown.Length;
        });

        Assert.Equal(0, length.Get());
        Assert.True(keymap.Bind("ctrl-o", "open"));
        Assert.True(length.IsStale);

        // "Ctrl+O".
        Assert.Equal(6, length.Get());
    }

    /// From the Beef's EventsTests, as above.
    [Fact]
    public void AContextInsideAnotherAndALayersDeclarations()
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

        // The menu itself, then a field in no menu, then past the stack.
        Assert.False(p.Eval(nested, 0));
        Assert.False(p.Eval(alone, 0));
        Assert.False(p.Eval(nested, 2));

        // `>` binds loosest.
        Assert.True(p.Parse("menu > textinput && !multiline || game"));
        Assert.True(p.Eval(nested, 1));

        Assert.False(p.Parse("menu >"));
        Assert.True(p.Parse("  "));

        // Empty: everywhere.
        Assert.True(p.IsEmpty);
        Assert.True(p.Eval(alone, 0));

        KeyContextLayer layer = new KeyContextLayer();
        layer.Declare("editor mode=insert");
        layer.Declare("mode=normal");
        Assert.Equal(2, layer.Keys.Count);

        // A deeper value replaces.
        Assert.Equal("normal", layer.Find("mode"));
        Assert.NotNull(layer.Find("editor"));
        Assert.Empty(layer.Find("editor")!);
        Assert.Null(layer.Find("menu"));

        // A copy, not a share.
        Assert.Equal(2, inner.Keys.Count);
        Assert.Single(outer.Keys);

        Assert.True(p.Parse("mode != insert"));
        Assert.True(p.Eval(layer));

        // Undeclared: not equal.
        Assert.True(p.Parse("menu != insert"));
        Assert.True(p.Eval(layer));
    }

    /// Not the Beef's. Its key name table was sized by a literal 58, so nothing would have caught
    /// a key added without a name; what matters for this table is that no two keys share a NAME,
    /// since Return deliberately has two of its own ("enter" and "return"), and that every name
    /// reads back.
    [Fact]
    public void TheKeyNameTableHasNoDuplicateNamesThoughReturnHasTwo()
    {
        System.Collections.Generic.HashSet<string> names = [];
        int returns = 0;
        foreach (KeymapDetail.NamedKey key in KeymapDetail.KeyNames)
        {
            Assert.False(string.IsNullOrEmpty(key.Name));
            Assert.False(string.IsNullOrEmpty(key.Text));
            Assert.True(names.Add(key.Name), $"two keys share the name {key.Name}");
            if (key.Code == KeyCode.Return)
            {
                returns++;
            }
        }

        Assert.Equal(58, names.Count);
        Assert.Equal(2, returns);

        // Whichever spelling it is written from, Return is shown and written the one way.
        Assert.True(StrokeTextIs("return", "Enter"));
        Assert.True(StrokeTextIs("enter", "Enter"));

        StringBuilder written = new StringBuilder();
        Keys.KeystrokeName(Stroke("return"), written);
        Assert.Equal("enter", written.ToString());
    }
}
