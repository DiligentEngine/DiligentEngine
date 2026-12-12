using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.GUI;

namespace Diligent.Editor.App;

// CommandPalette: every action by name. Its frame is markup (Data/Editor/CommandPalette.xml: the
// kit's picker, a search field over a list and a hint), its rows the registry's declarations filtered
// by what is typed (case folded): labels that start with it first, then labels that hold it, then a
// description or id that does. A row shows the action's label, its menu path and its chord; one
// disabled over the active page is dimmed and refuses with a line in the hint. Up and Down move along
// the rows, Enter or a click runs the lit one through the registry and closes the palette, Escape,
// its close button or a press outside closes it. It opens as a modal popup near the top of the
// window, the field focused.

/// One action's row: its label, where it is in the menus, its chord. The pointer over it lights it; a
/// click runs it.
[GuiReflect]
public partial class CommandPaletteRow : UIWidget
{
    /// The palette that holds it.
    private readonly CommandPalette m_palette;

    private readonly Label m_label;
    private readonly Label m_where;
    private readonly Label m_chord;

    public CommandPaletteRow(CommandPalette palette, int index)
    {
        m_palette = palette;
        Index = index;
        AddClass("palette-row");
        m_label = new Label();
        m_label.AddClass("row-name");
        m_where = new Label();
        m_where.AddClass("palette-where");
        m_chord = new Label();
        m_chord.AddClass("key");
        foreach (Label part in (Label[])[m_label, m_where, m_chord])
        {
            // The row takes the pointer, not its parts.
            part.HitTestVisible = false;
            AddChild(part);
        }
    }

    /// Its place among the rows shown.
    public int Index { get; }

    public Label LabelPart => m_label;

    public Label WherePart => m_where;

    public Label ChordPart => m_chord;

    public void Show(string label, string menuPath, string chord, bool enabled)
    {
        m_label.Text = label;
        m_where.Text = menuPath;
        m_chord.Text = chord;
        m_chord.Displayed = chord.Length > 0;
        if (enabled)
        {
            RemoveClass("disabled");
        }
        else
        {
            AddClass("disabled");
        }
    }

    protected override void OnMouseEnter(MouseEvent e) => m_palette.Light(Index);

    protected override void OnMouseClick(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        _ = m_palette.Run(Index);
    }
}

public sealed class CommandPalette
{
    /// Its frame's markup, under the data root.
    public const string MarkupPath = "Editor/CommandPalette.xml";

    /// How far down the window it opens, as a share of its height.
    private const float TopShare = 0.12f;

    /// BORROWED: the editor context's, outliving this.
    private readonly EditorActionRegistry m_actions;

    private readonly Node? m_content;

    // The frame's: the tree holds them.
    private readonly TextField? m_search;
    private readonly Node? m_list;
    private readonly Label? m_hint;

    /// What the hint says while it has nothing else to say: the markup's.
    private readonly string m_idleHint = string.Empty;

    /// The actions shown now, in their order. The registry's.
    private readonly List<EditorActionDeclaration> m_shown = [];

    /// A row per action shown.
    private readonly List<CommandPaletteRow> m_rows = [];

    /// The root it opened over, held weakly: a window closing destroys its root before the pickers
    /// of the editor go, and one that is gone reads as closed, so nothing reaches it.
    private Element<SceneRoot>? m_root;

    private int m_lit = -1;

    /// The palette over `actions`, its frame `content` (the markup's: `palette-search`,
    /// `palette-list`, `palette-hint` and `palette-close` by id); null makes a palette that never
    /// opens.
    public CommandPalette(EditorActionRegistry actions, Node? content)
    {
        ArgumentNullException.ThrowIfNull(actions);
        m_actions = actions;
        m_content = content;
        if (m_content == null)
        {
            return;
        }

        m_search = m_content.FindElement("palette-search") as TextField;
        m_list = m_content.FindElement("palette-list");
        m_hint = m_content.FindElement("palette-hint") as Label;
        if (m_hint != null)
        {
            m_idleHint = m_hint.Text;
        }

        m_search?.SetOnTextChanging(text => Filter(new string(text)));
        CloseButton?.SetOnClick(Close);

        // Up, Down and Enter before the search field takes them.
        _ = m_content.AddEventListener(EventType.KeyDown, e =>
        {
            KeyEvent key = (KeyEvent)e;
            KeyCode code = (KeyCode)key.KeyCode;
            if (key.Modifiers != 0)
            {
                return;
            }

            if ((code == KeyCode.Down) || (code == KeyCode.Up))
            {
                Step((code == KeyCode.Down) ? 1 : -1);
                e.Handled = true;
            }
            else if ((code == KeyCode.Return) || (code == KeyCode.KeypadEnter))
            {
                _ = RunLit();
                e.Handled = true;
            }
        }, true);
    }

    public bool IsOpen
    {
        get
        {
            SceneRoot? root = Root;
            return (root != null) && (m_content != null) && (root.EventDispatcher != null)
                && root.EventDispatcher.IsPopupOpen(m_content);
        }
    }

    /// The actions shown now, in their order. The registry's.
    public IReadOnlyList<EditorActionDeclaration> Shown => m_shown;

    /// The lit row (Enter's); -1 with none shown.
    public int Lit => m_lit;

    /// The rows shown, in their order. The palette's.
    public IReadOnlyList<CommandPaletteRow> Rows => m_rows;

    /// The close button at the search's end. The markup's.
    public Button? CloseButton => m_content?.FindElement("palette-close") as Button;

    /// What the hint says. The label's.
    public string Hint => (m_hint != null) ? m_hint.Text : string.Empty;

    private SceneRoot? Root => m_root?.Get();

    /// Opens it over `root`, near its top, the query empty and the field focused; false with no
    /// frame, a root in no GUI, or when it is open already.
    public bool Open(SceneRoot root)
    {
        ArgumentNullException.ThrowIfNull(root);
        EventDispatcher? dispatcher = root.EventDispatcher;
        if ((m_content == null) || (dispatcher == null) || IsOpen)
        {
            return false;
        }

        m_root = new Element<SceneRoot>(root);
        if (m_search != null)
        {
            m_search.Text = string.Empty;
        }

        Filter(string.Empty);
        PopupPlacement placement = new PopupPlacement
        {
            Side = PopupSide.Below,
            Align = PopupAlign.Center,
        };
        PopupOptions options = new PopupOptions
        {
            // Escape and a press outside close it.
            Kind = PopupKind.Auto,
            Modal = true,
            TakesFocus = true,
            FitContent = true,
            HasAnchorRect = true,
            AnchorRect = new Rect(0.0f, 0.0f, root.Size.X, root.Size.Y * TopShare),
            Placement = placement,
        };
        dispatcher.OpenPopup(root, m_content, options);
        if (m_search != null)
        {
            dispatcher.FocusNode = m_search;
        }

        return true;
    }

    public void Close()
    {
        if (IsOpen)
        {
            _ = Root!.EventDispatcher!.ClosePopup(m_content!);
        }
    }

    /// Filters for `text`, as typing it in the field does.
    public void SetQuery(string text)
    {
        if (m_search != null)
        {
            m_search.Text = text;
        }

        Filter(text);
    }

    public void Light(int index)
    {
        m_lit = (m_shown.Count == 0)
            ? -1
            : System.Math.Clamp(index, 0, m_shown.Count - 1);
        foreach (CommandPaletteRow row in m_rows)
        {
            if (row.Index == m_lit)
            {
                row.AddClass("current");
                m_list?.ScrollIntoView(row);
            }
            else
            {
                row.RemoveClass("current");
            }
        }
    }

    /// Moves the lit row by `by`, clamped at the ends.
    public void Step(int by) => Light(m_lit + by);

    /// Runs the lit action: the palette closes first (an action may open a dialog of its own). One
    /// disabled over the active page stays, its refusal in the hint; with none lit, nothing.
    public Result RunLit() => Run(m_lit);

    public Result Run(int index)
    {
        if ((index < 0) || (index >= m_shown.Count))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        EditorActionDeclaration action = m_shown[index];
        if (!m_actions.IsEnabled(action.Id))
        {
            SetHint(string.Create(CultureInfo.InvariantCulture,
                $"{action.Label} is not available now."));

            // The registry's refusal of a disabled action.
            return Result.Fail(ErrorCode.NotSupported);
        }

        // The registry may change as it runs.
        string id = action.Id;
        Close();
        return m_actions.Execute(id);
    }

    private static bool Holds(string text, string query) =>
        text.Contains(query, StringComparison.OrdinalIgnoreCase);

    private void Filter(string query)
    {
        m_shown.Clear();
        List<EditorActionDeclaration> holds = [];
        List<EditorActionDeclaration> elsewhere = [];
        foreach (EditorActionDeclaration action in m_actions.Actions)
        {
            if (Holds(action.Label, query))
            {
                if ((query.Length == 0)
                    || action.Label.StartsWith(query, StringComparison.OrdinalIgnoreCase))
                {
                    // A label that starts with it.
                    m_shown.Add(action);
                }
                else
                {
                    holds.Add(action);
                }
            }
            else if (Holds(action.Description, query) || Holds(action.Id, query))
            {
                elsewhere.Add(action);
            }
        }

        m_shown.AddRange(holds);
        m_shown.AddRange(elsewhere);
        ShowRows();
        SetHint((m_shown.Count == 0)
            ? string.Create(CultureInfo.InvariantCulture, $"Nothing matches {query}.")
            : m_idleHint);
        Light(0);
    }

    private void ShowRows()
    {
        if (m_list == null)
        {
            return;
        }

        while (m_rows.Count < m_shown.Count)
        {
            CommandPaletteRow row = new CommandPaletteRow(this, m_rows.Count);
            m_rows.Add(row);
            m_list.AddChild(row);
        }

        while (m_rows.Count > m_shown.Count)
        {
            CommandPaletteRow last = m_rows[^1];
            m_rows.RemoveAt(m_rows.Count - 1);
            m_list.RemoveChild(last);
        }

        for (int i = 0; i < m_shown.Count; i++)
        {
            EditorActionDeclaration action = m_shown[i];
            m_rows[i].Show(action.Label, action.MenuPath,
                m_actions.Shortcut(action.Id).ToString(), m_actions.IsEnabled(action.Id));
        }
    }

    private void SetHint(string text)
    {
        if (m_hint != null)
        {
            m_hint.Text = text;
        }
    }
}
