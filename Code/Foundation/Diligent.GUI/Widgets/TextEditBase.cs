using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// What the text field and the text area share: the editing model, the keys that drive it, the
// caret and selection it draws, and the IME it hosts.
//
// EVERY EDITING KEY ARRIVES AS A COMMAND, not as a key. The widget declares the "textinput" key
// context and registers a handler for each editing command's NAME, so the keymap decides which
// keystroke means which edit; a screen can rebind them and a menu can show and run them like any
// other command. The constructor wires all of them in one loop over TextEditCommand.
//
// THE TEXT COLOUR DRIVES THE CARET, so a caret shows on any background a sheet picks without the
// sheet having to say so, and `::caret` or `::selection` can still override either.
//
// IT REPORTS AN EDIT AND A COMMIT SEPARATELY, as the web's inputs do: every edit is `input`, and a
// committed value is `change`, sent when focus leaves with a value other than the last committed
// one, or when the widget submits. Code setting the value reports NEITHER, and the setter also
// bails when the value it is given already matches, so a binding writing back what was just typed
// leaves the caret where it is.
//
// A COMPOSITION IS NOT IN THE MODEL. An IME's uncommitted text is held beside the value and drawn
// over the selection it will replace, so the model's history never sees a half-typed word; it
// enters as typed text when the IME commits.
//
// THE CONTEXT MENU IS NOT PORTED YET. OnContextMenu, its items and the ContextMenu property need
// Menu, which is not ported; the same deferral is already recorded for UIWidget. Everything else
// in this class is here, and TextEditBase.bf stays until the menu lands.

[GuiReflect]
public abstract partial class TextEditBase : UIWidget
{
    protected const float CaretWidth = 1.5f;

    /// Seconds per on/off half-cycle.
    private const double BlinkPeriod = 0.5;

    private const string Bullet = "•";
    private const string MiddleDot = "·";

    private readonly TextEditModel m_model = new TextEditModel();

    /// The value last reported as changed.
    private string m_committed = string.Empty;

    /// An IME's text not yet committed.
    private string m_composition = string.Empty;

    /// Its caret, in characters.
    private int m_compositionCursor;

    /// What it shows: its value, or its mask.
    private readonly Text m_text = new Text();

    /// What bindings reading the text follow.
    private readonly Observable m_textChanged = new Observable();

    private string m_placeholder = string.Empty;

    /// Placeholder renderer; it shares the widget's font.
    private readonly Text m_hintText = new Text();

    private Color m_placeholderColor = new Color(0.55f, 0.58f, 0.62f, 1.0f);
    private Color m_caretColor = new Color(0.90f, 0.92f, 0.95f, 1.0f);
    private Color m_selectionColor = new Color(0.25f, 0.45f, 0.85f, 0.60f);

    private TextCallback? m_onTextChanging;
    private TextCallback? m_onTextChanged;
    private TextCallback? m_onSubmit;

    /// Drag-select in progress, with the pointer captured.
    private bool m_selecting;

    private readonly ShownCaretPlaces m_places;

    /// A line's share of a range, reused each draw.
    private readonly List<Float2> m_rangeBoxes = [];

    // Blink state, advanced by Update, and the model's clock.
    private bool m_caretVisible = true;
    private double m_blinkAccum;
    private double m_clock;

    /// A blink tick is running.
    private bool m_blinking;

    private bool m_placeholderShown;

    /// A mark for each character of a password.
    private string m_mask = Bullet;

    protected TextEditBase()
    {
        m_places = new ShownCaretPlaces(this);
        TabFocusable = true;
        KeyContext = "textinput";

        // Left and Right move across what it SHOWS, not what it holds.
        m_model.SetCaretPlaces(m_places);
        m_text.SetAlignment(TextHAlign.Start, TextVAlign.Top);
        m_hintText.SetAlignment(TextHAlign.Start, TextVAlign.Top);

        using (new Node.StyleWriteScope(this))
        {
            // `text-align` from the start, which a sheet changes.
            SetTextAlignment(TextHAlign.Start, TextVAlign.Top);
        }

        m_hintText.Color = m_placeholderColor;

        // Each editing command, by the name the keymap binds, runs on its model.
        for (int i = 0; i < (int)TextEditCommand.Count; i++)
        {
            TextEditCommand command = (TextEditCommand)i;
            OnCommand(TextEditModel.CommandName(command),
                (ref CommandEvent e) => RunEdit(command));
        }
    }

    /// The text, a read of which a binding records. Set from code the caret goes to its end and
    /// the history goes; it is the committed value now, and reports no edit. See the file comment.
    [GuiProperty("text", GuiPropertyFlags.TwoWay, "value")]
    public string Text
    {
        get
        {
            m_textChanged.Track();
            return m_model.Text;
        }

        set
        {
            if (value == m_model.Text)
            {
                // A binding writing back what was typed keeps the caret where it is.
                return;
            }

            m_model.Text = value;
            m_committed = value;
            Synced();
            m_textChanged.Notify();
        }
    }

    /// The editing model under it: its history, its rules.
    public TextEditModel Model => m_model;

    /// Byte offset of the caret, always on a grapheme boundary.
    public int Caret
    {
        get => m_model.Caret;
        set
        {
            m_model.SetCaret(value);
            CaretMoved();
        }
    }

    /// Each edit, with the text after it: the `input` event.
    public void SetOnTextChanging(TextCallback? callback) => m_onTextChanging = callback;

    /// A committed value: a submit, or focus leaving with a new one. The `change` event.
    public void SetOnTextChanged(TextCallback? callback) => m_onTextChanged = callback;

    /// A submit, after the value commits: the `submit` event.
    public void SetOnSubmit(TextCallback? callback) => m_onSubmit = callback;

    public bool HasSelection => m_model.HasSelection;

    public int SelectionStart => m_model.Selection.Start;

    public int SelectionEnd => m_model.Selection.End;

    public string SelectedText => m_model.SelectedText;

    public void SelectAll()
    {
        m_model.SelectAll();
        CaretMoved();
    }

    public void ClearSelection()
    {
        m_model.SetCaret(m_model.Caret);
        CaretMoved();
    }

    /// Hint text shown, dimmed, while the value is empty.
    [GuiProperty("placeholder", GuiPropertyFlags.Translatable, "description")]
    public string Placeholder
    {
        get => m_placeholder;
        set
        {
            m_placeholder = value;
            m_hintText.SetString(m_placeholder);
            SyncPlaceholderShown();
            Invalidate();
        }
    }

    public Color PlaceholderColor
    {
        get => m_placeholderColor;
        set
        {
            m_placeholderColor = value;
            m_hintText.Color = value;
            Invalidate();
        }
    }

    /// A read-only one shows, selects and copies its value but takes no edits: CSS's
    /// `:read-only`, where an editable one is `:read-write`.
    [GuiProperty("read-only")]
    public bool IsReadOnly
    {
        get => m_model.ReadOnly;
        set
        {
            if (value == m_model.ReadOnly)
            {
                return;
            }

            m_model.ReadOnly = value;
            MarkStyleStateDirty(StateReadOnly | StateReadWrite);
            Invalidate();
        }
    }

    public override uint WidgetStateFlags =>
        (IsReadOnly ? WidgetStates.None : WidgetStates.Editable)
        | (m_placeholderShown ? WidgetStates.PlaceholderShown : WidgetStates.None);

    /// The most graphemes it holds, 0 being no limit; what does not fit is cut.
    [GuiProperty("max-length")]
    public int MaxLength
    {
        get => m_model.MaxLength;
        set => m_model.MaxLength = value;
    }

    /// What it lets in, typed or pasted.
    public void SetInputFilter(InputFilter? filter) => m_model.SetFilter(filter);

    /// The filter by name, as markup and sheets give it: "none", "digits" or "hex-digits".
    [GuiProperty("input-filter")]
    public string InputFilterName
    {
        get => m_model.Filter.Mode switch
        {
            InputFilterMode.Digits => "digits",
            InputFilterMode.HexDigits => "hex-digits",
            InputFilterMode.Custom => "custom",
            _ => "none",
        };

        set
        {
            ReadOnlySpan<char> n = ParseUtil.Trim(value);
            InputFilter filter = new InputFilter
            {
                Mode = n.Equals("digits", StringComparison.Ordinal)
                    ? InputFilterMode.Digits
                    : (n.Equals("hex-digits", StringComparison.Ordinal)
                        ? InputFilterMode.HexDigits
                        : InputFilterMode.None),
            };
            SetInputFilter(filter);
        }
    }

    /// An enabled one wants platform text input while focused, so the bridge enables the
    /// window's IME accordingly.
    public override bool WantsTextInput => IsTreeEnabled;

    /// A masked field, such as a password: the platform's IME composes nothing in it.
    public override bool IsTextInputSecret => IsMasked;

    /// The caret and the selection are parts a sheet can style. See the file comment on colour.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("caret");
        outParts.Add("selection");
    }

    public Color CaretColor
    {
        get => m_caretColor;
        set
        {
            m_caretColor = value;
            Invalidate();
        }
    }

    public Color SelectionColor
    {
        get => m_selectionColor;
        set
        {
            m_selectionColor = value;
            Invalidate();
        }
    }

    /// Whether the caret shows now: focused, and in the visible half of its blink.
    public bool IsCaretShown => IsFocused && m_caretVisible;

    /// Advances the caret's blink and the model's clock. A focused one in a GUI drives it itself,
    /// on its root's clock; one in no GUI shows a steady caret unless its owner calls this.
    public void Update(double deltaSeconds)
    {
        m_clock += deltaSeconds;
        m_model.Time = m_clock;
        if (!IsFocused)
        {
            return;
        }

        m_blinkAccum += deltaSeconds;
        if (m_blinkAccum >= BlinkPeriod)
        {
            m_blinkAccum -= BlinkPeriod;
            m_caretVisible = !m_caretVisible;
            Invalidate();
        }
    }

}

/// Told some text: an edit, a committed value, or a submit. The Beef wrote the shape at each of
/// the three sites as an anonymous delegate type; one name serves all three here because all
/// three really are the same question asked at different moments.
public delegate void TextCallback(ReadOnlySpan<char> text);
