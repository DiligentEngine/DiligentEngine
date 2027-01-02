namespace Diligent.GUI;

using System;
using System.Runtime.CompilerServices;
using Diligent.Core;

// Node's measure and arrange: the two halves of a layout pass, and the cache that keeps the first
// from being run twice for the same question.
//
// MEASURE IS CACHED IN SEVERAL SLOTS, NOT ONE, and the Beef recorded why in a comment worth
// keeping: a flex item is measured for its base size and then again at its resolved size, so with
// one slot each level of nesting would measure what it holds twice, which is two to the power of
// the depth.
//
// EVERY ARRANGED EDGE ROUNDS TO THE DEVICE GRID ON ITS OWN, and the size is what the rounded edges
// make rather than a rounded size. That is what keeps neighbours sharing an edge after rounding,
// and it is why a third of 400 comes out 133 or 134 wide depending on where it starts. The
// container's own origin is already on the grid, so its children's space shares the device's.
//
// MEASURECONTENT IS ROUNDED UP TO THAT GRID for the same reason, from the other side: a box's
// edges round on their own, so a content size off the grid can lose up to a device pixel there.
// Text measured 29.06 wide, laid out in 29, would end in an ellipsis; rounded up, a box placed on
// the grid keeps all of its content.

public partial class Node
{
    /// How many measure results are kept. See the file comment: one is not enough.
    private const int MeasureSlots = 4;

    /// How many containers laid out on this thread; a GUI's pass reads the difference.
    private static uint s_layoutRunCounter;

    private MeasureCache m_measures;

    /// The slot the next measure replaces once all are in use.
    private byte m_measureNext;

    /// How many containers have laid out on this thread. A GUI's pass reads the difference across
    /// it to report how much work the frame did.
    public static uint LayoutRunCounter => s_layoutRunCounter;

    /// Its baseline at the size it has.
    public float Baseline => BaselineAt(m_size);

    /// Its baseline at a given size: the bottom of its content box, unless a widget that shows
    /// text knows better.
    public virtual float BaselineAt(Float2 size) => size.Y - Chrome.Bottom;

    /// The border-box size this node wants within `constraints`: its width and height where its
    /// style gives them, its content's plus its chrome where they are auto, then kept within its
    /// min and max and the constraints. Cached until its style, content or children change.
    public Float2 Measure(LayoutConstraints constraints)
    {
        for (byte i = 0; i < m_measureCount; i++)
        {
            if (m_measures[i].Key == constraints)
            {
                return m_measures[i].Size;
            }
        }

        LayoutStyle s = m_layoutStyle;

        // Its padding's percentages are of the box that holds it, the width it is measured in.
        if (constraints.PercentBase.X >= 0.0f)
        {
            m_percentWidth = constraints.PercentBase.X;
        }

        Float2 size = new Float2(0.0f, 0.0f);
        if (s.Kind != Display.None)
        {
            Thickness chrome = Chrome;
            float ch = chrome.TotalHorizontal;
            float cv = chrome.TotalVertical;
            bool contentBox = s.Sizing == BoxSizing.ContentBox;

            float? w = BorderBoxOf(s.Width, constraints.PercentBase.X, ch, contentBox);
            float? h = BorderBoxOf(s.Height, constraints.PercentBase.Y, cv, contentBox);

            // A percent, or a calc with one, that resolved to nothing: the axis had no limit.
            if ((!w.HasValue && LayoutImplDetail.IsRelative(s.Width))
                || (!h.HasValue && LayoutImplDetail.IsRelative(s.Height)))
            {
                m_followedContent = true;
            }

            // An aspect ratio gives the auto side from the other: one the style gives, else one
            // the container fixes, as a stretch does. It is the ratio of the box the sizing names.
            if (s.AspectRatio > 0.0f)
            {
                float rw = contentBox ? ch : 0.0f;
                float rh = contentBox ? cv : 0.0f;
                if (!h.HasValue && (w.HasValue || constraints.ExactWidth))
                {
                    h = (MathF.Max(0.0f, (w ?? constraints.Min.X) - rw) / s.AspectRatio) + rh;
                }
                else if (!w.HasValue && (h.HasValue || constraints.ExactHeight))
                {
                    w = (MathF.Max(0.0f, (h ?? constraints.Min.Y) - rh) * s.AspectRatio) + rw;
                }
            }

            float minW = BorderBoxOf(s.MinWidth, constraints.PercentBase.X, ch, contentBox) ?? 0.0f;
            float minH = BorderBoxOf(s.MinHeight, constraints.PercentBase.Y, cv, contentBox)
                ?? 0.0f;
            float maxW = MathF.Max(minW,
                BorderBoxOf(s.MaxWidth, constraints.PercentBase.X, ch, contentBox)
                ?? LayoutConstraints.Unbounded);
            float maxH = MathF.Max(minH,
                BorderBoxOf(s.MaxHeight, constraints.PercentBase.Y, cv, contentBox)
                ?? LayoutConstraints.Unbounded);

            if (w.HasValue && h.HasValue)
            {
                size = new Float2(w.Value, h.Value);
            }
            else
            {
                float availW = w ?? MathF.Min(constraints.Max.X, maxW);
                float availH = h ?? MathF.Min(constraints.Max.Y, maxH);
                if (s.Width.Kind == LayoutLengthKind.MaxContent)
                {
                    availW = LayoutConstraints.Unbounded;
                }
                else if (s.Width.Kind == LayoutLengthKind.MinContent)
                {
                    availW = ch;
                }

                if (s.Height.Kind == LayoutLengthKind.MaxContent)
                {
                    availH = LayoutConstraints.Unbounded;
                }
                else if (s.Height.Kind == LayoutLengthKind.MinContent)
                {
                    availH = cv;
                }

                Float2 content = MeasureContentOnGrid(new Float2(
                    LayoutImplDetail.Less(availW, ch),
                    LayoutImplDetail.Less(availH, cv)));
                size.X = w ?? (content.X + ch);
                size.Y = h ?? (content.Y + cv);
            }

            size.X = Diligent.Core.Math.Clamp(size.X, minW, maxW);
            size.Y = Diligent.Core.Math.Clamp(size.Y, minH, maxH);

            // The container's limit holds an auto size; a size the style gives overflows it, as
            // in CSS, unless the container fixes the size exactly, as flex's resolved size and a
            // stretch do. Exact is SAID, not read from a limit as low as the minimum: measured
            // with no room, meaning its min-content, a node with a width of its own keeps it.
            size.X = Fit(size.X, w.HasValue, constraints.ExactWidth, constraints.Min.X,
                constraints.Max.X);
            size.Y = Fit(size.Y, h.HasValue, constraints.ExactHeight, constraints.Min.Y,
                constraints.Max.Y);
        }

        byte slot = m_measureCount;
        if (slot < MeasureSlots)
        {
            m_measureCount++;
        }
        else
        {
            slot = m_measureNext;
            m_measureNext = (byte)((m_measureNext + 1) % MeasureSlots);
        }

        m_measures[slot] = new MeasureEntry(constraints, size);
        return size;
    }

    /// MeasureContent rounded up to the device grid its tree lays out on. See the file comment.
    public Float2 MeasureContentOnGrid(Float2 available)
    {
        Float2 content = MeasureContent(available);
        Node top = this;
        while (top.Parent != null)
        {
            top = top.Parent;
        }

        float s = top.TopPixelScale;
        return new Float2(UpToGrid(content.X, s), UpToGrid(content.Y, s));
    }

    /// The size of what is inside the chrome, given the space available there. A widget with
    /// content of its own, such as text or an image, answers it; the default measures the children
    /// by the display kind.
    public virtual Float2 MeasureContent(Float2 available)
    {
        if (m_children.Count == 0)
        {
            return new Float2(0.0f, 0.0f);
        }

        LayoutImplDetail.Flow flow = new LayoutImplDetail.Flow(this, m_layoutStyle, available.X,
            available.Y, new Float2(0.0f, 0.0f), false);
        return LayoutImplDetail.RunFlow(flow);
    }

    /// Places this node at `rect`, its border box in its parent's space, and lays out its children
    /// when its size changed or they need it.
    public void Arrange(Rect rect)
    {
        m_pixelScale = (Parent != null) ? Parent.m_pixelScale : TopPixelScale;
        float s = m_pixelScale;
        float left = Finite(Snap(rect.X, s));
        float top = Finite(Snap(rect.Y, s));

        m_placing = true;
        Position = new Float2(left, top);
        Float2 size = new Float2(
            MathF.Max(0.0f, Finite(Snap(rect.X + rect.Width, s) - left)),
            MathF.Max(0.0f, Finite(Snap(rect.Y + rect.Height, s) - top)));
        bool resized = size != m_size;
        if (resized)
        {
            m_size = size;
            HandleSizeChange();
        }

        m_placing = false;
        if (m_mirrorOnRtl)
        {
            // Laid out again when the direction changes.
            RefreshMirror();
        }

        if (resized || m_layoutDirty)
        {
            m_layoutDirty = false;
            m_childLayoutDirty = false;
            m_layingOut = true;
            OnLayout();
            m_layingOut = false;
            if (m_children.Count != 0)
            {
                // A container laid out; a leaf has nothing to place.
                s_layoutRunCounter++;
            }
        }
        else if (m_childLayoutDirty)
        {
            m_childLayoutDirty = false;
            for (int i = 0; i < m_children.Count; i++)
            {
                m_children[i].ArrangeAgain();
            }
        }
    }

    /// Lays out the children again where something in this subtree asked, which is the pass a GUI
    /// runs each frame, keeping this node where it is.
    public void ArrangeAgain() =>
        Arrange(new Rect(m_position.X, m_position.Y, m_size.X, m_size.Y));

    /// The layout pass for the tree this node tops: lays out what asked, over a few rounds while
    /// layouts resize what they hold. A GUI runs it each frame; a tree in no GUI runs it when its
    /// owner wants its geometry. How many containers laid out.
    ///
    /// THE ROUND LIMIT IS EIGHT, and it is a guard rather than an expectation: a layout that
    /// resizes what it holds can make more work for itself, and a pathological sheet could
    /// oscillate for ever. Eight rounds is far more than any settling layout needs.
    public uint UpdateLayout()
    {
        uint before = s_layoutRunCounter;
        for (int round = 0; (round < 8) && (m_layoutDirty || m_childLayoutDirty); round++)
        {
            // The top node's size is its style's, or what it holds where that is auto.
            Float2 size = Measure(new LayoutConstraints());
            Arrange(new Rect(m_position.X, m_position.Y, size.X, size.Y));
        }

        return s_layoutRunCounter - before;
    }

    /// A hair over the grid is float noise, not a pixel more.
    private static float UpToGrid(float v, float scale) =>
        (v < LayoutConstraints.Unbounded) ? MathF.Ceiling((v * scale) - 1.0e-3f) / scale : v;

    /// Half a pixel rounds away from nought, as the source trees' round does: MathF.Round rounds it
    /// to even, which put a centred child's edges at 7.5 and 22.5 on 8 and 22, a pixel short.
    private static float Snap(float v, float scale) => Diligent.Core.Math.Round(v * scale) / scale;

    /// Nought for what is not a number: MathF.Max keeps a NaN where 0 was meant, and a size of
    /// NaN never compares equal, so it would lay the children out again every frame, wrongly.
    private static float Finite(float v) => float.IsFinite(v) ? v : 0.0f;

    private static float Fit(float v, bool given, bool exact, float lo, float hi)
    {
        if (exact)
        {
            return lo;
        }

        return MathF.Max(lo, given ? v : MathF.Min(v, hi));
    }

    /// A length as a border-box size: a content-box sizing adds the chrome of that axis.
    private static float? BorderBoxOf(LayoutLength l, float baseLength, float chromeAxis,
        bool contentBox)
    {
        float? v = l.Resolve(baseLength);
        if (v.HasValue && contentBox)
        {
            return v.Value + chromeAxis;
        }

        return v;
    }

    /// The measure slots, in the node rather than on the heap.
    [InlineArray(MeasureSlots)]
    private struct MeasureCache
    {
        private MeasureEntry m_element;
    }
}
