using System.Collections.Generic;
using Diligent.Core;
using Diligent.Profiling;
using Diligent.VG;

namespace Diligent.GUI;

// Drawing a node and its subtree: its box under what it draws itself, then its children back to
// front, then whatever it draws above them.
//
// FOUR THINGS HAPPEN BEFORE ANY COLOUR IS PUT DOWN, and the order among them matters.
//
// 1. CULLING, against the subtree's ink rather than the node's bounds, because a node whose box is
//    off screen may still cast a shadow across it. A culled node forgets where it was drawn, since
//    there is nothing of it on screen to repaint.
// 2. THE DRAWN FRAME is stamped even when the node is fully transparent, so long as it is in view.
//    A fade in from nothing is in view and must be asked to draw again next frame; this is what
//    separates it from a node animating quietly out of sight, which asks for no frames at all.
// 3. DAMAGE, which is where it covers NOW beside where it covered BEFORE, so the frame repaints
//    both the new place and the old one.
// 4. THE REDRAW OVERLAY, skipped for the root, since the root's own invalidation covers the whole
//    window and would flash the lot.
//
// A NODE WITH CHILDREN FADES AS ONE PICTURE, which is CSS's opacity, and so does one with a filter
// or a blend mode: those go through a VG layer and are composited once. A leaf's opacity is
// multiplied into what it draws instead, so a label needs no offscreen target.
//
// A BACKDROP BLUR IS OF WHAT LIES BEHIND THE NODE, so a node drawing through a layer, where
// nothing lies behind, has to draw its backdrop FIRST, onto the canvas behind it, at its own
// opacity, the way CSS composites it. Frosted glass fading in then blurs as it fades, rather than
// showing the backdrop sharp until the fade ends and the blur arriving all at once.

public partial class Node
{
    /// Open as a popup: drawn after the whole tree in its root's space, unclipped by its
    /// ancestors, hit tested first, out of its parent's layout, while staying in its owner's
    /// subtree for its styles and its events' route. The dispatcher's popup stack sets it.
    public bool InTopLayer
    {
        get => m_topLayer;
        set
        {
            if (value == m_topLayer)
            {
                return;
            }

            m_topLayer = value;
            if (Parent != null)
            {
                // In or out of its parent's flow.
                Parent.RequestLayout();
            }

            Invalidate();
        }
    }

    /// An event's route ends here: a modal popup, below which everything is inert, its owner too.
    private bool m_routeStop;

    /// Where an event's route ends: a modal popup, below which everything is inert, its owner too.
    public bool RouteStop
    {
        get => m_routeStop;
        set => m_routeStop = value;
    }

    /// Takes the GUI's "enter the menu bar" key, which is F10 and the `menu.enter-bar` command: a
    /// menu bar focuses its first menu. False when it is not one to enter.
    public virtual bool EnterFromKeyboard() => false;

    /// What a modal popup draws over the root under itself: a dim, which is a widget's
    /// `::backdrop` part.
    public virtual void DrawBackdrop(DrawContext ctx, Rect bounds) =>
        NodeBox.FilledBox(new Color(0.0f, 0.0f, 0.0f, 0.45f), new NodeBox())
            .DrawUnder(ctx, bounds);

    /// Draws this node and its subtree through the context, applying its transform, opacity and
    /// optional child clip. Order: background, OnDraw, children back to front, foreground.
    public void Draw(DrawContext ctx)
    {
        System.ArgumentNullException.ThrowIfNull(ctx);

        if (!m_visible || !Displayed)
        {
            return;
        }

        ctx.Save();
        ctx.ConcatTransform(Transform);

        // Nothing it or its subtree draws reaches the clip: none of it is drawn.
        if (!ctx.IsVisible(SubtreeInk))
        {
            ctx.CountCulled();

            // Not on screen: nothing of it to draw again.
            m_drawnAreaValid = false;
            m_damageNoted = false;
            ctx.Restore();
            return;
        }

        // In view though fully transparent, it counts as drawn.
        DrawnFrame = ctx.Frame;
        if (m_alpha <= 0.0f)
        {
            // Shows nothing; a fade out noted where it showed.
            m_drawnAreaValid = false;
            m_damageNoted = false;
            ctx.Restore();
            return;
        }

        if (ctx.RecordsDamage)
        {
            Rect area = ctx.DeviceRect(SubtreeInk);
            if (!m_drawnAreaValid || m_damageNoted || (area != m_drawnArea))
            {
                ctx.RecordDamage(area);
            }

            m_drawnArea = area;
            m_drawnAreaValid = true;
            m_damageNoted = false;
        }

        ctx.CountDrawn();

        // The root would flash all.
        if (m_invalidatedSelf && ctx.RecordsRedraws && (Parent != null))
        {
            ctx.RecordRedraw(ScreenBounds);
        }

        m_invalidatedSelf = false;

        if (m_box.TextEffectsSet != 0)
        {
            ctx.VG.SetTextEffects(m_box.MergeTextEffects(ctx.VG.TextEffects));
        }

        bool layered = m_box.NeedsLayer || ((m_alpha < 1.0f) && (m_children.Count != 0));
        bool pushedOpacity = !layered && (m_alpha < 1.0f);
        bool backdropFirst = layered && (m_box.BackdropBlur > 0.0f);
        if (backdropFirst)
        {
            ctx.PushOpacity(m_alpha);
            m_box.DrawBackdrop(ctx, LocalBounds);
            ctx.PopOpacity();
        }

        if (layered)
        {
            // The drop shadow in device pixels, as the blur.
            VGDropShadow shadow = m_box.FilterShadow;
            shadow.Offset *= ctx.DeviceScale;
            shadow.Blur *= ctx.DeviceScale;
            ctx.VG.PushLayer(m_alpha * m_box.FilterOpacity, m_box.BlendMode,
                m_box.FilterBlur * ctx.DeviceScale, m_box.FilterColor, shadow);
        }
        else if (pushedOpacity)
        {
            ctx.PushOpacity(m_alpha);
        }

        Rect local = LocalBounds;

        // The phases timed apart; what is left in GUI.Draw is the walk, meaning culling,
        // transforms, clips and damage.
        using (ProfileScopeToken box = GlobalProfiler.ProfileScope("GUI.Draw.Box"))
        {
            m_box.DrawUnder(ctx, local, !backdropFirst);
        }

        using (ProfileScopeToken widget = GlobalProfiler.ProfileScope("GUI.Draw.Widget"))
        {
            OnDraw(ctx, local);
        }

        // Children clip to the padding box, inside the border, with its rounded corners, as CSS
        // clips overflow. A host without stencil fills gets a scissor on the padding box instead.
        bool clips = ClipsChildren;
        CornerRadii clipRadii = m_box.PaddingRadii;
        bool roundedClip = clips && !clipRadii.IsZero;
        if (roundedClip)
        {
            PathBuilder shape = new PathBuilder();
            ShapeBuilder.BuildRoundedRect(m_box.PaddingRect(local).ToRectangle(), clipRadii, shape);

            // Flattened as it is pushed.
            ctx.VG.PushClipPath(shape.ToPath());
        }
        else if (clips)
        {
            ctx.PushClip(m_box.PaddingRect(local));
        }

        bool scrolled = (m_scrollOffset.X != 0.0f) || (m_scrollOffset.Y != 0.0f);
        if (scrolled)
        {
            ctx.Save();
            Float2 shift = ScrollShift;
            Transform2D t = new Transform2D();
            t.Translate(-shift.X, -shift.Y);
            ctx.ConcatTransform(t);
        }

        if (!HasStackedChildren && (m_children.Count >= IndexedChildren)
            && ctx.GetVisibleBounds(out Rect view))
        {
            // Many children under a clip: those that can reach it, from the index, rather than
            // each asked in turn. A long column visited thousands only to cull them.
            List<Node> shown = [];
            ChildrenReaching(view, shown);
            foreach (Node child in shown)
            {
                if (!child.m_topLayer)
                {
                    child.Draw(ctx);
                }
            }
        }
        else if (!HasStackedChildren)
        {
            for (int i = 0; i < m_children.Count; i++)
            {
                Node child = m_children[i];

                // Drawn by the root's top layer, after the tree.
                if (!child.m_topLayer)
                {
                    child.Draw(ctx);
                }
            }
        }
        else
        {
            List<Node> order = [];
            ChildrenInPaintOrder(order);
            foreach (Node child in order)
            {
                if (!child.m_topLayer)
                {
                    child.Draw(ctx);
                }
            }
        }

        if (scrolled)
        {
            ctx.Restore();
        }

        if (roundedClip)
        {
            ctx.VG.PopClipPath();
        }
        else if (clips)
        {
            ctx.PopClip();
        }

        if (IsScrollContainer)
        {
            DrawScrollBars(ctx);
        }

        if (layered)
        {
            ctx.VG.PopLayer();
        }
        else if (pushedOpacity)
        {
            ctx.PopOpacity();
        }

        OnDrawAbove(ctx);
        ctx.Restore();

        // Drawn: clean until something invalidates it again.
        m_needsRedraw = false;
    }

    /// Subclass-drawn content over its children, such as a focus ring or a drag line.
    public virtual void OnDrawAbove(DrawContext ctx)
    {
    }
}
