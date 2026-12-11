using System;
using System.Globalization;

namespace Diligent.GUI;

// The code editor's find, replace and go-to-line bar, of the core's widgets: a field for what to
// find, toggles for matching case and whole words, how many matches and which, the previous and
// next, a close; replacing, a second field and Replace and Replace all; going to a line, one field
// (`line` or `line:column`). Return finds the next (Shift+Return the previous), replaces, or goes;
// Escape closes it, the focus back in the editor. The editor does the searching.
[GuiReflect]
public partial class CodeFindBar : UIWidget
{
    // Its rows, fields, buttons and count: its children.
    private readonly UIWidget m_findRow;
    private readonly UIWidget m_replaceRow;
    private readonly UIWidget m_lineRow;
    private readonly TextField m_query;
    private readonly TextField m_replacement;
    private readonly TextField m_line;
    private readonly Button m_case;
    private readonly Button m_word;
    private readonly Button m_previous;
    private readonly Button m_next;
    private readonly Button m_close;
    private readonly Button m_replaceOne;
    private readonly Button m_replaceAll;
    private readonly Label m_count;

    private FindMode m_mode = FindMode.Find;
    private bool m_shiftHeld;
    private System.Action? m_onChanged;
    private System.Action<bool>? m_onNext;
    private System.Action<bool>? m_onReplace;
    private System.Action<string>? m_onGoTo;
    private System.Action? m_onClose;

    public CodeFindBar()
    {
        Tag = "codefindbar";
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                // Over the editor, which places it.
                s.Placement = Diligent.GUI.Position.Absolute;
                s.Direction = FlexDirection.Column;
                s.RowGap = 4.0f;
            });

            Padding = new Thickness(6.0f, 4.0f, 6.0f, 4.0f);
        }

        m_findRow = MakeRow();
        m_query = Field(m_findRow, "query", "Find", 180.0f);
        m_query.SetOnTextChanging(text => Changed());
        m_case = Toggle(m_findRow, "case", "Aa", "Match case");
        m_word = Toggle(m_findRow, "word", "W", "Whole word");
        m_count = new Label();
        m_count.AddClass("count");
        m_findRow.AddChild(m_count);
        m_previous = MakeAction(
            m_findRow, "previous", "Prev", "Previous match (Shift+F3)", () => Next(true));
        m_next = MakeAction(
            m_findRow, "next", "Next", "Next match (F3)", () => Next(false));
        m_close = MakeAction(m_findRow, "close", "×", "Close (Escape)", Close);
        m_replaceRow = MakeRow();
        m_replacement = Field(m_replaceRow, "replacement", "Replace", 180.0f);
        m_replaceOne = MakeAction(
            m_replaceRow, "replace", "Replace", "Replace this match", () => Replace(false));
        m_replaceAll = MakeAction(
            m_replaceRow, "replace-all", "All", "Replace every match", () => Replace(true));
        m_lineRow = MakeRow();
        m_line = Field(m_lineRow, "line", "Line, or line:column", 180.0f);

        // The row keeps it.
        _ = MakeAction(m_lineRow, "close", "×", "Close (Escape)", Close);
        m_query.SetOnSubmit(text => Next(m_shiftHeld));
        m_replacement.SetOnSubmit(text => Replace(false));
        m_line.SetOnSubmit(text => m_onGoTo?.Invoke(new string(text)));

        // Return with Shift finds the previous; Escape closes, from any of its fields.
        _ = AddEventListener(
            EventType.KeyDown,
            e =>
            {
                KeyEvent key = (KeyEvent)e;
                m_shiftHeld = (key.Modifiers & Events.KeyModShift) != 0;
                if (((KeyCode)key.KeyCode == KeyCode.Escape) && (key.Modifiers == 0))
                {
                    Close();
                    e.Handled = true;
                }
            },
            true);

        Show(FindMode.Find, default);
        Displayed = false;
    }

    public enum FindMode : byte
    {
        Find,
        Replace,
        GoToLine,
    }

    public string Query => m_query.Text;

    public string Replacement => m_replacement.Text;

    public bool MatchCase => m_case.Checked;

    public bool WholeWord => m_word.Checked;

    public TextField QueryField => m_query;

    public TextField ReplacementField => m_replacement;

    public TextField LineField => m_line;

    public Button CaseToggle => m_case;

    public Button WordToggle => m_word;

    public Label CountLabel => m_count;

    public Button PreviousButton => m_previous;

    public Button NextButton => m_next;

    public Button CloseButton => m_close;

    public Button ReplaceButton => m_replaceOne;

    public Button ReplaceAllButton => m_replaceAll;

    /// Shows it in `mode`, its field holding `text` (all selected) and focused.
    public void Show(FindMode mode, ReadOnlySpan<char> text)
    {
        m_mode = mode;
        Displayed = true;
        m_findRow.Displayed = mode != FindMode.GoToLine;
        m_replaceRow.Displayed = mode == FindMode.Replace;
        m_lineRow.Displayed = mode == FindMode.GoToLine;
        TextField field = (mode == FindMode.GoToLine) ? m_line : m_query;
        if ((text.Length != 0) || (mode == FindMode.GoToLine))
        {
            field.Text = new string(text);
        }

        field.Model.SelectAll();
        field.RequestFocus();
        Changed();
    }

    public new void Close()
    {
        if (!Displayed)
        {
            return;
        }

        Displayed = false;
        m_onClose?.Invoke();
    }

    public FindMode GetMode() => m_mode;

    /// Shows which match is current (from 1; 0: none) of how many.
    public void SetCount(int current, int total)
    {
        if (m_query.Text.Length == 0)
        {
            m_count.Text = string.Empty;
        }
        else if (total == 0)
        {
            m_count.Text = "No results";
        }
        else
        {
            m_count.Text = string.Create(
                CultureInfo.InvariantCulture, $"{current} of {total}");
        }
    }

    // The editor's: what it does for each.
    public void SetOnChanged(System.Action? callback) => m_onChanged = callback;

    public void SetOnNext(System.Action<bool>? callback) => m_onNext = callback;

    public void SetOnReplace(System.Action<bool>? callback) => m_onReplace = callback;

    public void SetOnGoTo(System.Action<string>? callback) => m_onGoTo = callback;

    public void SetOnClose(System.Action? callback) => m_onClose = callback;

    // A row of it, its last child.
    private UIWidget MakeRow()
    {
        UIWidget row = new UIWidget();
        row.AddClass("row");
        row.EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Row;
            s.AlignItems = Align.Center;
            s.ColumnGap = 4.0f;
        });

        AddChild(row);
        return row;
    }

    private static TextField Field(UIWidget row, string cls, string placeholder, float width)
    {
        TextField field = new TextField();
        field.AddClass(cls);
        field.Placeholder = placeholder;
        field.EditLayoutStyle(s => s.Width = LayoutLength.Px(width));
        row.AddChild(field);
        return field;
    }

    private Button Toggle(UIWidget row, string cls, string text, string tip)
    {
        Button button = new Button();
        button.AddClass(cls);
        button.Text = text;
        button.Tooltip = tip;
        button.IsToggle = true;
        button.SetOnToggled(on => Changed());
        row.AddChild(button);
        return button;
    }

    private static Button MakeAction(UIWidget row, string cls, string text, string tip,
        System.Action click)
    {
        Button button = new Button();
        button.AddClass(cls);
        button.Text = text;
        button.Tooltip = tip;
        button.SetOnClick(click);
        row.AddChild(button);
        return button;
    }

    private void Changed() => m_onChanged?.Invoke();

    private void Next(bool backwards) => m_onNext?.Invoke(backwards);

    private void Replace(bool all) => m_onReplace?.Invoke(all);
}
