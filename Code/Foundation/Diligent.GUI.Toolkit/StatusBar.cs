using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// The status bar: items registered by id in a start zone and an end zone (the start zone takes
// what is left, so the end zone's items keep their place), ordered within their zone, and a
// message at the start of the start zone, held until replaced or for so many seconds on the GUI's
// clock. An item with a title can be hidden: the bar's context menu lists them as checked rows,
// and an application hears each change (to keep it with its settings).

/// Where on the bar an item goes.
public enum StatusZone : byte
{
    /// After the message, taking what is left.
    Start,

    /// At the bar's end.
    End,
}

/// One item of a status bar: what it shows is its children.
[GuiReflect(true)]
public partial class StatusItem : UIWidget
{
    private StatusZone m_zone = StatusZone.Start;
    private string m_title = string.Empty;

    // The bar it was added to, which holds it.
    private StatusBar? m_bar;

    public StatusItem()
    {
        Tag = "statusitem";
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Row;
                s.AlignItems = Align.Center;
                s.ColumnGap = 4.0f;
                s.Shrink = 0.0f;
            });
        }
    }

    /// Its zone (`zone`: start or end).
    public StatusZone Zone
    {
        get => m_zone;
        set
        {
            m_zone = value;
            Rehome();
        }
    }

    [GuiProperty("zone")]
    public string ZoneName
    {
        get => (m_zone == StatusZone.End) ? "end" : "start";
        set => Zone = ParseUtil.Trim(value).Equals("end", StringComparison.Ordinal)
            ? StatusZone.End
            : StatusZone.Start;
    }

    /// Its place in its zone: lower first, ties in the order they came (the layout's `order`).
    public int Order
    {
        get => LayoutStyle.Order;
        set
        {
            int order = value;
            EditLayoutStyle(s => s.Order = order);
        }
    }

    /// What the bar's menu calls it (`title`); with none it cannot be hidden from there.
    [GuiProperty("title", GuiPropertyFlags.Translatable)]
    public string Title
    {
        get => m_title;
        set => m_title = value ?? string.Empty;
    }

    internal StatusBar? BarInternal
    {
        get => m_bar;
        set => m_bar = value;
    }

    private void Rehome()
    {
        if ((m_bar != null) && (Parent != null))
        {
            m_bar.PlaceInternal(this);
        }
    }
}

[GuiReflect(true)]
public partial class StatusBar : UIWidget
{
    private readonly Panel m_start;
    private readonly Panel m_end;
    private readonly Label m_message;

    private Menu? m_menu;
    private MarkupChildHost? m_markupHost;
    private System.Action<string, bool>? m_onShownChanged;
    private uint m_messageId;

    // What is left of the timed message's seconds.
    private float m_messageLeft;

    public StatusBar()
    {
        Tag = "statusbar";

        // The core has no status role yet.
        AccessRoleName = "group";
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Row;
                s.AlignItems = Align.Center;
                s.ColumnGap = 12.0f;
            });

            Padding = new Thickness(8.0f, 2.0f, 8.0f, 2.0f);
        }

        m_start = MakeZone("start");
        m_start.EditLayoutStyle(s =>
        {
            s.Grow = 1.0f;
            s.Shrink = 1.0f;
            s.MinWidth = LayoutLength.Px(0.0f);

            // A long message gives way to the end zone.
            s.OverflowX = Overflow.Hidden;
        });

        m_end = MakeZone("end");
        m_message = new Label();
        m_message.AddClass("message");
        m_message.Displayed = false;
        m_message.EditLayoutStyle(s =>
        {
            s.Shrink = 1.0f;
            s.MinWidth = LayoutLength.Px(0.0f);

            // Before every item.
            s.Order = -1000000;
        });

        m_start.AddChild(m_message);
    }

    /// The message shown now (empty: none).
    public string Message => m_message.Displayed ? m_message.Text : string.Empty;

    public Label MessagePart => m_message;

    /// The menu of the items that can be hidden, while it is open.
    public Menu? ItemsMenu => ((m_menu != null) && m_menu.IsOpen) ? m_menu : null;

    /// Markup's children are its items (StatusItem), each placed as it arrives.
    public override Node ChildHost
    {
        get
        {
            if (m_markupHost == null)
            {
                m_markupHost = new MarkupChildHost(host =>
                {
                    while (host.ChildCount != 0)
                    {
                        Node child = host.GetChildAt(0)!;
                        host.RemoveChild(child);
                        if (child is StatusItem item)
                        {
                            AddItem(item);
                        }
                    }
                });

                AddChild(m_markupHost);
            }

            return m_markupHost;
        }
    }

    /// Adds `item` to its zone, in its order. Its id (Id) is what the bar knows it by.
    public void AddItem(StatusItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        item.BarInternal = this;
        PlaceInternal(item);
    }

    /// Takes the item `id` off the bar; false when there is none.
    public bool RemoveItem(ReadOnlySpan<char> id)
    {
        StatusItem? item = FindItem(id);
        if (item == null)
        {
            return false;
        }

        item.BarInternal = null;
        item.RemoveFromParent();
        return true;
    }

    /// The item `id`, or null.
    public StatusItem? FindItem(ReadOnlySpan<char> id)
    {
        Node[] zones = [m_start, m_end];
        foreach (Node zone in zones)
        {
            for (int i = 0; i < zone.ChildCount; i++)
            {
                if ((zone.GetChildAt(i) is StatusItem item)
                    && id.Equals(item.Id, StringComparison.Ordinal))
                {
                    return item;
                }
            }
        }

        return null;
    }

    /// The items of `zone`, in order, appended to `outItems`.
    public void GetItems(StatusZone zone, List<StatusItem> outItems)
    {
        ArgumentNullException.ThrowIfNull(outItems);

        int first = outItems.Count;
        Node host = (zone == StatusZone.End) ? m_end : m_start;
        for (int i = 0; i < host.ChildCount; i++)
        {
            if (host.GetChildAt(i) is StatusItem item)
            {
                int at = outItems.Count;
                while ((at > first) && (outItems[at - 1].Order > item.Order))
                {
                    at--;
                }

                outItems.Insert(at, item);
            }
        }
    }

    /// Shows or hides the item `id` (what the bar's menu does); false when there is none.
    public bool SetItemShown(string id, bool shown)
    {
        StatusItem? item = FindItem(id);
        if (item == null)
        {
            return false;
        }

        if (item.Displayed == shown)
        {
            return true;
        }

        item.Displayed = shown;
        m_onShownChanged?.Invoke(id, shown);
        return true;
    }

    public bool IsItemShown(ReadOnlySpan<char> id)
    {
        StatusItem? item = FindItem(id);
        return (item != null) && item.Displayed;
    }

    /// Told when the user (or SetItemShown) shows or hides an item, to keep it with the settings.
    public void SetOnItemShownChanged(System.Action<string, bool>? changed) =>
        m_onShownChanged = changed;

    /// Shows `text` at the start: until another replaces it or it is cleared (`seconds` 0), or for
    /// `seconds` on the GUI's clock.
    public void ShowMessage(string text, float seconds = 0.0f)
    {
        text ??= string.Empty;
        m_messageId++;
        m_message.Text = text;
        m_message.Displayed = text.Length != 0;
        if ((seconds <= 0.0f) || (text.Length == 0))
        {
            return;
        }

        uint shown = m_messageId;
        m_messageLeft = seconds;
        RunAction(new TickAction(elapsed =>
        {
            if (m_messageId != shown)
            {
                // Replaced: its own time counts now.
                return false;
            }

            m_messageLeft -= (float)elapsed.TotalSeconds;
            if (m_messageLeft > 0.0f)
            {
                return true;
            }

            ClearMessage();
            return false;
        }));
    }

    public void ClearMessage() => ShowMessage(string.Empty);

    /// Lists the items with a title, checked while they show; picking one shows or hides it. Opens
    /// at `position` (in this GUI's root); false when no item can be hidden.
    public bool OpenItemsMenu(Float2 position)
    {
        m_menu = new Menu();
        ShareTextStyle(m_menu, false);
        m_menu.SetAutoWidth(true);
        bool any = false;
        StatusZone[] zones = [StatusZone.Start, StatusZone.End];
        List<StatusItem> items = [];
        foreach (StatusZone zone in zones)
        {
            items.Clear();
            GetItems(zone, items);
            foreach (StatusItem item in items)
            {
                if (item.Title.Length == 0)
                {
                    continue;
                }

                string id = item.Id;
                _ = m_menu.AddCheckItem(
                    item.Title, item.Displayed, shown => _ = SetItemShown(id, shown));
                any = true;
            }
        }

        if (!any)
        {
            return false;
        }

        m_menu.Open(this, position);
        return true;
    }

    // Into its zone, last (its order places it among the others there).
    internal void PlaceInternal(StatusItem item)
    {
        item.RemoveFromParent();
        ((item.Zone == StatusZone.End) ? m_end : m_start).AddChild(item);
    }

    protected override void OnContextMenu(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        Node? top = RootNode;
        if ((top != null) && OpenItemsMenu(top.ConvertToNodeSpace(e.Position)))
        {
            e.Handled = true;
        }
    }

    private Panel MakeZone(string name)
    {
        Panel zone = new Panel();
        zone.AddClass(name);
        zone.EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Row;
            s.AlignItems = Align.Center;
            s.ColumnGap = 12.0f;
            s.Shrink = 0.0f;
        });

        AddChild(zone);
        return zone;
    }
}
