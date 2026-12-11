using System;
using System.Collections.Generic;
using Diligent.Core;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

/// A bar of tool buttons, menu buttons, separators, spacers and any other widget.
[GuiReflect(true)]
public partial class ToolBar : UIWidget
{
    private readonly ToolBarOverflow m_overflow;

    // Not owned: the bar's children.
    private readonly List<Node> m_hidden = [];

    private Menu? m_menu;
    private bool m_vertical;

    public ToolBar()
    {
        Tag = "toolbar";

        // The core has no tool bar role yet.
        AccessRoleName = "group";
        FocusGroup = true;
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                // Its separators stand up.
                s.Direction = FlexDirection.Row;
                s.ColumnGap = 2.0f;
                s.RowGap = 2.0f;
                s.AlignItems = Align.Center;

                // Never held at its items' length: what does not fit overflows (across, its
                // content's minimum holds).
                s.MinWidth = LayoutLength.Px(0.0f);
            });

            Padding = new Thickness(4.0f, 2.0f, 4.0f, 2.0f);
        }

        m_overflow = new ToolBarOverflow
        {
            Visible = false,
        };

        m_overflow.SetOnClick(OpenOverflow);
        AddChild(m_overflow);
    }

    /// Its items run down (`orientation: vertical`) rather than along.
    public bool IsVertical
    {
        get => m_vertical;
        set
        {
            m_vertical = value;
            m_overflow.VerticalInternal = value;
            KeepDirection();
            RequestLayout();
        }
    }

    [GuiProperty("orientation")]
    public string OrientationName
    {
        get => IsVertical ? "vertical" : "horizontal";
        set => IsVertical = ParseUtil.Trim(value).Equals("vertical", StringComparison.Ordinal);
    }

    /// The items that did not fit, in bar order (what the overflow menu lists).
    public IReadOnlyList<Node> Overflowed => m_hidden;

    public Node OverflowButton => m_overflow;

    /// The overflow menu, while it is open.
    public Menu? OverflowMenu => ((m_menu != null) && m_menu.IsOpen) ? m_menu : null;

    /// Lists what did not fit in a menu below the overflow button: a command's item for a button
    /// bound to one (its checked state too), a click's for one with a click, a menu button's
    /// opening its menu there; separators between the groups.
    public void OpenOverflow()
    {
        m_menu = new Menu();
        ShareTextStyle(m_menu, false);
        m_menu.SetAutoWidth(true);
        bool pendingSeparator = false;
        bool any = false;
        foreach (Node node in m_hidden)
        {
            if (IsSeparator(node))
            {
                pendingSeparator = any;
                continue;
            }

            if (pendingSeparator)
            {
                m_menu.AddSeparator();
            }

            pendingSeparator = false;
            any = true;
            AddOverflowRow(node);
        }

        m_menu.OpenBelow(this, m_overflow);
    }

    public override Float2 MeasureContent(Float2 available)
    {
        // Along: every item that shows now (what it asks while it fits); across: the tallest.
        bool column = IsVertical;
        float gap = column ? LayoutStyle.RowGap : LayoutStyle.ColumnGap;
        float along = 0.0f;
        float across = 0.0f;
        int count = 0;
        for (int i = 0; i < ChildCount; i++)
        {
            Node child = GetChildAt(i)!;
            if (!IsItem(child))
            {
                continue;
            }

            // Each as it would be with nothing in its way: a bar is never narrower across than
            // its widest item, whatever its container offers (a flex row's minimum asks).
            Float2 size = Natural(
                child,
                new Float2(LayoutConstraints.Unbounded, LayoutConstraints.Unbounded));
            along += column ? size.Y : size.X;
            across = CoreMath.Max(across, column ? size.X : size.Y);
            count++;
        }

        if (count > 1)
        {
            along += gap * (count - 1);
        }

        return column ? new Float2(across, along) : new Float2(along, across);
    }

    // Its items, laid out by itself: what fits shows, the rest goes to the overflow menu.
    public override void OnLayout()
    {
        KeepDirection();
        Rect content = ContentBounds;
        bool column = IsVertical;
        float room = column ? content.Height : content.Width;
        float gap = column ? LayoutStyle.RowGap : LayoutStyle.ColumnGap;
        Float2 avail = new Float2(
            column ? content.Width : LayoutConstraints.Unbounded,
            column ? LayoutConstraints.Unbounded : content.Height);

        List<Item> items = [];
        for (int i = 0; i < ChildCount; i++)
        {
            Node child = GetChildAt(i)!;
            if (!IsItem(child))
            {
                continue;
            }

            items.Add(new Item(child, Natural(child, avail), true));
        }

        float Along(Float2 s) => column ? s.Y : s.X;

        // What the shown items take, separators only between shown items.
        float Used(bool withOverflow)
        {
            float total = 0.0f;
            int count = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Shown
                    && (!IsSeparator(items[i].Node) || SeparatorShows(items, i)))
                {
                    total += Along(items[i].Size);
                    count++;
                }
            }

            if (withOverflow)
            {
                total += Along(Natural(m_overflow, avail));
                count++;
            }

            return (count > 1) ? (total + (gap * (count - 1))) : total;
        }

        Shrink(items, Along, Used(false) - room, column);

        // Hide the lowest priority first, the last of a priority first, until what shows fits.
        bool hiding = Used(false) > room + 0.5f;
        while (hiding && (Used(true) > room + 0.5f))
        {
            int pick = -1;
            for (int i = 0; i < items.Count; i++)
            {
                if (!items[i].Shown || !CanOverflow(items[i].Node))
                {
                    continue;
                }

                if ((pick < 0) || (Priority(items[i].Node) <= Priority(items[pick].Node)))
                {
                    pick = i;
                }
            }

            if (pick < 0)
            {
                // What is left cannot go.
                break;
            }

            Item hide = items[pick];
            hide.Shown = false;
            items[pick] = hide;
        }

        // A separator shows only between shown items; one left out is a break between groups in
        // the overflow menu.
        List<bool> shows = [];
        for (int i = 0; i < items.Count; i++)
        {
            shows.Add(
                items[i].Shown && (!IsSeparator(items[i].Node) || SeparatorShows(items, i)));
        }

        m_hidden.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            Item item = items[i];
            item.Shown = shows[i];
            items[i] = item;
            if (!shows[i])
            {
                m_hidden.Add(items[i].Node);
            }
        }

        bool overflowing = HasHiddenItem();

        // Spacers share what is left.
        float grow = 0.0f;
        foreach (Item item in items)
        {
            if (item.Shown)
            {
                grow += item.Node.LayoutStyle.Grow;
            }
        }

        float left = CoreMath.Max(0.0f, room - Used(overflowing));

        bool reverse = !column && IsRightToLeft;
        float at = 0.0f;

        // An item's slot takes its margins (its natural size has them); its box sits inside them.
        // Across, it stretches only when it has no size of its own there (a separator a sheet
        // makes shorter than the bar), and is centred otherwise.
        void Place(Node node, Float2 size, float extent)
        {
            LayoutStyle s = node.LayoutStyle;
            Thickness m = s.Margin;
            float crossBefore = column ? m.Left : m.Top;
            float crossMargins = column ? m.TotalHorizontal : m.TotalVertical;
            float crossRoom = CoreMath.Max(
                0.0f, (column ? content.Width : content.Height) - crossMargins);
            bool stretch = (s.AlignSelf == Align.Stretch)
                && (column ? s.Width : s.Height).IsAuto;
            float cross = stretch
                ? crossRoom
                : CoreMath.Min(
                    CoreMath.Max(0.0f, (column ? size.X : size.Y) - crossMargins), crossRoom);
            float crossAt = crossBefore + ((crossRoom - cross) * 0.5f);
            Rect r;
            if (column)
            {
                r = new Rect(
                    content.X + crossAt,
                    content.Y + at + m.Top,
                    cross,
                    CoreMath.Max(0.0f, extent - m.TotalVertical));
            }
            else
            {
                float slot = reverse
                    ? (content.X + content.Width - at - extent)
                    : (content.X + at);
                r = new Rect(
                    slot + m.Left,
                    content.Y + crossAt,
                    CoreMath.Max(0.0f, extent - m.TotalHorizontal),
                    cross);
            }

            node.Arrange(r);
            at += extent + gap;
        }

        foreach (Item item in items)
        {
            item.Node.Visible = item.Shown;
            if (!item.Shown)
            {
                item.Node.Arrange(new Rect(content.X, content.Y, 0.0f, 0.0f));
                continue;
            }

            float extent = Along(item.Size);
            if ((grow > 0.0f) && (item.Node.LayoutStyle.Grow > 0.0f))
            {
                extent += left * item.Node.LayoutStyle.Grow / grow;
            }

            Place(item.Node, item.Size, extent);
        }

        m_overflow.Visible = overflowing;
        if (overflowing)
        {
            // At the bar's end, whatever is left before it.
            Float2 size = Natural(m_overflow, avail);
            at = room - Along(size);
            Place(m_overflow, size, Along(size));
        }
        else
        {
            m_overflow.Arrange(new Rect(content.X, content.Y, 0.0f, 0.0f));
        }
    }

    private static bool IsSeparator(Node node) => node is Separator;

    // A row of a menu can stand for it: a tool button (a menu button among them) or a separator.
    private static bool CanOverflow(Node node) => (node is ToolButton) || IsSeparator(node);

    private static int Priority(Node node) =>
        (node is ToolButton button) ? button.OverflowPriority : 0;

    // Its border box with its margins, as it would be with nothing in its way.
    private static Float2 Natural(Node node, Float2 available)
    {
        LayoutConstraints constraints = new LayoutConstraints
        {
            Max = available,
        };

        Float2 size = node.Measure(constraints);
        Thickness m = node.LayoutStyle.Margin;
        return new Float2(size.X + m.TotalHorizontal, size.Y + m.TotalVertical);
    }

    // How much of `extent` an item may give up along the bar: down to its own minimum when it
    // shrinks and sets one; none for an automatic minimum (its content).
    private static float ShrinkRoom(Node node, float extent, bool column)
    {
        LayoutStyle s = node.LayoutStyle;
        if (s.Shrink <= 0.0f)
        {
            return 0.0f;
        }

        LayoutLength min = column ? s.MinHeight : s.MinWidth;
        if (min.IsAuto)
        {
            return 0.0f;
        }

        float floor = (min.Resolve(0.0f) ?? 0.0f)
            + (column ? s.Margin.TotalVertical : s.Margin.TotalHorizontal);
        return CoreMath.Max(0.0f, extent - floor);
    }

    // An item that may shrink (flex-shrink with a minimum of its own, as a label that ellipsizes:
    // CSS's automatic minimum keeps the rest at their content) gives up its room first, down to
    // that minimum, so a long text never pushes the tools out of the bar.
    private static void Shrink(List<Item> items, System.Func<Float2, float> along, float over,
        bool column)
    {
        float weight = 0.0f;
        float give = 0.0f;
        foreach (Item item in items)
        {
            float spare = ShrinkRoom(item.Node, along(item.Size), column);
            if (spare > 0.0f)
            {
                weight += item.Node.LayoutStyle.Shrink * along(item.Size);
                give += spare;
            }
        }

        if ((over <= 0.0f) || (weight <= 0.0f))
        {
            return;
        }

        // Each by its share of the shrink (CSS: flex-shrink times its size), held at its minimum.
        float leftToTake = CoreMath.Min(over, give);
        for (int round = 0; (round < 4) && (leftToTake > 0.01f); round++)
        {
            float share = 0.0f;
            foreach (Item item in items)
            {
                if (ShrinkRoom(item.Node, along(item.Size), column) > 0.0f)
                {
                    share += item.Node.LayoutStyle.Shrink * along(item.Size);
                }
            }

            if (share <= 0.0f)
            {
                break;
            }

            float cut = leftToTake;
            for (int i = 0; i < items.Count; i++)
            {
                float spare = ShrinkRoom(items[i].Node, along(items[i].Size), column);
                if (spare <= 0.0f)
                {
                    continue;
                }

                float take = CoreMath.Min(
                    spare,
                    cut * items[i].Node.LayoutStyle.Shrink * along(items[i].Size) / share);
                Item item = items[i];
                if (column)
                {
                    item.Size = new Float2(item.Size.X, item.Size.Y - take);
                }
                else
                {
                    item.Size = new Float2(item.Size.X - take, item.Size.Y);
                }

                items[i] = item;
                leftToTake -= take;
            }
        }
    }

    private static bool SeparatorShows(List<Item> items, int at)
    {
        // Only between two shown items that are not separators, and not after another shown one.
        bool before = false;
        for (int i = at - 1; i >= 0; i--)
        {
            if (!items[i].Shown)
            {
                continue;
            }

            if (IsSeparator(items[i].Node))
            {
                // The one before shows (or is itself left out): one break is enough.
                return false;
            }

            before = true;
            break;
        }

        if (!before)
        {
            return false;
        }

        for (int i = at + 1; i < items.Count; i++)
        {
            if (items[i].Shown && !IsSeparator(items[i].Node))
            {
                return true;
            }
        }

        return false;
    }

    // One of its items: displayed and in its flow. Not its overflow button, nor a popup it opened
    // (the overflow menu is its child while open, in the top layer), nor what stands out of the
    // flow.
    private bool IsItem(Node node) =>
        (node != m_overflow) && node.Displayed && !node.InTopLayer
            && (node.LayoutStyle.Placement != Diligent.GUI.Position.Absolute);

    private bool HasHiddenItem()
    {
        foreach (Node node in m_hidden)
        {
            if (!IsSeparator(node))
            {
                return true;
            }
        }

        return false;
    }

    private void AddOverflowRow(Node node)
    {
        if (node is not ToolButton button)
        {
            return;
        }

        if ((button is ToolMenuButton menuButton) && !menuButton.IsSplit)
        {
            // Its menu opens where it went: below the overflow button.
            MenuItem row = m_menu!.AddItem(
                button.Label, () => menuButton.OpenMenu(m_overflow));
            row.Enabled = button.IsTreeEnabled;
            return;
        }

        if (button.HasCommand)
        {
            MenuItem row = new MenuItem
            {
                Checkable = button.IsToggle,

                // Its label, keys, state: the command's.
                Command = button.Command,
            };

            string own = button.Text;
            if (own.Length != 0)
            {
                row.Text = own;
            }

            m_menu!.AdoptItem(row);
            return;
        }

        MenuItem clickRow = m_menu!.AddItem(
            button.Label, () => _ = button.HandleActivate());
        clickRow.Enabled = button.IsTreeEnabled;
    }

    // Its flex direction follows its orientation, pinned as code's: its separators read it to
    // stand up or lie across. Its orientation is the truth, since a restyle (its `orientation` set
    // from markup under the sheet's hand) returns an unpinned direction to its default.
    private void KeepDirection()
    {
        FlexDirection wanted = m_vertical ? FlexDirection.Column : FlexDirection.Row;
        if (LayoutStyle.Direction == wanted)
        {
            return;
        }

        LayoutStyle style = new LayoutStyle();
        style.Set(LayoutStyle);
        style.Direction = wanted;

        // Along, it gives way (what does not fit overflows); across, its content's minimum holds.
        style.MinWidth = m_vertical ? default : LayoutLength.Px(0.0f);
        style.MinHeight = m_vertical ? LayoutLength.Px(0.0f) : default;
        LayoutStyle = style;
        for (int i = 0; i < ChildCount; i++)
        {
            if (IsSeparator(GetChildAt(i)!))
            {
                // Its thickness lies along the other axis now.
                GetChildAt(i)!.RequestLayout();
            }
        }
    }

    private struct Item
    {
        public Item(Node node, Float2 size, bool shown)
        {
            Node = node;
            Size = size;
            Shown = shown;
        }

        public Node Node { get; set; }

        public Float2 Size { get; set; }

        public bool Shown { get; set; }
    }
}
