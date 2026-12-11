namespace Diligent.GUI;

// Which way a node's content runs, and what a change of parent does to it.
//
// A DIRECTION IS INHERITED BY DEFAULT, so changing it on one node has to be told to the subtree
// below it, and the walk STOPS at any node that sets its own: that node and everything under it
// already run their own way. The same walk happens when a node changes parent, since its new
// parent may run the other way, which is why HandleParentChange sits here.

public partial class Node
{
    private LayoutDirection m_direction = LayoutDirection.Inherit;
    private bool m_mirrorOnRtl;
    private AutoTranslate m_autoTranslate = AutoTranslate.Inherit;

    /// Told when this subtree joins or leaves a GUI, which the bindings that read which GUI a
    /// node is in follow.
    private readonly Observable m_sceneRootChanged = new Observable();

    /// Its boxes run as its parent's do: inherited, or auto, whose boxes follow the parent while
    /// its text follows its own content.
    public bool FollowsParentDirection =>
        (m_direction == LayoutDirection.Inherit) || (m_direction == LayoutDirection.Auto);

    /// Whether its content runs right to left: the first ancestor not inheriting says, else the
    /// GUI's language does.
    public bool IsRightToLeft
    {
        get
        {
            for (Node? n = this; n != null; n = n.Parent)
            {
                if ((n.m_direction == LayoutDirection.LeftToRight)
                    || (n.m_direction == LayoutDirection.RightToLeft))
                {
                    return n.m_direction == LayoutDirection.RightToLeft;
                }

                if (n.Parent == null)
                {
                    return n.ContextRightToLeft;
                }
            }

            return false;
        }
    }

    /// Its direction as CSS's `direction` names it: rtl, ltr, auto, or inherit for any other text.
    [GuiProperty]
    public string Direction
    {
        get => m_direction switch
        {
            LayoutDirection.RightToLeft => "rtl",
            LayoutDirection.LeftToRight => "ltr",
            LayoutDirection.Auto => "auto",
            _ => "inherit",
        };

        set => SetLayoutDirection(value switch
        {
            "rtl" => LayoutDirection.RightToLeft,
            "ltr" => LayoutDirection.LeftToRight,
            "auto" => LayoutDirection.Auto,
            _ => LayoutDirection.Inherit,
        });
    }

    /// Whether its drawing, with what it holds, flips left for right in right to left: an arrow or
    /// icon that points along the line. CSS has no such property; this is the GUI's
    /// `mirror-on-rtl`.
    [GuiProperty("mirror-on-rtl")]
    public bool MirrorOnRtl
    {
        get => m_mirrorOnRtl;
        set
        {
            if (value == m_mirrorOnRtl)
            {
                return;
            }

            m_mirrorOnRtl = value;
            RefreshMirror();
        }
    }

    /// Whether it is drawn flipped now.
    public bool IsMirrored => m_mirrored;

    /// Whether the GUI itself runs right to left, which only a root can answer: a node with no
    /// parent and no root falls back to left to right.
    protected virtual bool ContextRightToLeft => false;

    public LayoutDirection GetLayoutDirection() => m_direction;

    public void SetLayoutDirection(LayoutDirection direction)
    {
        PinStyle(StyleSlots.SlotBit(StyleSlot.SlotDirection));
        if (direction == m_direction)
        {
            return;
        }

        m_direction = direction;
        DirectionChanged();
    }

    public void RefreshMirror()
    {
        bool mirrored = m_mirrorOnRtl && IsRightToLeft;
        if (mirrored == m_mirrored)
        {
            return;
        }

        m_mirrored = mirrored;
        UpdateStyleTransform();
    }

    /// The direction changed here or above: the subtree lays out again, its rows running the other
    /// way, and restyles, since text-align's start and end follow it.
    public void DirectionChanged()
    {
        RequestLayoutTree();
        NotifyDirectionChange();
        if (m_styleWriting)
        {
            // The style pass applies it before its text, so only what it holds waits.
            for (int i = 0; i < m_children.Count; i++)
            {
                m_children[i].MarkStyleDirty(true);
            }
        }
        else
        {
            MarkStyleDirty(true);
        }

        Invalidate();
    }

    /// Which way an arrow key goes along the line: 1 toward the inline end, which is Right, or
    /// Left in right to left, -1 toward its start, and 0 for any other key.
    public int InlineStep(KeyCode key)
    {
        if ((key != KeyCode.Left) && (key != KeyCode.Right))
        {
            return 0;
        }

        return ((key == KeyCode.Right) != IsRightToLeft) ? 1 : -1;
    }

    /// Whether its text's paragraphs take their direction from their content: the first node up
    /// from it that sets a direction sets auto.
    public bool IsDirectionAuto
    {
        get
        {
            for (Node? n = this; n != null; n = n.Parent)
            {
                if (n.m_direction != LayoutDirection.Inherit)
                {
                    return n.m_direction == LayoutDirection.Auto;
                }
            }

            return false;
        }
    }

    /// Tells it and what it holds that the way they run may have changed, stopping below at a node
    /// that sets its own: text takes its paragraphs' direction from it.
    public void NotifyDirectionChange()
    {
        OnDirectionChange();
        for (int i = 0; i < m_children.Count; i++)
        {
            Node child = m_children[i];
            if (child.FollowsParentDirection)
            {
                child.NotifyDirectionChange();
            }
        }
    }

    /// The way it runs may have changed: its own direction, an ancestor's, or a new parent.
    public virtual void OnDirectionChange()
    {
    }

    protected void HandleParentChange()
    {
        OnParentChange();
        if (FollowsParentDirection)
        {
            // It may run another way under its new parent.
            NotifyDirectionChange();
        }

        Invalidate();
        SendEvent(new Event(EventType.ParentChanged, this));

        // The subtree may have joined or left a GUI.
        NotifySceneRootChanged();
    }

    /// Tells the bindings that read which GUI this subtree is in. A node with none costs a visit.
    protected void NotifySceneRootChanged()
    {
        m_sceneRootChanged.Notify();
        foreach (Node child in m_children)
        {
            child.NotifySceneRootChanged();
        }
    }
}
