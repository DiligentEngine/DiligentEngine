namespace Diligent.GUI;

using Diligent.Core;

// Where a node is and how big it is: the Transformable overrides, its size, its padding and
// margin, and the transforms that put it and its children in the world.
//
// SETTING A SIZE OR A POSITION FROM CODE WRITES THE LAYOUT STYLE TOO, which is the part of this
// file worth reading twice. A node told to be 100 wide is not simply resized: its layout style
// gains `width: 100px`, and the slot is pinned so the next restyle leaves it alone. Position goes
// further and takes the node OUT OF FLOW, since a node placed at a point is not in a row with its
// siblings; that is why the setter switches Placement to Absolute and asks the old parent to lay
// out again, so the siblings close the gap it left.
//
// NONE OF THAT HAPPENS WHILE A LAYOUT IS PLACING THE NODE, which is what IsBeingPlaced asks. The
// layout pass sets the same two properties, and if those writes pinned the slots the node would
// pin its own computed size and never be laid out again.

public partial class Node
{
    private Float2 m_size = new Float2(0.0f, 0.0f);
    private Thickness m_padding = new Thickness();

    /// Of the containing box's width, which is CSS's padding percentages.
    private Thickness m_paddingPercent = new Thickness();

    /// The containing box's width it was last measured in; -1 means unknown.
    private float m_percentWidth = -1.0f;

    /// A scroll container's offset: its children move by minus it.
    private Float2 m_scrollOffset = new Float2(0.0f, 0.0f);

    /// Position set from code put it where it is, so its insets are in the parent's box.
    private bool m_placedByCode;

    /// Open as a popup, so it sits in its root's space.
    private bool m_topLayer;

    /// Device pixels per unit at its last arrange: its edges round to them.
    private float m_pixelScale = 1.0f;

    /// mirror-on-rtl, and it runs right to left: flipped about its centre.
    private bool m_mirrored;

    public override Float2 Position
    {
        get => m_position;
        set
        {
            // A position that is not a number is no place (a projection before the screen has a
            // size): taken, it would become the node's inset and its size, and NaN never compares
            // equal, so the layout would stay wrong after a sane position came. Left where it was.
            if (!float.IsFinite(value.X) || !float.IsFinite(value.Y))
            {
                return;
            }

            if (!IsBeingPlaced)
            {
                PinStyle(StyleSlots.SlotBit(StyleSlot.SlotPosition)
                    | StyleSlots.SlotBit(StyleSlot.SlotLeft)
                    | StyleSlots.SlotBit(StyleSlot.SlotTop)
                    | StyleSlots.SlotBit(StyleSlot.SlotRight)
                    | StyleSlots.SlotBit(StyleSlot.SlotBottom));

                // THE ENUM MUST BE QUALIFIED HERE, and it is the only name in the port that
                // must. Node has a Position property of its own, so inside this class the name
                // Position resolves to it and not to the enum; the Beef never meets this because
                // its enum literals are written .Absolute and inferred from the target.
                bool wasInFlow = m_layoutStyle.Placement != Diligent.GUI.Position.Absolute;
                m_layoutStyle.Placement = Diligent.GUI.Position.Absolute;

                // At this place in its parent's box, not inside its border.
                m_placedByCode = true;
                m_layoutStyle.Left = LayoutLength.Px(value.X);
                m_layoutStyle.Top = LayoutLength.Px(value.Y);
                m_layoutStyle.Right = new LayoutLength();
                m_layoutStyle.Bottom = new LayoutLength();
                if (wasInFlow && (Parent != null))
                {
                    // Its siblings close the gap.
                    Parent.RequestLayout();
                }
            }

            if (value == m_position)
            {
                return;
            }

            base.Position = value;
            HandlePositionChange();
        }
    }

    public override float Rotation
    {
        get => m_rotation;
        set
        {
            if (value == m_rotation)
            {
                return;
            }

            base.Rotation = value;
            Invalidate();
        }
    }

    public override Float2 Scale
    {
        get => m_scale;
        set
        {
            if (value == m_scale)
            {
                return;
            }

            base.Scale = value;
            Invalidate();
        }
    }

    /// The node's size. From code it is the node's width and height in pixels, which is inline
    /// `width` and `height`, kept by every layout; a layout placing the node sets it without.
    public Float2 Size
    {
        get => m_size;
        set
        {
            bool styleChanged = false;
            if (!IsBeingPlaced)
            {
                PinStyle(StyleSlots.SlotBit(StyleSlot.SlotWidth)
                    | StyleSlots.SlotBit(StyleSlot.SlotHeight));
                LayoutLength w = LayoutLength.Px(value.X);
                LayoutLength h = LayoutLength.Px(value.Y);
                styleChanged = (m_layoutStyle.Width != w) || (m_layoutStyle.Height != h);
                m_layoutStyle.Width = w;
                m_layoutStyle.Height = h;
            }

            bool changed = value != m_size;
            if (changed)
            {
                m_size = value;
                HandleSizeChange();
            }

            if (styleChanged || (changed && !IsBeingPlaced))
            {
                RequestBoxLayout();
            }
        }
    }

    public Rect LocalBounds => new Rect(0.0f, 0.0f, m_size.X, m_size.Y);

    /// The world transform accumulates the parent chain, which is parentWorld times local. A node
    /// in the top layer, meaning an open popup, sits in its ROOT's space instead: its position is
    /// the root's, not its owner's, which is what lets a menu hang outside the window that opened
    /// it.
    public Transform2D WorldTransform
    {
        get
        {
            if (m_topLayer)
            {
                Node root = this;
                while (root.Parent != null)
                {
                    root = root.Parent;
                }

                return root.Transform * Transform;
            }

            return (Parent != null) ? (Parent.ChildrenTransform * Transform) : Transform;
        }
    }

    /// Where this node's children sit in the world: its own world transform, moved by its scroll
    /// offset, so a scroll container's content scrolls without being laid out again.
    public Transform2D ChildrenTransform
    {
        get
        {
            Transform2D t = WorldTransform;
            if ((m_scrollOffset.X != 0.0f) || (m_scrollOffset.Y != 0.0f))
            {
                Float2 shift = ScrollShift;
                t.Translate(-shift.X, -shift.Y);
            }

            return t;
        }
    }

    /// The scroll offset rounded to whole device pixels, so scrolled content does not shimmer
    /// between frames.
    public Float2 ScrollShift => new Float2(
        Diligent.Core.Math.Round(m_scrollOffset.X * m_pixelScale) / m_pixelScale,
        Diligent.Core.Math.Round(m_scrollOffset.Y * m_pixelScale) / m_pixelScale);

    public Float2 ConvertToWorldSpace(Float2 nodePoint) =>
        WorldTransform.TransformPoint(nodePoint);

    public Float2 ConvertToNodeSpace(Float2 worldPoint) =>
        WorldTransform.GetInverse().TransformPoint(worldPoint);

    /// A point of this node in its root's own space, where a popup attached to the root is
    /// placed. The root's transform, which is its display scale, maps that space to device
    /// pixels, and that is what world space is.
    public Float2 ConvertToRootSpace(Float2 nodePoint)
    {
        Node root = this;
        while (root.Parent != null)
        {
            root = root.Parent;
        }

        return root.ConvertToNodeSpace(ConvertToWorldSpace(nodePoint));
    }

    public Float2 ScreenPosition => ConvertToWorldSpace(new Float2(0.0f, 0.0f));

    public Rect ScreenBounds => WorldTransform.TransformRect(LocalBounds);

    /// The space inside the border the content starts from: its lengths, and its percentages of
    /// the containing box's width beside them, resolved against the width it was last measured in.
    /// Set from code, it is lengths alone.
    public Thickness Padding
    {
        get
        {
            if (m_paddingPercent.IsZero || (m_percentWidth <= 0.0f))
            {
                return m_padding;
            }

            float k = m_percentWidth * 0.01f;
            return new Thickness(
                m_padding.Left + (m_paddingPercent.Left * k),
                m_padding.Top + (m_paddingPercent.Top * k),
                m_padding.Right + (m_paddingPercent.Right * k),
                m_padding.Bottom + (m_paddingPercent.Bottom * k));
        }

        set
        {
            PinStyle(StyleSlots.SlotBit(StyleSlot.SlotPaddingTop)
                | StyleSlots.SlotBit(StyleSlot.SlotPaddingRight)
                | StyleSlots.SlotBit(StyleSlot.SlotPaddingBottom)
                | StyleSlots.SlotBit(StyleSlot.SlotPaddingLeft));
            m_padding = value;
            m_paddingPercent = new Thickness();
            RequestLayout();
            Invalidate();
        }
    }

    /// Padding in percentages of the containing box's width beside the lengths, which is CSS's
    /// `padding: 5%`; the style pass sets it.
    public Thickness PaddingPercent
    {
        get => m_paddingPercent;
        set
        {
            if (value == m_paddingPercent)
            {
                return;
            }

            m_paddingPercent = value;
            RequestLayout();
            Invalidate();
        }
    }

    /// Its padding as set, without the percentages.
    public Thickness PaddingLengths => m_padding;

    /// The space outside the border its container keeps clear.
    public Thickness Margin
    {
        get => m_layoutStyle.Margin;
        set
        {
            PinStyle(StyleSlots.SlotBit(StyleSlot.SlotMarginTop)
                | StyleSlots.SlotBit(StyleSlot.SlotMarginRight)
                | StyleSlots.SlotBit(StyleSlot.SlotMarginBottom)
                | StyleSlots.SlotBit(StyleSlot.SlotMarginLeft));
            m_layoutStyle.Margin = value;

            // Code gives lengths.
            m_layoutStyle.MarginPercent = new Thickness();
            RequestBoxLayout();
        }
    }

    /// Its margin within a containing box `width` wide: its lengths and its percentages of that
    /// width, which are none when the width is not known.
    public Thickness GetMarginWithin(float width)
    {
        Thickness p = m_layoutStyle.MarginPercent;
        if ((width <= 0.0f) || p.IsZero)
        {
            return m_layoutStyle.Margin;
        }

        float k = width * 0.01f;
        Thickness m = m_layoutStyle.Margin;
        return new Thickness(
            m.Left + (p.Left * k),
            m.Top + (p.Top * k),
            m.Right + (p.Right * k),
            m.Bottom + (p.Bottom * k));
    }

    protected void HandlePositionChange()
    {
        OnPositionChange();
        Invalidate();
        SendEvent(new Event(EventType.PositionChanged, this));
    }

    protected void HandleSizeChange()
    {
        if ((m_styleTransforms.Count != 0) || m_mirrored)
        {
            UpdateStyleTransform();
        }

        OnSizeChange();
        Invalidate();
        SendEvent(new Event(EventType.SizeChanged, this));
    }
}
