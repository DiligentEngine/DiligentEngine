using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core;

namespace Diligent.GUI;

// The accessibility tree, built from the widgets, which Accessibility only names.
//
// A WIDGET'S ROLE IS ITS AccessRoleName; its name, value, range, description and expanded state
// are the reflected properties its type marks `access`; its other states are the ones its
// selectors read; whether a screen reader may press it is its type's AccessActivates.
//
// A NODE WITH NO ROLE IS NO NODE OF ITS OWN: what it holds belongs to the nearest ancestor that
// has one. That is what keeps the tree a screen reader sees from mirroring the widget tree, which
// is full of panels and hosts that mean nothing to a reader. A LEAF ROLE'S PARTS ARE NONE EITHER,
// so a spin button reads as one control rather than as a field and two buttons.
//
// AN ITEM VIEW'S ITEMS ARE NODES WITH NO WIDGET, so a huge list costs a few dozen nodes rather
// than a hundred thousand. Their ids carry a bit that marks them, the view's key among the GUI's
// item views, and the item's key within that view, which is what lets an action name an item whose
// row may since have been recycled or moved.
//
// WHAT EACH NODE SAID IS KEPT AS ONE HASH, and a node whose hash is unchanged is not sent again.
// A node can be marked dirty by something that does not change what it READS AS, such as a fade's
// frames repainting it, and without the hash every frame of that animation would be an update to
// the reader.
//
// MARKING A NODE ALSO SENDS ITS OWNER, because its own change may have altered the owner's list of
// children. That is why Walk carries the nearest included ancestor down with it.
//
// THE FOCUS IS NOT ALWAYS THE FOCUSED NODE. An item view's focus is its CURRENT ITEM's, since what
// the keys move is the item; and a part of a leaf reads as the leaf, so focus inside a spin
// button's field reports the spin button.
//
// THE BEEF'S VARIANT PLUMBING IS GONE here as everywhere: a property's value is an `object?`, so
// AsText is a format and AsNumber a coerce, with nothing to dispose.

public partial class GUIContext
{
    // BUILDACCESSTREE AND DESCRIBEACCESS TOUCH NO FIELD OF THEIR OWN, and the analyzer would
    // rather they were static. They stay instance members: the Beef declared them on
    // `extension GUIContext` because a screen reader, an inspector or a test asks THE CONTEXT for
    // its tree, and the work does reach this context, through the node's own GUIContext, to hand
    // out item-view keys. Making them static would move that reach into the caller and change a
    // public API for an analyzer's convenience.
#pragma warning disable CA1822

    /// `root`'s whole tree as it is now, listening or not: the inspector's, and a test's.
    public AccessTreeUpdate BuildAccessTree(SceneRoot root)
    {
        ArgumentNullException.ThrowIfNull(root);

        AccessTreeUpdate update = new AccessTreeUpdate
        {
            Root = AccessibilityImplDetail.AccessIdOf(root),
            Full = true,
        };

        AccessibilityImplDetail.Builder builder = new AccessibilityImplDetail.Builder(root);
        builder.All(root, update.Nodes);
        update.Focus = AccessibilityImplDetail.FocusOf(root);
        return update;
    }

    /// `node`'s accessibility node as it is now, into `outNode`; false when it has none of its
    /// own, being without a role, hidden, or a part of a leaf.
    public bool DescribeAccess(Node node, AccessNode outNode)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(outNode);

        SceneRoot? root = node.SceneRoot;
        if (root == null)
        {
            return false;
        }

        for (Node? n = node; n != null; n = n.Parent)
        {
            if (AccessibilityImplDetail.Excluded(n) && (n is not SceneRoot))
            {
                return false;
            }

            if ((n != node) && Accessibility.IsLeafRole(AccessibilityImplDetail.RoleOf(n)))
            {
                // A leaf's part.
                return false;
            }
        }

        AccessRole role = AccessibilityImplDetail.RoleOf(node);
        if (role == AccessRole.None)
        {
            return false;
        }

        AccessibilityImplDetail.Builder builder = new AccessibilityImplDetail.Builder(root);
        outNode.Set(new AccessNode());
        builder.Describe(node, role, outNode);
        return true;
    }

#pragma warning restore CA1822

    /// An item view's key among this GUI's, given the first time it is asked; 0 for a node that
    /// is no item view.
    public uint AccessViewKey(Node view)
    {
        ArgumentNullException.ThrowIfNull(view);

        if (view is not ItemView items)
        {
            return 0;
        }

        if (items.AccessViewKey != 0)
        {
            return items.AccessViewKey;
        }

        uint key = m_nextAccessView++;
        m_accessViews[key] = view.TakeElementRef();
        items.AccessViewKey = key;
        return key;
    }

    /// Runs an action now; false when its node is gone or does not take it.
    public bool RunAccessAction(AccessActionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        Node? node = ResolveAccessId(request.Target);
        if (node == null)
        {
            return false;
        }

        if (Accessibility.IsAccessItemId(request.Target))
        {
            return RunItemAccessAction(node, request);
        }

        SceneRoot? root = node.SceneRoot;
        if ((root == null) || AccessibilityImplDetail.Excluded(node))
        {
            return false;
        }

        // Only what it advertises: the same description a screen reader was sent.
        AccessibilityImplDetail.Builder builder = new AccessibilityImplDetail.Builder(root);
        AccessNode described = new AccessNode();
        builder.Describe(node, AccessibilityImplDetail.RoleOf(node), described);
        if (!described.Takes(request.Action))
        {
            return false;
        }

        switch (request.Action)
        {
            case AccessAction.Focus:
                node.RequestFocus();
                return node.IsFocused;

            case AccessAction.Activate:
                return node.HandleActivate();

            case AccessAction.SetValue:
            {
                GuiPropertyInfo? value = AccessibilityImplDetail.AccessProperty(node, "value");
                object? given = request.HasNumber ? request.Number : request.Text;
                return (value != null) && value.Set(node, given);
            }

            case AccessAction.Increment:
            case AccessAction.Decrement:
            {
                GuiPropertyInfo? number =
                    AccessibilityImplDetail.AccessProperty(node, "value");
                double step = (described.Step > 0.0)
                    ? described.Step
                    : (described.Max - described.Min) / 100.0;
                double to = described.Number
                    + ((request.Action == AccessAction.Increment) ? step : -step);
                return (number != null) && number.Set(node, to);
            }

            case AccessAction.ScrollIntoView:
                for (Node? up = node.Parent; up != null; up = up.Parent)
                {
                    if (up.IsScrollContainer)
                    {
                        up.ScrollIntoView(node);
                    }
                }

                return true;

            case AccessAction.Expand:
            case AccessAction.Collapse:
            {
                GuiPropertyInfo? expanded =
                    AccessibilityImplDetail.AccessProperty(node, "expanded");
                return (expanded != null)
                    && expanded.Set(node, request.Action == AccessAction.Expand);
            }

            default:
                return false;
        }
    }

    /// An item's action, run through its view by its key: the item may have moved since.
    private static bool RunItemAccessAction(Node node, AccessActionRequest request)
    {
        SceneRoot? root = node.SceneRoot;
        if ((node is not ItemView view) || (root == null)
            || AccessibilityImplDetail.Excluded(node))
        {
            return false;
        }

        int item = view.GetItemOfAccessKey((uint)(request.Target & 0xFFFFFFFF));
        if (item < 0)
        {
            // Gone from the model.
            return false;
        }

        AccessibilityImplDetail.Builder builder = new AccessibilityImplDetail.Builder(root);
        AccessNode described = new AccessNode();
        builder.DescribeItem(view, item, described);
        if (!described.Takes(request.Action))
        {
            return false;
        }

        switch (request.Action)
        {
            case AccessAction.Focus:
                view.FocusItemFromAccess(item);
                return true;

            case AccessAction.Activate:
                view.ActivateItemFromAccess(item);
                return true;

            case AccessAction.ScrollIntoView:
                view.ScrollToItem(item);
                return true;

            case AccessAction.Expand:
            case AccessAction.Collapse:
                if (view is TreeView tree)
                {
                    if (request.Action == AccessAction.Expand)
                    {
                        tree.ExpandItem(item);
                    }
                    else
                    {
                        tree.CollapseItem(item);
                    }

                    return true;
                }

                return false;

            default:
                return false;
        }
    }

    /// The requests queued, each run.
    private void RunAccessRequests()
    {
        List<AccessActionRequest> requests = [];
        lock (m_accessLock)
        {
            requests.AddRange(m_accessRequests);
            m_accessRequests.Clear();
        }

        foreach (AccessActionRequest request in requests)
        {
            RunAccessAction(request);
        }
    }

    /// Each root's changes to the bridge.
    private void FlushAccessibility()
    {
        if ((m_accessBridge == null) || !m_accessBridge.IsListening)
        {
            m_accessListening = false;
            return;
        }

        bool starting = !m_accessListening;
        m_accessListening = true;

        foreach (SceneRoot root in m_roots)
        {
            if (starting)
            {
                root.AccessTreeSent = false;
            }

            AccessTreeUpdate update;
            ulong focusWas = root.AccessFocus;
            if (!root.AccessTreeSent)
            {
                update = BuildAccessTree(root);
                AccessibilityImplDetail.ClearMarks(root);
                root.AccessTreeSent = true;

                // What each said, so a mark alone sends nothing.
                foreach (AccessNode n in update.Nodes)
                {
                    if (Accessibility.IsAccessItemId(n.Id))
                    {
                        if (ResolveAccessId(n.Id) is ItemView view)
                        {
                            view.AccessItemsSent[n.Id] = AccessibilityImplDetail.HashOf(n);
                        }
                    }
                    else
                    {
                        Node? node = ResolveAccessId(n.Id);
                        if (node != null)
                        {
                            node.AccessSent = AccessibilityImplDetail.HashOf(n);
                        }
                    }
                }
            }
            else
            {
                update = new AccessTreeUpdate
                {
                    Root = AccessibilityImplDetail.AccessIdOf(root),
                };
                AccessibilityImplDetail.Builder builder =
                    new AccessibilityImplDetail.Builder(root);
                AccessibilityImplDetail.Changes changes =
                    new AccessibilityImplDetail.Changes(builder, update.Nodes);
                changes.Walk(root, null);
                update.Focus = AccessibilityImplDetail.FocusOf(root);
            }

            root.AccessFocus = update.Focus;
            if (update.Full || (update.Nodes.Count != 0) || (update.Focus != focusWas))
            {
                m_accessBridge.Update(update);
            }
        }
    }
}

/// What AccessibilityImpl keeps out of the public surface.
internal static class AccessibilityImplDetail
{
    public static ulong AccessIdOf(Node node)
    {
        Node.ElementRef r = node.TakeElementRef();
        return (r.Table != null) ? (((ulong)r.Generation << 32) | r.Slot) : 0;
    }

    /// The property of the node's type, or a base's, that its type marks `access` as `what`.
    public static GuiPropertyInfo? AccessProperty(Node node, ReadOnlySpan<char> what)
    {
        for (GuiTypeInfo? type = node.GuiType; type != null; type = type.Base)
        {
            foreach (GuiPropertyInfo property in type.OwnProperties)
            {
                if (what.Equals(property.Access, StringComparison.Ordinal))
                {
                    return property;
                }
            }
        }

        return null;
    }

    /// The property's value as text.
    public static string ReadText(Node node, GuiPropertyInfo property) =>
        AsText(property.Get(node));

    /// The property's value as a number, or null when it holds none.
    public static double? ReadNumber(Node node, GuiPropertyInfo property) =>
        AsNumber(property.Get(node));

    public static string AsText(object? value) => GuiValue.Format(value);

    public static double? AsNumber(object? value) =>
        (GuiValue.TryCoerce(value, typeof(double), out object? number) && (number != null))
            ? (double)number
            : null;

    public static bool Writable(GuiPropertyInfo property) => property.CanWrite;

    /// Whether a property's value is a number, as a slider's is and a text field's is not.
    public static bool IsNumeric(GuiPropertyInfo property)
    {
        Type type = property.ValueType;
        return (type == typeof(double)) || (type == typeof(float)) || (type == typeof(int))
            || (type == typeof(uint)) || (type == typeof(long));
    }

    public static AccessRole RoleOf(Node node)
    {
        if (node is SceneRoot)
        {
            return AccessRole.Window;
        }

        if (node is not UIWidget widget)
        {
            return AccessRole.None;
        }

        string named = widget.AccessRoleName;
        if ((named.Length != 0) && Accessibility.AccessRoleNamed(named, out AccessRole role))
        {
            return role;
        }

        return AccessRole.None;
    }

    /// Not read at all, with what it holds: not displayed, hidden, or aria-hidden.
    public static bool Excluded(Node node)
    {
        if (!node.Displayed || !node.Visible)
        {
            return true;
        }

        return (node is UIWidget widget) && widget.AccessHidden;
    }

    /// The ids in a space-separated list.
    public static void EachId(ReadOnlySpan<char> list, IdVisitor each)
    {
        int i = 0;
        while (i < list.Length)
        {
            while ((i < list.Length) && (list[i] == ' '))
            {
                i++;
            }

            int start = i;
            while ((i < list.Length) && (list[i] != ' '))
            {
                i++;
            }

            if (i > start)
            {
                each(list[start..i]);
            }
        }
    }

    public static UIWidget? FindById(Node under, ReadOnlySpan<char> id)
    {
        if ((under is UIWidget widget) && id.Equals(widget.Id, StringComparison.Ordinal))
        {
            return widget;
        }

        for (int i = 0; i < under.ChildCount; i++)
        {
            Node? child = under.GetChildAt(i);
            if (child == null)
            {
                continue;
            }

            UIWidget? found = FindById(child, id);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    /// An item's node id: the view's key among the GUI's item views, and the item's in its view.
    public static ulong ItemAccessId(Node top, ItemView view, int item)
    {
        GUIContext? gui = top.GUIContext;
        uint viewKey = (gui != null) ? gui.AccessViewKey(view) : 0;
        return Accessibility.AccessItemIdBit | ((ulong)viewKey << 32)
            | view.GetAccessKeyOfItem(item);
    }

    public static AccessRole ItemRoleOf(ItemView view) => view switch
    {
        TreeView => AccessRole.TreeItem,
        TableView => AccessRole.Row,
        _ => AccessRole.ListItem,
    };

    /// What a node says, as one number: sent again only when it changes.
    ///
    /// IT HASHES UTF-16 BYTES where the Beef hashed UTF-8, since this port's strings are UTF-16.
    /// The number never leaves the process and is only ever compared with another made the same
    /// way in the same run, so the difference does not matter; it is noted because the value is
    /// not the Beef's for the same tree.
    public static ulong HashOf(AccessNode n)
    {
        ArgumentNullException.ThrowIfNull(n);

        ulong h = Mix(Hashing.FnvOffsetBasis, (int)n.Role);
        h = MixText(h, n.Name);
        h = MixText(h, n.Description);
        h = MixText(h, n.Value);
        h = Mix(h, n.HasNumber);
        h = Mix(h, n.Number);
        h = Mix(h, n.Min);
        h = Mix(h, n.Max);
        h = Mix(h, n.Step);
        h = Mix(h, n.Bounds.X);
        h = Mix(h, n.Bounds.Y);
        h = Mix(h, n.Bounds.Width);
        h = Mix(h, n.Bounds.Height);
        h = Mix(h, n.States);
        h = Mix(h, n.Actions);
        h = Mix(h, n.PositionInSet);
        h = Mix(h, n.SetSize);
        h = Mix(h, n.Level);
        h = Mix(h, n.RowCount);
        h = Mix(h, n.ColumnCount);
        h = Mix(h, n.RowIndex);
        h = MixIds(h, n.Children);
        h = MixIds(h, n.LabelledBy);
        h = MixIds(h, n.DescribedBy);
        h = MixIds(h, n.Controls);
        return (h == 0) ? 1 : h;
    }

    public static void ClearMarks(Node node)
    {
        if (!node.IsAccessDirty && !node.HasAccessDirtyDescendant)
        {
            return;
        }

        node.ClearAccessDirty();
        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child != null)
            {
                ClearMarks(child);
            }
        }
    }

    public static ulong FocusOf(SceneRoot root)
    {
        ArgumentNullException.ThrowIfNull(root);

        Node? focus = root.EventDispatcher.FocusNode;

        // An item view's focus is its current item's: what the keys move is the item.
        if ((focus is ItemView view) && (view.CurrentItem >= 0) && !Excluded(view)
            && (RoleOf(view) != AccessRole.None))
        {
            return ItemAccessId(root, view, view.CurrentItem);
        }

        // The focus as a screen reader sees it: the nearest included node holding it.
        for (Node? n = focus; n != null; n = n.Parent)
        {
            if ((RoleOf(n) != AccessRole.None) && !Excluded(n))
            {
                // A part of a leaf, such as a spin button's field, reads as the leaf.
                Node leaf = n;
                for (Node? up = n.Parent; up != null; up = up.Parent)
                {
                    if (Accessibility.IsLeafRole(RoleOf(up)))
                    {
                        leaf = up;
                    }
                }

                return AccessIdOf(leaf);
            }
        }

        return AccessIdOf(root);
    }

    private static ulong Mix<T>(ulong h, T value)
        where T : unmanaged
    {
        ReadOnlySpan<T> one = new ReadOnlySpan<T>(in value);
        return Hashing.HashBytes(MemoryMarshal.AsBytes(one), h);
    }

    private static ulong MixText(ulong h, string s) =>
        Hashing.HashBytes(MemoryMarshal.AsBytes(s.AsSpan()), h ^ 0x9E3779B97F4A7C15UL);

    private static ulong MixIds(ulong h, List<ulong> list) =>
        Hashing.HashBytes(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(list)),
            h ^ (ulong)list.Count);

    /// Builds the nodes a screen reader is told about.
    public sealed class Builder
    {
        /// The root the ids in aria lists resolve under.
        private readonly Node m_top;

        public Builder(Node top) => m_top = top;

        /// An item view's item, a node with no widget of its own: where it stands among all the
        /// items, its bounds, estimated while it has no row, and what a screen reader may do.
        public void DescribeItem(ItemView view, int item, AccessNode outNode)
        {
            ArgumentNullException.ThrowIfNull(view);
            ArgumentNullException.ThrowIfNull(outNode);

            outNode.Id = ItemAccessId(m_top, view, item);
            outNode.Role = ItemRoleOf(view);

            StringBuilder name = new StringBuilder();
            view.GetItemText(item, name);
            outNode.Name = name.ToString();

            bool enabled = view.IsTreeEnabled;
            outNode.States |= Accessibility.AccessFocusable;
            if (!enabled)
            {
                outNode.States |= Accessibility.AccessDisabled;
            }

            if (view.IsItemSelected(item))
            {
                outNode.States |= Accessibility.AccessSelected;
            }

            if (view.IsFocused && (view.CurrentItem == item))
            {
                outNode.States |= Accessibility.AccessFocused;
            }

            outNode.Actions |= Accessibility.AccessActionBit(AccessAction.Focus)
                | Accessibility.AccessActionBit(AccessAction.ScrollIntoView);
            if (enabled)
            {
                outNode.Actions |= Accessibility.AccessActionBit(AccessAction.Activate);
            }

            ItemRow? row = view.RowForItem(item);
            if (row != null)
            {
                outNode.Bounds = row.ScreenBounds;
            }
            else
            {
                outNode.States |= Accessibility.AccessOffscreen;
                Rect b = view.ItemBounds(item);
                Float2 scrolled = view.ScrollOffset;
                Float2 at = view.ConvertToWorldSpace(
                    new Float2(b.X - scrolled.X, b.Y - scrolled.Y));
                outNode.Bounds = new Rect(at.X, at.Y, b.Width, b.Height);
            }

            IModel? model = view.Model;
            if (view is TreeView tree)
            {
                ModelIndex index = view.GetItemIndex(item);
                outNode.Level = tree.ItemDepth(item) + 1;
                outNode.PositionInSet = index.Row + 1;
                outNode.SetSize = (model != null) ? model.RowCount(model.ParentIndex(index)) : 0;
                if ((model != null) && model.HasChildren(index))
                {
                    bool open = tree.IsItemExpanded(item);
                    outNode.States |= open
                        ? Accessibility.AccessExpanded
                        : Accessibility.AccessCollapsed;
                    if (enabled)
                    {
                        outNode.Actions |= Accessibility.AccessActionBit(
                            open ? AccessAction.Collapse : AccessAction.Expand);
                    }
                }

                return;
            }

            outNode.PositionInSet = item + 1;
            outNode.SetSize = view.GetItemCount();
            if (view is TableView)
            {
                outNode.RowIndex = item + 1;
            }
        }

        /// The included nodes under `node`: each child with a role, or what a child without one
        /// holds, in order.
        public static void Children(Node node, List<ulong> outIds)
        {
            ArgumentNullException.ThrowIfNull(node);
            ArgumentNullException.ThrowIfNull(outIds);

            for (int i = 0; i < node.ChildCount; i++)
            {
                Node? child = node.GetChildAt(i);
                if ((child == null) || Excluded(child))
                {
                    continue;
                }

                if (RoleOf(child) != AccessRole.None)
                {
                    outIds.Add(AccessIdOf(child));
                }
                else
                {
                    Children(child, outIds);
                }
            }
        }

        /// Its name, appended: the widgets that label it, else its aria-label, else what its
        /// type names it by, else its tooltip.
        public void NameOf(UIWidget widget, StringBuilder outText, uint depth = 0)
        {
            ArgumentNullException.ThrowIfNull(widget);
            ArgumentNullException.ThrowIfNull(outText);

            if ((depth < 2) && (widget.AccessLabelledBy.Length != 0))
            {
                StringBuilder joined = new StringBuilder();
                EachId(widget.AccessLabelledBy, id =>
                {
                    UIWidget? by = FindById(m_top, id);
                    if (by != null)
                    {
                        if (joined.Length != 0)
                        {
                            joined.Append(' ');
                        }

                        NameOf(by, joined, depth + 1);
                    }
                });

                if (joined.Length != 0)
                {
                    outText.Append(joined);
                    return;
                }
            }

            if (widget.AccessLabel.Length != 0)
            {
                outText.Append(widget.AccessLabel);
                return;
            }

            GuiPropertyInfo? name = AccessProperty(widget, "name");
            if (name != null)
            {
                string text = ReadText(widget, name);
                if (text.Length != 0)
                {
                    outText.Append(text);
                    return;
                }
            }

            outText.Append(widget.TooltipText);
        }

        public void Ids(ReadOnlySpan<char> list, List<ulong> outIds)
        {
            ArgumentNullException.ThrowIfNull(outIds);

            EachId(list, id =>
            {
                UIWidget? found = FindById(m_top, id);
                if (found != null)
                {
                    outIds.Add(AccessIdOf(found));
                }
            });
        }

        public void Describe(Node node, AccessRole role, AccessNode outNode)
        {
            ArgumentNullException.ThrowIfNull(node);
            ArgumentNullException.ThrowIfNull(outNode);

            outNode.Id = AccessIdOf(node);
            outNode.Role = role;
            outNode.Bounds = node.ScreenBounds;

            if (node.TabFocusable)
            {
                outNode.States |= Accessibility.AccessFocusable;
                outNode.Actions |= Accessibility.AccessActionBit(AccessAction.Focus);
            }

            if (node.IsFocused)
            {
                outNode.States |= Accessibility.AccessFocused;
            }

            bool enabled = node.IsTreeEnabled;
            if (!enabled)
            {
                outNode.States |= Accessibility.AccessDisabled;
            }

            outNode.Actions |= Accessibility.AccessActionBit(AccessAction.ScrollIntoView);

            UIWidget? widget = node as UIWidget;
            if (widget != null)
            {
                DescribeWidget(widget, outNode);
            }

            if ((widget != null) && widget.AccessActivates && enabled)
            {
                outNode.Actions |= Accessibility.AccessActionBit(AccessAction.Activate);
            }

            DescribeValue(node, outNode, enabled);
            DescribeExpanded(node, outNode, enabled);

            if (node is ItemView view)
            {
                // Its items, not the rows it happens to have made, which recycle.
                List<int> items = [];
                view.GetAccessItems(items);
                foreach (int item in items)
                {
                    outNode.Children.Add(ItemAccessId(m_top, view, item));
                }

                if (view is TableView)
                {
                    outNode.RowCount = view.GetItemCount();
                    outNode.ColumnCount = (view.Model != null) ? view.Model.ColumnCount() : 0;
                }

                return;
            }

            if (!Accessibility.IsLeafRole(role))
            {
                Children(node, outNode.Children);
            }
        }

        /// An item view's items' nodes, added to `outNodes`.
        public void Items(ItemView view, List<AccessNode> outNodes)
        {
            ArgumentNullException.ThrowIfNull(view);
            ArgumentNullException.ThrowIfNull(outNodes);

            List<int> items = [];
            view.GetAccessItems(items);
            foreach (int item in items)
            {
                AccessNode described = new AccessNode();
                DescribeItem(view, item, described);
                outNodes.Add(described);
            }
        }

        /// Every included node from `node` down, `node` itself when it has a role, added to
        /// `outNodes`.
        public void All(Node node, List<AccessNode> outNodes)
        {
            ArgumentNullException.ThrowIfNull(node);
            ArgumentNullException.ThrowIfNull(outNodes);

            if (Excluded(node) && (node is not SceneRoot))
            {
                return;
            }

            AccessRole role = RoleOf(node);
            if (role != AccessRole.None)
            {
                AccessNode described = new AccessNode();
                Describe(node, role, described);
                outNodes.Add(described);
                if (Accessibility.IsLeafRole(role))
                {
                    return;
                }
            }

            if ((node is ItemView view) && (role != AccessRole.None))
            {
                Items(view, outNodes);
                return;
            }

            for (int i = 0; i < node.ChildCount; i++)
            {
                Node? child = node.GetChildAt(i);
                if (child != null)
                {
                    All(child, outNodes);
                }
            }
        }

        private void DescribeWidget(UIWidget widget, AccessNode outNode)
        {
            StringBuilder name = new StringBuilder();
            NameOf(widget, name);
            outNode.Name = name.ToString();

            uint states = widget.WidgetStateFlags;
            if ((states & WidgetStates.Indeterminate) != 0)
            {
                outNode.States |= Accessibility.AccessMixed;
            }
            else if ((states & WidgetStates.Checked) != 0)
            {
                outNode.States |= Accessibility.AccessChecked;
            }

            if ((states & WidgetStates.Selected) != 0)
            {
                outNode.States |= Accessibility.AccessSelected;
            }

            if ((states & WidgetStates.Editable) != 0)
            {
                outNode.States |= Accessibility.AccessEditable;
            }

            Ids(widget.AccessLabelledBy, outNode.LabelledBy);
            Ids(widget.AccessDescribedBy, outNode.DescribedBy);
            Ids(widget.AccessControls, outNode.Controls);

            // Its description: the names of the widgets that describe it, else its type's.
            StringBuilder description = new StringBuilder(outNode.Description);
            EachId(widget.AccessDescribedBy, id =>
            {
                UIWidget? by = FindById(m_top, id);
                if (by != null)
                {
                    if (description.Length != 0)
                    {
                        description.Append(' ');
                    }

                    NameOf(by, description);
                }
            });

            if (description.Length == 0)
            {
                GuiPropertyInfo? own = AccessProperty(widget, "description");
                if (own != null)
                {
                    description.Append(ReadText(widget, own));
                }
            }

            outNode.Description = description.ToString();
        }

        private static void DescribeValue(Node node, AccessNode outNode, bool enabled)
        {
            GuiPropertyInfo? value = AccessProperty(node, "value");
            if (value == null)
            {
                return;
            }

            object? v = value.Get(node);
            GuiPropertyInfo? secret = AccessProperty(node, "secret");
            bool hidden = (secret != null) && ((ReadNumber(node, secret) ?? 0.0) != 0.0);
            if (!hidden)
            {
                // A password's is not read out.
                outNode.Value = AsText(v);
            }

            if (IsNumeric(value))
            {
                outNode.HasNumber = true;
                outNode.Number = AsNumber(v) ?? 0.0;

                GuiPropertyInfo? min = AccessProperty(node, "min");
                if (min != null)
                {
                    outNode.Min = ReadNumber(node, min) ?? 0.0;
                }

                GuiPropertyInfo? max = AccessProperty(node, "max");
                if (max != null)
                {
                    outNode.Max = ReadNumber(node, max) ?? 0.0;
                }

                GuiPropertyInfo? step = AccessProperty(node, "step");
                if (step != null)
                {
                    outNode.Step = ReadNumber(node, step) ?? 0.0;
                }
            }

            bool takesValue = enabled && Writable(value)
                && (outNode.HasNumber
                    || ((outNode.States & Accessibility.AccessEditable) != 0));
            if (takesValue)
            {
                outNode.Actions |= Accessibility.AccessActionBit(AccessAction.SetValue);
                if (outNode.HasNumber)
                {
                    outNode.Actions |= Accessibility.AccessActionBit(AccessAction.Increment)
                        | Accessibility.AccessActionBit(AccessAction.Decrement);
                }
            }
        }

        private static void DescribeExpanded(Node node, AccessNode outNode, bool enabled)
        {
            GuiPropertyInfo? expanded = AccessProperty(node, "expanded");
            if (expanded == null)
            {
                return;
            }

            bool open = (ReadNumber(node, expanded) ?? 0.0) != 0.0;
            outNode.States |= open
                ? Accessibility.AccessExpanded
                : Accessibility.AccessCollapsed;
            if (enabled && Writable(expanded))
            {
                outNode.Actions |= Accessibility.AccessActionBit(
                    open ? AccessAction.Collapse : AccessAction.Expand);
            }
        }
    }

    /// The nodes marked since the last update: each one marked, and the included node above it,
    /// whose children may have changed, each once.
    public sealed class Changes
    {
        private readonly Builder m_builder;

        /// Borrowed.
        private readonly List<AccessNode> m_out;

        private readonly List<ulong> m_sent = [];

        public Changes(Builder builder, List<AccessNode> outNodes)
        {
            m_builder = builder;
            m_out = outNodes;
        }

        public void Send(Node node)
        {
            ArgumentNullException.ThrowIfNull(node);

            ulong id = AccessIdOf(node);
            if (m_sent.Contains(id))
            {
                return;
            }

            m_sent.Add(id);
            AccessNode described = new AccessNode();
            m_builder.Describe(node, RoleOf(node), described);
            ulong hash = HashOf(described);
            if (hash == node.AccessSent)
            {
                // Marked, yet it reads as it did, as a fade's frames do: nothing to send.
                return;
            }

            node.AccessSent = hash;
            m_out.Add(described);
        }

        public void SendItems(ItemView view)
        {
            ArgumentNullException.ThrowIfNull(view);

            List<AccessNode> items = [];
            m_builder.Items(view, items);
            foreach (AccessNode item in items)
            {
                ulong hash = HashOf(item);
                if (view.AccessItemsSent.TryGetValue(item.Id, out ulong was) && (was == hash))
                {
                    continue;
                }

                view.AccessItemsSent[item.Id] = hash;
                m_out.Add(item);
            }
        }

        public void Walk(Node node, Node? owner)
        {
            ArgumentNullException.ThrowIfNull(node);

            if (!node.IsAccessDirty && !node.HasAccessDirtyDescendant)
            {
                return;
            }

            bool marked = node.IsAccessDirty;
            bool below = node.HasAccessDirtyDescendant;
            bool root = node is SceneRoot;

            if (!root && Excluded(node))
            {
                ClearMarks(node);
                if (marked && (owner != null))
                {
                    // It left its owner's children.
                    Send(owner);
                }

                return;
            }

            node.ClearAccessDirty();
            AccessRole role = RoleOf(node);
            if (marked && (owner != null) && (owner != node))
            {
                Send(owner);
            }

            if ((node is ItemView view) && (role != AccessRole.None))
            {
                // Its rows' changes are its items': the view, and each item whose node changed.
                Send(node);
                SendItems(view);
                ClearChildMarks(node);
                return;
            }

            Node? next = (role != AccessRole.None) ? node : owner;
            if (Accessibility.IsLeafRole(role))
            {
                if (marked || below)
                {
                    // A part's change is the leaf's, as its name from its label.
                    Send(node);
                }

                ClearChildMarks(node);
                return;
            }

            if (marked && (role != AccessRole.None))
            {
                Send(node);
            }

            for (int i = 0; i < node.ChildCount; i++)
            {
                Node? child = node.GetChildAt(i);
                if (child != null)
                {
                    Walk(child, next);
                }
            }
        }

        private static void ClearChildMarks(Node node)
        {
            for (int i = 0; i < node.ChildCount; i++)
            {
                Node? child = node.GetChildAt(i);
                if (child != null)
                {
                    ClearMarks(child);
                }
            }
        }
    }
}

/// Told one id of a space-separated list.
internal delegate void IdVisitor(ReadOnlySpan<char> id);
