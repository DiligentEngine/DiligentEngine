using System;
using Diligent.Core;

namespace Diligent.GUI;

// EditableLabel: a label that becomes a field in place, a layer's name or a file's in a list. A
// double-click, or F2 while it is focused, edits it: a text field over its text, all of it
// selected. Return commits, as does focus leaving; Escape cancels. A multiline one (a comment)
// edits in a text area, where Return breaks a line and Ctrl+Return commits, its box growing and
// shrinking with the lines typed. Its field's context menu (cut, copy, paste) keeps it editing. A
// validator may refuse what was typed: Return then keeps it editing (the field marked
// `.invalid`), and focus leaving puts the old text back. A committed change reports `change`.

[GuiReflect(true)]
public partial class EditableLabel : Label
{
    // The field it edits in (its child).
    private TextEditBase? m_editor;

    private bool m_editing;
    private bool m_multiline;
    private Func<string, bool>? m_validator;
    private System.Action<string>? m_onCommitted;

    public EditableLabel()
    {
        Tag = "editablelabel";
        TabFocusable = true;
    }

    /// Whether it edits in a text area (Return breaks a line, Ctrl+Return commits) rather than a
    /// field; its text keeps its line breaks and wraps (white-space: pre-wrap, unless a sheet
    /// says), read from its top, where the text area puts it: a box shorter than its text cuts its
    /// end. Set while it is not editing.
    public bool IsMultiline
    {
        get => m_multiline;
        set
        {
            if ((value == m_multiline) || m_editing)
            {
                return;
            }

            m_multiline = value;
            using (new StyleWriteScope(this))
            {
                WhiteSpace = value ? TextWhiteSpace.PreWrap : TextWhiteSpace.Normal;
                SetTextAlignment(TextAlignH, value ? TextVAlign.Top : TextVAlign.Middle);
            }

            if (m_editor != null)
            {
                RemoveChild(m_editor);
                m_editor = null;
            }
        }
    }

    public bool IsEditing => m_editing;

    /// The field it edits in, a text area when multiline (null until it first edits).
    public TextEditBase? Editor => m_editor;

    /// Starts editing (as a double-click or F2 does).
    public void BeginEdit()
    {
        if (m_editing || !IsTreeEnabled)
        {
            return;
        }

        EnsureEditor();
        m_editing = true;
        m_editor!.Text = Text;
        m_editor.RemoveClass("invalid");
        m_editor.Displayed = true;
        m_editor.Model.SelectAll();
        m_editor.RequestFocus();
        RequestLayout();
        Invalidate();
    }

    /// Ends editing: commits what was typed (if the validator takes it) or puts it back. False when
    /// the validator refused and it is still editing.
    public bool EndEdit(bool commit)
    {
        if (!m_editing)
        {
            return true;
        }

        string typed = m_editor!.Text;
        if (commit && (m_validator != null) && !m_validator(typed))
        {
            m_editor.AddClass("invalid");
            return false;
        }

        m_editing = false;
        bool hadFocus = m_editor.IsFocused;
        m_editor.Displayed = false;
        if (hadFocus)
        {
            // The label keeps the focus the field had.
            RequestFocus();
        }

        // Its box is its own text's again.
        RequestLayout();

        if (commit && !string.Equals(typed, Text, StringComparison.Ordinal))
        {
            Text = typed;
            m_onCommitted?.Invoke(typed);
            SendEvent(new Event(EventType.Changed, this));
        }

        Invalidate();
        return true;
    }

    /// Decides whether typed text may be committed (false: it stays editing).
    public void SetValidator(Func<string, bool>? validator) => m_validator = validator;

    /// A change the user committed.
    public void SetOnTextCommitted(System.Action<string>? callback) => m_onCommitted = callback;

    // While it edits, the field draws the text; the label draws its box alone.
    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        if (!m_editing)
        {
            base.OnDraw(ctx, localBounds);
        }
    }

    // While a text area edits it, its box is the typed text's, so it grows with the lines.
    public override Float2 MeasureContent(Float2 available)
    {
        if (m_editing && m_multiline)
        {
            return ((TextArea)m_editor!).MeasureText(available.X);
        }

        return base.MeasureContent(available);
    }

    // The field's text lies where the label's was: its content box on the label's, its padding and
    // border reaching past the label's box. Over the whole box alone, a field's padding would leave
    // a label one line tall no room to show what is typed.
    public override void OnLayout()
    {
        if (m_editor == null)
        {
            return;
        }

        Rect content = ContentBounds;
        Thickness chrome = m_editor.Chrome;
        m_editor.Arrange(new Rect(
            content.X - chrome.Left,
            content.Y - chrome.Top,
            content.Width + chrome.TotalHorizontal,
            content.Height + chrome.TotalVertical));
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((e.Button == MouseButton.Left) && (e.ClickCount == 2)
            && ReferenceEquals(e.Target, this))
        {
            BeginEdit();
            e.Handled = true;
        }
    }

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        KeyCode key = (KeyCode)e.KeyCode;
        if (ReferenceEquals(e.Target, this) && (key == KeyCode.F2) && (e.Modifiers == 0))
        {
            BeginEdit();
            e.Handled = true;
        }
        else if (m_editing && ReferenceEquals(e.Target, m_editor) && (key == KeyCode.Escape))
        {
            _ = EndEdit(false);
            e.Handled = true;
        }
    }

    // Its field writes in its font and colour.
    protected override void OnTextStyleChange()
    {
        base.OnTextStyleChange();
        if (m_editor != null)
        {
            ShareTextStyle(m_editor);
        }
    }

    private void EnsureEditor()
    {
        if (m_editor != null)
        {
            return;
        }

        if (m_multiline)
        {
            TextArea area = new TextArea();
            area.SetOnTextChanging(text => RequestLayout());
            m_editor = area;
        }
        else
        {
            m_editor = new TextField();
        }

        m_editor.AddClass("editor");
        ShareTextStyle(m_editor);
        m_editor.SetOnSubmit(text => EndEdit(true));
        _ = m_editor.AddEventListener(EventType.FocusLost, e =>
        {
            // Focus went elsewhere: committed if it may be, else put back. Not to the field's own
            // context menu, which gives it back when it closes (a cut of what was selected).
            Menu? menu = m_editor!.ContextMenu;
            if ((menu != null) && menu.IsOpen)
            {
                return;
            }

            if (m_editing && !EndEdit(true))
            {
                _ = EndEdit(false);
            }
        });

        AddChild(m_editor);
    }
}
