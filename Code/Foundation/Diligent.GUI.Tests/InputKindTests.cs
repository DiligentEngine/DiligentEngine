using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Xunit;
using GuiInputKind = Diligent.GUI.InputKind;

namespace Diligent.GUI.Tests;

// The input kind: what drives the GUI now (the pointer, the keys, a pad), from what reaches it or a
// host's word; the focus ring, the cursor and a sheet's @media (input: ...) follow it.

/// A GUI with a focused button.
internal sealed class KindBed
{
    public KindBed()
    {
        Root = SceneFixtures.NewScene(400.0f, 300.0f);
        Focused = new Button
        {
            Size = new Float2(80.0f, 30.0f),
        };

        Root.AddChild(Focused);
        _ = Root.UpdateLayout();
        D.FocusNode = Focused;
    }

    public SceneRoot Root { get; }

    public Button Focused { get; }

    public EventDispatcher D => Root.EventDispatcher;

    /// A press and its release at `at`.
    public void Click(Float2 at)
    {
        _ = D.InjectMouseDown(at, MouseButton.Left);
        _ = D.InjectMouseUp(at, MouseButton.Left);
    }

    /// A press and its release on the backdrop.
    public void Click() => Click(new Float2(300.0f, 200.0f));
}

/// The input kind, what follows it, and how a sheet reads it.
///
/// ALL FIVE CASES OF THE BEEF SUITE.
public class InputKindTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    [Fact]
    public void TheKeysUntilThePointerIsUsedAPressAKeyAPadButtonAndAPadDirectionEachSayTheirs()
    {
        KindBed bed = new KindBed();
        Assert.Equal(GuiInputKind.Keyboard, bed.D.InputKind);
        Assert.True(bed.Focused.FocusVisible);
        bed.Click();
        Assert.Equal(GuiInputKind.Pointer, bed.D.InputKind);
        bed.D.FocusNode = bed.Focused;

        // The ring hides under the pointer.
        Assert.False(bed.Focused.FocusVisible);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Tab);
        Assert.Equal(GuiInputKind.Keyboard, bed.D.InputKind);
        bed.D.InjectPadButton(PadButton.West);
        Assert.Equal(GuiInputKind.Pad, bed.D.InputKind);

        // A pad drives as the keys do.
        Assert.True(bed.D.IsUsingKeyboard);
        bed.Click();
        bed.D.PressDirection(NavDirection.Down);
        bed.D.ReleaseDirection(NavDirection.Down);
        Assert.Equal(GuiInputKind.Pad, bed.D.InputKind);
        Assert.True(bed.Focused.FocusVisible);
    }

    [Fact]
    public void ThePadsEastStandingInForEscapeIsStillThePad()
    {
        KindBed bed = new KindBed();

        // Nothing takes it as back.
        _ = bed.Root.Context.Keymap.Bind("pad-east", "");
        bed.D.InjectPadButton(PadButton.East);
        Assert.Equal(GuiInputKind.Pad, bed.D.InputKind);
    }

    [Fact]
    public void AHostsWordSetsItTheRootHearsEachChangeOnceAndABindingFollowsIt()
    {
        KindBed bed = new KindBed();
        List<GuiInputKind> heard = [];
        _ = bed.Root.AddEventListener(
            EventType.InputKindChanged, e => heard.Add(bed.Root.EventDispatcher.InputKind));

        StringBuilder shown = new StringBuilder();
        EventDispatcher dispatcher = bed.D;
        _ = bed.Focused.Bind(() =>
        {
            _ = shown.Clear();
            _ = shown.Append(Events.InputKindName(dispatcher.ObserveInputKind()));
        });

        bed.Root.Context.Update(TimeSpan.Zero);
        Assert.Equal("keyboard", shown.ToString());

        // A stick pushed, which reaches no widget.
        bed.D.InputKind = GuiInputKind.Pad;
        bed.D.InputKind = GuiInputKind.Pad;
        bed.Root.Context.Update(TimeSpan.Zero);
        Assert.Equal("pad", shown.ToString());

        // A mouse moved.
        bed.D.InputKind = GuiInputKind.Pointer;
        Assert.Equal(2, heard.Count);
        Assert.Equal(GuiInputKind.Pad, heard[0]);
        Assert.Equal(GuiInputKind.Pointer, heard[1]);
        Assert.False(bed.Focused.FocusVisible);
    }

    [Fact]
    public void APadHidesTheCursorThePointerBringsItBackCursorNoneHidesItAnywhere()
    {
        KindBed bed = new KindBed();
        bed.Focused.Cursor = Cursor.Pointer;
        _ = bed.D.InjectMouseMove(new Float2(10.0f, 10.0f));
        Assert.Equal(Cursor.Pointer, bed.D.Cursor);
        bed.D.InputKind = GuiInputKind.Pad;
        Assert.Equal(Cursor.None, bed.D.Cursor);
        bed.D.InputKind = GuiInputKind.Pointer;
        Assert.Equal(Cursor.Pointer, bed.D.Cursor);
        Assert.Equal(Cursor.None, Events.CursorNamed("none"));
        Assert.Equal("none", Events.CursorName(Cursor.None));
        bed.Focused.CursorName = "none";
        Assert.Equal(Cursor.None, bed.D.Cursor);
    }

    [Fact]
    public void ASheetReadsItAsMediaInputRestylingWhenItChanges()
    {
        KindBed bed = new KindBed();
        bed.Focused.AddClass("hint");
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(
            styles,
            ".hint { opacity: 1; } @media (input: pad) { .hint { opacity: 0.25; } }"
            + " @media (input: pointer) { .hint { opacity: 0.5; } }");

        void Frame()
        {
            styles.MediaContext = bed.Root.MediaContext;
            styles.ApplyTree(bed.Root);
        }

        Frame();

        // The keys: neither.
        Assert.True(Near(bed.Focused.Alpha, 1.0f));
        bed.D.InputKind = GuiInputKind.Pad;
        Frame();
        Assert.True(Near(bed.Focused.Alpha, 0.25f));
        bed.D.InputKind = GuiInputKind.Pointer;
        Frame();
        Assert.True(Near(bed.Focused.Alpha, 0.5f));
        MediaContext keys = new MediaContext(100.0f, 100.0f, 96.0f)
        {
            Input = GuiInputKind.Keyboard,
        };

        Assert.True(new MediaQuery("(input: keyboard)").Evaluate(keys));

        // A value it does not know matches nothing.
        Assert.False(new MediaQuery("(input: mouse)").Evaluate(new MediaContext()));
    }
}
