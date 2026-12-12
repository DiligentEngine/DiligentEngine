using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.GUI;
using Xunit;
using Button = Diligent.GUI.Button;
using KeyCode = Diligent.GUI.KeyCode;

namespace Diligent.Editor.App.Tests;

/// The chord capture button: a click begins a capture, its focus taking every key; the next key
/// not a modifier is the chord, with the modifiers held; Escape cancels, Delete chooses none, a
/// modifier alone keeps waiting, and losing focus cancels. A chord a binding holds goes to the
/// button while it waits, not to the binding.
public class ShortcutCaptureTests
{
    [Fact]
    public void ClickPressChosenWithTheCancelClearModifierAloneAndFocusLostRules()
    {
        SceneRoot root = GuiFixtures.NewScene(400.0f, 300.0f);
        EventDispatcher d = root.EventDispatcher;

        ShortcutCaptureButton button = new ShortcutCaptureButton();
        Button other = new Button();
        root.AddChild(button);
        root.AddChild(other);

        button.SetChord(EditorShortcut.Of("ctrl-s"));
        Assert.Equal(EditorShortcut.Of("ctrl-s").ToString(), button.Text);
        Assert.False(button.IsCapturing);

        List<EditorShortcut> chosen = [];
        button.SetOnChordChosen(chosen.Add);

        // A binding of the keys the user will press: while the button waits, it does not run.
        int bound = 0;
        Assert.True(root.Context.Keymap.Bind("ctrl-shift-k", "test.bound"));
        _ = root.OnCommand("test.bound", (ref CommandEvent command) => bound++);

        // A click (or Return): it waits.
        Assert.True(button.HandleActivate());
        Assert.True(button.IsCapturing);
        Assert.True(button.IsFocused);
        Assert.True(button.CapturesAllKeys);
        Assert.True(button.HasClass("capturing"));

        // A modifier alone.
        _ = d.InjectKeyDown((uint)KeyCode.LeftCtrl, Events.KeyModCtrl);
        Assert.True(button.IsCapturing);
        Assert.Empty(chosen);

        // A key the shell could not name.
        _ = d.InjectKeyDown((uint)KeyCode.Unknown, Events.KeyModCtrl);
        Assert.True(button.IsCapturing);
        Assert.Empty(chosen);

        _ = d.InjectKeyDown((uint)KeyCode.K, Events.KeyModCtrl | Events.KeyModShift);
        Assert.False(button.IsCapturing);
        Assert.False(button.CapturesAllKeys);
        Assert.Single(chosen);
        Assert.Equal(EditorShortcut.Of("ctrl-shift-k"), chosen[0]);

        // The button's, not the binding's.
        Assert.Equal(0, bound);
        Assert.Equal(EditorShortcut.Of("ctrl-shift-k").ToString(), button.Text);

        // Escape cancels: the chord stays, nothing chosen.
        Assert.True(button.HandleActivate());
        _ = d.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(button.IsCapturing);
        Assert.Single(chosen);
        Assert.Equal(EditorShortcut.Of("ctrl-shift-k"), button.Chord);
        Assert.Equal(EditorShortcut.Of("ctrl-shift-k").ToString(), button.Text);

        // Delete chooses none.
        Assert.True(button.HandleActivate());
        _ = d.InjectKeyDown((uint)KeyCode.Delete);
        Assert.Equal(2, chosen.Count);
        Assert.False(chosen[1].IsSet);
        Assert.False(button.Chord.IsSet);
        Assert.Equal("Not set", button.Text);

        // The focus leaving cancels; the keys are the GUI's again.
        Assert.True(button.HandleActivate());
        other.RequestFocus();
        Assert.False(button.IsCapturing);
        Assert.False(button.CapturesAllKeys);
        Assert.False(button.HasClass("capturing"));
        Assert.Equal("Not set", button.Text);
        _ = d.InjectKeyDown((uint)KeyCode.K, Events.KeyModCtrl | Events.KeyModShift);
        Assert.Equal(1, bound);
        Assert.Equal(2, chosen.Count);

        // SetChord shows a chord set from outside (Reset showing the default) and ends a capture.
        Assert.True(button.HandleActivate());
        button.SetChord(EditorShortcut.Of("ctrl-s"));
        Assert.False(button.IsCapturing);
        Assert.False(button.CapturesAllKeys);
        Assert.Equal(EditorShortcut.Of("ctrl-s").ToString(), button.Text);

        // Not chosen by the user.
        Assert.Equal(2, chosen.Count);
    }
}
