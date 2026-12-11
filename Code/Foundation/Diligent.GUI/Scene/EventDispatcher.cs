using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// EventDispatcher: routes abstract input into the node tree.
//
// THE CORE IS PLATFORM-AGNOSTIC. Rather than hooking a window's input, it exposes an Inject
// surface that a shell bridge feeds with already-abstracted events. It hit tests through the
// root's OverFind, keeps the hover and press paths, the focus and the pointer capture, and starts
// each input event's route: capture down, target, bubble up.
//
// ITS REFERENCES INTO THE TREE ARE PLAIN, and dropped when a subtree leaves, which is what
// NotifySubtreeRemoved is for. The Beef held a COUNTED reference to the few things it must keep
// alive, which are an open popup, a tooltip, a drag's layer and preview, and a gesture's node;
// those holds are the collector's now, and the comments that marked them go with them. What
// survives is the DROPPING, because that was never about memory: a dispatcher still pointing into
// a removed subtree would route input to nodes no longer in the tree.
//
// THE WEAK HOLDS THAT REMAIN ARE ABOUT IDENTITY, not lifetime. A popup's saved focus and its home
// are Node.ElementRefs because the node they name may be gone by the time the popup closes, and
// the right answer then is "nothing" rather than a node a strong reference had kept alive. The
// home is weak for a second reason the Beef spells out: it may be this root itself, which owns
// this dispatcher, so a strong reference there would keep the root alive for ever.

/// How a popup closes (after the web's popover kinds): `Auto` on a press outside it and on `back`
/// (Escape, the pad's East), and when another auto popup that it does not hold opens; `Manual` only
/// from code (a dialog); `Hint` (a tooltip) on any press or key, never closing the others, never
/// taking focus or the pointer.
public enum PopupKind : byte
{
    Auto,
    Manual,
    Hint,
}

/// How a popup opens.
public partial class PopupOptions
{
    public PopupKind Kind { get; set; } = PopupKind.Auto;

    /// Everything below it is inert while it is open: no pointer, no keys, no bindings.
    public bool Modal { get; set; }

    /// Focus moves into it, meaning its first focusable node, else itself if focusable, and comes
    /// back when it closes; it is a containing navigation scope meanwhile.
    public bool TakesFocus { get; set; }

    /// What it is placed against, again every layout pass: a node, not owned, else a rectangle in
    /// the root's space, which is a point for a context menu, else nothing, and then it keeps its
    /// own position.
    public Node? Anchor { get; set; }

    public Rect AnchorRect { get; set; }

    public bool HasAnchorRect { get; set; }

    /// In the middle of the root, again every layout pass, by its size, as a picker over the
    /// window is; its anchor is then not asked.
    public bool Centered { get; set; }

    public PopupPlacement Placement { get; set; } = new PopupPlacement();

    /// Sized by what it holds, measured again every layout pass, as a tooltip is whose font a
    /// sheet gives it after it opens; else its own size when it opened.
    public bool FitContent { get; set; }

    /// The pointer passes through it to what is below, as a drag's preview does.
    public bool PassesPointer { get; set; }

    /// Closed, it goes back where it stood before it opened, rather than leaving the tree.
    public bool ReturnHome { get; set; }

    /// Told when it closes, and why, after the toggle event.
    public PopupClosedCallback? OnClosed { get; set; }

    /// Closed, it plays the sheet's exit before it goes: out of the popups at once, so input,
    /// focus and OnClosed move on, still drawn on top and taking no input, until what the sheet
    /// started has ended, as a dialog fading out. Else it goes at once, as a menu does.
    public bool LeavesOnClose { get; set; }

    /// Told when it has gone: out of the top layer and the tree, or back home, after its exit
    /// when it plays one; not when it opens again first.
    public PopupGoneCallback? OnGone { get; set; }
}

/// Told when a popup closes, and why.
public delegate void PopupClosedCallback(PopupCloseReason reason);

/// Told when a popup has gone.
public delegate void PopupGoneCallback();

/// Where a GUI's roots are on the screen, told by a host that places its windows: a drag goes on
/// over another root of the GUI, and one let go over no root ends outside, at a screen point.
/// Points are each root's pointer units (as input arrives).
public interface IRootPlaces
{
    /// The dispatcher of the root under `screen`, and the point in it; null over none.
    EventDispatcher? DispatcherAt(Float2 screen, out Float2 local);

    /// Where `local` in `dispatcher`'s root is on the screen; false when that is not known.
    bool ToScreen(EventDispatcher dispatcher, Float2 local, out Float2 screen);
}

/// Resolves a sheet over a subtree on demand, supplied by the host that owns the styles. A popup
/// is measured as it opens, so one whose markup was built this frame would otherwise be measured
/// before any style pass had reached it: at the markup's own sizes and with no font, then again
/// once the frame's style pass arrives, opening small in a corner and then resizing in view.
public interface IStylePass
{
    /// Styles the subtree under `node`, as the frame's own style pass does.
    void StyleSubtree(Node node);
}

/// Routes abstract input into one root's node tree.
///
/// DISPOSABLE BECAUSE OF ONE FIELD: the drag layer, which it makes when a drag starts and which is
/// a Node, so the dispatcher owns something with an end of life. A finished drag disposes it; this
/// is for the GUI that goes while a drag is still in the air. Its root disposes it.
public partial class EventDispatcher : System.IDisposable
{
    /// Before the first repeat.
    public const float RepeatDelay = 0.4f;

    /// The first repeats' interval.
    public const float RepeatSlowest = 0.16f;

    /// Once held long.
    public const float RepeatFastest = 0.05f;

    /// From slowest to fastest.
    public const float RepeatRampTime = 1.2f;

    /// Seconds between the presses of a double click.
    private const float ClickInterval = 0.45f;

    // Lengths in DIPs, as a person's hand measures them, scaled by the display to the device
    // pixels positions come in. Android's touch slop is 8dp, scaled the same way.

    /// Between the presses of a double click.
    private const float ClickSlop = 6.0f;

    /// Between two taps.
    private const float TapSlop = 24.0f;

    /// A stick at rest wobbles within this.
    private const float StickDeadZone = 0.2f;

    /// Pixels a second, pushed all the way.
    private const float StickSpeed = 1400.0f;

    /// DIPs a finger moved: panning, not tapping.
    private const float PanSlop = 8.0f;

    /// DIPs a second: slower let go just stops.
    private const float FlingMinSpeed = 60.0f;

    /// Seconds of the finger's path its speed is read over.
    private const float PanWindow = 0.1f;

    /// Seconds after one hid that the next shows at once.
    private const float TooltipWarm = 0.6f;

    /// Seconds an interactive one waits for the pointer.
    private const float TooltipGrace = 0.3f;

    private const float LongPressTime = 0.5f;

    private const ulong NoFinger = ulong.MaxValue;

    private const int PanSampleCount = 8;

    /// Not owned: the SceneRoot owns this dispatcher.
    private readonly Node m_root;

    /// Every finger down; the first, when active, is the pointer.
    private readonly List<Finger> m_fingers = [];

    /// The top layer, bottom first.
    private readonly List<PopupEntry> m_popups = [];

    /// Closed popups playing their exit: drawn under the open ones, taking no input.
    private readonly List<LeavingPopup> m_leaving = [];

    /// Root first: every node under the pointer.
    private readonly List<Node> m_hoverPath = [];

    /// The pressed node and the nodes holding it.
    private readonly List<Node> m_pressPath = [];

    /// What the last directional move weighed.
    private readonly NavTrace m_lastNavigation = new NavTrace();

    /// Told when focus moves.
    private readonly Observable m_focusChanged = new Observable();

    private readonly Observable m_inputKindChanged = new Observable();

    private readonly KeyCapture m_capture = new KeyCapture();

    private readonly DragPayload m_dragPayload = new DragPayload();

    /// The last file drop's paths.
    private readonly List<string> m_droppedFiles = [];

    public EventDispatcher(Node root)
    {
        ArgumentNullException.ThrowIfNull(root);

        m_root = root;
    }

    public Node Root => m_root;

    /// A finger down: its id, where it went down and where it is now (device pixels).
    public partial struct Finger
    {
        public Finger()
        {
        }

        public Finger(ulong id, Float2 start, Float2 now)
        {
            Id = id;
            Start = start;
            Now = now;
        }

        public ulong Id { get; set; }

        public Float2 Start { get; set; }

        public Float2 Now { get; set; }
    }

    /// One open popup of the top layer.
    private partial class PopupEntry
    {
        public Node? Popup { get; set; }

        public PopupOptions Options { get; set; } = new PopupOptions();

        /// Its own size, which placement shrinks from.
        public Float2 Size { get; set; }

        /// The focus it took, then the nodes holding it. Weak: see the file comment.
        public List<Node.ElementRef> SavedFocus { get; } = [];

        public NavScope ScopeBefore { get; set; } = NavScope.None;

        /// Where it goes back to when it closes. Weak, and the file comment says why it must be.
        public Node.ElementRef Home { get; set; } = new Node.ElementRef();

        public int HomeIndex { get; set; }
    }

    // A closed popup playing its exit (LeavesOnClose).
    private partial class LeavingPopup
    {
        public Node? Popup { get; set; }

        /// Where it goes back to once gone, weak as PopupEntry's is.
        public Node.ElementRef Home { get; set; } = new Node.ElementRef();

        public int HomeIndex { get; set; }

        public bool Modal { get; set; }

        public PopupGoneCallback? OnGone { get; set; }
    }

    // CaptureNextKey's wait.
    private partial class KeyCapture
    {
        public KeyCaptureCallback? OnKey { get; set; }

        public PopupGoneCallback? OnCancel { get; set; }

        public bool TakeEscape { get; set; }

        public bool Waiting { get; set; }

        /// The key it took types text next: dropped.
        public bool DropText { get; set; }

        /// A modifier key down, taken alone if released first.
        public uint PendingModifier { get; set; }
    }

    /// One sample of a finger's path, for reading its speed when it is let go.
    private partial struct PanSample
    {
        public PanSample()
        {
        }

        public PanSample(float time, Float2 position)
        {
            Time = time;
            Position = position;
        }

        public float Time { get; set; }

        public Float2 Position { get; set; }
    }
}

/// Told the keystroke CaptureNextKey waited for.
public delegate void KeyCaptureCallback(Keystroke stroke);

/// What EventDispatcher.bf keeps out of the public surface.
internal static partial class EventDispatcherDetail
{
    /// Whether `a` comes before `b` in the tab order, by tab-index alone.
    ///
    /// A POSITIVE INDEX COMES BEFORE A ZERO, and lower before higher; two equal indices, and the
    /// zeros among themselves, keep tree order. It is written as a strict "comes before" so an
    /// insertion sort leaves equal stops where they already were, which is what makes tree order
    /// the tie-break without anything having to say so.
    public static bool TabsBefore(Node a, Node b)
    {
        int x = a.TabIndex;
        int y = b.TabIndex;
        return (x > 0) && ((y == 0) || (x < y));
    }

    /// A near edge DOWN to the device grid, and SnapFar is a far edge up, so a box snapped with
    /// the pair is never smaller than it measured. A menu placed a fraction short of its rows
    /// would otherwise scroll.
    ///
    /// The small bias absorbs float noise, so a value already on the grid is not pushed a whole
    /// pixel by its own representation error.
    public static float SnapNear(float v, float scale) =>
        System.MathF.Floor((v * scale) + 0.001f) / scale;

    /// A far edge up to the device grid. See SnapNear.
    public static float SnapFar(float v, float scale) =>
        System.MathF.Ceiling((v * scale) - 0.001f) / scale;
}
