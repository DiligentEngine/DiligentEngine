namespace Diligent.GUI;

using System.Collections.Generic;
using Diligent.VG;

// The node's box, which is its background, border, radii and shadows, and how far what it draws
// actually reaches.
//
// INK IS NOT BOUNDS. A node's bounds are its size; its ink is everywhere it puts colour, which a
// drop shadow or a blur filter pushes well outside the box. Culling and damage both work in ink,
// because a node whose bounds are off screen may still have a shadow falling across it.
//
// THE SHADOW AND BLUR REACHES ARE NOT THE SAME MULTIPLE OF THEIR RADIUS, and that is deliberate
// rather than sloppy: CSS's shadow blur is twice the Gaussian sigma, so a shadow reaches
// 1.5 times its blur, while the filter's value IS a sigma and reaches 3 times. Both are the
// usual three-sigma cutoff, read through the two different conventions.

public partial class Node
{
    private readonly NodeBox m_box = new NodeBox();
    private bool m_boxFromStyle;

    private Rect m_subtreeInk;

    /// Clips its children to its box; ClipsChildren says whether it does, by this or its overflow.
    public bool ClipChildren
    {
        get => m_clipChildren;
        set
        {
            if (value == m_clipChildren)
            {
                return;
            }

            m_clipChildren = value;
            Invalidate();
        }
    }

    /// Clips its children to its box: set so, or its overflow is not visible, meaning hidden,
    /// scroll or auto.
    public bool ClipsChildren =>
        m_clipChildren
        || (m_layoutStyle.OverflowX != Overflow.Visible)
        || (m_layoutStyle.OverflowY != Overflow.Visible);

    /// Its box: read it, or set a new one with SetBox.
    public NodeBox Box => m_box;

    /// Whether its box paints a fill of its own, meaning a background colour, a layer or a border
    /// image: a widget's default face then gives way to it, which is a theme's.
    public bool BoxFills =>
        (m_box.BackgroundColor.A > 0.0f) || (m_box.Layers.Count != 0) || m_box.Skin.HasPicture;

    public bool IsBoxFromStyle => m_boxFromStyle;

    public bool IsTransformFromStyle => m_transformFromStyle;

    public List<TransformFunction> StyleTransforms => m_styleTransforms;

    /// Everywhere this node alone puts colour: its bounds, grown by any outset shadow.
    public virtual Rect InkBounds
    {
        get
        {
            Rect ink = LocalBounds;
            foreach (BoxShadow shadow in m_box.Shadows)
            {
                if (shadow.Inset)
                {
                    continue;
                }

                // The blur is CSS's: sigma is half of it.
                float reach = shadow.Spread + (1.5f * shadow.Blur);
                ink = Rect.Union(ink, new Rect(
                    shadow.Offset.X - reach,
                    shadow.Offset.Y - reach,
                    m_size.X + (2.0f * reach),
                    m_size.Y + (2.0f * reach)));
            }

            return ink;
        }
    }

    /// Everywhere this node and its subtree put colour, in its own space. Kept until something
    /// below it moves, since the walk is the expensive part.
    public Rect SubtreeInk
    {
        get
        {
            if (m_subtreeInkValid)
            {
                return m_subtreeInk;
            }

            Rect ink = InkBounds;
            if (!ClipsChildren && (m_children.Count >= IndexedChildren))
            {
                // Many children: what the index holds of their reach, not each asked again. It
                // counts hidden ones too, so it is never smaller than what they draw.
                RefreshChildIndex();
                if (m_children.Count != 0)
                {
                    ink = Rect.Union(ink, m_childIndex!.Bounds);
                }
            }
            else if (!ClipsChildren)
            {
                foreach (Node c in m_children)
                {
                    if (c.m_topLayer || !c.m_visible || (c.m_alpha <= 0.0f) || !c.Displayed)
                    {
                        continue;
                    }

                    ink = Rect.Union(ink, c.Transform.TransformRect(c.SubtreeInk));
                }
            }

            if (m_box.FilterBlur > 0.0f)
            {
                // This value IS a sigma, unlike the shadow's blur above.
                float reach = 3.0f * m_box.FilterBlur;
                ink = new Rect(
                    ink.X - reach,
                    ink.Y - reach,
                    ink.Width + (2.0f * reach),
                    ink.Height + (2.0f * reach));
            }

            if (!m_box.FilterShadow.IsNone)
            {
                // The drop shadow: the picture moved by its offset and spread by its blur.
                VGDropShadow shadow = m_box.FilterShadow;
                float reach = 3.0f * shadow.Blur;
                ink = Rect.Union(ink, new Rect(ink.X + shadow.Offset.X - reach,
                    ink.Y + shadow.Offset.Y - reach, ink.Width + (2.0f * reach),
                    ink.Height + (2.0f * reach)));
            }

            m_subtreeInk = ink;
            m_subtreeInkValid = true;
            return m_subtreeInk;
        }
    }

    /// Copies `nodeBox` into the node's box; the caller keeps its own.
    public void SetBox(NodeBox nodeBox, bool fromStyle = false)
    {
        m_box.Set(nodeBox);
        m_boxFromStyle = fromStyle;
        Invalidate();
    }

    /// CSS's `transform` about `transform-origin`: functions applied left to right after the
    /// node's own position, scale and rotation. Translations and the origin in percentages resolve
    /// against the node's size, now and whenever it changes. The functions are copied.
    public void SetStyleTransform(List<TransformFunction> functions, LengthValue originX,
        LengthValue originY, bool fromStyle = true)
    {
        if (!ReferenceEquals(functions, m_styleTransforms))
        {
            m_styleTransforms.Clear();
            m_styleTransforms.AddRange(functions);
        }

        m_transformOriginX = originX;
        m_transformOriginY = originY;
        m_transformFromStyle = fromStyle;
        UpdateStyleTransform();
    }

    /// Places the children in the content box, which Arrange calls when needed. The default lays
    /// them out by the display kind; a composite widget arranges its own.
    public virtual void OnLayout() => LayoutChildren();

    /// Subclass-drawn content, between background and children.
    public virtual void OnDraw(DrawContext ctx, Rect localBounds)
    {
    }
}
