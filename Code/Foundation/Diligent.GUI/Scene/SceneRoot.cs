using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Fonts;

namespace Diligent.GUI;

// SceneRoot: the root of one GUI's widget tree, and its coordinator. A Node subclass that sits at
// the top; it owns the event dispatcher and its display scale, and reaches its GUIContext's
// manager, queue, element table and set.
//
// THE BEEF KEPT GUICONTEXT AND SCENEROOT IN ONE FILE and this port splits them, which is why the
// context's ServiceEntry is in GUIContext.cs rather than here: one type per file where the types
// are this size, and the two have different reasons to change.
//
// EACH ROOT IS SCALED ON ITS OWN, one per window or render target. Its tree lays out in logical
// units, which its display scale, being the window's content scale times a UI scale, maps to
// device pixels through the root's own transform. That is what makes drawing and hit testing
// agree, and lets two windows on monitors of different density each keep their own.
//
// NODES REACH THE COORDINATOR THROUGH NODE'S VIRTUALS, which walk up the parent chain; this class
// overrides them to answer with its own. That indirection is why Node can name the manager, the
// queue and the dispatcher everywhere and call into them almost nowhere.
//
// A COMMAND STARTS AT THE FOCUS AND STOPS AT A MODAL. CommandStart answers the focused node when
// it is in this tree, and a modal popup when the focus is beneath one, since what lies under a
// modal is inert and so are its bindings. The run then walks capture down and bubble up, and a
// handler that took the command without passing it on ends the walk.
//
// BACK IS ANSWERED BY THE TOP LAYER FIRST, before anything beneath it hears it: the topmost auto
// popup closes whether or not it holds the focus, which is what makes Escape close a combo box's
// list.

/// The root of one GUI's widget tree.
public partial class SceneRoot : Node
{
    /// The nodes this frame drew that invalidated themselves, in world space.
    private readonly List<Rect> m_frameRedraws = [];

    /// Old areas noted since the last frame, in device pixels.
    private List<Rect> m_pendingDamage = [];

    /// The last frame's damage.
    private List<Rect> m_lastDamage = [];

    /// Fading.
    private readonly List<RedrawFlash> m_flashes = [];

    /// In progress.
    private readonly FrameStats m_frameStats = new FrameStats();

    private readonly FrameStats m_lastFrame = new FrameStats();

    /// The GUI this root is part of.
    private readonly GUIContext m_context;

    /// Pointer, hover and focus: this root's own.
    private readonly EventDispatcher m_eventDispatcher;

    /// Its whole tree went to the bridge.
    private bool m_accessTreeSent;

    /// The focus the bridge was last told.
    private ulong m_accessFocus;

    /// Its whole tree went to the bridge. The GUI's accessibility pass reads and sets it, where
    /// the Beef reached the field itself with [Friend].
    internal bool AccessTreeSent
    {
        get => m_accessTreeSent;
        set => m_accessTreeSent = value;
    }

    /// The focus the bridge was last told, the same reach as above.
    internal ulong AccessFocus
    {
        get => m_accessFocus;
        set => m_accessFocus = value;
    }

    private float m_displayScale = 1.0f;
    private DebugOverlay m_debugOverlay;
    private Rect m_lastDamageBounds;

    /// The overlay's text, which is the host's.
    private CachedFont? m_debugFont;

    private ulong m_framesDrawn;

    /// The picture baker's, as of the last frame drawn.
    private ulong m_bakeGeneration;

    private bool m_framePublished;
    private float m_timeScale = 1.0f;
    private bool m_paused;
    private uint m_lastLayoutCount;
    private Float2 m_viewport = new Float2(0.0f, 0.0f);

    /// A root of `context`'s GUI, beside its other roots; a GUI of one root is a context with one.
    public SceneRoot(GUIContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        m_context = context;
        m_eventDispatcher = new EventDispatcher(this);
        m_context.AddRoot(this);
        m_eventDispatcher.SetKeystrokeRouter(RouteKeystroke);
        m_eventDispatcher.SetOnInput(() => m_context.TookInput(this));

        // F10, bound in every GUI: the first node in this tree that takes it, a menu bar.
        OnCommand("menu.enter-bar", (ref CommandEvent command) => EnterFromKeyboardIn(this));

        // Shift+F10, bound in every GUI: the focused node's context menu.
        OnCommand("menu.context",
            (ref CommandEvent command) => m_eventDispatcher.InjectContextMenu());

        // Ctrl+Shift+D or the pad's North, bound in every GUI: a drag picked up at the focus.
        OnCommand("drag.pick", (ref CommandEvent command) => m_eventDispatcher.PickDrag());
    }

    public GUIContext Context => m_context;

    public override GUIContext? GUIContext => m_context;

    public override EffectScheduler? EffectScheduler => m_context.EffectScheduler;

    public override ActionManager? ActionManager => m_context.ActionManager;

    public override MutationQueue? MutationQueue => m_context.MutationQueue;

    /// NOT NULLABLE HERE, where Node declares it so. A node reaches its dispatcher through its
    /// parent and may have none; a ROOT owns one for its whole life, so narrowing the override
    /// says what is true and spares every caller holding a root a null check it cannot fail.
    public override EventDispatcher EventDispatcher => m_eventDispatcher;

    public override IFontService? FontService => m_context.FontService;

    public override ResourceProvider? ResourceProvider => m_context.ResourceProvider;

    public override ElementTable? ElementTable => m_context.ElementTable;

    public override ElementSet? ElementSet => m_context.ElementSet;

    /// How fast this root's actions run: 0 while it is paused.
    public float EffectiveTimeScale => m_paused ? 0.0f : m_timeScale;

    /// How many containers the last layout pass laid out; none in a frame where nothing moved.
    public uint LastLayoutCount => m_lastLayoutCount;

    public override void OnStylePassEnded() => m_eventDispatcher.GrantPendingFocus();

    /// A host's per-frame hook, run by the GUI's Update.
    public virtual void OnUpdate(TimeSpan elapsed)
    {
    }

    /// Runs this root's layout pass: every container that requested a layout, parents first,
    /// again while a layout requests more, at most a few rounds. A host runs it after styling and
    /// before drawing; Update runs it too.
    public new uint UpdateLayout()
    {
        using (Diligent.Profiling.ProfileScopeToken profiled =
            Diligent.Profiling.GlobalProfiler.ProfileScope("GUI.Layout"))
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            m_lastLayoutCount = base.UpdateLayout();

            // The top layer follows what moved.
            m_eventDispatcher.PlacePopups();

            // The GUI's Update lays out too, so this adds rather than assigns.
            m_frameStats.LayoutMs += System.Diagnostics.Stopwatch
                .GetElapsedTime(started).TotalMilliseconds;
            m_frameStats.LaidOut += m_lastLayoutCount;
        }

        return m_lastLayoutCount;
    }

    /// Runs command `id` along this root's focus path, which is the root alone when nothing here
    /// is focused. False when the command is disabled, nothing handled it, or every handler
    /// passed it on.
    public bool RunCommand(ReadOnlySpan<char> id)
    {
        Command? command = m_context.Commands.Find(id);
        if ((command != null) && !Observer.Untracked(() => command.Enabled))
        {
            return false;
        }

        // Back closes the topmost auto popup before anything under it hears it: see the file
        // comment.
        if (id.Equals(Keys.BackCommand, StringComparison.Ordinal)
            && m_eventDispatcher.CloseTopAutoPopup(PopupCloseReason.Escape))
        {
            return true;
        }

        // Focused first, up to this root or a modal popup, below which everything is inert.
        List<Node> path = [];
        for (Node? n = CommandStart(); n != null; n = n.Parent)
        {
            path.Add(n);
            if (n.RouteStop)
            {
                break;
            }
        }

        CommandEvent e = new CommandEvent
        {
            Id = new string(id),
            Phase = CommandPhase.Capture,
            Propagate = false,
            Stop = false,
        };

        for (int i = path.Count - 1; i >= 0; i--)
        {
            path[i].RunCommandHandlers(ref e);
            if (e.Stop)
            {
                // Taken on the way down: a modal wrapper, or a mode that owns the key.
                return true;
            }
        }

        e.Phase = CommandPhase.Bubble;
        foreach (Node n in path)
        {
            e.Propagate = false;
            if (n.RunCommandHandlers(ref e) && !e.Propagate)
            {
                // This one took it.
                return true;
            }
        }

        // Every handler passed it on, or none ran.
        return false;
    }

    /// Whether command `id` is enabled and a handler for it is on this root's focus path. A read
    /// a binding follows: the focus, the command's state and the handlers.
    public bool IsCommandAvailable(ReadOnlySpan<char> id)
    {
        m_context.Commands.TrackChanges();
        m_eventDispatcher.ObserveFocus();

        Command? command = m_context.Commands.Find(id);
        if ((command != null) && !command.Enabled)
        {
            return false;
        }

        if (id.Equals(Keys.BackCommand, StringComparison.Ordinal)
            && m_eventDispatcher.HasTopAutoPopup)
        {
            return true;
        }

        for (Node? n = CommandStart(); n != null; n = n.Parent)
        {
            if (n.HandlesCommand(id))
            {
                return true;
            }

            if (n.RouteStop)
            {
                break;
            }
        }

        return false;
    }

    /// The key contexts in force at `from`, root first, one layer per node up from it that
    /// declares one, up to this root or a modal popup: what the keymap matches against there.
    public static void KeyContextsAt(Node from, List<KeyContextLayer> outStack)
    {
        ArgumentNullException.ThrowIfNull(outStack);

        List<Node> path = [];
        for (Node? n = from; n != null; n = n.Parent)
        {
            path.Add(n);
            if (n.RouteStop)
            {
                break;
            }
        }

        KeyContextLayer layer = new KeyContextLayer();
        for (int i = path.Count - 1; i >= 0; i--)
        {
            if (path[i].KeyContext.Length != 0)
            {
                layer.Declare(path[i].KeyContext);
                KeyContextLayer copy = new KeyContextLayer();
                copy.Set(layer);
                outStack.Add(copy);
            }
        }
    }

    /// A chord cut short: what its keys so far are whole for runs, which is a binding of its
    /// first key alone that waited to see whether the chord went on, and the chord ends.
    public void FinishChord()
    {
        List<Keystroke> chord = m_context.Chord;
        List<KeyContextLayer> stack = [];
        KeyContextsAt(CommandStart(), stack);

        StringBuilder command = new StringBuilder();
        bool whole = (chord.Count != 0) && m_context.Keymap.MatchWhole(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(chord), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(stack), command);
        chord.Clear();
        if (whole)
        {
            RunCommand(command.ToString());
        }
    }

    /// A keystroke no widget used: matched against the GUI's keymap in this root's focus-path
    /// contexts, where a chord waits for its next keystroke, and a match runs its command. True
    /// when it was taken, meaning a match or the start of a chord.
    public bool RouteKeystroke(Keystroke stroke)
    {
        // Root first.
        List<KeyContextLayer> stack = [];
        KeyContextsAt(CommandStart(), stack);

        List<Keystroke> chord = m_context.Chord;
        chord.Add(stroke);
        m_context.ResetChordAge();

        StringBuilder command = new StringBuilder();
        KeymapMatch match = m_context.Keymap.Match(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(chord),
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(stack),
            command);

        if ((match == KeymapMatch.None) && (chord.Count > 1))
        {
            // A chord broken off: what came before runs as whole if it is (its first key's own
            // binding), then the keystroke alone.
            chord.RemoveAt(chord.Count - 1);
            FinishChord();
            chord.Add(stroke);
            match = m_context.Keymap.Match(
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(chord),
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(stack),
                command);
        }

        if (match == KeymapMatch.Pending)
        {
            // The chord may go on: taken, and it waits.
            return true;
        }

        chord.Clear();
        if ((match == KeymapMatch.None) || (command.Length == 0))
        {
            // No binding, or unbound here: as if none.
            return false;
        }

        // Nothing on the focus path handles it (a menu's keys on a bar button with no menu open):
        // as if unbound, so the key goes on to navigation. One disabled is still taken.
        string id = command.ToString();
        bool handled = (id == Keys.BackCommand) && m_eventDispatcher.HasTopAutoPopup;
        for (Node? n = CommandStart(); (n != null) && !handled; n = n.Parent)
        {
            handled = n.HandlesCommand(id);
            if (n.RouteStop)
            {
                break;
            }
        }

        if (!handled)
        {
            return false;
        }

        // A disabled command that has a handler still takes the key. An enabled one takes it when a
        // handler took the command; when every handler passed it on, the key goes on as an unbound
        // one does.
        Command? found = m_context.Commands.Find(id);
        bool disabled = (found != null) && !found.Enabled;
        return RunCommand(id) || disabled;
    }

    protected override float TopPixelScale => m_displayScale;

    /// A root going takes its tree with it, as any node does, and leaves its GUI's list of roots:
    /// a window closed is a root gone, and the GUI's other roots forget its drags.
    ///
    /// WHAT THE BEEF'S DESTRUCTOR DID. RemoveRoot was its, called as the root was freed; here it
    /// is the one thing a root adds to Node's own disposal.
    protected override void Dispose(bool disposing)
    {
        bool first = !IsDisposed;
        base.Dispose(disposing);
        if (disposing && first)
        {
            m_eventDispatcher.Dispose();
            m_context.RemoveRoot(this);
        }
    }

    /// A node with no direction of its own, under no ancestor with one, runs as the GUI's language
    /// is written.
    ///
    /// THE OVERRIDE WAS MISSING: the base answers false, so a right-to-left language never reached
    /// a tree that had not been told by hand. A DirectionTests case found it.
    protected override bool ContextRightToLeft
    {
        get
        {
            Diligent.I18N.Localization? loc = m_context.Localization;
            return (loc != null) && loc.IsRightToLeft();
        }
    }

    /// A node with no `lang` above it speaks the GUI's language, which is its Localization's.
    protected override void ContextLanguage(StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        if (m_context.Localization != null)
        {
            outText.Append(m_context.Localization.Language);
        }
    }

    /// The first visible, enabled node from `node` down, in pre-order, that takes the keyboard's
    /// entry.
    private static bool EnterFromKeyboardIn(Node node)
    {
        if (!node.Visible || !node.IsTreeEnabled)
        {
            return false;
        }

        if ((node != node.RootNode) && node.EnterFromKeyboard())
        {
            return true;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            if (EnterFromKeyboardIn(node.GetChildAt(i)!))
            {
                return true;
            }
        }

        return false;
    }

    /// Where a command or a keystroke starts: the focus here, else the root; below a modal popup,
    /// the modal popup, since what is under it is inert and its bindings too.
    private Node CommandStart()
    {
        Node start = FocusInThisTree();
        return m_eventDispatcher.IsInputLive(start) ? start : m_eventDispatcher.FocusScopeRoot;
    }

    /// The focused node when it is in this tree, else this root.
    private Node FocusInThisTree()
    {
        Node? focus = m_eventDispatcher.FocusNode;
        for (Node? n = focus; n != null; n = n.Parent)
        {
            if (n == this)
            {
                return focus!;
            }
        }

        return this;
    }

    private void PublishFrame()
    {
        // Copied into, not replaced: what LastFrameStats handed out stays the last frame's.
        m_lastFrame.Set(m_frameStats);
        m_lastFrame.FramesDrawn = m_framesDrawn;
        m_frameStats.Reset();
        m_framePublished = true;
    }

    /// One fading rectangle of the redraw overlay.
    ///
    /// THE BEEF HELD A RUNNING STOPWATCH PER FLASH. One timestamp is the same information with
    /// nothing to dispose, and the overlay only ever asks how old the flash is.
    private partial class RedrawFlash
    {
        /// In this root's space.
        public Rect Box { get; set; }

        /// When it was noted, as a stopwatch timestamp.
        public long Started { get; set; }
    }
}
