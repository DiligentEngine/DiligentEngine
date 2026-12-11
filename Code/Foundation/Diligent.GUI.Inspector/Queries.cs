using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Diligent.GUI.Inspector;

// What the inspector asks of a GUI, over the core's public API alone: the tree in order, a node
// described (its identity, states, box, reflected properties, bindings, commands and listeners),
// the nodes a selector matches, and a property set through the path markup uses. The panes draw
// these; a tool (an MCP server, once the GUI is hosted) can serve the same answers.
//
// WHERE THE BEEF WROTE FREE FUNCTIONS in a `static {}` block, this is a static class, as every
// other Beef free function in this port became one; and where its records owned their `String`
// fields, these hold strings, which own nothing. Each record keeps its `Set`, which a caller
// reusing one still wants.

/// One node of a tree, as the tree pane lists it.
public sealed class TreeEntry
{
    public Node? Target { get; set; }

    public uint Depth { get; set; }

    public string Label { get; set; } = string.Empty;

    /// Visible and in the layout, with its ancestors.
    public bool Shown { get; set; } = true;

    public void Set(TreeEntry other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Target = other.Target;
        Depth = other.Depth;
        Label = other.Label;
        Shown = other.Shown;
    }
}

/// A reflected property of a node and its value now.
public sealed class ReflectedValue
{
    /// As the type names it.
    public string Name { get; set; } = string.Empty;

    /// As markup and sheets name it (empty when they cannot set it).
    public string CssName { get; set; } = string.Empty;

    /// As text (empty when it has none).
    public string Value { get; set; } = string.Empty;

    /// The key it is translated from (empty when it is not).
    public string Key { get; set; } = string.Empty;

    public bool ReadOnly { get; set; }

    public void Set(ReflectedValue other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Name = other.Name;
        CssName = other.CssName;
        Value = other.Value;
        Key = other.Key;
        ReadOnly = other.ReadOnly;
    }
}

/// What the inspector shows of one node.
public sealed class NodeDescription
{
    public string Type { get; set; } = string.Empty;

    public string Tag { get; set; } = string.Empty;

    public string Id { get; set; } = string.Empty;

    public List<string> Classes { get; } = [];

    /// The pseudo-classes it has now ("hover", "focus"; "(forced)" when forced).
    public List<string> States { get; } = [];

    /// Its border box in the GUI's world.
    public Rect Bounds { get; set; }

    public Thickness Margin { get; set; }

    public Thickness Padding { get; set; }

    public bool Shown { get; set; } = true;

    public bool Enabled { get; set; } = true;

    public bool TabFocusable { get; set; }

    public List<ReflectedValue> Properties { get; } = [];

    public int Bindings { get; set; }

    /// Each command it handles ("menu.open (capture)").
    public List<string> Commands { get; } = [];

    /// Each event it listens for ("click", "keydown (capture)").
    public List<string> Listeners { get; } = [];

    public void Set(NodeDescription other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Type = other.Type;
        Tag = other.Tag;
        Id = other.Id;
        QueriesDetail.CopyStrings(other.Classes, Classes);
        QueriesDetail.CopyStrings(other.States, States);
        Bounds = other.Bounds;
        Margin = other.Margin;
        Padding = other.Padding;
        Shown = other.Shown;
        Enabled = other.Enabled;
        TabFocusable = other.TabFocusable;
        Properties.Clear();
        foreach (ReflectedValue p in other.Properties)
        {
            ReflectedValue copy = new ReflectedValue();
            copy.Set(p);
            Properties.Add(copy);
        }

        Bindings = other.Bindings;
        QueriesDetail.CopyStrings(other.Commands, Commands);
        QueriesDetail.CopyStrings(other.Listeners, Listeners);
    }
}

/// What a screen reader is told of a node.
public sealed class AccessDescription
{
    /// It has a node of its own (else it reads as part of an ancestor).
    public bool Own { get; set; }

    /// When not: the ancestor it reads as part of (its tree label).
    public string ReadAs { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public List<string> States { get; } = [];

    public List<string> Actions { get; } = [];

    public void Set(AccessDescription other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Own = other.Own;
        ReadAs = other.ReadAs;
        Role = other.Role;
        Name = other.Name;
        Value = other.Value;
        Description = other.Description;
        QueriesDetail.CopyStrings(other.States, States);
        QueriesDetail.CopyStrings(other.Actions, Actions);
    }
}

/// One thing a screen reader would trip on.
public sealed class AccessIssue
{
    public Node? Target { get; set; }

    public string Message { get; set; } = string.Empty;

    public void Set(AccessIssue other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Target = other.Target;
        Message = other.Message;
    }
}

public static class Queries
{
    /// A node as a line of the tree: its type, then #id and .classes for a widget
    /// ("Button #ok .primary").
    public static string Label(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);

        StringBuilder text = new StringBuilder(node.GetType().Name);
        if (node is UIWidget widget)
        {
            if (widget.Id.Length != 0)
            {
                _ = text.Append(" #").Append(widget.Id);
            }

            foreach (string cls in widget.Classes)
            {
                _ = text.Append(" .").Append(cls);
            }
        }

        return text.ToString();
    }

    /// The tree under `root` (itself included) in document order, each node at its depth below it,
    /// added to `outEntries`.
    public static void Tree(Node root, List<TreeEntry> outEntries)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(outEntries);

        QueriesDetail.Walk(root, 0, true, outEntries);
    }

    /// `node` described for the inspector, into `outDescription` (a new one).
    public static void Describe(Node node, NodeDescription outDescription)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(outDescription);

        NodeDescription d = outDescription;
        d.Type = node.GetType().Name;
        d.Bounds = node.ScreenBounds;
        d.Margin = node.Margin;
        d.Padding = node.Padding;
        d.Shown = node.IsTreeVisible;
        d.Enabled = node.IsTreeEnabled;
        d.TabFocusable = node.TabFocusable;
        d.Bindings = node.BindingCount;
        uint forced = node.ForcedStyleStates;

        void State(bool on, uint bit, string name)
        {
            bool isForced = (forced & bit) != 0;
            if (!on && !isForced)
            {
                return;
            }

            d.States.Add((isForced && !on) ? (name + " (forced)") : name);
        }

        if (node is UIWidget widget)
        {
            d.Tag = widget.Tag;
            d.Id = widget.Id;
            foreach (string cls in widget.Classes)
            {
                d.Classes.Add(cls);
            }

            uint widgetStates = widget.WidgetStateFlags;
            State(widget.Hovered, Node.StateHover, "hover");
            State(widget.Pressed, Node.StateActive, "active");
            State(widget.IsFocused, Node.StateFocus, "focus");
            State(widget.FocusVisible, Node.StateFocusVisible, "focus-visible");
            State(widget.IsFocusWithin, Node.StateFocusWithin, "focus-within");
            State((widgetStates & WidgetStates.Checked) != 0, Node.StateChecked, "checked");
            State(!widget.Enabled, Node.StateDisabled, "disabled");
            State((widgetStates & WidgetStates.Selected) != 0, Node.StateSelected, "selected");
        }

        // Its reflected properties, its own type's first.
        for (GuiTypeInfo? t = node.GuiType; t != null; t = t.Base)
        {
            foreach (GuiPropertyInfo property in t.OwnProperties)
            {
                ReflectedValue value = new ReflectedValue
                {
                    Name = property.Name,
                    CssName = property.Css,
                    ReadOnly = !property.CanWrite,
                    Key = node.TranslationKey(property.Name) ?? string.Empty,
                };

                // WHERE THE BEEF CONVERTED A VARIANT to a String and asked whether it had one,
                // the coercion answers both at once.
                if (GuiValue.TryCoerce(property.Get(node), typeof(string), out object? text)
                    && (text is string shown))
                {
                    value.Value = shown;
                }

                d.Properties.Add(value);
            }
        }

        node.ForEachCommandHandler((id, phase) =>
            d.Commands.Add((phase == CommandPhase.Capture) ? (id + " (capture)") : id));
        node.ForEachListener((type, capture) =>
        {
            string name = Events.EventTypeName(type);
            string shown = (name.Length != 0) ? name : "(an event)";
            d.Listeners.Add(capture ? (shown + " (capture)") : shown);
        });
    }

    /// What a screen reader is told of `node`, into `outDescription` (a new one).
    public static void DescribeAccess(Node node, AccessDescription outDescription)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(outDescription);

        AccessDescription d = outDescription;
        SceneRoot? root = node.SceneRoot;
        if (root == null)
        {
            return;
        }

        AccessNode a = new AccessNode();
        if (!root.Context.DescribeAccess(node, a))
        {
            for (Node? up = node.Parent; up != null; up = up.Parent)
            {
                if (root.Context.DescribeAccess(up, a))
                {
                    d.ReadAs = Label(up);
                    break;
                }
            }

            return;
        }

        d.Own = true;
        d.Role = Accessibility.AccessRoleName(a.Role);
        d.Name = a.Name;
        d.Value = a.HasNumber
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"{a.Number} (from {a.Min} to {a.Max}, by {a.Step})")
            : a.Value;
        d.Description = a.Description;
        foreach ((uint Bit, string Name) s in QueriesDetail.AccessStates)
        {
            if ((a.States & s.Bit) != 0)
            {
                d.States.Add(s.Name);
            }
        }

        foreach ((AccessAction Action, string Name) s in QueriesDetail.AccessActions)
        {
            if ((a.Actions & Accessibility.AccessActionBit(s.Action)) != 0)
            {
                d.Actions.Add(s.Name);
            }
        }
    }

    /// What under `root` a screen reader would trip on, added to `outIssues`: a control the
    /// keyboard reaches with no name, and an aria relation naming no widget.
    public static void AuditAccess(SceneRoot root, List<AccessIssue> outIssues)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(outIssues);

        QueriesDetail.Audit(root, root, outIssues);
    }

    /// The widgets under `root` (itself included) a CSS selector matches, in document order, added
    /// to `outNodes`.
    public static void Query(Node root, ReadOnlySpan<char> selector, List<Node> outNodes)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(outNodes);

        StyleSelector parsed = new StyleSelector(selector);
        if (parsed.IsEmpty)
        {
            return;
        }

        QueriesDetail.Select(root, parsed, outNodes);
    }

    /// Sets property `name` (its CSS name, or its type's name in any case) to `text` as markup
    /// does: an attribute the widget claims, else inline CSS the next restyle applies (which a
    /// sheet's rules do not outrank). False when the node is no widget, or has no such property or
    /// attribute.
    public static bool SetProperty(Node node, ReadOnlySpan<char> name, ReadOnlySpan<char> text)
    {
        ArgumentNullException.ThrowIfNull(node);

        if (node is not UINode uinode)
        {
            return false;
        }

        // One the widget claims (a label's text).
        if (uinode.SetMarkupAttribute(name, text))
        {
            return true;
        }

        string attribute = name.ToString();
        bool known = StyleProperties.FindStyleProperty(name) != null;
        for (GuiTypeInfo? t = node.GuiType; (t != null) && !known; t = t.Base)
        {
            foreach (GuiPropertyInfo property in t.OwnProperties)
            {
                // A property's own name is PascalCase and markup's camelCase: compared in any
                // case, as the GUI's reflection finds a property by it.
                if ((property.Css.Length != 0)
                    && (name.Equals(property.Css, StringComparison.Ordinal)
                        || name.Equals(property.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    attribute = property.Css;
                    known = true;
                    break;
                }
            }
        }

        if (!known)
        {
            return false;
        }

        uinode.SetInlineStyle(attribute, text);
        return true;
    }
}

/// What Queries keeps out of the public surface.
internal static class QueriesDetail
{
    public static readonly (uint Bit, string Name)[] AccessStates =
    [
        (Accessibility.AccessFocusable, "focusable"),
        (Accessibility.AccessFocused, "focused"),
        (Accessibility.AccessDisabled, "disabled"),
        (Accessibility.AccessChecked, "checked"),
        (Accessibility.AccessMixed, "mixed"),
        (Accessibility.AccessSelected, "selected"),
        (Accessibility.AccessExpanded, "expanded"),
        (Accessibility.AccessCollapsed, "collapsed"),
        (Accessibility.AccessEditable, "editable"),
    ];

    public static readonly (AccessAction Action, string Name)[] AccessActions =
    [
        (AccessAction.Focus, "focus"),
        (AccessAction.Activate, "activate"),
        (AccessAction.SetValue, "set value"),
        (AccessAction.Increment, "increment"),
        (AccessAction.Decrement, "decrement"),
        (AccessAction.ScrollIntoView, "scroll into view"),
        (AccessAction.Expand, "expand"),
        (AccessAction.Collapse, "collapse"),
    ];

    /// `to` made a copy of `from`'s strings.
    public static void CopyStrings(List<string> from, List<string> to)
    {
        to.Clear();
        to.AddRange(from);
    }

    /// `node` and what it holds into `outEntries`, `node` at `depth`; `shown`: its ancestors show.
    public static void Walk(Node node, uint depth, bool shown, List<TreeEntry> outEntries)
    {
        bool here = shown && node.Visible && node.Displayed;
        outEntries.Add(new TreeEntry
        {
            Target = node,
            Depth = depth,
            Label = Queries.Label(node),
            Shown = here,
        });

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child != null)
            {
                Walk(child, depth + 1, here, outEntries);
            }
        }
    }

    /// Whether a widget under `node` (itself included) has the id `id`.
    public static bool HasId(Node node, ReadOnlySpan<char> id)
    {
        if ((node is UIWidget w) && id.Equals(w.Id, StringComparison.Ordinal))
        {
            return true;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if ((child != null) && HasId(child, id))
            {
                return true;
            }
        }

        return false;
    }

    /// An issue for each id in the space separated `ids` no widget under `root` has.
    public static void Relation(SceneRoot root, Node node, string attribute, string ids,
        List<AccessIssue> outIssues)
    {
        int i = 0;
        while (i < ids.Length)
        {
            while ((i < ids.Length) && (ids[i] == ' '))
            {
                i++;
            }

            int start = i;
            while ((i < ids.Length) && (ids[i] != ' '))
            {
                i++;
            }

            if ((i > start) && !HasId(root, ids.AsSpan(start, i - start)))
            {
                outIssues.Add(new AccessIssue
                {
                    Target = node,
                    Message = string.Concat(
                        attribute, " names no widget: #", ids.AsSpan(start, i - start)),
                });
            }
        }
    }

    /// AuditAccess's walk: `node` and what it holds, in `root`.
    public static void Audit(SceneRoot root, Node node, List<AccessIssue> outIssues)
    {
        if (node is UIWidget widget)
        {
            AccessNode a = new AccessNode();
            if (node.TabFocusable && root.Context.DescribeAccess(node, a)
                && (a.Name.Length == 0))
            {
                outIssues.Add(new AccessIssue
                {
                    Target = node,
                    Message = "a focusable " + Accessibility.AccessRoleName(a.Role)
                        + " with no name",
                });
            }

            Relation(root, node, "aria-labelledby", widget.AccessLabelledBy, outIssues);
            Relation(root, node, "aria-describedby", widget.AccessDescribedBy, outIssues);
            Relation(root, node, "aria-controls", widget.AccessControls, outIssues);
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child != null)
            {
                Audit(root, child, outIssues);
            }
        }
    }

    /// Query's walk: the widgets under `node` (itself included) `selector` matches.
    public static void Select(Node node, StyleSelector selector, List<Node> outNodes)
    {
        if ((node is UIWidget widget) && selector.Select(widget))
        {
            outNodes.Add(node);
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child != null)
            {
                Select(child, selector, outNodes);
            }
        }
    }
}
