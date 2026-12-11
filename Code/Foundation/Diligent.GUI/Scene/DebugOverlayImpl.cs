using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.VG;

namespace Diligent.GUI;

// The debug overlay's input half, drawn by a root over its tree in its own space: the focus path,
// the tab order, the last directional move, and the node under the pointer.
//
// HAIRLINES ARE A DEVICE PIXEL, so the overlay stays a hair wide on a scaled display.
//
// TEXT IS LEFT OUT WITHOUT A FONT rather than drawn in a fallback. The host supplies the debug
// font, and an overlay that invented one would draw a different size on every host.
//
// A REDRAW FLASH FADES OVER HALF A SECOND, and the flashes are kept in the ROOT's space while the
// recorder gives them in world space: a root that moves or scales would otherwise drag its old
// flashes with it.
//
// A NAVIGATION SCORE PAST THE NO-OVERLAP TIER IS SHOWN WITH A `~`, and the tier subtracted. The
// search scores a candidate that does not overlap across the move by adding a large constant, so
// the raw number would be meaningless to read; the tilde says "this one was off to the side".
//
// A FOCUS PATH IS DRAWN FROM THE FOCUSED NODE OUTWARD, each ancestor fainter than the last and
// only the first few named, so a deep tree does not fill the screen with text.

public partial class SceneRoot
{
    /// This frame's redraws join the flashes, which fade. See the file comment.
    private void DrawRedrawFlashes(DrawContext ctx)
    {
        const double Fade = 0.5;

        Transform2D toRoot = Transform.GetInverse();
        foreach (Rect world in m_frameRedraws)
        {
            m_flashes.Add(new RedrawFlash
            {
                Box = toRoot.TransformRect(world),
                Started = Stopwatch.GetTimestamp(),
            });
        }

        m_frameRedraws.Clear();

        VGContext g = ctx.VG;
        for (int i = 0; i < m_flashes.Count;)
        {
            double age = Stopwatch.GetElapsedTime(m_flashes[i].Started).TotalSeconds;
            if (age >= Fade)
            {
                m_flashes.RemoveAt(i);
                continue;
            }

            float strength = (float)(1.0 - (age / Fade));
            g.FillRect(m_flashes[i].Box.ToRectangle(),
                new Color(1.0f, 0.2f, 0.2f, 0.35f * strength));
            i++;
        }
    }

    /// The debug overlay's input half, in this root's space.
    private void DrawInputOverlay(DrawContext ctx)
    {
        VGContext g = ctx.VG;
        float hair = 1.0f / Diligent.Core.Math.Max(ctx.DeviceScale, 0.01f);
        Color tab = DebugOverlayImplDetail.Tab;
        Color focusColor = DebugOverlayImplDetail.Focus;

        if (m_debugOverlay.TabOrder)
        {
            DrawTabOrder(g, hair, tab);
        }

        if (m_debugOverlay.Navigation)
        {
            DrawNavigation(g, hair);
        }

        if (m_debugOverlay.FocusPath)
        {
            DrawFocusPath(g, hair, focusColor);
        }

        if (m_debugOverlay.Pointer)
        {
            Node? over = m_eventDispatcher.OverNode;
            if ((over != null) && (over != this))
            {
                Rect frame = InRootSpace(over);
                g.StrokeRect(frame.ToRectangle(), DebugOverlayImplDetail.Pointer, 2.0f * hair);

                StringBuilder name = new StringBuilder();
                over.DebugName(name);
                name.Append(CultureInfo.InvariantCulture,
                    $" {(int)over.Size.X}x{(int)over.Size.Y}");
                DebugOverlayImplDetail.DrawTag(g, m_debugFont,
                    new Rect(frame.X, frame.Bottom + 16.0f, frame.Width, frame.Height),
                    name.ToString(), DebugOverlayImplDetail.Pointer);
            }
        }
    }

    /// Each stop numbered at its top-left, joined centre to centre in the order Tab takes.
    private void DrawTabOrder(VGContext g, float hair, Color tab)
    {
        List<Node> stops = [];
        m_eventDispatcher.TabStops(stops);

        Float2 previous = new Float2(0.0f, 0.0f);
        for (int i = 0; i < stops.Count; i++)
        {
            Rect frame = InRootSpace(stops[i]);
            Float2 centre = new Float2(frame.X + (frame.Width * 0.5f),
                frame.Y + (frame.Height * 0.5f));
            if (i > 0)
            {
                g.DrawLine(previous, centre, new Color(tab.R, tab.G, tab.B, 0.6f),
                    1.5f * hair);
            }

            previous = centre;
            g.StrokeRect(frame.ToRectangle(), new Color(tab.R, tab.G, tab.B, 0.5f), hair);
            g.FillCircle(new Float2(frame.X, frame.Y), 9.0f, tab);

            if (m_debugFont != null)
            {
                g.DrawText((i + 1).ToString(CultureInfo.InvariantCulture), m_debugFont,
                    new Rectangle(frame.X - 9.0f, frame.Y - 9.0f, 18.0f, 18.0f),
                    TextAlignment.Center, VerticalAlignment.Middle,
                    new Color(0.0f, 0.0f, 0.0f, 1.0f));
            }
        }
    }

    /// Where focus moved from, every candidate it weighed, and an arrow to the one chosen.
    private void DrawNavigation(VGContext g, float hair)
    {
        NavTrace trace = m_eventDispatcher.LastNavigation;
        if (!trace.Any)
        {
            return;
        }

        Transform2D toRoot = Transform.GetInverse();
        Rect from = toRoot.TransformRect(trace.From);
        Float2 fromCentre = new Float2(from.X + (from.Width * 0.5f),
            from.Y + (from.Height * 0.5f));
        g.StrokeRect(from.ToRectangle(), new Color(1.0f, 1.0f, 1.0f, 0.9f), 2.0f * hair);

        foreach (NavCandidate c in trace.Candidates)
        {
            Rect frame = toRoot.TransformRect(c.Bounds);
            Color color = c.Verdict switch
            {
                NavVerdict.Chosen => DebugOverlayImplDetail.Chosen,
                NavVerdict.Beaten => DebugOverlayImplDetail.Beaten,
                NavVerdict.Clipped => DebugOverlayImplDetail.Clipped,
                _ => DebugOverlayImplDetail.Behind,
            };

            g.StrokeRect(frame.ToRectangle(), color,
                ((c.Verdict == NavVerdict.Chosen) ? 2.0f : 1.0f) * hair);
            if (c.Verdict == NavVerdict.Chosen)
            {
                g.DrawLine(fromCentre,
                    new Float2(frame.X + (frame.Width * 0.5f), frame.Y + (frame.Height * 0.5f)),
                    DebugOverlayImplDetail.Chosen, 2.0f * hair);
            }

            if ((m_debugFont != null)
                && ((c.Verdict == NavVerdict.Chosen) || (c.Verdict == NavVerdict.Beaten)))
            {
                // See the file comment on the no-overlap tier.
                bool far = c.Score >= NavTrace.NoOverlapTier;
                int score = (int)(far ? c.Score - NavTrace.NoOverlapTier : c.Score);
                string text = far
                    ? string.Create(CultureInfo.InvariantCulture, $"~{score}")
                    : score.ToString(CultureInfo.InvariantCulture);
                g.DrawText(text, m_debugFont,
                    new Rectangle(frame.Right - 48.0f, frame.Bottom - 16.0f, 46.0f, 16.0f),
                    TextAlignment.Right, VerticalAlignment.Middle, color);
            }
        }

        if (trace.Overridden || trace.Wrapped)
        {
            DebugOverlayImplDetail.DrawTag(g, m_debugFont, from,
                trace.Overridden ? "nav override" : "wrapped",
                DebugOverlayImplDetail.Chosen);
        }
    }

    /// The focused node strong, each node holding it fainter the further out, and the path named
    /// from the focused node outward.
    private void DrawFocusPath(VGContext g, float hair, Color focusColor)
    {
        Node? focused = m_eventDispatcher.FocusNode;
        if (focused == null)
        {
            return;
        }

        StringBuilder path = new StringBuilder();
        float alpha = 0.7f;
        int depth = 0;
        for (Node? n = focused.Parent; (n != null) && (n != this); n = n.Parent)
        {
            g.StrokeRect(InRootSpace(n).ToRectangle(),
                new Color(focusColor.R, focusColor.G, focusColor.B, alpha), hair);
            alpha = Diligent.Core.Math.Max(0.15f, alpha * 0.75f);
            if (depth++ < 4)
            {
                path.Append(" < ");
                n.DebugName(path);
            }
        }

        Rect frame = InRootSpace(focused);
        g.StrokeRect(frame.ToRectangle(), focusColor, 2.0f * hair);

        StringBuilder name = new StringBuilder();
        focused.DebugName(name);
        name.Append(path);
        DebugOverlayImplDetail.DrawTag(g, m_debugFont, frame, name.ToString(), focusColor);
    }

    /// `node`'s border box in this root's space.
    private Rect InRootSpace(Node node) =>
        (Transform.GetInverse() * node.WorldTransform).TransformRect(node.LocalBounds);

}

/// What DebugOverlayImpl keeps out of the public surface: the overlay's colours and its tags.
internal static class DebugOverlayImplDetail
{
    public static readonly Color Focus = new Color(0.2f, 0.85f, 1.0f, 1.0f);
    public static readonly Color Tab = new Color(1.0f, 0.85f, 0.2f, 1.0f);
    public static readonly Color Pointer = new Color(1.0f, 0.3f, 0.85f, 1.0f);
    public static readonly Color LabelBack = new Color(0.0f, 0.0f, 0.0f, 0.75f);
    public static readonly Color Chosen = new Color(0.3f, 1.0f, 0.4f, 1.0f);
    public static readonly Color Beaten = new Color(0.45f, 0.65f, 1.0f, 0.9f);
    public static readonly Color Behind = new Color(0.6f, 0.6f, 0.6f, 0.35f);
    public static readonly Color Clipped = new Color(1.0f, 0.35f, 0.3f, 0.6f);

    /// A name tag over the top-left of `frame`, inside it when the frame is at the top.
    public static void DrawTag(VGContext g, CachedFont? font, Rect frame,
        ReadOnlySpan<char> text, Color color)
    {
        ArgumentNullException.ThrowIfNull(g);

        if ((font == null) || (text.Length == 0))
        {
            return;
        }

        const float Height = 16.0f;

        // A debug font's rough advance.
        float width = (7.0f * text.Length) + 8.0f;
        float y = (frame.Y >= Height) ? frame.Y - Height : frame.Y;
        g.FillRect(new Rectangle(frame.X, y, width, Height), LabelBack);
        g.DrawText(text, font, new Rectangle(frame.X + 4.0f, y, width - 4.0f, Height),
            TextAlignment.Left, VerticalAlignment.Middle, color);
    }
}
