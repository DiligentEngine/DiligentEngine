using System;
using System.Text;
using Diligent.GUI;

namespace Diligent.Editor.Input;

// A binding's input on the grid (hint "inputCode": a key, a mouse button, a gamepad's button or
// stick): a key capture showing the input it is, which, clicked, listens for the next one pressed on
// any device the action takes. The page listens (it reads the devices each frame); while it does the
// button reads so and its focus takes every key, so no shortcut runs the key pressed. Escape is an
// input a game binds, so it does not cancel: clicking again does, or the focus leaving.

/// What the capture editor asks of its page, by the row's path. One unset does nothing.
public sealed class InputCaptureServices
{
    /// The input the row holds, as the page names it ("W", "Gamepad A", "Left Stick"), appended.
    public System.Action<string, StringBuilder>? Describe { get; set; }

    /// Listens for the row's input, or (listening already) stops.
    public System.Action<string>? Toggle { get; set; }

    /// Whether the page listens for the row's input now.
    public Func<string, bool>? Listening { get; set; }

    /// Stops listening (the focus left the row's button).
    public System.Action? Cancel { get; set; }
}

public sealed class InputCaptureEditor : SingleControlEditor
{
    public const string ListeningText = "Press an input...";

    /// The page's; it outlives the editor.
    private readonly InputCaptureServices m_services;

    private readonly CaptureButton m_button;

    /// The objects' inputs differ.
    private bool m_mixed;

    /// `services` is borrowed and outlives it.
    public InputCaptureEditor(InputCaptureServices services)
    {
        m_services = services;
        AddClass("input-capture");
        m_button = new CaptureButton(this);
        m_button.AddClass("key-capture");
        m_button.SetOnClick(() =>
        {
            m_services.Toggle?.Invoke(Path);
            Show();
        });

        Hold(m_button);
    }

    public Button Button => m_button;

    public bool IsListening => (m_services.Listening != null) && m_services.Listening(Path);

    /// The editor for every input row `registry` shows; `services` outlives it.
    public static void Register(PropertyEditorRegistry registry, InputCaptureServices services)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.RegisterHint(InputMapRows.InputCodeHint,
            () => new InputCaptureEditor(services));
    }

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        m_mixed = value.Mixed;
        Show();
    }

    // The button as the listen stands: it says so and takes every key while it listens. The editor
    // shows itself when it starts or stops one, not the grid: a refresh of the rows could take its
    // focus, and its focus leaving stops the listen.
    private void Show()
    {
        bool listening = IsListening;
        if (listening)
        {
            m_button.Text = ListeningText;
        }
        else if (m_mixed)
        {
            m_button.Text = Toolkit.MixedValueText();
        }
        else
        {
            StringBuilder described = new StringBuilder();
            m_services.Describe?.Invoke(Path, described);
            m_button.Text = described.ToString();
        }

        if (listening)
        {
            m_button.AddClass("capturing");
        }
        else
        {
            m_button.RemoveClass("capturing");
        }

        // While it listens its focus takes every key (none runs a shortcut instead).
        m_button.CapturesAllKeys = listening;
        if (listening)
        {
            m_button.FocusElement();
        }

        m_button.Enabled = !IsReadOnly;
        m_button.Tooltip = listening
            ? "Press the input to bind (click again to stop)"
            : "Click, then press the input to bind";
    }

    // The button: its focus leaving stops a listen.
    private sealed class CaptureButton : Button
    {
        private readonly InputCaptureEditor m_owner;

        internal CaptureButton(InputCaptureEditor owner) => m_owner = owner;

        // The press is the button's: the grid's row would take the focus on it, and the focus
        // leaving would stop the listen before this click could.
        protected override void OnMouseDown(MouseEvent e)
        {
            ArgumentNullException.ThrowIfNull(e);

            if (e.Button == MouseButton.Left)
            {
                e.Handled = true;
            }

            base.OnMouseDown(e);
        }

        protected override void OnFocusLost()
        {
            if (m_owner.IsListening && (m_owner.m_services.Cancel != null))
            {
                m_owner.m_services.Cancel();
                m_owner.Show();
            }

            base.OnFocusLost();
        }
    }
}
