using Diligent.Core;

namespace Diligent.GUI;

// Flinging a scroller: the throw a finger leaves behind.
//
// IT IS SOLVED IN CLOSED FORM, NOT STEPPED. Each tick asks where the scroll should BE at the time
// elapsed since the fling began, from an exponential decay, rather than adding a decaying velocity
// to the offset. That makes the path identical at any frame rate, and makes a dropped frame change
// nothing: the next tick lands where it would have.
//
// ONE TICK PER SCROLLER, NOT PER FLING. `m_flingTicking` guards it, so a second fling during the
// first restarts the curve, by rewriting the velocity, start and time, rather than adding a second
// action pulling the same offset two ways.
//
// IT STOPS WHEN IT IS SLOW *OR* WHEN IT CANNOT MOVE. The second test is the one that matters at an
// edge: a fling into the end of the content would otherwise tick out its whole curve against a
// clamp, pinning a frame request for nothing.
//
// A FLING CANCELS SMOOTH SCROLLING, since both drive the same offset and the fling is the later
// instruction.
//
// THE SPEED IS CLAMPED, because it comes from a finger: a sample pair a few milliseconds apart can
// report an implausible speed, and the clamp keeps one bad sample from throwing the content out of
// range.

public partial class Node
{
    private Float2 m_flingVelocity;
    private Float2 m_flingStart;
    private float m_flingTime;

    /// A fling tick is running. See the file comment.
    private bool m_flingTicking;

    /// Throws the scroller at `velocity`, in its own units per second.
    public void Fling(Float2 velocity)
    {
        const float Max = LayoutImplDetail.MaxFlingSpeed;

        m_smoothScrolling = false;
        m_flingVelocity = new Float2(
            Math.Clamp(velocity.X, -Max, Max),
            Math.Clamp(velocity.Y, -Max, Max));
        m_flingStart = m_scrollOffset;
        m_flingTime = 0.0f;
        m_flinging = true;

        if (m_flingTicking || (ActionManager == null))
        {
            return;
        }

        m_flingTicking = true;
        RunAction(new TickAction(elapsed =>
        {
            if (!m_flinging)
            {
                m_flingTicking = false;
                return false;
            }

            // Closed form. See the file comment.
            const float Tau = LayoutImplDetail.FlingTau;
            m_flingTime += (float)elapsed.TotalSeconds;
            float decay = System.MathF.Exp(-m_flingTime / Tau);
            Float2 v = m_flingVelocity;
            Float2 before = m_scrollOffset;
            ApplyScrollOffset(new Float2(
                m_flingStart.X + (v.X * Tau * (1.0f - decay)),
                m_flingStart.Y + (v.Y * Tau * (1.0f - decay))));

            const float StopSpeed = LayoutImplDetail.FlingStopSpeed;
            bool slow = (Math.Abs(v.X) * decay < StopSpeed)
                && (Math.Abs(v.Y) * decay < StopSpeed);

            // Nearly stopped, or held at an end. See the file comment.
            if (slow || (m_scrollOffset == before))
            {
                m_flinging = false;
                m_flingTicking = false;
                return false;
            }

            return true;
        }));
    }
}
