using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;

namespace Diligent.GUI;

// UIWidget: a UINode with the CSS identity and the inputs the styling engine matches on. Its tag,
// id and classes are what selectors see; it also carries its tooltip, its accessibility
// overrides, and the drag and context-menu behaviour markup can set declaratively.
//
// POSITION AMONG WIDGETS NUMBERS EVERY SIBLING AT ONCE, not just the one asked. `:nth-child` and
// its kin are asked of each widget in turn while a sheet matches a list, so numbering one at a
// time is quadratic; the first ask after the children change numbers them all and stamps the
// parent's children-generation on each. The stored parent is COMPARED and never followed, which
// is what makes holding it safe.
//
// THE FOUND MENU IS KEPT, not looked up each time. Open, the menu LEAVES the page for the top
// layer, and closed it goes back into the tree, so a search by id would find it in one place and
// then another; holding it once found sidesteps that entirely.

/// The states a widget's own pseudo-classes read: `:checked`, `:indeterminate`, `:read-only` and
/// `:read-write`, `:placeholder-shown`, `:selected`. Constants, as they are combined and kept as
/// one value.
public static class WidgetStates
{
    public const uint None = 0;
    public const uint Checked = 1u << 0;
    public const uint Indeterminate = 1u << 1;

    /// The user edits its value, which is `:read-write`; otherwise `:read-only`.
    public const uint Editable = 1u << 2;

    public const uint PlaceholderShown = 1u << 3;

    /// An item view's row in its selection, which is `:selected`.
    public const uint Selected = 1u << 4;
}

/// A UINode with the CSS identity selectors match on.
[GuiReflect]
public partial class UIWidget : UINode
{
    private readonly List<string> m_classes = [];

    private string m_tag = string.Empty;
    private string m_id = string.Empty;

    /// PositionAmongWidgets's: numbered under this arrangement of that parent's children. The
    /// parent is compared, never followed.
    private Node? m_positionParent;

    private uint m_positionGeneration;
    private int m_widgetPosition = 1;
    private int m_positionCount = 1;

    private string m_tooltip = string.Empty;

    /// Its tooltip takes the pointer.
    private bool m_tooltipInteractive;

    private string m_accessRole = string.Empty;
    private string m_accessLabel = string.Empty;
    private string m_accessLabelledBy = string.Empty;
    private string m_accessDescribedBy = string.Empty;
    private string m_accessControls = string.Empty;
    private bool m_accessHidden;

    private string m_contextMenuId = string.Empty;

    /// The menu it opens, once found. See the file comment on keeping it.
    private Node? m_contextMenu;
    private string m_dragType = string.Empty;
    private string m_dragValue = string.Empty;
    private string m_dragLabel = string.Empty;
    private string m_dropReason = string.Empty;

    /// auto, none, block.
    private byte m_dragMode;

    public string Tag
    {
        get => m_tag;
        set
        {
            m_tag = value;

            // The selectors it matches change.
            MarkStyleDirty(true);
            Invalidate();
        }
    }

    [GuiProperty]
    public string Id
    {
        get => m_id;
        set
        {
            m_id = value;
            MarkStyleDirty(true);
            Invalidate();
        }
    }

    public int ClassCount => m_classes.Count;

    public IReadOnlyList<string> Classes => m_classes;

    /// Its WidgetStates flags; a widget with such a state reports it, and marks itself for a
    /// restyle when it changes.
    public virtual uint WidgetStateFlags => WidgetStates.None;

    [GuiProperty("tooltip", GuiPropertyFlags.Translatable)]
    public string Tooltip
    {
        get => m_tooltip;
        set => m_tooltip = value;
    }

    public override string TooltipText => m_tooltip;

    [GuiProperty("tooltip-interactive")]
    public bool TooltipInteractive
    {
        get => m_tooltipInteractive;
        set => m_tooltipInteractive = value;
    }

    public override bool IsTooltipInteractive => m_tooltipInteractive;

    /// What a screen reader takes it for, over its type's; empty means its type's.
    [GuiProperty("role")]
    public string AccessRoleName
    {
        get => m_accessRole;
        set
        {
            m_accessRole = value;
            MarkAccessDirty();
        }
    }

    /// Its name over what it shows, which is `aria-label`.
    [GuiProperty("aria-label", GuiPropertyFlags.Translatable)]
    public string AccessLabel
    {
        get => m_accessLabel;
        set
        {
            m_accessLabel = value;
            MarkAccessDirty();
        }
    }

    /// The ids of the widgets that name it, space separated, which is `aria-labelledby`.
    [GuiProperty("aria-labelledby")]
    public string AccessLabelledBy
    {
        get => m_accessLabelledBy;
        set
        {
            m_accessLabelledBy = value;
            MarkAccessDirty();
        }
    }

    /// The ids of the widgets that describe it, which is `aria-describedby`.
    [GuiProperty("aria-describedby")]
    public string AccessDescribedBy
    {
        get => m_accessDescribedBy;
        set
        {
            m_accessDescribedBy = value;
            MarkAccessDirty();
        }
    }

    /// The ids of the widgets it controls, which is `aria-controls`.
    [GuiProperty("aria-controls")]
    public string AccessControls
    {
        get => m_accessControls;
        set
        {
            m_accessControls = value;
            MarkAccessDirty();
        }
    }

    /// Whether a screen reader may press it, run as a press of Return is: a button's kind of
    /// widget says so, for its type and every type derived from it.
    public virtual bool AccessActivates => false;

    /// Hidden from screen readers, with what it holds, which is `aria-hidden`: a decoration.
    [GuiProperty("aria-hidden")]
    public bool AccessHidden
    {
        get => m_accessHidden;
        set
        {
            m_accessHidden = value;
            MarkAccessDirty();
        }
    }

    /// Drags as this payload type; empty means it does not drag.
    [GuiProperty("drag-type")]
    public string DragType
    {
        get => m_dragType;
        set => m_dragType = value;
    }

    /// The payload's value, which may be a data reference.
    [GuiProperty("drag-value")]
    public string DragValue
    {
        get => m_dragValue;
        set => m_dragValue = value;
    }

    /// The payload's label, else its value.
    [GuiProperty("drag-label")]
    public string DragLabel
    {
        get => m_dragLabel;
        set => m_dragLabel = value;
    }

    /// `drag`: auto, meaning it drags when it has a type and otherwise passes the press up; none,
    /// meaning it never drags and the press passes up; or block, meaning the walk ends here, so
    /// nothing above drags from a press on it.
    [GuiProperty("drag")]
    public string DragModeName
    {
        get => (m_dragMode == 1) ? "none" : ((m_dragMode == 2) ? "block" : "auto");
        set
        {
            ReadOnlySpan<char> m = ParseUtil.Trim(value);
            m_dragMode = m.Equals("none", StringComparison.Ordinal)
                ? (byte)1
                : (m.Equals("block", StringComparison.Ordinal) ? (byte)2 : (byte)0);
        }
    }

    /// What a drop here says it would do, shown by the pointer while it would take one.
    [GuiProperty("drop-reason")]
    public string DropReason
    {
        get => m_dropReason;
        set => m_dropReason = value;
    }

    /// The id of a Menu in its GUI that a context menu asked for over it opens, at the pointer.
    protected override void OnContextMenu(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((m_contextMenuId.Length != 0) && OpenContextMenu(e))
        {
            e.Handled = true;
        }
    }

    /// Finds the menu and opens it at the event's position. See the file comment.
    private bool OpenContextMenu(MouseEvent e)
    {
        Menu? menu = m_contextMenu as Menu;
        Node? root = RootNode;
        if (root == null)
        {
            return false;
        }

        if (menu == null)
        {
            menu = NavigationDetail.FindWidgetById(root, m_contextMenuId) as Menu;
            if (menu == null)
            {
                return false;
            }

            m_contextMenu = menu;
        }

        menu.Open(this, root.ConvertToNodeSpace(e.Position));
        return true;
    }

    [GuiProperty("context-menu")]
    public string ContextMenuId
    {
        get => m_contextMenuId;
        set
        {
            // The style pass writes it again at every restyle: the same id keeps the menu found,
            // since a closed menu is out of the tree, where it could not be found again.
            if (value == m_contextMenuId)
            {
                return;
            }

            m_contextMenuId = value;
        }
    }

    /// Calls `each` with every class of a space-separated list.
    public static void ForEachClass(ReadOnlySpan<char> classes, ClassVisitor each)
    {
        ArgumentNullException.ThrowIfNull(each);

        int start = 0;
        for (int i = 0; i <= classes.Length; i++)
        {
            if ((i == classes.Length) || ParseUtil.IsWhiteSpace(classes[i]))
            {
                if (i > start)
                {
                    each(classes[start..i]);
                }

                start = i + 1;
            }
        }
    }

    /// Its type and, when it has one, its id.
    public override void DebugName(StringBuilder outText)
    {
        base.DebugName(outText);
        if (m_id.Length != 0)
        {
            outText.Append(" #");
            outText.Append(m_id);
        }
    }

    public void AddClass(ReadOnlySpan<char> cls)
    {
        if ((cls.Length != 0) && !HasClass(cls))
        {
            m_classes.Add(new string(cls));
            MarkStyleDirty(true);
            Invalidate();
        }
    }

    public void RemoveClass(ReadOnlySpan<char> cls)
    {
        for (int i = 0; i < m_classes.Count; i++)
        {
            if (cls.Equals(m_classes[i], StringComparison.Ordinal))
            {
                m_classes.RemoveAt(i);
                MarkStyleDirty(true);
                Invalidate();
                return;
            }
        }
    }

    public bool HasClass(ReadOnlySpan<char> cls)
    {
        foreach (string c in m_classes)
        {
            if (cls.Equals(c, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// Each class of a space-separated list added, as markup's `class` gives them.
    public void AddClasses(ReadOnlySpan<char> classes) => ForEachClass(classes, AddClass);

    public void RemoveClasses(ReadOnlySpan<char> classes) => ForEachClass(classes, RemoveClass);

    public void ToggleClass(ReadOnlySpan<char> cls)
    {
        if (HasClass(cls))
        {
            RemoveClass(cls);
        }
        else
        {
            AddClass(cls);
        }
    }

    /// Its 1-based place among its parent's widgets and how many there are, which `:nth-child`
    /// and its kin read. The first ask after the children change numbers every widget there at
    /// once.
    public void PositionAmongWidgets(out int position, out int count)
    {
        Node? parent = Parent;
        if (parent == null)
        {
            position = 1;
            count = 1;
            return;
        }

        if ((m_positionParent != parent) || (m_positionGeneration != parent.ChildrenGeneration))
        {
            int total = 0;
            for (int i = 0; i < parent.ChildCount; i++)
            {
                if (parent.GetChildAt(i) is UIWidget)
                {
                    total++;
                }
            }

            int at = 0;
            for (int i = 0; i < parent.ChildCount; i++)
            {
                if (parent.GetChildAt(i) is UIWidget w)
                {
                    w.m_widgetPosition = ++at;
                    w.m_positionCount = total;
                    w.m_positionParent = parent;
                    w.m_positionGeneration = parent.ChildrenGeneration;
                }
            }
        }

        position = m_widgetPosition;
        count = m_positionCount;
    }

    public override bool OwnsPressDrag(Float2 local) =>
        (m_dragMode == 2) || base.OwnsPressDrag(local);

    protected override bool OnDragRequested(DragRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if ((m_dragMode != 0) || (m_dragType.Length == 0))
        {
            return false;
        }

        request.Payload.Type = m_dragType;
        request.Payload.Value = m_dragValue;
        request.Payload.Label = (m_dragLabel.Length == 0) ? m_dragValue : m_dragLabel;
        return true;
    }

    protected override void OnDragQuery(DropQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        base.OnDragQuery(query);
        if ((query.Effect == DropEffect.None) && !query.Refused
            && TakesDropType(query.Payload.Type) && (m_dropReason.Length != 0))
        {
            query.Accept();
            query.Reason = m_dropReason;
        }
    }
}

/// What ForEachClass is given for each class of a list.
public delegate void ClassVisitor(ReadOnlySpan<char> cls);

/// Where markup's children land for a widget that takes them in its own way, such as a menu's
/// items or a tree's items: unseen and out of the tree, each handed to `adopt` as it arrives,
/// which takes it out.
[GuiReflect]
public partial class MarkupChildHost : UIWidget
{
    private readonly ChildAdopter? m_adopt;

    public MarkupChildHost(ChildAdopter? adopt)
    {
        m_adopt = adopt;
        Displayed = false;
    }

    public override void OnChildrenChanged()
    {
        if ((m_adopt != null) && (ChildCount != 0))
        {
            m_adopt(this);
        }
    }
}

/// Takes the children a MarkupChildHost has been given.
public delegate void ChildAdopter(Node node);
