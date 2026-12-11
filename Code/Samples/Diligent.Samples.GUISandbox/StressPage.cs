using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.GUI;
using CoreMath = Diligent.Core.Math;

namespace Diligent.Samples.GUISandbox;

/// The Stress page: the worst case the GUI's performance work is measured on. Its markup
/// (pages/stress.xml) holds the controls; this builds the sections into #stress-root at a load
/// from 1 to 20: a long column of rows, text in several faces and sizes, every box effect at once,
/// running animations, a list and a table of 100,000 rows, deep nesting, and many generated rules
/// (Rules) for the cascade to match against.
public sealed class StressPage
{
    /// The rows of the list and of the table, whatever the load (they are virtualized).
    public const int ViewRows = 100000;

    /// Classes the rows take in turn, which the generated rules name.
    public const int RowKinds = 50;

    /// `font` is borrowed (null: the views' default).
    private readonly CachedFont? m_font;

    // The views' models: the sandbox keeps this page alive longer than its GUI, so the views
    // (their clients) go first. WHERE THE BEEF DELETED THEM in its destructor, the collector takes
    // them once the views that read them have gone.
    private StringListModel? m_listModel;
    private TableModel? m_tableModel;

    /// In the page, which the sandbox owns: borrowed, all three.
    private Node? m_root;
    private Label? m_stats;
    private Node? m_animations;

    private int m_load = 1;
    private bool m_alt;
    private bool m_animating = true;

    public StressPage(CachedFont? font)
    {
        m_font = font;
    }

    public int Load => m_load;

    public bool IsBuilt { get; private set; }

    /// Rules for the page's sheet, appended to `outCss`: `count` of them, most matching nothing,
    /// as a large stylesheet's do, the rest matching rows through descendant and child selectors.
    public static void Rules(int count, StringBuilder outCss)
    {
        ArgumentNullException.ThrowIfNull(outCss);

        for (int i = 0; i < count; i++)
        {
            int kind = i % RowKinds;
            switch (i % 4)
            {
                case 0:
                    _ = outCss.AppendFormat(
                        CultureInfo.InvariantCulture,
                        ".stress-root .k{0} > .cell {{ margin-left: 0px; }}\n",
                        kind);
                    break;

                case 1:
                    _ = outCss.AppendFormat(
                        CultureInfo.InvariantCulture,
                        ".alt .k{0} .tag {{ letter-spacing: 0px; }}\n",
                        kind);
                    break;

                case 2:
                    _ = outCss.AppendFormat(
                        CultureInfo.InvariantCulture,
                        ".unused-{0} .stress-row .note {{ color: #ff00ff; }}\n",
                        i);
                    break;

                default:
                    _ = outCss.AppendFormat(
                        CultureInfo.InvariantCulture,
                        ".stress-row.k{0} + .stress-row > .cell {{ border-radius: 3px; }}\n",
                        kind);
                    break;
            }
        }
    }

    /// Finds its controls and its root under `page` and wires them.
    public void Attach(Node page)
    {
        ArgumentNullException.ThrowIfNull(page);

        m_root = page.FindElement("stress-root");
        m_stats = page.FindElement("stress-stats") as Label;
        NumberField? load = page.FindElement("stress-load") as NumberField;
        if (page.FindElement("stress-build") is Button build)
        {
            build.SetOnClick(() => Build((load != null) ? (int)load.Value : 1));
        }

        if (page.FindElement("stress-restyle") is Button restyle)
        {
            restyle.SetOnClick(ToggleAlt);
        }

        if (page.FindElement("stress-animate") is CheckBox animate)
        {
            animate.SetOnToggled(SetAnimating);
        }

        if (load != null)
        {
            load.Value = m_load;
        }
    }

    /// The load the page is built at (1 to 20) the first time it is shown.
    public void SetLoad(int load) => m_load = (int)CoreMath.Clamp(load, 1, 20);

    /// Builds the sections again at `load`.
    public void Build(int load)
    {
        if (m_root == null)
        {
            return;
        }

        SetLoad(load);

        // Each section's build time is printed: building is part of the worst case too.
        Stopwatch watch = Stopwatch.StartNew();
        void Timed(string what)
        {
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"GUISandbox stress: {what} built in {watch.Elapsed.TotalMilliseconds:F1} ms"));
            watch.Restart();
        }

        // Goes with the old sections.
        m_animations = null;
        m_root.RemoveAllChildren();
        Timed("the old sections removed");
        BuildColumn(Section("Rows", "stress-column"), 400 * m_load);
        Timed("rows");
        BuildText(Section("Text", "stress-text"), 40 * m_load);
        Timed("text");
        BuildEffects(Section("Box effects", "stress-wrap"), 24 * m_load);
        Timed("effects");
        BuildAnimations(Section("Animations", "stress-anim"), 150 * m_load);
        Timed("animations");
        BuildViews(Section("A list and a table of 100,000 rows", "stress-views"));
        Timed("views");
        BuildDeep(Section("Nesting", "stress-deep"), (int)CoreMath.Min(100 * m_load, 500));
        Timed("nesting");
        IsBuilt = true;
    }

    /// Shows the last frame's costs on the page.
    public void ShowStats(FrameStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);

        if (m_stats == null)
        {
            return;
        }

        StringBuilder text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"Last frame at load {m_load}: ");
        stats.Describe(text);
        m_stats.Text = text.ToString();
    }

    /// A new `T` made the last child of `parent`, with `cls` when given. Borrowed: the tree holds
    /// it.
    private static T Add<T>(Node parent, ReadOnlySpan<char> cls = default)
        where T : UIWidget, new()
    {
        T node = new T();
        if (cls.Length != 0)
        {
            node.AddClass(cls);
        }

        parent.AddChild(node);
        return node;
    }

    private static Label AddLabel(Node parent, ReadOnlySpan<char> cls, string text)
    {
        Label label = Add<Label>(parent, cls);
        label.Text = text;
        return label;
    }

    private static void BuildColumn(Node column, int rows)
    {
        for (int i = 0; i < rows; i++)
        {
            Panel row = Add<Panel>(column, "stress-row");
            row.AddClass(string.Create(CultureInfo.InvariantCulture, $"k{i % RowKinds}"));
            _ = AddLabel(row, "tag", string.Create(CultureInfo.InvariantCulture, $"Row {i}"));
            _ = Add<UIWidget>(row, "cell");
            _ = Add<UIWidget>(row, "cell");
            _ = AddLabel(row, "note", "a note that the sibling rules dim");
        }
    }

    private static void BuildText(Node body, int count)
    {
        string[] sizes = ["t1", "t2", "t3", "t4"];
        for (int i = 0; i < count; i++)
        {
            if (i % 5 == 4)
            {
                RichText rich = Add<RichText>(body, "t");
                rich.AddClass(sizes[i % 4]);
                rich.WhiteSpace = TextWhiteSpace.Normal;
                rich.Text = "Rich text with [b]bold[/b], [i]italic[/i] and"
                    + " [color=#e69138]coloured[/color] runs, wrapped at the page's width like"
                    + " the rest.";
                continue;
            }

            Label label = AddLabel(
                body,
                "t",
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Line {i}: a sentence long enough to wrap onto a second line at the page's width, shaped and measured every time the text or its width changes."));
            label.AddClass(sizes[i % 4]);
            label.WhiteSpace = TextWhiteSpace.Normal;
        }
    }

    private static void BuildEffects(Node body, int count)
    {
        string[] kinds = [string.Empty, "fx-glass", "fx-blur", "fx-multiply", "fx-group"];
        for (int i = 0; i < count; i++)
        {
            string kind = kinds[i % 5];
            if (kind == "fx-group")
            {
                // A group fading as one picture, with children of its own.
                Panel group = Add<Panel>(body, "fx");
                group.AddClass(kind);
                _ = AddLabel(group, default, "group");
                _ = AddLabel(group, default, "of two");
                continue;
            }

            Label cell = AddLabel(
                body, "fx", string.Create(CultureInfo.InvariantCulture, $"effect {i}"));
            if (kind.Length != 0)
            {
                cell.AddClass(kind);
            }
        }
    }

    private static void BuildDeep(Node body, int levels)
    {
        Node at = body;
        for (int i = 0; i < levels; i++)
        {
            at = Add<Panel>(at, "deep");
        }

        _ = AddLabel(
            at, default, string.Create(CultureInfo.InvariantCulture, $"{levels} levels down"));
    }

    /// A titled section whose body (returned) takes `cls`.
    private Panel Section(string title, ReadOnlySpan<char> cls)
    {
        Panel section = Add<Panel>(m_root!, "section");
        _ = AddLabel(section, "section-title", title);
        return Add<Panel>(section, cls);
    }

    private void BuildAnimations(Node body, int count)
    {
        m_animations = body;
        for (int i = 0; i < count; i++)
        {
            UIWidget cell = Add<UIWidget>(body, (i % 2 == 0) ? "spin" : "pulse");
            cell.SetInlineStyle(
                "animation-delay",
                string.Create(CultureInfo.InvariantCulture, $"{(i * 37) % 1000}ms"));
        }

        SetAnimating(m_animating);
    }

    private void BuildViews(Node body)
    {
        if (m_listModel == null)
        {
            // Made once: the rows are the same whatever the load.
            m_listModel = new StringListModel();
            string[] rows = new string[ViewRows];
            for (int i = 0; i < ViewRows; i++)
            {
                rows[i] = string.Create(CultureInfo.InvariantCulture, $"List row {i}");
            }

            m_listModel.SetItems(rows);

            m_tableModel = new TableModel();
            m_tableModel.SetColumns(["Name", "Score", "Group"]);
            for (int i = 0; i < ViewRows; i++)
            {
                // The model keeps copies of them.
                Variant[] cells =
                [
                    new Variant(string.Create(CultureInfo.InvariantCulture, $"Entry {i}")),
                    new Variant((long)((i * 7919) % 1000)),
                    new Variant(string.Create(CultureInfo.InvariantCulture, $"G{i % 12}")),
                ];

                m_tableModel.AddRow(cells);
            }
        }

        ListView list = Add<ListView>(body);
        list.Size = new Float2(260.0f, 240.0f);
        list.Font = m_font;
        list.RowHeight = 22.0f;
        list.Model = m_listModel;
        TableView table = Add<TableView>(body);
        table.Size = new Float2(360.0f, 240.0f);
        table.Font = m_font;
        table.RowHeight = 22.0f;
        table.Model = m_tableModel;
    }

    private void ToggleAlt()
    {
        if (m_root is not UIWidget root)
        {
            return;
        }

        m_alt = !m_alt;
        if (m_alt)
        {
            root.AddClass("alt");
        }
        else
        {
            root.RemoveClass("alt");
        }
    }

    private void SetAnimating(bool animating)
    {
        m_animating = animating;
        if (m_animations is not UIWidget body)
        {
            return;
        }

        if (animating)
        {
            body.RemoveClass("still");
        }
        else
        {
            body.AddClass("still");
        }
    }
}
