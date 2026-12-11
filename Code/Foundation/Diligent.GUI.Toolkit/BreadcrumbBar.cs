using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// The breadcrumb bar: where a view is, as segments from its root to the current one, each carrying
// its target (an id the application gets back), so the application keeps no table beside it. A
// click navigates on release; the last segment is the current one, shown so and inert. When the
// segments do not fit, the current one and as many before it as fit stay, filled from the end, and
// the rest fold into a "…" button whose menu lists them. One tab stop: Left and Right move along it
// (mirrored right to left, where its segments run right to left and its chevrons turn), Return
// navigates. Given a children callback, each chevron opens a menu of what lies in the segment
// before it (Down on a segment too), a child chosen navigated to. The segments but the current take
// drops of the application's types. Opt-in, a click on the bar's empty end makes it a field holding
// the current item's id (the path), Return giving the text to the application, Escape or focus
// leaving putting the segments back. History (back, forward, up) is the view's that holds it.
//
// WHAT THE PORT LEFT OUT: the Beef kept the segments while the field's own context menu was open,
// by asking the field for it. The GUI's text editing has no context menu ported yet (TextEditBase
// says so), so focus leaving the field always ends the edit; the check comes back with that menu.

/// One segment of a breadcrumb bar: what it shows and what navigating to it means. A class: it
/// owns its text; Set copies another into it.
public sealed class BreadcrumbItem
{
    public BreadcrumbItem()
    {
    }

    public BreadcrumbItem(string id, string text)
    {
        Id = id;
        Text = text;
    }

    public BreadcrumbItem(string id, string text, string tooltip)
    {
        Id = id;
        Text = text;
        Tooltip = tooltip;
    }

    public BreadcrumbItem(string id, string text, string tooltip, string icon)
    {
        Id = id;
        Text = text;
        Tooltip = tooltip;
        Icon = icon;
    }

    /// What the application gets back (a folder's path, a node's id).
    public string Id { get; set; } = string.Empty;

    /// What it shows.
    public string Text { get; set; } = string.Empty;

    /// Shown on hover (the full path); empty: none.
    public string Tooltip { get; set; } = string.Empty;

    /// An icon's path, loaded as a button's; empty: none.
    public string Icon { get; set; } = string.Empty;

    public void Set(BreadcrumbItem other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Id = other.Id;
        Text = other.Text;
        Tooltip = other.Tooltip;
        Icon = other.Icon;
    }
}

/// A segment: a button with the item's text and icon (`crumb`; the current one `.current`).
[GuiReflect]
public partial class BreadcrumbSegment : Button
{
    // The bar that holds it.
    private BreadcrumbBar? m_bar;
    private int m_index;

    public BreadcrumbSegment()
    {
        Tag = "crumb";
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                s.Shrink = 0.0f;
                s.MinWidth = LayoutLength.Px(0.0f);
            });
        }
    }

    /// Whether it is the current segment, to a screen reader (its description).
    [GuiProperty("", GuiPropertyFlags.None, "description")]
    public string AccessDescription => HasClass("current") ? "current" : string.Empty;

    internal BreadcrumbBar? BarInternal
    {
        get => m_bar;
        set => m_bar = value;
    }

    internal int IndexInternal
    {
        get => m_index;
        set => m_index = value;
    }

    // A drop of the bar's types, on a segment but the current.
    protected override void OnDragQuery(DropQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        if ((m_bar != null) && m_bar.TakesDropInternal(m_index, query.Payload.Type))
        {
            query.Accept();
        }
    }

    protected override void OnDrop(DragEvent e) => m_bar?.DroppedInternal(m_index, e);
}

/// The mark between two segments (`crumbseparator`): a chevron toward the current one; given a
/// children callback, a button opening the menu of what lies in the segment before it (`.menu`).
[GuiReflect]
public partial class BreadcrumbSeparator : Button
{
    private int m_owner;

    public BreadcrumbSeparator()
    {
        Tag = "crumbseparator";

        // Its menu opens from the keys by Down on the segment.
        TabFocusable = false;
        HitTestVisible = false;

        // Drawn pointing right; right to left, it points left.
        MirrorOnRtl = true;
    }

    /// The segment whose children its menu lists.
    public int Owner => m_owner;

    internal int OwnerInternal
    {
        get => m_owner;
        set => m_owner = value;
    }

    public override Float2 MeasureContent(Float2 available) => new Float2(8.0f, 10.0f);

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        Rect c = ContentBounds;
        float cx = c.X + (c.Width * 0.5f);
        float cy = c.Y + (c.Height * 0.5f);
        PathBuilder chevron = new PathBuilder();
        chevron.MoveTo(cx - 1.5f, cy - 3.5f);
        chevron.LineTo(cx + 2.0f, cy);
        chevron.LineTo(cx - 1.5f, cy + 3.5f);
        ctx.VG.StrokePath(
            chevron.ToPath(),
            TextColor,
            new StrokeStyle(1.25f, VGLineCap.Round, VGLineJoin.Round));
    }
}

[GuiReflect(true)]
public partial class BreadcrumbBar : UIWidget
{
    private readonly List<BreadcrumbItem> m_items = [];
    private readonly List<BreadcrumbSegment> m_segments = [];

    // [i - 1]: before segment i.
    private readonly List<BreadcrumbSeparator> m_separators = [];
    private readonly Button m_overflow;
    private readonly BreadcrumbSeparator m_overflowSeparator;

    // What the open chevron's menu lists.
    private readonly List<BreadcrumbItem> m_children = [];

    private Menu? m_menu;

    // The path, while it is edited.
    private TextField? m_field;

    // The item that takes Tab (one of its children, not held).
    private Node? m_roving;
    private int m_folded;
    private bool m_pathEditable;
    private bool m_editingPath;
    private string m_dropTypes = string.Empty;
    private System.Action<BreadcrumbItem>? m_onNavigate;
    private System.Action<BreadcrumbItem, List<BreadcrumbItem>>? m_onChildren;
    private System.Action<BreadcrumbItem, DragPayload, DropEffect>? m_onDrop;
    private System.Action<string>? m_onPathSubmitted;

    public BreadcrumbBar()
    {
        Tag = "breadcrumbbar";

        // The core has no navigation role yet.
        AccessRoleName = "group";
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Row;
                s.AlignItems = Align.Center;
                s.ColumnGap = 2.0f;

                // Never held at its segments' length: they fold.
                s.MinWidth = LayoutLength.Px(0.0f);
            });

            Padding = new Thickness(4.0f, 2.0f, 4.0f, 2.0f);
        }

        m_overflow = new Button
        {
            Tag = "crumboverflow",
            Visible = false,
        };

        m_overflow.SetOnClick(OpenOverflow);
        AddChild(m_overflow);
        m_overflowSeparator = MakeSeparator();
        m_overflowSeparator.Visible = false;
    }

    public int ItemCount => m_items.Count;

    /// Whether a click on its empty end edits the path as text (off by default).
    public bool IsPathEditable
    {
        get => m_pathEditable;
        set => m_pathEditable = value;
    }

    public bool IsEditingPath => m_editingPath;

    public TextField? PathField => m_field;

    /// How many segments, from the root, folded into the overflow menu (0: all show).
    public int FoldedCount => m_folded;

    public Button OverflowButton => m_overflow;

    /// Its segments, from the root to the current one (the last); copies kept.
    public void SetItems(IReadOnlyList<BreadcrumbItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        foreach (BreadcrumbSegment segment in m_segments)
        {
            RemoveChild(segment);
        }

        foreach (BreadcrumbSeparator separator in m_separators)
        {
            RemoveChild(separator);
        }

        m_segments.Clear();
        m_separators.Clear();
        m_items.Clear();
        m_roving = null;
        if (m_editingPath)
        {
            EndPathEdit(false);
        }

        for (int i = 0; i < items.Count; i++)
        {
            BreadcrumbItem item = items[i];
            BreadcrumbItem copy = new BreadcrumbItem();
            copy.Set(item);
            m_items.Add(copy);
            if (i > 0)
            {
                BreadcrumbSeparator separator = MakeSeparator();
                separator.OwnerInternal = i - 1;
                m_separators.Add(separator);
            }

            BreadcrumbSegment segment = new BreadcrumbSegment
            {
                BarInternal = this,
                IndexInternal = i,
                Text = item.Text,
            };

            Label? text = segment.TextPart;
            if (text != null)
            {
                // The current one, when even it does not fit.
                text.TextOverflow = TextOverflow.Ellipsis;
                text.EditLayoutStyle(s => s.MinWidth = LayoutLength.Px(0.0f));
            }

            if (item.Icon.Length != 0)
            {
                segment.Icon = item.Icon;
            }

            segment.Tooltip = item.Tooltip;
            if ((i + 1) == items.Count)
            {
                segment.AddClass("current");
            }

            int index = i;
            segment.SetOnClick(() => _ = Navigate(index));
            AddChild(segment);
            m_segments.Add(segment);
        }

        RequestLayout();
    }

    /// Its segments from a `/` path: each folder's id the path up to it. A leading `/` is a segment
    /// of its own (the root), as is a drive (`C:`); empty parts are skipped.
    public void SetPath(ReadOnlySpan<char> path)
    {
        List<BreadcrumbItem> items = [];
        int at = 0;
        if ((path.Length != 0) && (path[0] == '/'))
        {
            items.Add(new BreadcrumbItem("/", "/", "/"));
            at = 1;
        }

        while (at < path.Length)
        {
            int end = at;
            while ((end < path.Length) && (path[end] != '/'))
            {
                end++;
            }

            if (end > at)
            {
                string upTo = new string(path[..end]);
                items.Add(new BreadcrumbItem(upTo, new string(path[at..end]), upTo));
            }

            at = end + 1;
        }

        SetItems(items);
    }

    public BreadcrumbItem ItemAt(int index) => m_items[index];

    /// Told the item navigated to (a segment clicked, chosen from the overflow menu, or Return).
    public void SetOnNavigate(System.Action<BreadcrumbItem>? callback) =>
        m_onNavigate = callback;

    /// Navigates to segment `index` (as a click does); false for the current one or none.
    public bool Navigate(int index)
    {
        if ((index < 0) || ((index + 1) >= m_items.Count))
        {
            // The current segment is where it is.
            return false;
        }

        if (m_onNavigate != null)
        {
            // The callback may set new items.
            BreadcrumbItem item = new BreadcrumbItem();
            item.Set(m_items[index]);
            m_onNavigate(item);
        }

        return true;
    }

    /// Gives the children of an item (what its chevron's menu lists, appended as new items): with
    /// it, the chevrons are buttons; without (the default), marks.
    public void SetOnChildren(System.Action<BreadcrumbItem, List<BreadcrumbItem>>? callback)
    {
        m_onChildren = callback;
        bool menus = m_onChildren != null;

        void Show(BreadcrumbSeparator separator)
        {
            separator.HitTestVisible = menus;
            if (menus)
            {
                separator.AddClass("menu");
            }
            else
            {
                separator.RemoveClass("menu");
            }
        }

        Show(m_overflowSeparator);
        foreach (BreadcrumbSeparator separator in m_separators)
        {
            Show(separator);
        }
    }

    /// Opens the menu of segment `index`'s children below `anchor` (its chevron, else itself);
    /// choosing one navigates to it. False with no callback or no children.
    public bool OpenChildren(int index, Node anchor)
    {
        if ((m_onChildren == null) || (index < 0) || (index >= m_items.Count))
        {
            return false;
        }

        m_children.Clear();
        m_onChildren(m_items[index], m_children);
        if (m_children.Count == 0)
        {
            return false;
        }

        m_menu = new Menu();
        ShareTextStyle(m_menu, false);
        m_menu.SetAutoWidth(true);
        for (int i = 0; i < m_children.Count; i++)
        {
            int child = i;
            _ = m_menu.AddItem(m_children[i].Text, () =>
            {
                if ((m_onNavigate != null) && (child < m_children.Count))
                {
                    BreadcrumbItem picked = new BreadcrumbItem();
                    picked.Set(m_children[child]);
                    m_onNavigate(picked);
                }
            });
        }

        m_menu.OpenBelow(this, anchor);
        return true;
    }

    /// The menu open now: the overflow's or a chevron's.
    public Menu? GetOpenMenu() => ((m_menu != null) && m_menu.IsOpen) ? m_menu : null;

    /// Segments but the current take drops whose type is among `types` (space-separated).
    public void SetSegmentDropTypes(string types) => m_dropTypes = types ?? string.Empty;

    /// Told a drop on a segment: its item, what was dropped and with what effect.
    public void SetOnSegmentDrop(
        System.Action<BreadcrumbItem, DragPayload, DropEffect>? callback) =>
        m_onDrop = callback;

    /// Told the text typed when Return ends the edit (the application navigates, or not).
    public void SetOnPathSubmitted(System.Action<string>? callback) =>
        m_onPathSubmitted = callback;

    /// Makes it a field holding the current item's id, all selected.
    public void BeginPathEdit()
    {
        if (m_editingPath)
        {
            return;
        }

        if (m_field == null)
        {
            m_field = new TextField();
            m_field.AddClass("path");
            m_field.SetOnSubmit(text => EndPathEdit(true));
            _ = m_field.AddEventListener(
                EventType.FocusLost, e => EndPathEdit(false));
            AddChild(m_field);
        }

        m_editingPath = true;
        m_field.Text = (m_items.Count == 0) ? string.Empty : m_items[^1].Id;
        m_field.Displayed = true;
        m_field.SelectAll();
        m_field.RequestFocus();
        RequestLayout();
    }

    /// Ends the edit: with `submit`, the text goes to the application.
    public void EndPathEdit(bool submit)
    {
        if (!m_editingPath)
        {
            return;
        }

        m_editingPath = false;
        string typed = m_field!.Text;
        bool hadFocus = m_field.IsFocused;
        m_field.Displayed = false;
        RequestLayout();
        if (hadFocus && (m_roving != null))
        {
            // Hidden while the field showed; the layout places it.
            m_roving.Visible = true;
            m_roving.RequestFocus();
        }

        if (submit)
        {
            m_onPathSubmitted?.Invoke(typed);
        }
    }

    /// The segments, from the root.
    public BreadcrumbSegment SegmentAt(int index) => m_segments[index];

    /// The separator before segment `index` (from 1).
    public BreadcrumbSeparator SeparatorBefore(int index) => m_separators[index - 1];

    /// Lists the folded segments below the "…" button; choosing one navigates to it.
    public void OpenOverflow()
    {
        m_menu = new Menu();
        ShareTextStyle(m_menu, false);
        m_menu.SetAutoWidth(true);
        for (int i = 0; i < m_folded; i++)
        {
            int index = i;
            _ = m_menu.AddItem(m_items[i].Text, () => _ = Navigate(index));
        }

        m_menu.OpenBelow(this, m_overflow);
    }

    public override Float2 MeasureContent(Float2 available)
    {
        // Every segment and separator as it would be with nothing in its way (what it asks while
        // all fit), as tall as the tallest.
        float gap = LayoutStyle.ColumnGap;
        float along = 0.0f;
        float across = 0.0f;
        int count = 0;

        void Add(Node node)
        {
            Float2 size = Natural(node);
            along += size.X;
            across = CoreMath.Max(across, size.Y);
            count++;
        }

        for (int i = 0; i < m_segments.Count; i++)
        {
            if (i > 0)
            {
                Add(m_separators[i - 1]);
            }

            Add(m_segments[i]);
        }

        if (count > 1)
        {
            along += gap * (count - 1);
        }

        return new Float2(along, across);
    }

    // Its segments, laid out by itself: from the end, as many as fit; the rest folded.
    public override void OnLayout()
    {
        Rect content = ContentBounds;
        float gap = LayoutStyle.ColumnGap;
        int count = m_segments.Count;

        void Hide(Node node)
        {
            node.Visible = false;
            node.Arrange(new Rect(content.X, content.Y, 0.0f, 0.0f));
        }

        if (m_editingPath)
        {
            // The field over the whole bar, the segments away.
            Hide(m_overflow);
            Hide(m_overflowSeparator);
            foreach (BreadcrumbSegment segment in m_segments)
            {
                Hide(segment);
            }

            foreach (BreadcrumbSeparator separator in m_separators)
            {
                Hide(separator);
            }

            m_field!.Arrange(content);
            return;
        }

        List<Float2> segments = [];
        List<Float2> separators = [];
        for (int i = 0; i < count; i++)
        {
            segments.Add(Natural(m_segments[i]));
            if (i > 0)
            {
                separators.Add(Natural(m_separators[i - 1]));
            }
        }

        // "…" where the font draws it, else three full stops (a baked atlas may lack it).
        m_overflow.Text = TextLayout.EllipsisFor(m_overflow.Font);
        Float2 overflow = Natural(m_overflow);
        Float2 overflowSeparator = Natural(m_overflowSeparator);

        // What segments `first` to the last take, with the "…" and its separator before them when
        // any fold.
        float Used(int from)
        {
            float total = 0.0f;
            int items = 0;
            for (int i = from; i < count; i++)
            {
                if (i > from)
                {
                    total += separators[i - 1].X;
                    items++;
                }

                total += segments[i].X;
                items++;
            }

            if (from > 0)
            {
                total += overflow.X + overflowSeparator.X;
                items += 2;
            }

            return (items > 1) ? (total + (gap * (items - 1))) : total;
        }

        int first = 0;
        while ((count > 0) && ((first + 1) < count)
            && (Used(first) > (content.Width + 0.5f)))
        {
            first++;
        }

        m_folded = first;
        bool reverse = IsRightToLeft;
        float at = 0.0f;

        void Place(Node node, Float2 size, float extent)
        {
            float height = CoreMath.Min(size.Y, content.Height);
            float y = content.Y + ((content.Height - height) * 0.5f);
            float x = reverse
                ? (content.X + content.Width - at - extent)
                : (content.X + at);
            node.Arrange(new Rect(x, y, CoreMath.Max(0.0f, extent), height));
            at += extent + gap;
        }

        bool folding = first > 0;
        m_overflowSeparator.OwnerInternal = (first > 0) ? (first - 1) : 0;
        m_overflow.Visible = folding;
        m_overflowSeparator.Visible = folding;
        if (folding)
        {
            Place(m_overflow, overflow, overflow.X);
            Place(m_overflowSeparator, overflowSeparator, overflowSeparator.X);
        }
        else
        {
            Hide(m_overflow);
            Hide(m_overflowSeparator);
        }

        for (int i = 0; i < count; i++)
        {
            if (i > 0)
            {
                BreadcrumbSeparator separator = m_separators[i - 1];
                if (i > first)
                {
                    separator.Visible = true;
                    Place(separator, separators[i - 1], separators[i - 1].X);
                }
                else
                {
                    Hide(separator);
                }
            }

            BreadcrumbSegment segment = m_segments[i];
            if (i < first)
            {
                Hide(segment);
                continue;
            }

            segment.Visible = true;

            // The current one, alone and still too long, takes what is left (its text cut short).
            float extent = ((i + 1) == count)
                ? CoreMath.Min(segments[i].X, content.Width - at)
                : segments[i].X;
            Place(segment, segments[i], extent);
        }

        KeepTabStop();
    }

    // The one tab stop goes where focus went among its items.
    public override void OnDescendantFocused(Node focused)
    {
        base.OnDescendantFocused(focused);
        List<Node> stops = [];
        Stops(stops);
        foreach (Node item in stops)
        {
            if (item == focused)
            {
                m_roving = item;
                KeepTabStop();
                return;
            }
        }
    }

    internal bool TakesDropInternal(int index, ReadOnlySpan<char> type)
    {
        if (((index + 1) >= m_items.Count) || (m_dropTypes.Length == 0))
        {
            return false;
        }

        ReadOnlySpan<char> rest = ParseUtil.Trim(m_dropTypes);
        while (rest.Length != 0)
        {
            int end = 0;
            while ((end < rest.Length) && (rest[end] != ' '))
            {
                end++;
            }

            if (type.Equals(rest[..end], StringComparison.Ordinal))
            {
                return true;
            }

            rest = ParseUtil.Trim(rest[end..]);
        }

        return false;
    }

    internal void DroppedInternal(int index, DragEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((m_onDrop != null) && (index >= 0) && (index < m_items.Count))
        {
            BreadcrumbItem item = new BreadcrumbItem();
            item.Set(m_items[index]);
            m_onDrop(item, e.Payload, e.Effect);
        }
    }

    // A click on its empty end edits the path, where it may.
    protected override void OnMouseClick(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((e.Target != this) || (e.Button != MouseButton.Left) || !m_pathEditable
            || m_editingPath)
        {
            return;
        }

        e.Handled = true;
        BeginPathEdit();
    }

    // Left and Right (the other way right to left), Home and End move along its items; Down opens
    // a segment's children; Escape leaves the path's edit.
    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        KeyCode key = (KeyCode)e.KeyCode;
        if (m_editingPath)
        {
            if ((key == KeyCode.Escape) && (e.Modifiers == 0))
            {
                EndPathEdit(false);
                e.Handled = true;
            }

            return;
        }

        if (e.Modifiers != 0)
        {
            return;
        }

        if (key == KeyCode.Down)
        {
            for (int i = 0; i < m_segments.Count; i++)
            {
                if (m_segments[i].IsFocused)
                {
                    Node anchor = (((i + 1) < m_segments.Count) && m_separators[i].Visible)
                        ? m_separators[i]
                        : m_segments[i];
                    if (OpenChildren(i, anchor))
                    {
                        e.Handled = true;
                    }

                    return;
                }
            }

            return;
        }

        List<Node> stops = [];
        Stops(stops);
        if (stops.Count == 0)
        {
            return;
        }

        int at = stops.Count;
        for (int i = 0; i < stops.Count; i++)
        {
            if (stops[i].IsFocused)
            {
                at = i;
            }
        }

        if (at == stops.Count)
        {
            return;
        }

        int next = at;
        int step = InlineStep(key);
        if (step != 0)
        {
            if ((step < 0) && (at > 0))
            {
                next = at - 1;
            }
            else if ((step > 0) && ((at + 1) < stops.Count))
            {
                next = at + 1;
            }
        }
        else if (key == KeyCode.Home)
        {
            next = 0;
        }
        else if (key == KeyCode.End)
        {
            next = stops.Count - 1;
        }
        else
        {
            return;
        }

        e.Handled = true;
        if (next != at)
        {
            stops[next].RequestFocus();
        }
    }

    // Its border box with its margins, as it would be with nothing in its way, a whole number of
    // pixels across: placed on the pixel grid, a fraction short would cut its text with an
    // ellipsis.
    private static Float2 Natural(Node node)
    {
        LayoutConstraints constraints = new LayoutConstraints();
        constraints.Max = new Float2(
            LayoutConstraints.Unbounded, LayoutConstraints.Unbounded);
        Float2 size = node.Measure(constraints);
        Thickness m = node.LayoutStyle.Margin;
        return new Float2(
            CoreMath.Ceil(size.X + m.TotalHorizontal), size.Y + m.TotalVertical);
    }

    private BreadcrumbSeparator MakeSeparator()
    {
        BreadcrumbSeparator separator = new BreadcrumbSeparator();
        separator.SetOnClick(() => _ = OpenChildren(separator.OwnerInternal, separator));
        if (m_onChildren != null)
        {
            separator.HitTestVisible = true;
            separator.AddClass("menu");
        }

        AddChild(separator);
        return separator;
    }

    // What the keys move along, in order: the "…" while segments fold, then the shown segments.
    private void Stops(List<Node> outStops)
    {
        if (m_folded > 0)
        {
            outStops.Add(m_overflow);
        }

        for (int i = m_folded; i < m_segments.Count; i++)
        {
            outStops.Add(m_segments[i]);
        }
    }

    // One of its items takes Tab: the one focus was last on, else the current segment.
    private void KeepTabStop()
    {
        List<Node> stops = [];
        Stops(stops);
        bool held = false;
        foreach (Node item in stops)
        {
            held = held || (item == m_roving);
        }

        if (!held)
        {
            m_roving = (stops.Count == 0) ? null : stops[^1];
        }

        m_overflow.TabFocusable = m_overflow == m_roving;
        foreach (BreadcrumbSegment segment in m_segments)
        {
            segment.TabFocusable = segment == m_roving;
        }
    }
}
