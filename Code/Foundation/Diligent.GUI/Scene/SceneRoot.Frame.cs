using System;
using System.Collections.Generic;
using System.Diagnostics;
using Diligent.Fonts;
using Diligent.Profiling;
using Diligent.VG;

namespace Diligent.GUI;

// Whether a frame is needed, drawing one, and what it changed.
//
// AN IDLE GUI COSTS NOTHING. NeedsFrame gathers every reason a frame might be wanted, and a host
// that gets false may skip the frame entirely. The reasons go into the frame stats, so a host can
// say WHY it drew.
//
// AN ACTION ON A NODE OUT OF VIEW STILL RUNS, and still asks for no frame. The GUI's update ticks
// it either way; what is tested here is only whether what it does would SHOW. A node culled at the
// last frame, running an animation that cannot move it, changes nothing visible.
//
// A BAKE LANDING SINCE THIS ROOT LAST DREW FORCES A REDRAW, because what drew as paths while the
// baker was working draws from the bake now, and nothing else would notice the difference.
//
// THE FRAME IS PUBLISHED BEFORE IT IS DRAWN. Style and layout are finished by then, so the last
// frame's stats start from them and the draw completes them. A host that draws without asking
// NeedsFrame first gets the publish done for it at the top of DrawFrame.
//
// THE CLIP IS PUSHED OUTSIDE THE ROOT'S OWN TRANSFORM, and in DEVICE pixels: the root's layout
// size times its display scale. The Beef's comment records what goes wrong otherwise, and it is
// not obvious: using the layout size cuts the drawing to a corner on a scaled display, to 1/1.75
// of it at 175%.
//
// THE WINDOW BOUNDS THE DRAWING ONLY. Navigation and hit testing still reach a node outside it;
// this clip culls drawing, and nothing else.
//
// DAMAGE IS DOUBLE-BUFFERED: the old areas of nodes that changed are noted as they change, into
// `pending`, and the new areas as they draw, into `last`. Swapping the two at the top of the frame
// is what makes one frame's damage the union of both halves without copying either.

public partial class SceneRoot
{
    /// What the last frame drew changed, in device pixels: each node's area where it is new,
    /// changed, moved or gone. A host that can present part of a frame redraws this much; empty
    /// when nothing changed.
    public List<Rect> LastDamage => m_lastDamage;

    public Rect LastDamageBounds => m_lastDamageBounds;

    /// The frame being built: every phase under this root writes into it, which is why Node's
    /// FrameStats walks to its root.
    public override FrameStats FrameStats => m_frameStats;

    /// The last frame: its style, layout and reasons as NeedsFrame closed it, and its draw, which
    /// is absent when the frame was skipped.
    public FrameStats LastFrameStats => m_lastFrame;

    public override uint LastDrawnFrame => (uint)m_framesDrawn;

    /// Its animations' time scale, 1 being real time. A paused root's stand still.
    public float TimeScale
    {
        get => m_timeScale;
        set => m_timeScale = Diligent.Core.Math.Max(0.0f, value);
    }

    public bool Paused
    {
        get => m_paused;
        set => m_paused = value;
    }

    /// What the debug overlay shows over this GUI's tree; nothing by default.
    public DebugOverlay DebugOverlay
    {
        get => m_debugOverlay;
        set
        {
            if (value == m_debugOverlay)
            {
                return;
            }

            m_debugOverlay = value;
            Invalidate();
        }
    }

    /// The font the overlay names nodes and numbers tab stops in; with none it draws no text.
    public CachedFont? DebugFont
    {
        get => m_debugFont;
        set => m_debugFont = value;
    }

    /// The redraw flashes still fading, in this root's space.
    public int RedrawFlashCount => m_flashes.Count;

    /// Whether anything wants a frame. See the file comment.
    public bool NeedsFrame()
    {
        FrameReasons why = m_frameStats.Reasons;

        // A bake landed since this root last drew. See the file comment.
        IPictureBaker? baker = m_context.PictureBaker;
        if ((baker != null) && (baker.Generation != m_bakeGeneration))
        {
            Invalidate();
        }

        why.Redraw = NeedsRedraw;
        why.Layout = IsLayoutDirty || HasLayoutDirtyDescendant;
        why.Pending = m_context.EffectScheduler.HasPending;
        why.HeldDirection = m_eventDispatcher.IsHoldingDirection;

        Node? animated = null;
        if (!m_paused)
        {
            m_context.ActionManager.AnyAction((action, target) =>
            {
                if ((target.SceneRoot != this) || !target.IsTreeVisible || !action.AsksForFrames)
                {
                    return false;
                }

                // Out of view and unable to come into view. See the file comment.
                if (target.WasOutOfView && !action.CanMoveTarget)
                {
                    return false;
                }

                animated = target;
                return true;
            });
        }

        why.Animation = animated != null;
        // AnimatedNode is a string here, where the Beef kept a buffer to append into.
        if (animated != null)
        {
            System.Text.StringBuilder name = new System.Text.StringBuilder();
            animated.DebugName(name);
            m_frameStats.AnimatedNode = name.ToString();
        }
        else
        {
            m_frameStats.AnimatedNode = string.Empty;
        }

        why.Overlay = m_debugOverlay.RedrawFlash && (m_flashes.Count != 0);
        m_frameStats.Reasons = why;

        bool needed = why.Any;
        PublishFrame();
        return needed;
    }

    /// Draws the tree as Draw does, timing it and counting what it made: the host's frame. A
    /// frame drawn through Draw alone goes uncounted.
    public void DrawFrame(DrawContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        using (ProfileScopeToken profiled = GlobalProfiler.ProfileScope("GUI.Draw"))
        {
            if (!m_framePublished)
            {
                // A host that draws every frame without asking.
                PublishFrame();
            }

            long watch = Stopwatch.GetTimestamp();
            VGBatch before = ctx.VG.GetBatch();
            int vertices = before.Vertices.Count + before.BoxVertices.Count;
            int commands = before.Commands.Count;
            uint drawn = ctx.NodesDrawn;
            uint culled = ctx.NodesCulled;

            // The nodes drawn note it; FramesDrawn is set after.
            ctx.Frame = (uint)(m_framesDrawn + 1);
            ctx.PictureBaker = m_context.PictureBaker;
            m_bakeGeneration = (m_context.PictureBaker != null)
                ? m_context.PictureBaker.Generation
                : 0;

            m_frameRedraws.Clear();
            if (m_debugOverlay.RedrawFlash)
            {
                ctx.SetRedrawRecorder(m_frameRedraws);
            }

            // Damage is double-buffered. See the file comment.
            (m_lastDamage, m_pendingDamage) = (m_pendingDamage, m_lastDamage);
            m_pendingDamage.Clear();
            ctx.SetDamageRecorder(m_lastDamage);

            // In device pixels, outside the root's transform. See the file comment.
            bool sized = (Size.X > 0.0f) && (Size.Y > 0.0f);
            if (sized)
            {
                ctx.PushClip(new Rect(Position.X, Position.Y, Size.X * m_displayScale,
                    Size.Y * m_displayScale));
            }

            Draw(ctx);

            if (sized)
            {
                ctx.PopClip();
            }

            ctx.SetRedrawRecorder(null);
            ctx.SetDamageRecorder(null);

            m_lastDamageBounds = default;
            for (int i = 0; i < m_lastDamage.Count; i++)
            {
                m_lastDamageBounds = (i == 0)
                    ? m_lastDamage[i]
                    : Rect.Union(m_lastDamageBounds, m_lastDamage[i]);
            }

            // Flushed: its last command counts.
            VGBatch batch = ctx.VG.GetBatch();
            m_lastFrame.DrawMs = Stopwatch.GetElapsedTime(watch).TotalMilliseconds;
            m_lastFrame.NodesDrawn = ctx.NodesDrawn - drawn;
            m_lastFrame.NodesCulled = ctx.NodesCulled - culled;
            m_lastFrame.Vertices =
                (uint)(batch.Vertices.Count + batch.BoxVertices.Count - vertices);
            m_lastFrame.Commands = (uint)(batch.Commands.Count - commands);
            m_lastFrame.FramesDrawn = m_framesDrawn + 1;
            m_framesDrawn++;
            m_framePublished = false;
        }
    }

    public override void AddDamage(Rect device) => m_pendingDamage.Add(device);

    public override void OnDrawAbove(DrawContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        // The top layer, after the tree.
        m_eventDispatcher.DrawPopups(ctx);

        if (m_debugOverlay.AnyLayout)
        {
            DrawLayoutOverlay(ctx, m_debugOverlay);
        }

        if (m_debugOverlay.RedrawFlash)
        {
            DrawRedrawFlashes(ctx);
        }

        if (m_debugOverlay.AnyInput)
        {
            DrawInputOverlay(ctx);
        }
    }
}
