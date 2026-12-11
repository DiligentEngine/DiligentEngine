using System.Collections.Generic;

namespace Diligent.GUI;

// What a change to a node marks, and nothing more: the flags a style pass, a layout pass, a frame
// and the accessibility bridge each read to find the work waiting for them. Every one of these
// walks UP the parent chain and stops at the first ancestor already marked, so a burst of changes
// deep in a tree costs one walk, not one per change.
//
// The marks are deliberately cheap and deliberately coarse. A node that restyles does not work out
// WHAT changed about it; it says so, and the pass that comes next decides, because the pass knows
// the sheets and the node does not. The one comment the Beef left on that is kept verbatim on
// ChildrenStyleChanged, because it records a measurement: marking each child there made building a
// long list quadratic.

public partial class Node
{
    /// Every child's reach is to be read again, rather than the few in m_changedChildren.
    private bool m_childIndexAll = true;

    /// The spatial index of its children, built only once a container has enough of them to pay
    /// for it, and null until then. The body comes with the draw stage; the field is here because
    /// NoteChildChanged's first question is whether there is an index to keep up to date at all.
    private ChildIndex? m_childIndex;

    /// Children something under changed in, since the index was last checked.
    private readonly List<Node> m_changedChildren = [];

    /// Whether m_stacked holds what its children's paint order is.
    private bool m_stackedKnown;

    private bool m_styleDirty = true;
    private bool m_styleSubtreeDirty = true;
    private bool m_childStyleDirty;
    private bool m_styleMotionDirty;
    private bool m_childrenArrangementChanged;
    private uint m_changedStyleStates;
    private uint m_forcedStyleStates;

    private bool m_accessDirty = true;
    private bool m_accessChildDirty;

    private bool m_needsRedraw = true;
    private bool m_invalidatedSelf = true;
    private bool m_subtreeInkValid;
    private bool m_damageNoted;
    private bool m_drawnAreaValid;
    private Rect m_drawnArea;

    private StyleSlotSet m_stylePins;
    private readonly UnstyledValues m_unstyled = new UnstyledValues();

    /// This node must be restyled, with its subtree when `withDescendants`, since a selector with
    /// a combinator may match them differently. Its ancestors learn a descendant waits, so the
    /// style pass finds it.
    public void MarkStyleDirty(bool withDescendants)
    {
        m_styleDirty = true;
        m_styleSubtreeDirty = m_styleSubtreeDirty || withDescendants;
        for (Node? p = Parent; (p != null) && !p.m_childStyleDirty; p = p.Parent)
        {
            p.m_childStyleDirty = true;
        }
    }

    /// What a tween moves changed: the style pass applies the style it has with the node's
    /// animated layer over it again, without resolving the cascade anew.
    public void MarkStyleMotionDirty()
    {
        m_styleMotionDirty = true;
        for (Node? p = Parent; (p != null) && !p.m_childStyleDirty; p = p.Parent)
        {
            p.m_childStyleDirty = true;
        }
    }

    public bool IsStyleMotionDirty => m_styleMotionDirty;

    /// `states` changed on this node: it restyles, and its subtree too when the sheets read them
    /// through it.
    public void MarkStyleStateDirty(uint states)
    {
        m_changedStyleStates |= states;
        MarkStyleDirty(false);
    }

    public uint ChangedStyleStates => m_changedStyleStates;

    /// States the style pass reads as set whatever the node's own are: the inspector forcing
    /// :hover, :active, :focus, :focus-visible, :checked or :disabled to see their rules.
    public uint ForcedStyleStates
    {
        get => m_forcedStyleStates;
        set
        {
            uint changed = value ^ m_forcedStyleStates;
            if (changed == 0)
            {
                return;
            }

            m_forcedStyleStates = value;

            // What a forced state turns with it: disabled is not enabled, focus-visible is focus.
            uint marks = changed;
            if ((changed & StateDisabled) != 0)
            {
                marks |= StateEnabled;
            }

            if ((changed & StateFocusVisible) != 0)
            {
                marks |= StateFocus;
            }

            MarkStyleStateDirty(marks);
        }
    }

    /// Its children's arrangement changed: a selector reading siblings (:nth-child, `+`, `~`) may
    /// match them differently. The style pass decides once whether they restyle, since it knows
    /// its sheets; marking each child here made building a long list quadratic.
    public void ChildrenStyleChanged()
    {
        // Its index of its children is of others.
        m_childIndexAll = true;
        m_stackedKnown = false;
        m_changedChildren.Clear();

        // Its accessibility node's children changed.
        MarkAccessDirty();
        m_childrenArrangementChanged = true;
        MarkStyleDirty(false);
    }

    /// Its children were added, removed or moved since its last restyle.
    public bool ChildrenArrangementChanged => m_childrenArrangementChanged;

    public bool IsStyleDirty => m_styleDirty;

    public bool IsStyleSubtreeDirty => m_styleSubtreeDirty;

    public bool HasStyleDirtyDescendant => m_childStyleDirty;

    public void ClearStyleDirty()
    {
        m_styleDirty = false;
        m_styleMotionDirty = false;
        m_styleSubtreeDirty = false;
        m_childStyleDirty = false;
        m_childrenArrangementChanged = false;
        m_changedStyleStates = 0;
    }

    /// Pins `slots` as code's, which does nothing while a StyleWriteScope lives.
    public void PinStyle(StyleSlotSet slots)
    {
        if (!m_styleWriting)
        {
            m_stylePins |= slots;
        }
    }

    /// Gives `slots` back to the sheet: the next restyle sets them, or returns them to the node's
    /// own value.
    public void UnpinStyle(StyleSlotSet slots)
    {
        m_stylePins &= ~slots;
        MarkStyleDirty(false);
    }

    public bool IsStylePinned(StyleSlot slot) => m_stylePins.Has(slot);

    public StyleSlotSet StylePins => m_stylePins;

    /// Its own values, captured now unless they were captured already.
    public UnstyledValues CaptureUnstyledValues()
    {
        if (!m_unstyled.Captured)
        {
            m_unstyled.Captured = true;
            m_unstyled.Alpha = m_alpha;
            m_unstyled.Padding = m_padding;
            m_unstyled.Layout.Set(m_layoutStyle);
            m_unstyled.Visible = m_visible;
            m_unstyled.Enabled = m_enabled;
            m_unstyled.ClipChildren = m_clipChildren;
        }

        return m_unstyled;
    }

    /// Something about how it draws changed: the frame redraws it, and where it was is to be drawn
    /// over.
    public void Invalidate()
    {
        // What shows differently may read differently.
        MarkAccessDirty();
        m_needsRedraw = true;
        m_invalidatedSelf = true;
        m_subtreeInkValid = false;

        if (!IsTreeVisible || (m_quietInvalidations != 0))
        {
            // Hidden: where it showed is to be drawn again.
            NoteOldArea(null);

            // No frame for what is not shown, but the ancestors' bookkeeping still hears it:
            // their child indexes and subtree ink would otherwise answer with where this was when
            // it hid, once the ancestor that hides it is shown again.
            NoteReachChanged();
            return;
        }

        // The topmost: its root.
        NoteOldArea(MarkAncestorsForRedraw());
    }

    /// Tells each ancestor that what is under it may reach elsewhere now, its subtree ink and its
    /// child index, without marking anything for redrawing.
    private void NoteReachChanged()
    {
        Node through = this;
        for (Node? p = Parent; p != null; p = p.Parent)
        {
            p.m_subtreeInkValid = false;
            p.NoteChildChanged(through);
            through = p;
        }
    }

    /// Its ancestors draw again, what holds it having changed, up to its root, which it returns:
    /// what Invalidate does above the node, without the node's own area counting as changed.
    public Node MarkAncestorsForRedraw()
    {
        // The child of each ancestor the change came up through.
        Node through = this;
        for (Node? p = Parent; p != null; p = p.Parent)
        {
            p.m_needsRedraw = true;

            // What it holds may reach elsewhere now.
            p.m_subtreeInkValid = false;

            // And that child's reach may have moved.
            p.NoteChildChanged(through);
            through = p;
        }

        return through;
    }

    /// A frame's damage: the root collects the areas, in device pixels, that changed since its
    /// last frame, which is where a node was before it changed, moved, hid or went. Nodes other
    /// than a root keep none.
    public virtual void AddDamage(Rect device)
    {
    }

    /// What it covered when last drawn is to be drawn again, told to its root, once a frame.
    private void NoteOldArea(Node? root)
    {
        if (!m_drawnAreaValid || m_damageNoted)
        {
            return;
        }

        m_damageNoted = true;
        Node to = root ?? RootNode;
        to.AddDamage(m_drawnArea);
    }

    public bool NeedsRedraw => m_needsRedraw;

    /// Its accessibility node may read differently: the next update sends it, and its ancestors
    /// learn something below waits, so the walk finds it. A node starts marked.
    public void MarkAccessDirty()
    {
        m_accessDirty = true;
        for (Node? p = Parent; (p != null) && !p.m_accessChildDirty; p = p.Parent)
        {
            p.m_accessChildDirty = true;
        }
    }

    public bool IsAccessDirty => m_accessDirty;

    public bool HasAccessDirtyDescendant => m_accessChildDirty;

    /// Something under `child` changed, so that child's reach is to be read again. Past a quarter
    /// of the children it stops keeping the list and reads them all, which is cheaper than a long
    /// list of individuals.
    private void NoteChildChanged(Node child)
    {
        if ((m_childIndex == null) || m_childIndexAll)
        {
            return;
        }

        if (m_changedChildren.Count > (m_children.Count / 4) + 8)
        {
            m_childIndexAll = true;
            m_changedChildren.Clear();
            return;
        }

        m_changedChildren.Add(child);
    }
}
