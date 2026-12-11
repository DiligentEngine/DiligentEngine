using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// The node picker of a graph view: the kinds of node a source makes, under their categories, with
// a search over their names. A graph view opens it from its menu over nothing and when a link is
// dropped on nothing (then only the kinds with a pin that fits). Typing filters it; Up and Down
// move along it, Enter or a click chooses.

/// A row of a node picker: a kind of node, or a category's heading.
[GuiReflect]
public partial class GraphPickerRow : UIWidget
{
    // The picker that holds it.
    private readonly GraphNodePicker m_picker;
    private readonly Label m_label;

    private int m_shown = -1;

    public GraphPickerRow(GraphNodePicker picker)
    {
        m_picker = picker;
        Tag = "graphpickerrow";
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Row;
                s.AlignItems = Align.Center;
                s.MinHeight = LayoutLength.Px(20.0f);
                s.Shrink = 0.0f;
            });

            Padding = new Thickness(12.0f, 1.0f, 8.0f, 1.0f);
        }

        m_label = new Label
        {
            HitTestVisible = false,
        };

        AddChild(m_label);
    }

    /// Its place among the kinds shown; -1 for a heading.
    public int Shown => m_shown;

    public Label Label => m_label;

    public void Show(string text, int shown)
    {
        m_shown = shown;
        m_label.Text = text;
        if (shown < 0)
        {
            AddClass("category");
        }
        else
        {
            RemoveClass("category");
        }
    }

    protected override void OnMouseEnter(MouseEvent e)
    {
        if (m_shown >= 0)
        {
            m_picker.Current = m_shown;
        }
    }

    protected override void OnMouseClick(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((m_shown < 0) || (e.Button != MouseButton.Left))
        {
            return;
        }

        e.Handled = true;
        _ = m_picker.Choose(m_shown);
    }
}

[GuiReflect]
public partial class GraphNodePicker : UIWidget
{
    // The Beef's cWidth; `Width` alone would hide Node's.
    public const float PickerWidth = 240.0f;
    public const float ListHeight = 280.0f;

    private readonly TextField m_search;
    private readonly UIWidget m_list;
    private readonly List<GraphPickerRow> m_rows = [];
    private readonly List<GraphNodeType> m_types = [];

    // The kinds shown, by their place in m_types.
    private readonly List<int> m_shown = [];

    private int m_current = -1;
    private System.Action<GraphNodeType>? m_onChosen;

    public GraphNodePicker()
    {
        Tag = "graphnodepicker";
        using (new StyleWriteScope(this))
        {
            Padding = new Thickness(6.0f, 6.0f, 6.0f, 6.0f);
            EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Column;
                s.RowGap = 4.0f;
                s.Width = LayoutLength.Px(PickerWidth);
            });
        }

        m_search = new TextField
        {
            Placeholder = "Search",
        };

        m_search.SetOnTextChanging(text => Filter(text));
        AddChild(m_search);
        m_list = new UIWidget
        {
            Tag = "graphpickerlist",
        };

        using (new StyleWriteScope(m_list))
        {
            m_list.EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Column;
                s.MaxHeight = LayoutLength.Px(ListHeight);
                s.OverflowY = Overflow.Auto;
            });
        }

        AddChild(m_list);

        // Up, Down and Enter before the search field takes them.
        _ = AddEventListener(
            EventType.KeyDown,
            e =>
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
                    _ = ChooseCurrent();
                    e.Handled = true;
                }
            },
            true);
    }

    /// The kinds shown now, in their order, and which is current (lit; Enter's).
    public int ShownCount => m_shown.Count;

    public int Current
    {
        get => m_current;
        set
        {
            int shown = (m_shown.Count == 0)
                ? -1
                : System.Math.Clamp(value, 0, m_shown.Count - 1);
            m_current = shown;
            foreach (GraphPickerRow row in m_rows)
            {
                if ((row.Shown >= 0) && (row.Shown == shown))
                {
                    row.AddClass("current");
                    m_list.ScrollIntoView(row);
                }
                else
                {
                    row.RemoveClass("current");
                }
            }
        }
    }

    public TextField SearchField => m_search;

    /// The kinds it offers, in the source's order (a category's kinds together under it); copies
    /// kept.
    public void SetTypes(IReadOnlyList<GraphNodeType> types)
    {
        ArgumentNullException.ThrowIfNull(types);

        m_types.Clear();
        foreach (GraphNodeType type in types)
        {
            GraphNodeType copy = new GraphNodeType();
            copy.Set(type);
            m_types.Add(copy);
        }

        m_search.Text = string.Empty;
        Filter(default);
    }

    /// Searches for `text`, as typing it in the field does.
    public void SetQuery(string text)
    {
        m_search.Text = text;
        Filter(text);
    }

    /// Told the kind chosen.
    public void SetOnChosen(System.Action<GraphNodeType>? callback) => m_onChosen = callback;

    public GraphNodeType ShownAt(int index) => m_types[m_shown[index]];

    public void Step(int by) => Current = m_current + by;

    /// Chooses the current kind; false when none is shown.
    public bool ChooseCurrent() => Choose(m_current);

    public bool Choose(int shown)
    {
        if ((shown < 0) || (shown >= m_shown.Count))
        {
            return false;
        }

        GraphNodeType chosen = new GraphNodeType();
        chosen.Set(m_types[m_shown[shown]]);
        m_onChosen?.Invoke(chosen);
        return true;
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (!BoxFills)
        {
            ctx.VG.FillRect(
                localBounds.ToRectangle(), new Color(0.18f, 0.20f, 0.25f, 1.0f));
        }

        base.OnDraw(ctx, localBounds);
    }

    // Whether `text` holds `part`, ignoring the case of ASCII letters.
    private static bool Holds(ReadOnlySpan<char> text, ReadOnlySpan<char> part)
    {
        static char Lower(char c) =>
            ((c >= 'A') && (c <= 'Z')) ? (char)(c - 'A' + 'a') : c;

        if (part.Length == 0)
        {
            return true;
        }

        for (int i = 0; (i + part.Length) <= text.Length; i++)
        {
            int n = 0;
            while ((n < part.Length) && (Lower(text[i + n]) == Lower(part[n])))
            {
                n++;
            }

            if (n == part.Length)
            {
                return true;
            }
        }

        return false;
    }

    private void Filter(ReadOnlySpan<char> query)
    {
        m_shown.Clear();
        int count = 0;

        void Row(string text, int shown)
        {
            while (m_rows.Count <= count)
            {
                GraphPickerRow made = new GraphPickerRow(this);
                m_rows.Add(made);
                m_list.AddChild(made);
            }

            m_rows[count++].Show(text, shown);
        }

        if (query.Length == 0)
        {
            // Under their categories, each once, in the order they first come.
            List<string> categories = [];
            foreach (GraphNodeType type in m_types)
            {
                bool seen = false;
                foreach (string at in categories)
                {
                    seen = seen
                        || string.Equals(at, type.Category, StringComparison.Ordinal);
                }

                if (!seen)
                {
                    categories.Add(type.Category);
                }
            }

            foreach (string category in categories)
            {
                if (category.Length != 0)
                {
                    Row(category, -1);
                }

                for (int i = 0; i < m_types.Count; i++)
                {
                    if (string.Equals(
                        m_types[i].Category, category, StringComparison.Ordinal))
                    {
                        Row(m_types[i].Name, m_shown.Count);
                        m_shown.Add(i);
                    }
                }
            }
        }
        else
        {
            for (int i = 0; i < m_types.Count; i++)
            {
                if (Holds(m_types[i].Name, query))
                {
                    Row(m_types[i].Name, m_shown.Count);
                    m_shown.Add(i);
                }
            }
        }

        while (m_rows.Count > count)
        {
            GraphPickerRow last = m_rows[^1];
            m_list.RemoveChild(last);
            m_rows.RemoveAt(m_rows.Count - 1);
        }

        // Shown again below.
        m_current = -2;
        Current = 0;
    }
}
