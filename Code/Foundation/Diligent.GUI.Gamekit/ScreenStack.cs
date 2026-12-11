using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;

namespace Diligent.GUI;

// A game's screens: a `screens` element (ScreenStack), placed where a game's screens go (any
// number per root), holding `screen` elements on a stack. Push takes a node, or a document loaded
// fresh each time; pop, replace and clear. A screen says whether it covers what is under it (hides
// it), blocks its input (makes it inert, so a press held there is let go) and pauses the game; the
// stack reports the pause (the game decides what pausing means). A screen is a navigation scope
// and remembers its focus, so a pop refocuses the screen now on top; on a push, its `nav-default`
// or its first focusable, else the screen itself (a HUD: `back` still starts there). A press on a
// screen's empty area leaves the focus where it is, so `back` (Escape, the pad's East) still
// reaches it: the top screen hears `back` first (a script's handler may take it; `back="none"`
// keeps it), else the stack pops, never below its last screen and never in the frame that pushed.
// A screen popped leaves through the core's Leave (its sheet's exit plays), out of the stack, its
// focus and its input at once; one pushed enters through the core's Enter (`:entering` while its
// sheet's entrance plays), and a pop during its entrance leaves from where it is. The screens
// under a covering one show again as it starts leaving, not once it has gone. A game that may
// hitch caps the GUI's clock step (GUIContext.MaxClockStep) so an entrance or exit is slowed
// rather than skipped.
//
// Lifecycle as named events on the screen: `screenenter`, `screenshown`, `screenleave`,
// `screenhidden` (covered) and `screenrevealed`; the stack tells `pausechange`.
//
// A SCREEN'S STACK IS SET THROUGH AN INTERNAL, where the Beef reached in with `[Friend]`. Three
// fields are the stack's business and not a screen's public surface: which stack it is on, whether
// it is covered, and the three flags the stack reads while it settles. They are internal members
// of the screen here, which is the same reach said in the language.

/// One of a game's screens: its content, and how it sits over the screens under it.
[GuiReflect(true)]
public partial class Screen : UIWidget
{
    private bool m_covers;
    private bool m_blocks = true;
    private bool m_pauses;
    private bool m_popsOnBack = true;

    public Screen()
    {
        Tag = "screen";

        // Tab and the arrows stay in it; it remembers its focus.
        NavScope = NavScope.Contain;

        // A press on its empty area keeps the focus (and `back`) here.
        KeepsFocus = true;

        // Its entrance over (the core's Enter), it is shown, while it is still on its stack.
        _ = AddEventListener(EventType.Entered, e =>
        {
            if (StackInternal != null)
            {
                SendNamedEvent("screenshown");
            }
        });
    }

    /// It hides the screens under it (a full-screen menu over the game).
    [GuiProperty("covers")]
    public bool Covers
    {
        get => m_covers;
        set
        {
            m_covers = value;
            StackInternal?.Settle();
        }
    }

    /// The screens under it take no input (a pause menu); off, they do (a HUD over the game).
    [GuiProperty("blocks")]
    public bool Blocks
    {
        get => m_blocks;
        set
        {
            m_blocks = value;
            StackInternal?.Settle();
        }
    }

    /// The game pauses while it is on the stack (the stack reports it).
    [GuiProperty("pauses")]
    public bool Pauses
    {
        get => m_pauses;
        set
        {
            m_pauses = value;
            StackInternal?.Settle();
        }
    }

    /// What `back` does on it: "pop" (the default) or "none" (it keeps its back: a title screen).
    [GuiProperty("back")]
    public string Back
    {
        get => m_popsOnBack ? "pop" : "none";
        set => m_popsOnBack = !string.Equals(value, "none", StringComparison.Ordinal);
    }

    public bool PopsOnBack => m_popsOnBack;

    /// The stack it is on, or null (not pushed, or popped and leaving).
    public ScreenStack? Stack => StackInternal;

    /// Hidden by a covering screen above it.
    public bool IsCovered => CoveredInternal;

    /// The stack it is on, which the stack sets as it pushes and pops. Internal: see the file
    /// comment on the Beef's `[Friend]`.
    internal ScreenStack? StackInternal { get; set; }

    internal bool CoveredInternal { get; set; }

    internal bool BlocksInternal => m_blocks;

    internal bool CoversInternal => m_covers;

    internal bool PausesInternal => m_pauses;
}

/// A stack of screens: the top one shows, takes the input and hears `back` first.
[GuiReflect(true, "Screens")]
public partial class ScreenStack : UIWidget
{
    /// Bottom first.
    private readonly List<Screen> m_screens = [];

    private bool m_paused;
    private bool m_justPushed;

    /// Push adding its screen as a child.
    private bool m_adding;

    private System.Action<bool>? m_onPausedChanged;

    public ScreenStack()
    {
        Tag = "screens";

        // The sheet may lay it out otherwise.
        using (new StyleWriteScope(this))
        {
            // Each screen fills it.
            EditLayoutStyle(s => s.Kind = Display.Stack);
        }

        // A Back that pops nothing (the last screen, or one that keeps its back) is passed on, so
        // what is above can handle it; when nothing does, the key is unhandled (a phone's platform
        // takes it).
        _ = OnCommand(Keys.BackCommand, (ref CommandEvent command) => command.Propagate = !Back());
    }

    public Screen? Top => (m_screens.Count == 0) ? null : m_screens[^1];

    public int Count => m_screens.Count;

    /// Whether a screen on the stack pauses the game.
    public bool IsPaused => m_paused;

    /// A screen markup (or code) adds as a child is pushed, in order: a `Screens` element holding
    /// `Screen`s starts with them on its stack, the last on top.
    public override Node AddChild(Node? child)
    {
        Screen? screen = ((child != null) && !m_adding) ? (child as Screen) : null;
        if ((screen != null) && (screen.StackInternal == null) && !screen.IsLeaving)
        {
            _ = Push(screen);
            return this;
        }

        return base.AddChild(child!);
    }

    /// Pushes `content`: a Screen as it is, anything else in a new screen; it shows on top, takes
    /// the focus (its remembered, its `nav-default`, else its first focusable) and hears
    /// `screenenter`. The screen, or null when `content` is a screen already on a stack.
    public Screen? Push(Node content)
    {
        ArgumentNullException.ThrowIfNull(content);

        Screen? screen = content as Screen;
        if ((screen != null) && (screen.StackInternal != null))
        {
            return null;
        }

        if (screen == null)
        {
            // Made for it: the content fills it, as a document's root fills the screen (a menu's
            // scrim covers the game, not only its card).
            screen = new Screen();
            using (new Node.StyleWriteScope(screen))
            {
                screen.EditLayoutStyle(s => s.Kind = Display.Stack);
            }

            screen.AddChild(content);
        }

        if (ReferenceEquals(screen.Parent, this) && screen.IsLeaving)
        {
            // One leaving, pushed again: whole again.
            RemoveChild(screen);
        }

        screen.StackInternal = this;
        screen.CoveredInternal = false;
        screen.SetInert(false);
        screen.Visible = true;
        m_screens.Add(screen);
        m_adding = true;
        AddChild(screen);
        m_adding = false;
        NoteJustPushed();
        Settle();
        FocusScreen(screen);
        screen.SendNamedEvent("screenenter");

        // `:entering` for the sheet's entrance; `screenshown` once it has played.
        screen.Enter();
        return screen;
    }

    /// Pushes the document at `path` (its markup, loaded fresh through the GUI's resources, its
    /// `{{values}}` bound to the GUI's data). Null when it cannot be read or made.
    public Screen? PushDocument(ReadOnlySpan<char> path)
    {
        Node? content = LoadDocument(path);
        return (content == null) ? null : Push(content);
    }

    /// Takes the top screen off: it leaves (its exit plays, out of input at once), the screens
    /// under it show and take input as the new top says, and the new top takes the focus it had.
    /// False when the stack is empty.
    public bool Pop()
    {
        if (m_screens.Count == 0)
        {
            return false;
        }

        TakeOffTop();
        Settle();
        Screen? top = Top;
        if (top != null)
        {
            FocusScreen(top);
        }

        return true;
    }

    /// Swaps the top screen for `content` (pushed as Push does); with none, pushes it.
    public Screen? Replace(Node content)
    {
        if ((content is Screen screen) && (screen.StackInternal != null))
        {
            return null;
        }

        if (m_screens.Count != 0)
        {
            TakeOffTop();
        }

        return Push(content);
    }

    public Screen? ReplaceDocument(ReadOnlySpan<char> path)
    {
        Node? content = LoadDocument(path);
        return (content == null) ? null : Replace(content);
    }

    /// Takes every screen off, the top first.
    public void Clear()
    {
        while (m_screens.Count != 0)
        {
            TakeOffTop();
        }

        Settle();
    }

    /// What `back` does when the top screen did not take it: pops it, unless it keeps its back, it
    /// is the last, or it was pushed this frame (the Back that pushed it). Whether it popped.
    public bool Back()
    {
        Screen? top = Top;
        if ((top == null) || !top.PopsOnBack || (m_screens.Count <= 1) || m_justPushed)
        {
            return false;
        }

        return Pop();
    }

    public Screen? At(int index) =>
        ((index >= 0) && (index < m_screens.Count)) ? m_screens[index] : null;

    /// Whether the game should take the input: no screen on top that blocks it, and the pointer at
    /// `position` (device pixels) over nothing of the GUI that takes it.
    public bool WantsGameInput(Float2 position)
    {
        Screen? top = Top;
        if ((top != null) && top.Blocks)
        {
            return false;
        }

        EventDispatcher? dispatcher = EventDispatcher;
        return (dispatcher == null) || !dispatcher.IsPointerOver(position);
    }

    /// Told when the pause starts or ends (as `pausechange` is, with "paused" or "running").
    public void SetOnPausedChanged(System.Action<bool>? callback) => m_onPausedChanged = callback;

    /// How the screens sit, after one of them changed how it covers, blocks or pauses.
    public void Settle()
    {
        bool blocked = false;
        bool covered = false;
        bool paused = false;

        // A screen's handlers may push or pop screens (each of which settles the stack again):
        // walk a pinned copy, and stop once the stack is not the one being walked, since the
        // settle the change made has already placed every screen.
        List<Screen> walked = [.. m_screens];
        for (int i = walked.Count - 1; i >= 0; i--)
        {
            Screen screen = walked[i];
            screen.SetInert(blocked);
            if (covered != screen.CoveredInternal)
            {
                screen.CoveredInternal = covered;
                screen.Visible = !covered;
                screen.SendNamedEvent(covered ? "screenhidden" : "screenrevealed");
                if (!SameScreens(walked))
                {
                    return;
                }
            }

            blocked = blocked || screen.BlocksInternal;
            covered = covered || screen.CoversInternal;
            paused = paused || screen.PausesInternal;
        }

        if (paused != m_paused)
        {
            m_paused = paused;
            m_onPausedChanged?.Invoke(paused);
            SendNamedEvent("pausechange", paused ? "paused" : "running");
        }
    }

    /// Whether the stack is still exactly `walked`, bottom first.
    private bool SameScreens(List<Screen> walked)
    {
        if (walked.Count != m_screens.Count)
        {
            return false;
        }

        for (int k = 0; k < walked.Count; k++)
        {
            if (!ReferenceEquals(walked[k], m_screens[k]))
            {
                return false;
            }
        }

        return true;
    }

    // Its remembered focus, its `nav-default` or its first focusable; with nothing focusable (a
    // HUD), the screen itself, so `back` and its commands still start in it.
    private void FocusScreen(Screen screen)
    {
        EventDispatcher? dispatcher = EventDispatcher;
        if (dispatcher == null)
        {
            return;
        }

        Node? target = Navigation.FocusTargetOf(screen);
        dispatcher.FocusNode = target ?? screen;
    }

    // The top screen leaves: off the stack and out of input now, its exit still to play.
    private void TakeOffTop()
    {
        Screen top = m_screens[^1];
        m_screens.RemoveAt(m_screens.Count - 1);
        top.StackInternal = null;
        top.SendNamedEvent("screenleave");
        top.Leave();
    }

    // The frame that pushed may not pop (the Back that pushed it): marked until the GUI's next
    // drain.
    private void NoteJustPushed()
    {
        m_justPushed = true;
        MutationQueue? queue = MutationQueue;
        if (queue == null)
        {
            m_justPushed = false;
            return;
        }

        queue.Enqueue(() => m_justPushed = false);
    }

    // The document at `path`, made through the GUI's elements, resources and fonts, its values
    // bound to the GUI's data; null when there is none.
    private Node? LoadDocument(ReadOnlySpan<char> path)
    {
        ResourceProvider? resources = ResourceProvider;
        ElementSet? elements = ElementSet;
        StringBuilder text = new StringBuilder();
        if ((resources == null) || (elements == null) || !resources.LoadText(path, text))
        {
            return null;
        }

        MarkupLoader loader = new MarkupLoader(elements, resources, FontService);
        SceneRoot? root = SceneRoot;
        if (root != null)
        {
            loader.SetDataModel(root.Context.Data);
        }

        return loader.LoadFromString(text.ToString());
    }
}
