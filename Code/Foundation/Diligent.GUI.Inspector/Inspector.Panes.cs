using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;

namespace Diligent.GUI.Inspector;

// The panes the inspector is built of: its sheet, the widgets it builds once, the tree rebuilt
// when the inspected shape changes, and the details rebuilt for the node selected.
public sealed partial class Inspector
{
    private string Sheet()
    {
        int size = (int)m_options.FontSize;
        StringBuilder text = new StringBuilder();
        _ = text.AppendFormat(
            CultureInfo.InvariantCulture,
            ".inspector, .inspector label, .inspector button, .inspector textfield,"
                + " .inspector checkbox, .inspector tab"
                + " {{ font-family: {0}; font-size: {1}px; }}\n",
            m_options.FontFamily,
            size);

        _ = text.Append(
            ".inspector { width: 100%; height: 100%; flex-direction: column;"
                + " background-color: #181b21; padding: 6px; gap: 6px; color: #d6dbe3; }\n"
                + ".ibar { flex-direction: row; align-items: center; gap: 6px; height: 28px;"
                + " flex-shrink: 0; }\n"
                + ".itabs > tabbar { flex-shrink: 0; }\n"
                + ".ibar textfield { flex-grow: 1; height: 26px; }\n"
                + ".ibar button { height: 26px; padding-left: 10px; padding-right: 10px; }\n"
                + ".itabs { flex-grow: 1; min-height: 0px; }\n"
                + ".ielements { flex-direction: column; gap: 6px; flex-grow: 1;"
                + " min-height: 0px; }\n"
                + ".itree { flex-grow: 2; min-height: 160px; }\n"
                + ".idetails { flex-grow: 3; min-height: 160px; overflow-x: hidden; }\n"
                + ".idetailbody { flex-direction: column; gap: 2px; padding: 4px; }\n"
                + ".ihead { color: #ffffff; font-size: 15px; }\n"
                + ".isection { color: #7fb2ff; margin-top: 8px; }\n"
                + ".irule { color: #e6c07b; margin-top: 4px; }\n"
                + ".iline { color: #c8ced8; white-space: normal; }\n"
                + ".idim { color: #7d8594; }\n"
                + ".iover { color: #6b7280; }\n"
                + ".iforce { flex-direction: row; flex-wrap: wrap; gap: 8px; }\n"
                + ".iprop { flex-direction: row; align-items: center; gap: 6px; height: 24px; }\n"
                + ".iprop label { width: 140px; color: #c8ced8; }\n"
                + ".iprop textfield { flex-grow: 1; height: 22px; }\n"
                + "framesgraph { flex-grow: 1; min-height: 120px; }\n");

        return text.ToString();
    }

    // A new `T` (of the class `cls` when given), the last child of `parent`, which holds it.
    private static T Add<T>(Node parent, ReadOnlySpan<char> cls = default)
        where T : Node, new()
    {
        T node = new T();
        if ((cls.Length != 0) && (node is UIWidget w))
        {
            w.AddClass(cls);
        }

        parent.AddChild(node);
        return node;
    }

    private static Label Text(Node parent, ReadOnlySpan<char> cls, ReadOnlySpan<char> text)
    {
        Label label = Add<Label>(parent, cls);
        label.Text = text.ToString();
        return label;
    }

    // The group headed `header` in `groups`, added when there is none.
    private static StyleGroup GroupOf(List<StyleGroup> groups, string header)
    {
        foreach (StyleGroup g in groups)
        {
            if (string.Equals(g.Header, header, StringComparison.Ordinal))
            {
                return g;
            }
        }

        StyleGroup made = new StyleGroup
        {
            Header = header,
        };

        groups.Add(made);
        return made;
    }

    // A new line of `property` (and `value`), in `group`.
    private static StyleLine LineIn(StyleGroup group, string property, string value)
    {
        StyleLine line = new StyleLine
        {
            Property = property,
            Value = value,
        };

        group.Lines.Add(line);
        return line;
    }

    // `items` joined by commas, "(none)" when there are none.
    private static string Joined(string lead, List<string> items) =>
        (items.Count == 0) ? (lead + "(none)") : (lead + string.Join(", ", items));

    // A thickness as "top right bottom left", whole pixels.
    private static string Sides(Thickness t) => string.Create(
        CultureInfo.InvariantCulture,
        $"{(int)t.Top} {(int)t.Right} {(int)t.Bottom} {(int)t.Left}");

    private void Build()
    {
        Panel shell = Add<Panel>(m_root, "inspector");
        m_shell = shell;
        Panel bar = Add<Panel>(shell, "ibar");
        CheckBox pick = Add<CheckBox>(bar);
        pick.Text = "Pick";
        m_pick = pick;
        pick.SetOnToggled(on =>
        {
            if (on != m_picking)
            {
                Picking = on;
            }
        });

        TextField query = Add<TextField>(bar);
        query.Placeholder = "selector, Enter to select the first match";
        query.SetOnSubmit(text => _ = SelectQuery(text));
        m_queryCount = Text(bar, "idim", default);

        TabView tabs = Add<TabView>(shell, "itabs");
        TabPage elements = tabs.AddPage("Elements");
        elements.Closable = false;
        elements.AddClass("ielements");
        m_model = new StringListModel();
        ListView tree = Add<ListView>(elements, "itree");
        tree.Font = m_font;
        tree.RowHeight = m_options.FontSize + 7.0f;
        tree.Model = m_model;
        tree.SetOnSelectionChanged(index =>
        {
            if (m_selecting || !index.IsValid || (index.Row >= m_entries.Count))
            {
                return;
            }

            Node? node = m_entries[index.Row].Target;

            // The tree may have changed since.
            if ((m_target != null) && (node != null) && Contains(m_target, node))
            {
                Select(node);
            }
        });

        // A row activated (a double click, Enter) folds its branch or opens it.
        tree.SetOnActivated(index =>
        {
            if (!index.IsValid || (index.Row >= m_entries.Count))
            {
                return;
            }

            Node? node = m_entries[index.Row].Target;
            if ((m_target != null) && (node != null) && Contains(m_target, node)
                && (node.ChildCount != 0))
            {
                SetCollapsed(node, !IsCollapsed(node));
            }
        });

        m_tree = tree;
        ScrollView details = Add<ScrollView>(elements, "idetails");
        m_details = Add<Panel>(details, "idetailbody");

        TabPage frames = tabs.AddPage("Frames");
        frames.Closable = false;
        frames.AddClass("ielements");
        _ = Text(
            frames,
            "idim",
            "Style (orange), layout (green) and draw (blue) of each frame drawn; the line is"
                + " 16.7 ms.");
        m_frames = Add<FramesGraph>(frames);
    }

    private void RebuildTree()
    {
        if ((m_target == null) || (m_model == null) || (m_tree == null))
        {
            return;
        }

        // The whole tree, less what folded branches hold; a fold of a node gone is forgotten.
        List<TreeEntry> all = [];
        Queries.Tree(m_target, all);
        for (int i = m_collapsed.Count - 1; i >= 0; i--)
        {
            bool present = false;
            foreach (TreeEntry e in all)
            {
                present = present || ReferenceEquals(e.Target, m_collapsed[i]);
            }

            if (!present)
            {
                m_collapsed.RemoveAt(i);
            }
        }

        m_entries.Clear();

        // The depth of the fold being skipped, none when MaxValue.
        uint foldedBelow = uint.MaxValue;
        foreach (TreeEntry e in all)
        {
            if ((foldedBelow != uint.MaxValue) && (e.Depth > foldedBelow))
            {
                continue;
            }

            foldedBelow = ((e.Target != null) && IsCollapsed(e.Target))
                ? e.Depth
                : uint.MaxValue;
            TreeEntry kept = new TreeEntry();
            kept.Set(e);
            m_entries.Add(kept);
        }

        List<string> rows = [];
        foreach (TreeEntry e in m_entries)
        {
            StringBuilder row = new StringBuilder();

            // Indented by no-break spaces: a row's white space collapses, theirs does not.
            for (uint d = 0; d < e.Depth; d++)
            {
                _ = row.Append("   ");
            }

            // A branch says whether it is open (-) or folded (+); a leaf leaves the room.
            int children = e.Target?.ChildCount ?? 0;
            _ = row.Append(
                (children == 0)
                    ? "  "
                    : ((e.Target != null) && IsCollapsed(e.Target) ? "+ " : "- "));
            _ = row.Append(e.Label);
            if (!e.Shown)
            {
                _ = row.Append("  (hidden)");
            }

            rows.Add(row.ToString());
        }

        m_selecting = true;
        m_model.SetItems(rows.ToArray());
        m_selecting = false;
        Node? selected = Selected;
        if (selected == null)
        {
            return;
        }

        for (int i = 0; i < m_entries.Count; i++)
        {
            if (ReferenceEquals(m_entries[i].Target, selected))
            {
                m_selecting = true;
                m_tree.SelectedItem = i;
                m_selecting = false;
            }
        }
    }

    private void RebuildDetails()
    {
        if (m_details == null)
        {
            return;
        }

        m_details.RemoveAllChildren();
        m_detailsStale = false;
        Node? node = Selected;
        m_detailsFor = node;
        if (node == null)
        {
            _ = Text(
                m_details,
                "idim",
                "Nothing selected: pick a node, choose one in the tree, or query a selector.");
            return;
        }

        NodeDescription d = new NodeDescription();
        Queries.Describe(node, d);
        Panel body = m_details;
        _ = Text(body, "ihead", Queries.Label(node));
        if (d.Tag.Length != 0)
        {
            _ = Text(body, "idim", "<" + d.Tag + ">");
        }

        DetailStates(body, node, d);
        DetailBox(body, node, d);
        DetailStyles(body, node);
        DetailProperties(body, d);
        DetailAccess(body, node);

        void Section(ReadOnlySpan<char> title, List<string> items)
        {
            if (items.Count == 0)
            {
                return;
            }

            _ = Text(body, "isection", title);
            foreach (string item in items)
            {
                _ = Text(body, "iline", item);
            }
        }

        Section("Commands", d.Commands);
        Section("Listeners", d.Listeners);
        if (d.Bindings != 0)
        {
            _ = Text(
                body,
                "idim",
                string.Create(CultureInfo.InvariantCulture, $"{d.Bindings} bindings"));
        }
    }

    // States, and the toggles that force them for the style pass.
    private void DetailStates(Panel body, Node node, NodeDescription d)
    {
        _ = Text(body, "isection", "States");
        _ = Text(
            body,
            "iline",
            (d.States.Count != 0) ? string.Join(", ", d.States) : "(none)");
        Panel force = Add<Panel>(body, "iforce");
        foreach ((string Name, uint State) f in Forceable)
        {
            CheckBox box = Add<CheckBox>(force);
            box.Text = f.Name;
            box.Checked = (node.ForcedStyleStates & f.State) != 0;
            uint state = f.State;
            box.SetOnToggled(on =>
            {
                Node? n = Selected;
                if (n != null)
                {
                    n.ForcedStyleStates =
                        on ? (n.ForcedStyleStates | state) : (n.ForcedStyleStates & ~state);
                }
            });
        }
    }

    private static void DetailBox(Panel body, Node node, NodeDescription d)
    {
        _ = Text(body, "isection", "Box");
        _ = Text(
            body,
            "iline",
            string.Create(
                CultureInfo.InvariantCulture,
                $"at {(int)d.Bounds.X}, {(int)d.Bounds.Y}  size {(int)node.Size.X} x {(int)node.Size.Y}"));
        _ = Text(
            body,
            "iline",
            "margin " + Sides(d.Margin) + "   padding " + Sides(d.Padding));
        Float2 wanted = node.Measure(new LayoutConstraints());
        _ = Text(
            body,
            "idim",
            string.Create(
                CultureInfo.InvariantCulture,
                $"measures {(int)wanted.X} x {(int)wanted.Y} unbounded"));
    }

    // Styles, grouped by rule (the winner of each property first; overridden ones dim). A rule's
    // declaration and the inline style's are fields: Enter edits the rule itself (every node it
    // matches follows), or the node's inline style.
    private void DetailStyles(Panel body, Node node)
    {
        if ((node is not UIWidget widget) || (m_targetStyles == null))
        {
            return;
        }

        _ = Text(body, "isection", "Styles");
        _ = Text(
            body,
            "idim",
            "Grouped by rule; a dim name is overridden. Enter edits the rule (or the inline"
                + " style).");
        List<StyleExplanation> explained = [];
        m_targetStyles.ExplainStyle(widget, explained);
        List<StyleGroup> groups = [];
        foreach (StyleExplanation e in explained)
        {
            if ((e.Origin == StyleOrigin.Inherited) && (e.InheritedFrom != null))
            {
                LineIn(
                    GroupOf(groups, "inherited from " + Queries.Label(e.InheritedFrom)),
                    e.Property,
                    e.Value);
                continue;
            }

            if (e.Origin == StyleOrigin.Code)
            {
                LineIn(GroupOf(groups, "set by code"), e.Property, string.Empty);
            }

            for (int i = 0; i < e.Declarations.Count; i++)
            {
                StyleDeclarationSource source = e.Declarations[i];
                string header = source.Inline
                    ? "inline style"
                    : string.Create(
                        CultureInfo.InvariantCulture,
                        $"{source.Selector}   {source.Sheet}:{source.Line}");
                StyleLine line = LineIn(GroupOf(groups, header), e.Property, source.Value);
                line.Won = (i == 0) && (e.Origin != StyleOrigin.Code);
                line.Important = source.Important;
                line.Editable = true;
                line.Inline = source.Inline;
                line.Rule = source.Rule;
            }
        }

        foreach (StyleGroup g in groups)
        {
            _ = Text(body, "irule", g.Header);
            foreach (StyleLine line in g.Lines)
            {
                if (!line.Editable)
                {
                    _ = Text(
                        body,
                        "iline",
                        (line.Value.Length != 0)
                            ? (line.Property + ": " + line.Value)
                            : line.Property);
                    continue;
                }

                Panel row = Add<Panel>(body, "iprop");
                _ = Text(row, line.Won ? "iline" : "iover", line.Property);
                TextField field = Add<TextField>(row);
                field.Text = line.Important ? (line.Value + " !important") : line.Value;
                string property = line.Property;

                // Compared, never followed: a sheet replaced since makes it a miss.
                StyleRule? rule = line.Rule;
                bool inlineStyle = line.Inline;
                field.SetOnSubmit(text =>
                {
                    Node? n = Selected;
                    if ((n == null) || (m_targetStyles == null))
                    {
                        return;
                    }

                    if (inlineStyle)
                    {
                        _ = Queries.SetProperty(n, property, text);
                    }
                    else if (rule != null)
                    {
                        m_targetStyles.EditDeclaration(rule, property, text);
                    }

                    // Shown again next refresh, not under this field's call.
                    m_detailsStale = true;
                });
            }
        }

        if (groups.Count == 0)
        {
            _ = Text(body, "idim", "(no rule sets anything)");
        }
    }

    // Reflected properties, edited as markup sets them (Enter applies).
    private void DetailProperties(Panel body, NodeDescription d)
    {
        _ = Text(body, "isection", "Properties");
        foreach (ReflectedValue p in d.Properties)
        {
            Panel row = Add<Panel>(body, "iprop");

            // A translated one names its key ("text @menu.play").
            string shown = (p.CssName.Length != 0) ? p.CssName : p.Name;
            _ = Text(row, default, (p.Key.Length != 0) ? (shown + " @" + p.Key) : shown);
            if (p.ReadOnly)
            {
                _ = Text(row, "idim", p.Value);
                continue;
            }

            TextField field = Add<TextField>(row);
            field.Text = p.Value;

            // By the name markup gives it: its own camelCased ("text" for Text), which an
            // attribute the widget claims answers to as well as a property with a CSS name.
            string name = p.Name;
            if (name.Length != 0)
            {
                name = char.ToLowerInvariant(name[0]) + name[1..];
            }

            field.SetOnSubmit(text =>
            {
                Node? n = Selected;
                if (n != null)
                {
                    _ = Queries.SetProperty(n, name, text);
                }
            });
        }
    }

    // What a screen reader is told of it, and what in the GUI it would trip on.
    private static void DetailAccess(Panel body, Node node)
    {
        _ = Text(body, "isection", "Accessibility");
        AccessDescription a = new AccessDescription();
        Queries.DescribeAccess(node, a);
        if (!a.Own)
        {
            _ = Text(
                body,
                "idim",
                (a.ReadAs.Length != 0)
                    ? ("no node of its own: read as part of " + a.ReadAs)
                    : "not read: hidden, or in no GUI");
        }
        else
        {
            _ = Text(body, "iline", a.Role + " \"" + a.Name + "\"");
            if (a.Value.Length != 0)
            {
                _ = Text(body, "iline", "value " + a.Value);
            }

            if (a.Description.Length != 0)
            {
                _ = Text(body, "iline", "description " + a.Description);
            }

            _ = Text(body, "idim", Joined("states ", a.States));
            _ = Text(body, "idim", Joined("actions ", a.Actions));
        }

        SceneRoot? root = node.SceneRoot;
        if (root == null)
        {
            return;
        }

        List<AccessIssue> issues = [];
        Queries.AuditAccess(root, issues);
        _ = Text(
            body,
            "idim",
            (issues.Count == 0)
                ? "audit: nothing in this GUI a screen reader trips on"
                : string.Create(CultureInfo.InvariantCulture, $"audit: {issues.Count} in this GUI"));
        foreach (AccessIssue issue in issues)
        {
            string lead = (issue.Target != null) ? Queries.Label(issue.Target) : string.Empty;
            _ = Text(body, "iline", lead + ": " + issue.Message);
        }
    }

    // One line of the styles section: a declaration, or what code or an ancestor set.
    private sealed class StyleLine
    {
        public string Property { get; set; } = string.Empty;

        public string Value { get; set; } = string.Empty;

        public bool Won { get; set; } = true;

        public bool Important { get; set; }

        public bool Editable { get; set; }

        public bool Inline { get; set; }

        public StyleRule? Rule { get; set; }
    }

    // The styles section's lines under one header (a rule, the inline style, code, an ancestor).
    private sealed class StyleGroup
    {
        public string Header { get; set; } = string.Empty;

        public List<StyleLine> Lines { get; } = [];
    }
}
