using Diligent.Core;
using Diligent.Fonts;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// A focused field holding a value, 200 by 24 in a root 400 by 100, in the mock font (6px a byte).
internal sealed class FieldBed
{
    public FieldBed(string value = "")
    {
        Font = new CachedFont(new MockFont(), null!);
        Root = SceneFixtures.NewScene(400.0f, 100.0f);
        Field = new TextField
        {
            Size = new Float2(200.0f, 24.0f),
            Font = Font,
        };

        Root.AddChild(Field);
        if (value.Length > 0)
        {
            Field.Text = value;
        }

        Field.RequestFocus();
    }

    public CachedFont Font { get; }

    public SceneRoot Root { get; }

    public TextField Field { get; }

    public EventDispatcher D => Root.EventDispatcher;
}

/// TextField: the keyboard and text-input path end to end. Text arrives through the dispatcher's
/// InjectText (routed to the focused node), editing keys through InjectKeyDown; a mock font (6px a
/// byte) drives caret placement.
///
/// ALL THIRTY FIVE CASES OF THE BEEF SUITE.
public class TextFieldTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    private static uint Key(KeyCode k) => (uint)k;

    [Fact]
    public void TypedTextIsInsertedAtTheCaretAndTheCaretAdvances()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 100.0f);
        TextField f = new TextField
        {
            Size = new Float2(100.0f, 24.0f),
        };

        root.AddChild(f);
        EventDispatcher d = root.EventDispatcher;

        // Focus the field (text only routes to the focused node).
        f.RequestFocus();
        Assert.True(f.IsFocused);

        _ = d.InjectText("Hi");
        Assert.Equal("Hi", f.Text);
        Assert.Equal(2, f.Caret);

        // Move the caret to the start and insert there.
        _ = d.InjectKeyDown(Key(KeyCode.Home));
        Assert.Equal(0, f.Caret);
        _ = d.InjectText("Oh ");
        Assert.Equal("Oh Hi", f.Text);
        Assert.Equal(3, f.Caret);
    }

    [Fact]
    public void TextOnlyReachesAFocusedField()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 100.0f);
        TextField f = new TextField
        {
            Size = new Float2(100.0f, 24.0f),
        };

        root.AddChild(f);

        // Not focused: dropped.
        _ = root.EventDispatcher.InjectText("nope");
        Assert.Empty(f.Text);
    }

    [Fact]
    public void BackspaceAndDeleteRemoveWholeCodepoints()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 100.0f);
        TextField f = new TextField
        {
            Size = new Float2(100.0f, 24.0f),
        };

        root.AddChild(f);
        EventDispatcher d = root.EventDispatcher;
        f.RequestFocus();

        // 'a' + 'e acute', caret at the end. OFFSETS ARE CODE UNITS where the Beef counted
        // bytes, which is the module's UTF-16 rule: the Beef read 3 here, and both are the end.
        f.Text = "aé";
        Assert.Equal(2, f.Caret);

        // Removes the whole 'e acute'.
        _ = d.InjectKeyDown(Key(KeyCode.Backspace));
        Assert.Equal("a", f.Text);
        Assert.Equal(1, f.Caret);

        _ = d.InjectKeyDown(Key(KeyCode.Home));

        // Removes 'a' at the front.
        _ = d.InjectKeyDown(Key(KeyCode.Delete));
        Assert.Empty(f.Text);
        Assert.Equal(0, f.Caret);

        // Backspace at the start and delete at the end do nothing.
        _ = d.InjectKeyDown(Key(KeyCode.Backspace));
        _ = d.InjectKeyDown(Key(KeyCode.Delete));
        Assert.Empty(f.Text);
    }

    [Fact]
    public void CaretNavigationStepsByCodepointAndClamps()
    {
        TextField f = new TextField
        {
            Size = new Float2(100.0f, 24.0f),
        };

        SceneRoot root = SceneFixtures.NewScene();
        root.AddChild(f);
        EventDispatcher d = root.EventDispatcher;
        f.RequestFocus();

        // One code unit each (the Beef's 2 bytes and 3 bytes), caret at 2: OFFSETS ARE CODE
        // UNITS here. Each step is still one whole character, which is what the case is about.
        f.Text = "é€";
        _ = d.InjectKeyDown(Key(KeyCode.Home));
        Assert.Equal(0, f.Caret);

        // Over 'e acute'.
        _ = d.InjectKeyDown(Key(KeyCode.Right));
        Assert.Equal(1, f.Caret);

        // Over the euro sign.
        _ = d.InjectKeyDown(Key(KeyCode.Right));
        Assert.Equal(2, f.Caret);

        // Clamped at the end.
        _ = d.InjectKeyDown(Key(KeyCode.Right));
        Assert.Equal(2, f.Caret);

        // Back over the euro sign.
        _ = d.InjectKeyDown(Key(KeyCode.Left));
        Assert.Equal(1, f.Caret);

        _ = d.InjectKeyDown(Key(KeyCode.End));
        Assert.Equal(2, f.Caret);
    }

    [Fact]
    public void EachEditIsAnInputReturnAndLeavingCommitAChangeReturnSubmits()
    {
        TextField f = new TextField
        {
            Size = new Float2(100.0f, 24.0f),
        };

        TextField other = new TextField();
        SceneRoot root = SceneFixtures.NewScene();
        root.AddChild(f);
        root.AddChild(other);
        EventDispatcher d = root.EventDispatcher;
        f.RequestFocus();

        int inputs = 0;
        int changes = 0;
        int submits = 0;
        int inputEvents = 0;
        int changeEvents = 0;
        int submitEvents = 0;
        string last = string.Empty;
        f.SetOnTextChanging(v => { ++inputs; last = v.ToString(); });
        f.SetOnTextChanged(_ => ++changes);
        f.SetOnSubmit(_ => ++submits);
        _ = f.AddEventListener(EventType.Input, _ => ++inputEvents);
        _ = f.AddEventListener(EventType.Changed, _ => ++changeEvents);
        _ = f.AddEventListener(EventType.Submit, _ => ++submitEvents);

        _ = d.InjectText("x");
        Assert.Equal(1, inputs);
        Assert.Equal("x", last);
        _ = d.InjectKeyDown(Key(KeyCode.Backspace));
        Assert.Equal(2, inputs);
        Assert.Empty(last);

        // A move is no edit.
        _ = d.InjectKeyDown(Key(KeyCode.Home));
        Assert.Equal(2, inputs);
        Assert.Equal(2, inputEvents);

        // Nothing committed yet (and the value is back where it was).
        Assert.Equal(0, changes);

        _ = d.InjectText("go");
        _ = d.InjectKeyDown(Key(KeyCode.Return));
        Assert.Equal(1, changes);
        Assert.Equal(1, submits);
        Assert.Equal(1, changeEvents);
        Assert.Equal(1, submitEvents);

        // The same value: submitted again, not changed again.
        _ = d.InjectKeyDown(Key(KeyCode.Return));
        Assert.Equal(1, changes);
        Assert.Equal(2, submits);

        _ = d.InjectText("!");

        // Leaving commits the new value.
        other.RequestFocus();
        Assert.Equal(2, changes);
        Assert.Equal(2, submits);

        // Code's value reports nothing.
        f.Text = "from code";
        Assert.Equal(4, inputs);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void AMousePressFocusesAndPlacesTheCaretAtTheNearestBoundary()
    {
        // 6px a byte.
        CachedFont cf = new CachedFont(new MockFont(), null!);
        SceneRoot root = SceneFixtures.NewScene(200.0f, 100.0f);
        TextField f = new TextField
        {
            Size = new Float2(100.0f, 24.0f),
            Font = cf,

            // Widths at the boundaries: 0, 6, 12, 18, 24.
            Text = "abcd",
        };

        root.AddChild(f);
        EventDispatcher d = root.EventDispatcher;

        // A press near x = 13 (content x, no padding): the nearest boundary is offset 2 (12).
        _ = d.InjectMouseDown(new Float2(13.0f, 12.0f), MouseButton.Left);
        Assert.True(f.IsFocused);
        Assert.Equal(2, f.Caret);

        // Past the end: the caret at the end.
        _ = d.InjectMouseDown(new Float2(90.0f, 12.0f), MouseButton.Left);
        Assert.Equal(4, f.Caret);

        // At the far left: the caret at the start.
        _ = d.InjectMouseDown(new Float2(0.0f, 12.0f), MouseButton.Left);
        Assert.Equal(0, f.Caret);
    }

    [Fact]
    public void TheCaretDrawsOnlyWhileFocused()
    {
        CachedFont cf = new CachedFont(new MockFont(), null!);
        TextField f = new TextField
        {
            Size = new Float2(100.0f, 24.0f),
            Font = cf,
        };

        // Not focused: no caret geometry (an empty text, and no glyph atlas: no glyph geometry).
        Assert.Equal(0, WidgetFixtures.DrawnGeometry(f));

        // Focused (through a root, so RequestFocus routes): the caret is drawn.
        SceneRoot root = SceneFixtures.NewScene();
        root.AddChild(f);
        f.RequestFocus();

        // The caret's quad.
        Assert.True(WidgetFixtures.DrawnGeometry(f) > 0);
    }

    [Fact]
    public void WantsTextInputDrivesTheDispatchersTextInputWishByFocus()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 100.0f);
        TextField f = new TextField
        {
            Size = new Float2(100.0f, 24.0f),
        };

        // A widget that does not edit.
        Button plain = new Button
        {
            Size = new Float2(100.0f, 24.0f),
        };

        root.AddChild(f);
        root.AddChild(plain);
        EventDispatcher d = root.EventDispatcher;

        // An editable field wants text input; a button does not.
        Assert.True(f.WantsTextInput);
        Assert.False(plain.WantsTextInput);

        // Nothing focused.
        Assert.False(d.WantsTextInput);
        f.RequestFocus();

        // The field is focused.
        Assert.True(d.WantsTextInput);
        plain.RequestFocus();

        // Focus moved to a widget that does not edit.
        Assert.False(d.WantsTextInput);

        // A disabled field does not want text input.
        f.RequestFocus();
        f.Enabled = false;
        Assert.False(f.WantsTextInput);
        Assert.False(d.WantsTextInput);
    }

    [Fact]
    public void TheBlinkTogglesTheCaretOverTimeWhileFocused()
    {
        SceneRoot root = SceneFixtures.NewScene();
        TextField f = new TextField();
        root.AddChild(f);
        root.Size = new Float2(200.0f, 100.0f);
        root.UpdateLayout();

        // Shown at once.
        f.RequestFocus();
        Assert.True(f.IsCaretShown);

        // The field drives its own blink on the GUI's clock: off after half a period, on after
        // another, and the GUI asks for frames meanwhile.
        static void Frames(SceneRoot scene, int n)
        {
            for (int i = 0; i < n; ++i)
            {
                scene.Context.Update(SceneFixtures.Seconds(0.1));
            }
        }

        Frames(root, 3);
        Assert.True(f.IsCaretShown);
        Assert.True(root.NeedsFrame());

        // 0.6 s.
        Frames(root, 3);
        Assert.False(f.IsCaretShown);

        // 1.1 s.
        Frames(root, 5);
        Assert.True(f.IsCaretShown);

        // Unfocused: no caret, and the blink stops asking for frames.
        f.ReleaseFocus();
        Frames(root, 2);
        Assert.False(f.IsCaretShown);
        Frames(root, 1);
        Assert.False(root.Context.ActionManager.AnyAction((action, target) => target == f));

        // Focused again: it blinks again (a new tick), starting shown.
        f.RequestFocus();
        Assert.True(f.IsCaretShown);
        Frames(root, 6);
        Assert.False(f.IsCaretShown);
    }

    // === Selection ===

    [Fact]
    public void ShiftAndTheArrowsExtendASelectionTheSelectionReportsItsText()
    {
        FieldBed fx = new FieldBed("hello");
        fx.Field.Caret = 0;
        Assert.False(fx.Field.HasSelection);

        _ = fx.D.InjectKeyDown(Key(KeyCode.Right), Events.KeyModShift);
        _ = fx.D.InjectKeyDown(Key(KeyCode.Right), Events.KeyModShift);
        Assert.True(fx.Field.HasSelection);
        Assert.Equal("he", fx.Field.SelectedText);
        Assert.Equal(2, fx.Field.Caret);

        // A plain Right collapses the selection to its right edge.
        _ = fx.D.InjectKeyDown(Key(KeyCode.Right));
        Assert.False(fx.Field.HasSelection);
        Assert.Equal(2, fx.Field.Caret);
    }

    [Fact]
    public void ShiftHomeSelectsToTheStartPlainLeftCollapsesToTheSelectionsStart()
    {
        FieldBed fx = new FieldBed("hello");
        fx.Field.Caret = 5;
        _ = fx.D.InjectKeyDown(Key(KeyCode.Home), Events.KeyModShift);
        Assert.Equal("hello", fx.Field.SelectedText);

        // Plain Left with a selection puts the caret at the selection's start (offset 0).
        _ = fx.D.InjectKeyDown(Key(KeyCode.Left));
        Assert.False(fx.Field.HasSelection);
        Assert.Equal(0, fx.Field.Caret);
    }

    [Fact]
    public void TypingOverASelectionReplacesIt()
    {
        FieldBed fx = new FieldBed("hello");
        fx.Field.SelectAll();
        Assert.Equal("hello", fx.Field.SelectedText);
        _ = fx.D.InjectText("X");
        Assert.Equal("X", fx.Field.Text);
        Assert.Equal(1, fx.Field.Caret);
        Assert.False(fx.Field.HasSelection);
    }

    [Fact]
    public void BackspaceAndDeleteRemoveTheWholeSelection()
    {
        FieldBed fx = new FieldBed("hello");
        fx.Field.Caret = 1;
        _ = fx.D.InjectKeyDown(Key(KeyCode.Right), Events.KeyModShift);
        _ = fx.D.InjectKeyDown(Key(KeyCode.Right), Events.KeyModShift);

        // "ell" selected.
        _ = fx.D.InjectKeyDown(Key(KeyCode.Right), Events.KeyModShift);
        Assert.Equal("ell", fx.Field.SelectedText);
        _ = fx.D.InjectKeyDown(Key(KeyCode.Backspace));
        Assert.Equal("ho", fx.Field.Text);
        Assert.Equal(1, fx.Field.Caret);
    }

    // === Clipboard ===

    [Fact]
    public void CtrlCAndCtrlVCopyAndPasteASelectionThroughTheClipboard()
    {
        TestClipboard clip = new TestClipboard();
        FieldBed fx = new FieldBed("hello");
        fx.D.Clipboard = clip;

        fx.Field.Caret = 0;
        _ = fx.D.InjectKeyDown(Key(KeyCode.Right), Events.KeyModShift);

        // "he" selected.
        _ = fx.D.InjectKeyDown(Key(KeyCode.Right), Events.KeyModShift);
        _ = fx.D.InjectKeyDown(Key(KeyCode.C), Events.KeyModCtrl);
        Assert.Equal("he", clip.Text);

        // Pasted at the end.
        _ = fx.D.InjectKeyDown(Key(KeyCode.End));
        _ = fx.D.InjectKeyDown(Key(KeyCode.V), Events.KeyModCtrl);
        Assert.Equal("hellohe", fx.Field.Text);
    }

    [Fact]
    public void CtrlXCutsTheSelectionToTheClipboard()
    {
        TestClipboard clip = new TestClipboard();
        FieldBed fx = new FieldBed("hello");
        fx.D.Clipboard = clip;

        fx.Field.SelectAll();
        _ = fx.D.InjectKeyDown(Key(KeyCode.X), Events.KeyModCtrl);
        Assert.Equal("hello", clip.Text);
        Assert.Empty(fx.Field.Text);
    }

    [Fact]
    public void APasteWithNoClipboardIsHarmless()
    {
        FieldBed fx = new FieldBed("hi");

        // No clipboard set: nothing happens.
        _ = fx.D.InjectKeyDown(Key(KeyCode.V), Events.KeyModCtrl);
        Assert.Equal("hi", fx.Field.Text);
    }

    [Fact]
    public void PastedLineBreaksBecomeSpacesToKeepTheValueOnOneLine()
    {
        TestClipboard clip = new TestClipboard();
        clip.SetText("a\nb\r\nc");
        FieldBed fx = new FieldBed();
        fx.D.Clipboard = clip;
        _ = fx.D.InjectKeyDown(Key(KeyCode.V), Events.KeyModCtrl);
        Assert.Equal("a b c", fx.Field.Text);
    }

    // === Placeholder and max-length ===

    [Fact]
    public void APlaceholderIsStoredAndReported()
    {
        TextField f = new TextField
        {
            Placeholder = "Search...",
        };

        Assert.Equal("Search...", f.Placeholder);
    }

    [Fact]
    public void MaxLengthCapsTypedInputAndTruncatesAPaste()
    {
        TestClipboard clip = new TestClipboard();
        FieldBed fx = new FieldBed();
        fx.Field.MaxLength = 3;
        _ = fx.D.InjectText("ab");

        // Only 'c' fits (a cap of 3).
        _ = fx.D.InjectText("cd");
        Assert.Equal("abc", fx.Field.Text);

        // More input past the cap is dropped.
        _ = fx.D.InjectText("z");
        Assert.Equal("abc", fx.Field.Text);

        // A paste is cut to the room left too (here: none).
        clip.SetText("XYZ");
        fx.D.Clipboard = clip;
        _ = fx.D.InjectKeyDown(Key(KeyCode.V), Events.KeyModCtrl);
        Assert.Equal("abc", fx.Field.Text);
    }

    [Fact]
    public void MaxLengthCountsGraphemesNotBytesOrCodepoints()
    {
        FieldBed fx = new FieldBed();
        fx.Field.MaxLength = 2;

        // Three 2-byte 'e acute'.
        _ = fx.D.InjectText("ééé");
        Assert.Equal("éé", fx.Field.Text);

        FieldBed combining = new FieldBed();
        combining.Field.MaxLength = 2;

        // 'e' and a combining acute, three times.
        _ = combining.D.InjectText("ééé");
        Assert.Equal("éé", combining.Field.Text);
    }

    // === Mouse selection ===

    [Fact]
    public void ADoubleClickSelectsTheWordUnderThePointer()
    {
        // Words at 0-3, 4-7, 8-11 (6px a byte).
        FieldBed fx = new FieldBed("foo bar baz");

        // Two presses at the same spot with no time between: a double click, inside "bar".
        // About byte 5.
        Float2 pos = new Float2((5.0f * 6.0f) + 3.0f, 12.0f);
        _ = fx.D.InjectMouseDown(pos, MouseButton.Left);
        _ = fx.D.InjectMouseUp(pos, MouseButton.Left);
        _ = fx.D.InjectMouseDown(pos, MouseButton.Left);
        Assert.Equal("bar", fx.Field.SelectedText);
    }

    [Fact]
    public void DraggingThePointerExtendsTheSelection()
    {
        FieldBed fx = new FieldBed("hello");

        // Pressed at the start, moved right to about offset 3, released.
        _ = fx.D.InjectMouseDown(new Float2(0.0f, 12.0f), MouseButton.Left);
        Assert.False(fx.Field.HasSelection);

        // Captured by the pressed field.
        _ = fx.D.InjectMouseMove(new Float2(3.0f * 6.0f, 12.0f));
        Assert.True(fx.Field.HasSelection);
        Assert.Equal("hel", fx.Field.SelectedText);
        _ = fx.D.InjectMouseUp(new Float2(3.0f * 6.0f, 12.0f), MouseButton.Left);

        // A move after the release no longer extends it.
        _ = fx.D.InjectMouseMove(new Float2(5.0f * 6.0f, 12.0f));
        Assert.Equal("hel", fx.Field.SelectedText);
    }

    [Fact]
    public void ShiftClickExtendsTheSelectionFromTheCaret()
    {
        FieldBed fx = new FieldBed("hello");

        // After 'h'.
        fx.Field.Caret = 1;
        _ = fx.D.InjectMouseDown(new Float2(4.0f * 6.0f, 12.0f), MouseButton.Left,
            Events.KeyModShift);

        Assert.True(fx.Field.HasSelection);
        Assert.Equal("ell", fx.Field.SelectedText);
    }

    [Fact]
    public void ARightPressKeepsTheCaretAndTheSelection()
    {
        FieldBed fx = new FieldBed("hello");
        fx.Field.Caret = 1;
        _ = fx.D.InjectMouseDown(new Float2(4.0f * 6.0f, 12.0f), MouseButton.Left,
            Events.KeyModShift);

        _ = fx.D.InjectMouseUp(new Float2(4.0f * 6.0f, 12.0f), MouseButton.Left);
        Assert.Equal("ell", fx.Field.SelectedText);

        // Where a context menu opens.
        _ = fx.D.InjectMouseDown(new Float2(0.0f, 12.0f), MouseButton.Right);
        _ = fx.D.InjectMouseUp(new Float2(0.0f, 12.0f), MouseButton.Right);
        Assert.Equal("ell", fx.Field.SelectedText);
        Assert.Equal(4, fx.Field.Caret);

        // And no drag-select began.
        _ = fx.D.InjectMouseMove(new Float2(2.0f * 6.0f, 12.0f));
        Assert.Equal("ell", fx.Field.SelectedText);
    }

    [Fact]
    public void WhatItShowsIsCutAtItsPaddingNotDrawnPastItsBox()
    {
        // 16 bytes at 6px is 96 wide, in a content box of 52 (60 less 4 each side): the selection
        // drawn behind the whole value is clipped to the content box, with room for a caret.
        CachedFont cf = new CachedFont(new MockFont(), null!);
        SceneRoot root = SceneFixtures.NewScene(200.0f, 100.0f);
        TextField f = new TextField
        {
            Font = cf,
            Padding = new Thickness(4.0f, 0.0f),
            Size = new Float2(60.0f, 24.0f),
            Text = "abcdefghijklmnop",
        };

        root.AddChild(f);
        root.UpdateLayout();
        f.RequestFocus();
        f.SelectAll();

        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas);
        f.Draw(dc);
        Assert.NotEmpty(canvas.GetBatch().Commands);
        foreach (VGCommand cmd in canvas.GetBatch().Commands)
        {
            Assert.True(cmd.ClipRect.X >= 4.0f - 0.01f);
            Assert.True(cmd.ClipRect.X + cmd.ClipRect.Width <= 56.0f + 1.5f + 0.01f);
        }
    }

    // === The editing model's keys and rules ===

    [Fact]
    public void TheEditingKeysAreCommandsWordMovesUndoAndABindingThatOverridesOne()
    {
        FieldBed fx = new FieldBed("one two three");
        _ = fx.D.InjectKeyDown(Key(KeyCode.Left), Events.KeyModCtrl);

        // Before "three".
        Assert.Equal(8, fx.Field.Caret);
        _ = fx.D.InjectKeyDown(Key(KeyCode.Backspace), Events.KeyModCtrl);
        Assert.Equal("one three", fx.Field.Text);
        _ = fx.D.InjectKeyDown(Key(KeyCode.Z), Events.KeyModCtrl);
        Assert.Equal("one two three", fx.Field.Text);
        _ = fx.D.InjectKeyDown(Key(KeyCode.Y), Events.KeyModCtrl);
        Assert.Equal("one three", fx.Field.Text);

        // A screen unbinds Ctrl+A in fields: the keystroke does nothing there now.
        fx.Field.Caret = 0;
        Assert.True(fx.Root.Context.Keymap.Bind("ctrl-a", "", "textinput"));
        _ = fx.D.InjectKeyDown(Key(KeyCode.A), Events.KeyModCtrl);
        Assert.False(fx.Field.HasSelection);

        // A menu runs the command by its name along the focus path all the same.
        Assert.True(fx.Root.RunCommand("text.select-all"));
        Assert.Equal("one three", fx.Field.SelectedText);
        Assert.True(fx.Root.IsCommandAvailable("text.paste"));
    }

    [Fact]
    public void TypingKeysAreTheFieldsUpAndDownStillMoveFocus()
    {
        FieldBed fx = new FieldBed("ab");
        Button below = new Button
        {
            Position = new Float2(0.0f, 50.0f),
            Size = new Float2(100.0f, 24.0f),
        };

        fx.Root.AddChild(below);
        fx.Root.UpdateLayout();

        // Taken: no activation, the text comes as text input.
        Assert.True(fx.D.InjectKeyDown(Key(KeyCode.Space)));
        Assert.True(fx.Field.IsFocused);
        _ = fx.D.InjectKeyDown(Key(KeyCode.Down));
        Assert.True(below.IsFocused);
    }

    [Fact]
    public void AReadOnlyFieldTakesNoEditsFromKeysTypingOrPasteAndStillCopies()
    {
        TestClipboard clip = new TestClipboard();
        clip.SetText("pasted");
        FieldBed fx = new FieldBed("fixed");
        fx.D.Clipboard = clip;
        fx.Field.IsReadOnly = true;
        _ = fx.D.InjectText("x");
        _ = fx.D.InjectKeyDown(Key(KeyCode.Backspace));
        _ = fx.D.InjectKeyDown(Key(KeyCode.V), Events.KeyModCtrl);
        Assert.Equal("fixed", fx.Field.Text);
        fx.Field.SelectAll();
        _ = fx.D.InjectKeyDown(Key(KeyCode.X), Events.KeyModCtrl);
        Assert.Equal("fixed", clip.Text);
        Assert.Equal("fixed", fx.Field.Text);
    }

    [Fact]
    public void AnInputFilterLetsInOnlyWhatItAccepts()
    {
        FieldBed fx = new FieldBed();
        fx.Field.SetInputFilter(InputFilter.Digits());
        _ = fx.D.InjectText("a1b2");
        Assert.Equal("12", fx.Field.Text);
    }

    [Fact]
    public void ALongValueScrollsToKeepTheCaretInView()
    {
        // 200 wide, 6px a byte: 33 characters fit.
        FieldBed fx = new FieldBed();

        // 40: 240px.
        _ = fx.D.InjectText("0123456789012345678901234567890123456789");
        Assert.True(fx.Field.ScrollX > 0.0f);
        Assert.True(Near(fx.Field.ScrollX, 240.0f - (200.0f - 1.5f)));
        _ = fx.D.InjectKeyDown(Key(KeyCode.Home));
        Assert.True(Near(fx.Field.ScrollX, 0.0f));

        // A click maps through the scroll: at the right edge after End, the caret is near the end.
        _ = fx.D.InjectKeyDown(Key(KeyCode.End));
        _ = fx.D.InjectMouseDown(new Float2(199.0f, 12.0f), MouseButton.Left);
        Assert.True(fx.Field.Caret >= 39);
    }

    [Fact]
    public void AShortLineSitsWhereItsAlignmentPutsItStartBeingTheRightInRightToLeft()
    {
        // 200 wide, 6px a byte: "abcd" is 24px; the view is 198.5 (the caret's width kept clear).
        static Float2 At(TextField f, float x) => f.ConvertToRootSpace(new Float2(x, 12.0f));

        {
            FieldBed fx = new FieldBed("abcd");
            fx.Root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
            fx.Root.UpdateLayout();

            // Against the right edge: the line spans 174.5 to 198.5.
            _ = fx.D.InjectMouseDown(At(fx.Field, 183.0f), MouseButton.Left);
            _ = fx.D.InjectMouseUp(At(fx.Field, 183.0f), MouseButton.Left);

            // Just past the a.
            Assert.Equal(1, fx.Field.Caret);
            _ = fx.D.InjectMouseDown(At(fx.Field, 20.0f), MouseButton.Left);
            _ = fx.D.InjectMouseUp(At(fx.Field, 20.0f), MouseButton.Left);

            // Left of this left-to-right run: its start.
            Assert.Equal(0, fx.Field.Caret);
        }

        {
            FieldBed fx = new FieldBed("abcd");
            fx.Field.SetTextAlignment(TextHAlign.End, TextVAlign.Middle);
            fx.Root.UpdateLayout();
            _ = fx.D.InjectMouseDown(At(fx.Field, 183.0f), MouseButton.Left);
            _ = fx.D.InjectMouseUp(At(fx.Field, 183.0f), MouseButton.Left);
            Assert.Equal(1, fx.Field.Caret);

            // 87.25 to 111.25.
            fx.Field.SetTextAlignment(TextHAlign.Center, TextVAlign.Middle);
            _ = fx.D.InjectMouseDown(At(fx.Field, 99.0f), MouseButton.Left);
            _ = fx.D.InjectMouseUp(At(fx.Field, 99.0f), MouseButton.Left);
            Assert.Equal(2, fx.Field.Caret);
        }
    }

    [Fact]
    public void ALongRightToLeftLineRestsOnItsStartTheRightAndScrollsFromThere()
    {
        FieldBed fx = new FieldBed();
        fx.Root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        fx.Root.UpdateLayout();

        // 240px.
        _ = fx.D.InjectText("0123456789012345678901234567890123456789");

        // The caret at the end of this left-to-right run, its right: the right part shows.
        Assert.True(Near(fx.Field.ScrollX, 0.0f));

        // The run's start, its left: scrolled from the right.
        _ = fx.D.InjectKeyDown(Key(KeyCode.Home));
        Assert.True(Near(fx.Field.ScrollX, 240.0f - (200.0f - 1.5f)));
    }

    [Fact]
    public void APasswordShowsAMaskKeepsCaretsOnItsCharactersAndLetsNothingOut()
    {
        TestClipboard clip = new TestClipboard();
        FieldBed fx = new FieldBed();
        fx.D.Clipboard = clip;
        fx.Field.IsPassword = true;
        _ = fx.D.InjectText("sécret");
        Assert.Equal("sécret", fx.Field.Text);

        // A press after the third mark (6px a code unit, one unit a bullet: 6 a character, where
        // the Beef's UTF-8 bullet was three bytes and so 18).
        _ = fx.D.InjectMouseDown(new Float2((3.0f * 6.0f) + 1.0f, 12.0f), MouseButton.Left);

        // After "sec": one code unit each, the Beef's 4 bytes.
        Assert.Equal(3, fx.Field.Caret);
        fx.Field.SelectAll();
        _ = fx.D.InjectKeyDown(Key(KeyCode.C), Events.KeyModCtrl);
        _ = fx.D.InjectKeyDown(Key(KeyCode.X), Events.KeyModCtrl);
        Assert.False(clip.HasText);
        Assert.Equal("sécret", fx.Field.Text);
    }

    [Fact]
    public void AnIMEsCompositionShowsInPlaceOfTheSelectionUntilItCommitsAsText()
    {
        FieldBed fx = new FieldBed("ab cd");

        // After "ab ".
        fx.Field.Caret = 3;
        int inputs = 0;
        fx.Field.SetOnTextChanging(_ => ++inputs);
        Assert.True(fx.D.InjectComposition("xyz", 2));

        // Not the value yet.
        Assert.Equal("ab cd", fx.Field.Text);
        Assert.Equal(0, inputs);

        // It types where the composition is, the caret two characters into it (6px a byte).
        Assert.True(fx.D.GetTextInputArea(out Rect area, out float caretX));
        Assert.True(Near(area.X, 18.0f));
        Assert.True(Near(area.Width, 18.0f));
        Assert.True(Near(caretX, 12.0f));

        // Ended.
        _ = fx.D.InjectComposition("", 0);

        // Committed.
        _ = fx.D.InjectText("XY");
        Assert.Equal("ab XYcd", fx.Field.Text);
        Assert.Equal(1, inputs);

        // Over a selection, the committed text replaces it; leaving drops an unfinished one.
        fx.Field.SelectAll();
        _ = fx.D.InjectComposition("q", 1);
        fx.Field.ReleaseFocus();
        Assert.Equal("ab XYcd", fx.Field.Text);
    }

    [Fact]
    public void NotFocusedALineTooLongForTheFieldRestsOnItsStart()
    {
        FieldBed fx = new FieldBed();

        // 240px in 200.
        _ = fx.D.InjectText("0123456789012345678901234567890123456789");

        // Focused: the caret, at the end, in view.
        Assert.True(fx.Field.ScrollX > 0.0f);
        fx.Field.ReleaseFocus();

        // Left: its start shows.
        Assert.True(Near(fx.Field.ScrollX, 0.0f));

        // Set while not focused (a value shown by code): its start too.
        TextField other = new TextField
        {
            Size = new Float2(60.0f, 24.0f),
            Font = fx.Font,
        };

        fx.Root.AddChild(other);
        other.Text = "-9.81234567";
        fx.Root.UpdateLayout();
        Assert.True(Near(other.ScrollX, 0.0f));
    }
}
