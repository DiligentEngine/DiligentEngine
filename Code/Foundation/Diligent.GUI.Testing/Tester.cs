using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.GUI.Inspector;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Testing;

/// Drives one root as a user would, a frame after every action on a fixed clock. It holds the root
/// without owning it: the root must outlive it.
///
/// WHAT THE PORT CHANGED: the failure handler and the capture are not owned, a C# delegate
/// replaced being simply dropped where the Beef deleted the last.
public sealed class Tester
{
    /// The tester's one finger, and its second.
    private const ulong Finger = 1;
    private const ulong SecondFinger = 2;

    private const int Steps = 8;

    private readonly List<string> m_failures = [];
    private readonly SceneRoot m_root;
    private readonly StyleManager? m_styles;
    private readonly TimeSpan m_frame;

    private Action<string>? m_onFailure;
    private Action<string>? m_capture;

    /// `styles` styles it each frame (null: the root is styled elsewhere, or not at all).
    public Tester(SceneRoot root, StyleManager? styles = null)
        : this(root, styles, DefaultFrame)
    {
    }

    public Tester(SceneRoot root, StyleManager? styles, TimeSpan frame)
    {
        ArgumentNullException.ThrowIfNull(root);

        m_root = root;
        m_styles = styles;
        m_frame = frame;
        Frame();
    }

    /// A sixtieth of a second, by ticks.
    public static TimeSpan DefaultFrame => new TimeSpan(TimeSpan.TicksPerSecond / 60);

    /// Every failure so far, oldest first.
    public IReadOnlyList<string> Failures => m_failures;

    private EventDispatcher Dispatcher => m_root.EventDispatcher;

    /// Where failures go as well as into Failures (a test asserts there). Replaces the last.
    public void SetFailureHandler(Action<string>? handler) => m_onFailure = handler;

    /// What saves the screen at a failure, given a name for it (`failure-1`, ...): a host with a
    /// device (the sandbox's image tests) writes the frame there; none, nothing is saved. Replaces
    /// the last.
    public void SetFailureCapture(Action<string>? capture) => m_capture = capture;

    /// One frame: the clock moves by the frame's length, then style and layout.
    public void Frame()
    {
        m_root.Context.Update(m_frame);
        m_styles?.ApplyTree(m_root);
        m_root.UpdateLayout();
    }

    /// Frames until `time` has passed (an animation runs, a held key repeats).
    public void Advance(TimeSpan time)
    {
        double frames = time.TotalSeconds / m_frame.TotalSeconds;
        long count = (long)(frames + 0.5);
        for (long i = 0; i < count; i++)
        {
            Frame();
        }
    }

    /// What `finder` finds, added to `outNodes`.
    public void All(Finder finder, List<Node> outNodes) => finder.All(m_root, outNodes);

    public bool Exists(Finder finder)
    {
        List<Node> found = [];
        finder.All(m_root, found);
        return found.Count != 0;
    }

    /// The one node `finder` finds; a failure (and null) when it finds none or several.
    public Node? One(Finder finder)
    {
        List<Node> found = [];
        finder.All(m_root, found);
        if (found.Count == 1)
        {
            return found[0];
        }

        StringBuilder message = new StringBuilder(finder.Describe());
        _ = message.Append(
            CultureInfo.InvariantCulture,
            $" found {found.Count} nodes, expected one");
        foreach (Node n in found)
        {
            _ = message.Append("\n  found: ").Append(Queries.Label(n));
        }

        _ = message.Append('\n').Append(Dump());
        Fail(message.ToString());
        return null;
    }

    public bool Click(Finder target) => Press(target, MouseButton.Left, 1);

    public bool RightClick(Finder target) => Press(target, MouseButton.Right, 1);

    public bool DoubleClick(Finder target) => Press(target, MouseButton.Left, 2);

    /// The pointer moves over the middle of what `target` finds.
    public bool Hover(Finder target)
    {
        if (!Aim(target, out Float2 at))
        {
            return false;
        }

        _ = Dispatcher.InjectMouseMove(at);
        Frame();
        return true;
    }

    /// The pointer leaves the root (what it hovered is left).
    public void Leave()
    {
        _ = Dispatcher.InjectMouseMove(new Float2(-1.0f, -1.0f));
        Frame();
    }

    /// The wheel turned over the middle of what `target` finds, by `delta` in notches, as the
    /// platform reports them (a negative y scrolls down, the wheel turned toward the user).
    public bool Scroll(Finder target, Float2 delta, uint modifiers = 0)
    {
        if (!Aim(target, out Float2 at))
        {
            return false;
        }

        _ = Dispatcher.InjectMouseMove(at);
        _ = Dispatcher.InjectMouseWheel(at, delta, modifiers);
        Frame();
        return true;
    }

    /// A finger down and up on the middle of what `target` finds.
    public bool Tap(Finder target)
    {
        if (!Aim(target, out Float2 at))
        {
            return false;
        }

        EventDispatcher d = Dispatcher;
        _ = d.InjectTouchDown(Finger, at);
        Frame();
        _ = d.InjectTouchUp(Finger, at);
        Frame();
        return true;
    }

    /// A finger down on `from`'s middle, moved in steps by `by`, lifted there: a swipe that pans
    /// what it is over (as fast as the steps make it, which flings).
    public bool Swipe(Finder from, Float2 by)
    {
        if (!Aim(from, out Float2 start))
        {
            return false;
        }

        EventDispatcher d = Dispatcher;
        _ = d.InjectTouchDown(Finger, start);
        Frame();
        for (int i = 1; i <= Steps; i++)
        {
            float t = (float)i / Steps;
            _ = d.InjectTouchMove(
                Finger, new Float2(start.X + (by.X * t), start.Y + (by.Y * t)));
            Frame();
        }

        _ = d.InjectTouchUp(Finger, new Float2(start.X + by.X, start.Y + by.Y));
        Frame();
        return true;
    }

    /// Two fingers on `target`'s middle, `span` apart across, pinched to `toSpan` apart in steps,
    /// lifted there (a gesture where the target's touch-action takes one).
    public bool Pinch(Finder target, float span, float toSpan) =>
        TwoFingers(target, span, toSpan, 0.0f, new Float2(0.0f, 0.0f));

    /// Two fingers on `target`'s middle turned `radians` about it, clockwise, in steps.
    public bool Rotate(Finder target, float radians, float span = 100.0f) =>
        TwoFingers(target, span, span, radians, new Float2(0.0f, 0.0f));

    /// Two fingers on `target`'s middle moved together by `by` (device pixels), in steps.
    public bool TwoFingerPan(Finder target, Float2 by, float span = 100.0f) =>
        TwoFingers(target, span, span, 0.0f, by);

    /// Pressed on `from`, moved in steps to `to`'s middle, released there.
    public bool DragTo(Finder from, Finder to)
    {
        Node? target = One(to);
        if (target == null)
        {
            return false;
        }

        Rect box = target.ScreenBounds;
        return DragTo(
            from, new Float2(box.X + (box.Width * 0.5f), box.Y + (box.Height * 0.5f)));
    }

    /// Pressed on `from`, moved in steps to `to` (the root's world), released there.
    public bool DragTo(Finder from, Float2 to)
    {
        if (!Aim(from, out Float2 start))
        {
            return false;
        }

        EventDispatcher d = Dispatcher;
        _ = d.InjectMouseMove(start);
        _ = d.InjectMouseDown(start, MouseButton.Left);
        Frame();
        for (int i = 1; i <= Steps; i++)
        {
            float t = (float)i / Steps;
            _ = d.InjectMouseMove(new Float2(
                start.X + ((to.X - start.X) * t), start.Y + ((to.Y - start.Y) * t)));
            Frame();
        }

        _ = d.InjectMouseUp(to, MouseButton.Left);
        Frame();
        return true;
    }

    /// Text typed into what has the focus.
    public void Type(ReadOnlySpan<char> text)
    {
        _ = Dispatcher.InjectText(text);
        Frame();
    }

    /// A key chord ("return", "ctrl-a", "shift-tab", "pad-south"); false for one it does not know.
    public bool Press(ReadOnlySpan<char> chord)
    {
        Keystroke? stroke = Keys.ParseKeystroke(chord);
        if (!stroke.HasValue)
        {
            Fail(
                string.Create(CultureInfo.InvariantCulture, $"no such key chord: {chord}"));
            return false;
        }

        Keystroke s = stroke.Value;
        if (s.Pad)
        {
            Dispatcher.InjectPadButton((PadButton)s.Code);
        }
        else
        {
            _ = Dispatcher.InjectKeyDown(s.Code, s.Modifiers);
            _ = Dispatcher.InjectKeyUp(s.Code, s.Modifiers);
        }

        Frame();
        return true;
    }

    /// An arrow, the d-pad or the stick held one way for `time` (it repeats as it does for a
    /// user).
    public void HoldDirection(NavDirection direction, TimeSpan time)
    {
        Dispatcher.PressDirection(direction);
        Frame();
        Advance(time);
        Dispatcher.ReleaseDirection(direction);
        Frame();
    }

    /// A pad button pressed.
    public void PadPress(PadButton button)
    {
        Dispatcher.InjectPadButton(button);
        Frame();
    }

    /// Files the OS drops on the middle of what `target` finds.
    public bool DropFiles(Finder target, IReadOnlyList<string> paths)
    {
        if (!Aim(target, out Float2 at))
        {
            return false;
        }

        _ = Dispatcher.InjectFileDrop(at, paths);
        Frame();
        return true;
    }

    /// The tree under the root, one node a line, indented by depth.
    public string Dump() => Dump(null);

    /// The tree under `around` (the root when null), one node a line, indented by depth.
    public string Dump(Node? around)
    {
        List<TreeEntry> entries = [];
        Queries.Tree(around ?? m_root, entries);
        StringBuilder text = new StringBuilder();
        foreach (TreeEntry e in entries)
        {
            for (uint d = 0; d < e.Depth; d++)
            {
                _ = text.Append("  ");
            }

            _ = text.Append(e.Label);
            string shown = (e.Target != null) ? Aiming.TextOf(e.Target) : string.Empty;
            if (shown.Length != 0)
            {
                _ = text.Append(" \"").Append(shown).Append('"');
            }

            if (!e.Shown)
            {
                _ = text.Append(" (hidden)");
            }

            _ = text.Append('\n');
        }

        return text.ToString();
    }

    private void Fail(string message)
    {
        m_failures.Add(message);
        m_onFailure?.Invoke(message);
        m_capture?.Invoke(
            string.Create(CultureInfo.InvariantCulture, $"failure-{m_failures.Count}"));
    }

    // The middle of the one node `target` finds, if a pointer there reaches it (not something over
    // it): AimAt's check.
    private bool Aim(Finder target, out Float2 at)
    {
        at = new Float2(0.0f, 0.0f);
        Node? node = One(target);
        if (node == null)
        {
            return false;
        }

        if (Aiming.AimAt(m_root, node, out at, out Node? over))
        {
            return true;
        }

        Fail(target.Describe() + " is covered at its middle by "
            + ((over != null) ? Queries.Label(over) : "nothing"));
        return false;
    }

    private bool Press(Finder target, MouseButton button, int clicks)
    {
        if (!Aim(target, out Float2 at))
        {
            return false;
        }

        EventDispatcher d = Dispatcher;
        _ = d.InjectMouseMove(at);
        for (int i = 0; i < clicks; i++)
        {
            _ = d.InjectMouseDown(at, button);
            _ = d.InjectMouseUp(at, button);
            Frame();
        }

        return true;
    }

    // Two fingers about `target`'s middle, from `span` apart across to `toSpan`, the line between
    // them turning `turn` and their middle moving `by`, eight steps a frame each.
    private bool TwoFingers(Finder target, float span, float toSpan, float turn, Float2 by)
    {
        if (!Aim(target, out Float2 middle))
        {
            return false;
        }

        Float2 Place(float t, float side)
        {
            float half = (span + ((toSpan - span) * t)) * 0.5f * side;
            float angle = turn * t;
            return new Float2(
                middle.X + (by.X * t) + (half * CoreMath.Cos(angle)),
                middle.Y + (by.Y * t) + (half * CoreMath.Sin(angle)));
        }

        EventDispatcher d = Dispatcher;
        _ = d.InjectTouchDown(Finger, Place(0.0f, -1.0f));
        _ = d.InjectTouchDown(SecondFinger, Place(0.0f, 1.0f));
        Frame();
        for (int i = 1; i <= Steps; i++)
        {
            float t = (float)i / Steps;
            _ = d.InjectTouchMove(Finger, Place(t, -1.0f));
            _ = d.InjectTouchMove(SecondFinger, Place(t, 1.0f));
            Frame();
        }

        _ = d.InjectTouchUp(SecondFinger, Place(1.0f, 1.0f));
        _ = d.InjectTouchUp(Finger, Place(1.0f, -1.0f));
        Frame();
        return true;
    }
}
