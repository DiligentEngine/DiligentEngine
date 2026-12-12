using System;
using Diligent.Editor.Core;
using Diligent.GUI;

namespace Diligent.Editor.App;

// ShortcutCaptureButton: a button that shows a chord and, once clicked, takes the next key the user
// presses as the new one, with the modifiers held. While it waits its focus captures every key
// (Node.CapturesAllKeys), so no binding runs the chord instead. Escape cancels the capture,
// Backspace or Delete chooses "no shortcut", a modifier alone is not a chord, and losing focus
// cancels. What Preferences > Shortcuts puts in every row.

[GuiReflect]
public partial class ShortcutCaptureButton : Button
{
    /// Told the chord the user chose.
    private System.Action<EditorShortcut>? m_onChosen;

    public ShortcutCaptureButton()
    {
        AddClass("shortcut-capture");
        ShowChord();
        SetOnClick(BeginCapture);
    }

    public EditorShortcut Chord { get; private set; } = new EditorShortcut();

    public bool IsCapturing { get; private set; }

    /// Told the chord the user chose (unset: no shortcut); the button shows it.
    public void SetOnChordChosen(System.Action<EditorShortcut>? chosen) => m_onChosen = chosen;

    /// Shows a chord set from outside (Reset showing the default) and ends a capture.
    public void SetChord(EditorShortcut chord)
    {
        Chord = chord;
        StopCapture();
        ShowChord();
    }

    public void BeginCapture()
    {
        if (IsCapturing)
        {
            return;
        }

        IsCapturing = true;
        AddClass("capturing");
        Text = "Press the keys (Esc cancels, Del clears)";
        RequestFocus();
        CapturesAllKeys = true;
    }

    public void CancelCapture()
    {
        if (!IsCapturing)
        {
            return;
        }

        StopCapture();
        ShowChord();
    }

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (!IsCapturing)
        {
            // Return or Space click it (the dispatcher's activation), which begins a capture.
            base.OnKeyDown(e);
            return;
        }

        e.Handled = true;
        KeyCode key = (KeyCode)e.KeyCode;
        if ((key == KeyCode.Escape) && (e.Modifiers == 0))
        {
            CancelCapture();
        }
        else if (((key == KeyCode.Backspace) || (key == KeyCode.Delete)) && (e.Modifiers == 0))
        {
            Choose(new EditorShortcut());
        }
        else if ((key != KeyCode.Unknown) && (Events.ModifierOfKey(key) == Events.KeyModNone))
        {
            Choose(new EditorShortcut(new Keystroke(e.KeyCode,
                e.Modifiers & (Events.KeyModShift | Events.KeyModCtrl | Events.KeyModAlt
                    | Events.KeyModSuper), false)));
        }

        // A modifier alone, or a key the shell could not name, is no chord: it keeps waiting.
    }

    protected override void OnFocusLost()
    {
        CancelCapture();
        base.OnFocusLost();
    }

    private void StopCapture()
    {
        if (!IsCapturing)
        {
            return;
        }

        IsCapturing = false;
        RemoveClass("capturing");
        CapturesAllKeys = false;
    }

    private void Choose(EditorShortcut chord)
    {
        StopCapture();
        Chord = chord;
        ShowChord();
        m_onChosen?.Invoke(chord);
    }

    private void ShowChord()
    {
        string text = Chord.ToString();
        Text = (text.Length == 0) ? "Not set" : text;
    }
}
