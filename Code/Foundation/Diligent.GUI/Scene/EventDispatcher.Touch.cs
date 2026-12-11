using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// Touch: fingers, panning, flinging, two-finger gestures, and the files the OS drops.
//
// ONE FINGER IS THE POINTER AND THE REST ARE ONLY FOLLOWED. The first finger down drives the whole
// pointer path, so a widget written for a mouse works untouched; later fingers are tracked so a
// gesture can start, but they send no pointer events.
//
// A PAN CANCELS THE PRESS. A scroller taking over under the finger calls CancelPointer, so the row
// the finger landed on is not clicked when the scroll ends. That is the single most important rule
// here, and it is why `IsPanning` exists at all.
//
// PANNING IS ONLY OFFERED ALONG AN AXIS THE touch-action LEAVES TO THE GUI. Along any other, the
// finger keeps going as the pointer, which is how a node's own drag still works on a touch screen.
// The axis is chosen by the larger movement, so a diagonal drag commits to one.
//
// THE CONTENT KEEPS TO THE FINGER FROM WHERE IT WENT DOWN, not from where panning began: `m_panLast`
// starts at the press point, so the slop the finger travelled before the pan was recognised is not
// lost and the content does not jump.
//
// A FINGER LANDING ON A FLINGING SCROLLER CATCHES IT: the fling stops and that touch clicks
// nothing, because the reader meant to stop the scroll rather than to tap what it stopped on.
//
// A GESTURE BEATS A PRESS. A second finger over a node that takes gestures cancels the first
// finger's press and takes over; the gesture's target is the COMMON ANCESTOR of what the two
// fingers hit, so pinching across two children zooms what holds them both.
//
// ROTATION TAKES THE SHORTER WAY ROUND. The raw angle difference wraps past half a turn, so it is
// folded into the range around zero before it accumulates; without that, one frame's jitter across
// the wrap would spin the target.
//
// A TRACKPAD'S PINCH IS THE SAME GESTURE MARKED AS THE MOUSE'S, with no rotation and no
// translation, so a node that handles two-finger pinch gets trackpad pinch for free.
//
// A FLING NEEDS SPEED, measured over the last tenth of a second from a ring of samples rather than
// from the final two points: the last pair alone is mostly noise at the moment a finger lifts.
//
// A SCROLLER SCROLLS IN ITS OWN UNITS while a finger moves in device pixels, which a display scale
// or a transform makes differ. InNodeUnits converts a DELTA by converting both ends, which is what
// keeps a rotated or scaled scroller following the finger.
//
// FILES THE OS DROPS ARRIVE AS AN ORDINARY DRAG of type "files", so a widget that accepts a drop
// accepts a file drop with no extra code; only when no node takes it does the GUI's own handler
// hear about it.

public partial class EventDispatcher
{
    /// The fingers down, in the order they went down.
    public IReadOnlyList<Finger> Fingers => m_fingers;

    /// Two fingers are making a gesture.
    public bool IsGesturing => m_gesturing;

    /// A finger is panning a scroller; its press was cancelled.
    public bool IsPanning => m_panning;

    public bool IsTouchActive => m_touchActive;

    public bool InjectTouchDown(ulong finger, Float2 position)
    {
        if (FindFinger(finger) < 0)
        {
            m_fingers.Add(new Finger(finger, position, position));
        }

        if (BeginGesture())
        {
            // A second finger over a node that takes gestures.
            return true;
        }

        if (m_touchActive)
        {
            // A second finger: followed, not the pointer.
            return false;
        }

        m_touchActive = true;
        m_touchFinger = finger;
        m_panning = false;
        m_panScroller = null;
        m_panSampleCount = 0;

        bool caught = false;
        for (Node? n = HitTest(position); n != null; n = n.Parent)
        {
            if (n.IsFlinging)
            {
                n.StopFling();
                caught = true;
            }
        }

        bool used = PointerDown(position, MouseButton.Left, 0, PointerType.Touch, finger);
        AddPanSample(position);
        if (caught)
        {
            // A catch, not a tap. See the file comment.
            CancelPointer();
            m_longPressArmed = false;
            return true;
        }

        return used;
    }

    public bool InjectTouchMove(ulong finger, Float2 position)
    {
        int at = FindFinger(finger);
        if (at >= 0)
        {
            m_fingers[at] = new Finger(m_fingers[at].Id, m_fingers[at].Start, position);
        }

        if (m_gesturing && IsGestureFinger(finger))
        {
            MoveGesture();
            return true;
        }

        if (!m_touchActive || (finger != m_touchFinger))
        {
            return false;
        }

        AddPanSample(position);
        if (!m_panning && !m_dragActive && !m_touchDragArmed)
        {
            Float2 moved = new Float2(position.X - m_pressAt.X, position.Y - m_pressAt.Y);

            // Only along an axis touch-action leaves to the GUI. See the file comment.
            Node? under = HitTest(m_pressAt);
            byte allowed = (under != null) ? under.EffectiveTouchActions : Events.TouchAuto;
            byte axis = (Diligent.Core.Math.Abs(moved.X) > Diligent.Core.Math.Abs(moved.Y))
                ? Events.TouchPanX
                : Events.TouchPanY;
            if (((Diligent.Core.Math.Abs(moved.X) > Dips(PanSlop)) || (Diligent.Core.Math.Abs(moved.Y) > Dips(PanSlop)))
                && ((allowed & axis) != 0))
            {
                Node? scroller = PanScrollerFor(moved);
                if (scroller != null)
                {
                    m_panning = true;
                    m_panScroller = scroller;

                    // The content keeps to the finger from where it went down.
                    m_panLast = m_pressAt;
                    CancelPointer();
                    m_longPressArmed = false;
                }
            }
        }

        if (m_panning)
        {
            m_panScroller?.ScrollBy(InNodeUnits(m_panScroller, m_panLast,
                new Float2(m_panLast.X - position.X, m_panLast.Y - position.Y)));
            m_panLast = position;
            m_mousePos = position;
            return true;
        }

        return PointerMove(position, PointerType.Touch, finger);
    }

    public bool InjectTouchUp(ulong finger, Float2 position)
    {
        int at = FindFinger(finger);
        if (at >= 0)
        {
            m_fingers.RemoveAt(at);
        }

        if (m_gesturing && IsGestureFinger(finger))
        {
            // The other finger, still down, does nothing more.
            EndGesture(EventType.GestureEnd);
            return true;
        }

        if (!m_touchActive || (finger != m_touchFinger))
        {
            return false;
        }

        m_touchActive = false;
        if (m_panning)
        {
            AddPanSample(position);
            m_panning = false;
            Float2 v = PanVelocity();
            if ((m_panScroller != null)
                && (Diligent.Core.Math.Abs(v.X) + Diligent.Core.Math.Abs(v.Y) > Dips(FlingMinSpeed)))
            {
                m_panScroller.Fling(InNodeUnits(m_panScroller, position,
                    new Float2(-v.X, -v.Y)));
            }

            m_panScroller = null;
            UpdateHoverPath(null, position);
            return true;
        }

        if (m_touchDragArmed && !m_dragActive)
        {
            // Held to drag and let go still: neither a drag nor a tap.
            CancelPointer();
        }

        m_touchDragArmed = false;
        bool used = PointerUp(position, MouseButton.Left, 0, PointerType.Touch, finger);

        // The finger lifted: nothing is under it.
        UpdateHoverPath(null, position);
        return used;
    }

    /// A finger the platform took back, as for a system gesture: no release follows. Its gesture
    /// is cancelled, its press cancelled, its pan ended where it is.
    public bool InjectTouchCancel(ulong finger)
    {
        int at = FindFinger(finger);
        if (at >= 0)
        {
            m_fingers.RemoveAt(at);
        }

        if (m_gesturing && IsGestureFinger(finger))
        {
            EndGesture(EventType.GestureCancel);
            return true;
        }

        if (!m_touchActive || (finger != m_touchFinger))
        {
            return false;
        }

        if (!m_panning)
        {
            CancelPointer();
        }

        m_touchActive = false;
        m_panning = false;
        m_panScroller = null;
        m_longPressArmed = false;
        m_touchDragArmed = false;
        UpdateHoverPath(null, m_mousePos);
        return true;
    }

    /// A trackpad's pinch at the pointer. See the file comment.
    public bool InjectPinch(EventType phase, float scaleDelta)
    {
        if (phase == EventType.GestureStart)
        {
            if (m_gesturing)
            {
                return false;
            }

            Node? target = HitTest(m_mousePos);
            if ((target == null)
                || ((target.EffectiveTouchActions & Events.TouchPinchZoom) != 0))
            {
                return false;
            }

            m_gestureIdA = NoFinger;
            m_gestureIdB = NoFinger;
            m_gestureFocus0 = m_mousePos;
            m_gestureScale = 1.0f;
            m_gestureRotation = 0.0f;
            m_gestureTranslation = new Float2(0.0f, 0.0f);
            m_gesturePointer = PointerType.Mouse;
            m_gestureTarget = target;
            m_gesturing = true;
            RouteGesture(EventType.GestureStart, 1.0f, 0.0f, new Float2(0.0f, 0.0f));
            return true;
        }

        if (!m_gesturing || (m_gesturePointer != PointerType.Mouse))
        {
            return false;
        }

        if (phase == EventType.GestureChange)
        {
            if (m_gestureTarget!.RootNode != m_root)
            {
                EndGesture(EventType.GestureCancel);
                return true;
            }

            m_gestureScale *= scaleDelta;
            RouteGesture(EventType.GestureChange, scaleDelta, 0.0f, new Float2(0.0f, 0.0f));
            return true;
        }

        EndGesture((phase == EventType.GestureCancel)
            ? EventType.GestureCancel
            : EventType.GestureEnd);
        return true;
    }

    /// Ends the gesture in progress as cancelled: its target hears `gesturecancel`.
    public void CancelGesture()
    {
        if (m_gesturing)
        {
            EndGesture(EventType.GestureCancel);
        }
    }

    public int FindFinger(ulong id)
    {
        for (int i = 0; i < m_fingers.Count; i++)
        {
            if (m_fingers[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// Files the OS dropped, as an ordinary drag. See the file comment.
    public bool InjectFileDrop(Float2 position, IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        if (paths.Count == 0)
        {
            return false;
        }

        if (m_dragActive)
        {
            CancelDrag();
        }

        NoteInput();

        m_droppedFiles.Clear();
        foreach (string path in paths)
        {
            m_droppedFiles.Add(path);
        }

        // The payload is a readonly field here, so it is FILLED rather than replaced; the Beef
        // deleted the old one and made a new one.
        m_dragPayload.Type = "files";
        m_dragPayload.Value = m_droppedFiles;
        m_dragPayload.Label = (paths.Count == 1)
            ? paths[0]
            : string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{paths.Count} files");
        m_dragPayload.Allowed = Events.DropEffectsCopy;

        m_dragActive = true;
        m_dragSource = null;
        m_dragModifiers = 0;
        QueryDrop(position);

        bool taken = (m_dropTarget != null) && (m_dropEffect != DropEffect.None);
        Drop();
        if (!taken && (m_onFileDrop != null))
        {
            return m_onFileDrop(paths, RootPoint(position));
        }

        return taken;
    }

    /// What has the files no node takes: the GUI's own handler, such as an import or an open.
    public void SetOnFileDrop(FileDropCallback? handler) => m_onFileDrop = handler;

    /// `dips` in the device pixels positions come in: the root's display scale times it.
    private float Dips(float dips) => dips * ((m_root != null) ? m_root.PixelScale : 1.0f);

    /// A second press of the same button near in time and place is a double click, a third a
    /// triple. Positions are in device pixels.
    private void CountClick(Float2 position, MouseButton button, PointerType pointer)
    {
        float dx = position.X - m_lastPressAt.X;
        float dy = position.Y - m_lastPressAt.Y;

        // A finger wobbles more.
        float slop = Dips((pointer == PointerType.Touch) ? TapSlop : ClickSlop);
        bool near = ((dx * dx) + (dy * dy)) <= (slop * slop);
        bool soon = m_time - m_lastPressTime <= ClickInterval;

        m_clickCount = ((button == m_lastPressButton) && near && soon && (m_clickCount > 0))
            ? m_clickCount + 1
            : 1;
        m_lastPressTime = m_time;
        m_lastPressAt = position;
        m_lastPressButton = button;
    }

    private bool BeginGesture()
    {
        if (m_gesturing || (m_fingers.Count != 2))
        {
            return false;
        }

        // The common ancestor of what the two fingers hit. See the file comment.
        Node? target = CommonAncestor(HitTest(m_fingers[0].Now), HitTest(m_fingers[1].Now));
        if ((target == null) || ((target.EffectiveTouchActions & Events.TouchPinchZoom) != 0))
        {
            return false;
        }

        if (m_touchActive)
        {
            // The first finger's press: a gesture, not a tap.
            CancelPointer();
            m_longPressArmed = false;
            m_touchDragArmed = false;
            m_panning = false;
            m_panScroller = null;
            m_touchActive = false;
            UpdateHoverPath(null, m_fingers[0].Now);
        }

        m_gestureIdA = m_fingers[0].Id;
        m_gestureIdB = m_fingers[1].Id;

        Float2 a = m_fingers[0].Now;
        Float2 b = m_fingers[1].Now;
        m_gestureSpan0 = Diligent.Core.Math.Max(Diligent.Core.Math.Distance(a, b), 1.0f);
        m_gestureAngle = MathF.Atan2(b.Y - a.Y, b.X - a.X);
        m_gestureFocus0 = new Float2((a.X + b.X) * 0.5f, (a.Y + b.Y) * 0.5f);
        m_gestureScale = 1.0f;
        m_gestureRotation = 0.0f;
        m_gestureTranslation = new Float2(0.0f, 0.0f);
        m_gesturePointer = PointerType.Touch;
        m_gestureTarget = target;
        m_gesturing = true;
        RouteGesture(EventType.GestureStart, 1.0f, 0.0f, new Float2(0.0f, 0.0f));
        return true;
    }

    private bool IsGestureFinger(ulong id) =>
        (m_gesturePointer == PointerType.Touch)
        && ((id == m_gestureIdA) || (id == m_gestureIdB));

    private void MoveGesture()
    {
        int ia = FindFinger(m_gestureIdA);
        int ib = FindFinger(m_gestureIdB);
        if ((ia < 0) || (ib < 0))
        {
            return;
        }

        if (m_gestureTarget!.RootNode != m_root)
        {
            // Its node left the tree.
            EndGesture(EventType.GestureCancel);
            return;
        }

        Float2 a = m_fingers[ia].Now;
        Float2 b = m_fingers[ib].Now;
        float scale = Diligent.Core.Math.Max(Diligent.Core.Math.Distance(a, b), 1.0f) / m_gestureSpan0;
        float angle = MathF.Atan2(b.Y - a.Y, b.X - a.X);

        // The shorter way round. See the file comment.
        float turned = angle - m_gestureAngle;
        if (turned > MathF.PI)
        {
            turned -= 2.0f * MathF.PI;
        }
        else if (turned < -MathF.PI)
        {
            turned += 2.0f * MathF.PI;
        }

        m_gestureAngle = angle;
        Float2 focus = new Float2((a.X + b.X) * 0.5f, (a.Y + b.Y) * 0.5f);

        // In the GUI's units, as positions are: not the node's own, which its gesture may turn.
        Float2 translation = InNodeUnits(m_root, m_gestureFocus0,
            new Float2(focus.X - m_gestureFocus0.X, focus.Y - m_gestureFocus0.Y));
        float scaleDelta = scale / m_gestureScale;
        Float2 translationDelta = new Float2(translation.X - m_gestureTranslation.X,
            translation.Y - m_gestureTranslation.Y);

        m_gestureScale = scale;
        m_gestureRotation += turned;
        m_gestureTranslation = translation;
        RouteGesture(EventType.GestureChange, scaleDelta, turned, translationDelta);
    }

    private void EndGesture(EventType type)
    {
        m_gesturing = false;
        Node? target = m_gestureTarget;
        m_gestureTarget = null;

        if ((target != null) && (target.RootNode == m_root))
        {
            target.RouteEvent(new GestureEvent(type, target)
            {
                Pointer = m_gesturePointer,
                Focus = GestureFocus(),
                Scale = m_gestureScale,
                Rotation = m_gestureRotation,
                Translation = m_gestureTranslation,
            });
        }
    }

    private Float2 GestureFocus()
    {
        int ia = FindFinger(m_gestureIdA);
        int ib = FindFinger(m_gestureIdB);
        if ((ia < 0) || (ib < 0))
        {
            return m_gestureFocus0;
        }

        Float2 a = m_fingers[ia].Now;
        Float2 b = m_fingers[ib].Now;
        return new Float2((a.X + b.X) * 0.5f, (a.Y + b.Y) * 0.5f);
    }

    private void RouteGesture(EventType type, float scaleDelta, float rotationDelta,
        Float2 translationDelta) =>
        m_gestureTarget!.RouteEvent(new GestureEvent(type, m_gestureTarget)
        {
            Pointer = m_gesturePointer,
            Focus = GestureFocus(),
            Scale = m_gestureScale,
            Rotation = m_gestureRotation,
            Translation = m_gestureTranslation,
            ScaleDelta = scaleDelta,
            RotationDelta = rotationDelta,
            TranslationDelta = translationDelta,
        });

    /// A move of `delta` at world point `at`, in `node`'s own units. See the file comment.
    private static Float2 InNodeUnits(Node node, Float2 at, Float2 delta)
    {
        Float2 from = node.ConvertToNodeSpace(at);
        Float2 to = node.ConvertToNodeSpace(new Float2(at.X + delta.X, at.Y + delta.Y));
        return new Float2(to.X - from.X, to.Y - from.Y);
    }

    /// The nearest scroller at or above where the finger went down that can move along the way
    /// it moved, meaning its larger axis.
    private Node? PanScrollerFor(Float2 moved)
    {
        bool across = Diligent.Core.Math.Abs(moved.X) > Diligent.Core.Math.Abs(moved.Y);
        for (Node? n = HitTest(m_pressAt); n != null; n = n.Parent)
        {
            if (!n.IsScrollContainer)
            {
                continue;
            }

            Float2 range = n.ScrollRange;
            if ((across ? range.X : range.Y) > 0.0f)
            {
                return n;
            }
        }

        return null;
    }

    private void AddPanSample(Float2 position)
    {
        // A ring of the last few points on the dispatcher's clock.
        m_panSamples[m_panSampleCount % PanSampleCount] = new PanSample(m_time, position);
        m_panSampleCount++;
    }

    /// The finger's speed over its last window. See the file comment on why not the last pair.
    private Float2 PanVelocity()
    {
        if (m_panSampleCount < 2)
        {
            return new Float2(0.0f, 0.0f);
        }

        PanSample last = m_panSamples[(m_panSampleCount - 1) % PanSampleCount];
        PanSample first = last;
        int kept = Diligent.Core.Math.Min(m_panSampleCount, PanSampleCount);
        for (int i = 1; i < kept; i++)
        {
            PanSample s = m_panSamples[(m_panSampleCount - 1 - i) % PanSampleCount];
            if (last.Time - s.Time > PanWindow)
            {
                break;
            }

            first = s;
        }

        float dt = last.Time - first.Time;
        if (dt <= 0.004f)
        {
            return new Float2(0.0f, 0.0f);
        }

        return new Float2((last.Position.X - first.Position.X) / dt,
            (last.Position.Y - first.Position.Y) / dt);
    }
}
