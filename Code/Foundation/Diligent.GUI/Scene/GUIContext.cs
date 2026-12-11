using System;
using System.Collections.Generic;
using Diligent.Fonts;
using Diligent.I18N;

namespace Diligent.GUI;

// GUIContext: one GUI, of any number of roots, which may be windows, render targets, or a panel
// in the world. It holds what belongs to the GUI rather than to a window: the animation clock,
// deferred tree edits, the bindings' scheduler, the named data, the commands and the keymap, the
// element table weak handles resolve through, and the element set.
//
// ONE SCHEDULER FOR EVERY ROOT, and that is the point of it living here: one flush a frame across
// all the roots, so a binding in one root reading a value another wrote runs once, in order.
//
// THE ELEMENT TABLE IS THE GUI'S, NOT A ROOT'S, so a weak handle survives its node moving between
// roots.
//
// THE CLOCK STEPS AT MOST SO FAR. A hitch SLOWS the motion rather than skipping it, which is why
// MaxClockStep exists: a game sets it so a level loading under a menu does not jump that menu's
// entrance to its end. The step is built in ticks, because TimeSpan.FromSeconds would round to
// whole milliseconds and a frame is not a whole number of them.
//
// ACCESSIBILITY REQUESTS ARRIVE FROM ANY THREAD and are run on the GUI's. A platform's screen
// reader calls in from its own thread, so a request is copied under a lock and replayed at the
// top of the next update, through the same paths input takes.
//
// A SERVICE IS A VOID POINTER IN THE BEEF AND STAYS UNTYPED HERE, as object: it is how a library
// finds something the host owns, by key, without either side naming the other's types. Reads are
// tracked, so a binding that read a service runs again when it is set.

/// One GUI, of any number of roots.
///
/// IT IS DISPOSABLE BECAUSE THE BEEF'S DESTRUCTOR DID TWO THINGS THAT STILL MATTER. It cleared
/// the Localization, which unhooks this context's handler from the host's object and so stops a
/// dead GUI being told about language changes; and it CLOSED the element table, which makes every
/// weak handle into this GUI read as gone rather than resolving into a torn-down tree. Neither is
/// about freeing memory, which is why both survive the collector.
public partial class GUIContext : System.IDisposable
{
    private const float ChordTimeout = 1.0f;

    private readonly ActionManager m_actionManager = new ActionManager();
    private readonly MutationQueue m_mutationQueue = new MutationQueue();
    private readonly EffectScheduler m_effects = new EffectScheduler();

    /// What weak references to this GUI's nodes resolve through.
    private readonly ElementTable m_elements = new ElementTable();

    private readonly DataModel m_data = new DataModel();
    private readonly CommandSet m_commands = new CommandSet();
    private readonly Keymap m_keymap = new Keymap();
    private readonly Observable m_languageChanged = new Observable();

    /// What libraries find through the GUI; each one borrowed.
    private readonly List<ServiceEntry> m_services = [];

    private readonly Observable m_servicesChanged = new Observable();

    /// A chord typed so far, in the active root.
    private readonly List<Keystroke> m_chord = [];

    /// Guards the requests, which any thread adds.
    private readonly object m_accessLock = new object();

    /// Item views by key, for their items' ids.
    private readonly Dictionary<uint, Node.ElementRef> m_accessViews = [];

    private readonly List<AccessActionRequest> m_accessRequests = [];

    /// Not owned: each root registers itself and leaves when it goes.
    private readonly List<SceneRoot> m_roots = [];

    private readonly Observable m_activeChanged = new Observable();

    private readonly ElementSet m_elementSet = ElementSet.All();

    private IFontService? m_fontService;

    /// The user's preferences, for media queries.
    private bool m_darkScheme = true;

    private ContrastPreference m_contrast = ContrastPreference.NoPreference;
    private bool m_reducedMotion;
    private ResourceProvider? m_resources;
    private IPictureBaker? m_baker;

    /// The host's.
    private Localization? m_localization;

    private uint m_localizationToken;

    /// The host's.
    private IAccessibilityBridge? m_accessBridge;

    /// It listened at the last update.
    private bool m_accessListening;

    private uint m_nextAccessView = 1;
    private float m_chordAge;

    /// The clock's step at most this; 0 means unlimited.
    private float m_maxClockStep;

    private SceneRoot? m_active;
    private uint m_lastBindingCount;

    /// The host's.
    private IRootPlaces? m_rootPlaces;

    /// The host's.
    private IStylePass? m_stylePass;

    public GUIContext()
    {
        // A GUI's own bindings come later, so they win a tie.
        TextEditingKeys.BindTextEditingKeys(m_keymap);

        m_keymap.Bind("f10", "menu.enter-bar");
        m_keymap.Bind("shift-f10", "menu.context");

        // A menu's moves, bindings in its key context.
        m_keymap.Bind("up", Keys.MenuUpCommand, Keys.MenuKeyContext);
        m_keymap.Bind("down", Keys.MenuDownCommand, Keys.MenuKeyContext);
        m_keymap.Bind("left", Keys.MenuLeftCommand, Keys.MenuKeyContext);
        m_keymap.Bind("right", Keys.MenuRightCommand, Keys.MenuKeyContext);
        m_keymap.Bind("return", Keys.MenuActivateCommand, Keys.MenuKeyContext);
        m_keymap.Bind("space", Keys.MenuActivateCommand, Keys.MenuKeyContext);

        // A drag from the keys and the pad: picked up at the focus, dropped with Return or South.
        m_keymap.Bind("ctrl-shift-d", "drag.pick");
        m_keymap.Bind("pad-north", "drag.pick");

        // Back: one command for the keyboard and the pad, which a game rebinds like any.
        m_keymap.Bind("escape", Keys.BackCommand);

        // A phone's back button.
        m_keymap.Bind("back", Keys.BackCommand);
        m_keymap.Bind("pad-east", Keys.BackCommand);
    }

    /// Lets the GUI go: its roots and their trees are disposed, its handler on the host's
    /// Localization is unhooked, and every weak handle into it reads as gone.
    ///
    /// THE ROOTS GO FIRST, so each tree ends while its GUI still answers for it: a node's disposal
    /// reaches the action manager and the mutation queue through its root, and a closed element
    /// table would make the slots it frees unreachable anyway. Over a copy, because a root leaves
    /// this list as it is disposed.
    public void Dispose()
    {
        foreach (SceneRoot root in m_roots.ToArray())
        {
            root.Dispose();
        }

        Localization = null;
        m_elements.Close();
        m_effects.Dispose();
        System.GC.SuppressFinalize(this);
    }

    public ActionManager ActionManager => m_actionManager;

    public MutationQueue MutationQueue => m_mutationQueue;

    public EffectScheduler EffectScheduler => m_effects;

    /// The GUI's named values, which markup binds to.
    public DataModel Data => m_data;

    public CommandSet Commands => m_commands;

    public Keymap Keymap => m_keymap;

    /// The chord typed so far in the active root, which that root adds to and clears.
    ///
    /// THE BEEF REACHED THIS WITH [Friend], its escape hatch for one type touching another's
    /// privates. C# has `internal`, which is the same reach at assembly scope and needs no
    /// annotation at the call site; the two members below are the whole of what SceneRoot
    /// touched.
    internal List<Keystroke> Chord => m_chord;

    /// A keystroke arrived, so the chord has not gone stale.
    internal void ResetChordAge() => m_chordAge = 0.0f;

    public ElementTable ElementTable => m_elements;

    /// How many bindings the last Update ran.
    public uint LastBindingCount => m_lastBindingCount;

    public int RootCount => m_roots.Count;

    /// What this GUI's markup may create, which is every registered element by default. Set, it
    /// takes a copy and the caller keeps its own.
    public ElementSet ElementSet
    {
        get => m_elementSet;
        set => m_elementSet.Set(value);
    }

    /// Where its roots are on the screen, which is the host's business for one that places its
    /// windows: a drag goes on from root to root, and one let go over none ends outside.
    /// Borrowed; null means each root alone.
    public IRootPlaces? RootPlaces
    {
        get => m_rootPlaces;
        set
        {
            m_rootPlaces = value;
            foreach (SceneRoot root in m_roots)
            {
                root.EventDispatcher!.RootPlaces = value;
            }
        }
    }

    /// What styles a popup's subtree as it opens, which is the host's, the one owning the sheet,
    /// so a popup opened the frame its markup was built is styled before it is measured.
    /// Borrowed; null means such a popup is measured at its markup's own sizes first.
    public IStylePass? StylePass
    {
        get => m_stylePass;
        set
        {
            m_stylePass = value;
            foreach (SceneRoot root in m_roots)
            {
                root.EventDispatcher!.StylePass = value;
            }
        }
    }

    /// The fonts its text asks for, including a rich text's own faces; borrowed.
    public IFontService? FontService
    {
        get => m_fontService;
        set => m_fontService = value;
    }

    /// What the host knows of the user's preferences, which sheets read as
    /// prefers-color-scheme, prefers-contrast and prefers-reduced-motion. A change restyles at
    /// the next frame.
    public bool DarkScheme
    {
        get => m_darkScheme;
        set => m_darkScheme = value;
    }

    public ContrastPreference ContrastPreference
    {
        get => m_contrast;
        set => m_contrast = value;
    }

    public bool ReducedMotion
    {
        get => m_reducedMotion;
        set => m_reducedMotion = value;
    }

    /// The most the GUI's clock moves in one update, in seconds; 0, the default, is no limit.
    /// See the file comment.
    public float MaxClockStep
    {
        get => m_maxClockStep;
        set => m_maxClockStep = Diligent.Core.Math.Max(0.0f, value);
    }

    /// The resources its text asks for, such as a rich text's icons; borrowed.
    public ResourceProvider? ResourceProvider
    {
        get => m_resources;
        set => m_resources = value;
    }

    /// The host's picture baker, meaning its renderer's: an SVG skin drawn from a texture baked
    /// at the size it shows, rather than as paths every frame. None means paths. Borrowed.
    public IPictureBaker? PictureBaker
    {
        get => m_baker;
        set => m_baker = value;
    }

    /// The texts its translated properties resolve through, the host's; borrowed. Its changes,
    /// such as a language, a table or pseudolocalization, re-resolve every translated property
    /// and restyle the roots. Null means a translated property shows its key.
    public Localization? Localization
    {
        get => m_localization;
        set
        {
            if (value == m_localization)
            {
                return;
            }

            m_localization?.RemoveOnChanged(m_localizationToken);
            m_localization = value;
            m_localizationToken = 0;
            if (m_localization != null)
            {
                m_localizationToken = m_localization.OnChanged(LanguageChanged);
            }

            LanguageChanged();
        }
    }

    /// The host's bridge to a screen reader; null means none. While it listens, each Update sends
    /// every root's nodes that changed, all of them the first time, and the focus.
    public IAccessibilityBridge? AccessibilityBridge
    {
        get => m_accessBridge;
        set
        {
            m_accessBridge = value;

            // A new listener starts from the whole tree.
            m_accessListening = false;
        }
    }

    /// The root last given input, or the first: where keystrokes, the gamepad and command
    /// availability go. A host may set it.
    public SceneRoot? ActiveRoot
    {
        get => m_active ?? ((m_roots.Count == 0) ? null : m_roots[0]);
        set
        {
            if (value == m_active)
            {
                return;
            }

            m_active = value;
            m_activeChanged.Notify();
        }
    }

    public SceneRoot? GetRootAt(int index) =>
        ((index >= 0) && (index < m_roots.Count)) ? m_roots[index] : null;

    /// Defines a command of this GUI.
    public Command DefineCommand(ReadOnlySpan<char> id) => m_commands.Define(id);

    /// Advances every root by `elapsed`, once a frame: what a platform's screen reader asked,
    /// the clock with each root's actions at its own time scale, each root's input repeat and
    /// per-frame hook, the bindings whose values changed, the deferred tree edits, each root's
    /// layout, then what changed to the accessibility bridge.
    public void Update(TimeSpan elapsed)
    {
        // What a platform asked since: this frame shows it.
        RunAccessRequests();

        float seconds = (float)elapsed.TotalSeconds;

        // See the file comment on the clock's step.
        TimeSpan step = ((m_maxClockStep > 0.0f) && (seconds > m_maxClockStep))
            ? new TimeSpan((long)(m_maxClockStep * (double)TimeSpan.TicksPerSecond))
            : elapsed;

        m_actionManager.Update(step, target =>
        {
            SceneRoot? root = target.SceneRoot;
            return (root != null) ? root.EffectiveTimeScale : 1.0f;
        });

        if (m_chord.Count != 0)
        {
            m_chordAge += seconds;
            if (m_chordAge > ChordTimeout)
            {
                // A chord not finished in time: what its keys so far bind, which is its first
                // key alone, runs.
                ActiveRoot?.FinishChord();
                m_chord.Clear();
            }
        }

        // A root's hook may add or remove roots: walk a copy.
        List<SceneRoot> roots = [.. m_roots];
        foreach (SceneRoot root in roots)
        {
            root.EventDispatcher!.Tick(seconds);
            root.OnUpdate(elapsed);
        }

        m_lastBindingCount = m_effects.Flush();
        m_mutationQueue.Drain();
        foreach (SceneRoot root in m_roots)
        {
            root.UpdateLayout();
        }

        // Each root's changes to the accessibility bridge, last.
        FlushAccessibility();
    }

    /// Read by what follows the language, such as a translated property's binding: it reruns
    /// when the language changes.
    public void TrackLanguage() => m_languageChanged.Track();

    /// A service a library finds through the GUI, by its key: borrowed, the host's to keep alive
    /// while set, and null clears it. What reads one follows it.
    public void SetService(ReadOnlySpan<char> key, object? service)
    {
        for (int i = 0; i < m_services.Count; i++)
        {
            if (key.Equals(m_services[i].Key, StringComparison.Ordinal))
            {
                if (service == null)
                {
                    m_services.RemoveAt(i);
                }
                else
                {
                    m_services[i].Service = service;
                }

                m_servicesChanged.Notify();
                return;
            }
        }

        if (service != null)
        {
            m_services.Add(new ServiceEntry
            {
                Key = new string(key),
                Service = service,
            });
        }

        m_servicesChanged.Notify();
    }

    /// The service under `key`, or null; a read a binding follows.
    public object? GetService(ReadOnlySpan<char> key)
    {
        m_servicesChanged.Track();
        foreach (ServiceEntry entry in m_services)
        {
            if (key.Equals(entry.Key, StringComparison.Ordinal))
            {
                return entry.Service;
            }
        }

        return null;
    }

    /// `root` took input from the user: it becomes the active root, and the other roots' light
    /// popups, meaning auto ones and tooltips, close as a press outside them would.
    public void TookInput(SceneRoot root)
    {
        foreach (SceneRoot other in m_roots)
        {
            if (other != root)
            {
                other.EventDispatcher!.CloseLightPopups();
            }
        }

        ActiveRoot = root;
    }

    /// Runs command `id` along the active root's focus path.
    public bool RunCommand(ReadOnlySpan<char> id)
    {
        SceneRoot? root = ActiveRoot;
        return (root != null) && root.RunCommand(id);
    }

    /// Whether command `id` is available on the active root's focus path. A read a binding
    /// follows: the active root, its focus, the command and the handlers.
    public bool IsCommandAvailable(ReadOnlySpan<char> id)
    {
        m_activeChanged.Track();
        SceneRoot? root = ActiveRoot;
        return (root != null) && root.IsCommandAvailable(id);
    }

    /// Speaks `text` through the bridge, such as a score or a level loaded: news no node holds.
    public void Announce(ReadOnlySpan<char> text,
        AnnouncePriority priority = AnnouncePriority.Polite)
    {
        if ((m_accessBridge != null) && m_accessBridge.IsListening)
        {
            m_accessBridge.Announce(text, priority);
        }
    }

    /// Asks for an action a platform sends, from any thread; it runs in the next Update, on the
    /// GUI's thread, through the paths input takes. A copy is kept and the caller keeps its own.
    public void RequestAccessAction(AccessActionRequest request)
    {
        AccessActionRequest copy = new AccessActionRequest();
        copy.Set(request);
        lock (m_accessLock)
        {
            m_accessRequests.Add(copy);
        }
    }

    /// The node an accessibility id names, or null when it is gone; an item's is its view's.
    public Node? ResolveAccessId(ulong id)
    {
        if (Accessibility.IsAccessItemId(id))
        {
            if (m_accessViews.TryGetValue((uint)((id & ~Accessibility.AccessItemIdBit) >> 32),
                out Node.ElementRef view))
            {
                return view.Resolve();
            }

            return null;
        }

        return m_elements.Resolve((uint)(id & 0xFFFFFFFF), (uint)(id >> 32));
    }

    internal void AddRoot(SceneRoot root)
    {
        m_roots.Add(root);
        root.EventDispatcher!.RootPlaces = m_rootPlaces;
        root.EventDispatcher.StylePass = m_stylePass;
    }

    /// A root goes: the others' drags forget it.
    internal void RemoveRoot(SceneRoot root)
    {
        m_roots.Remove(root);
        foreach (SceneRoot other in m_roots)
        {
            other.EventDispatcher!.ForgetRoot(root.EventDispatcher!);
        }

        if (m_active == root)
        {
            ActiveRoot = null;
        }
    }

    private void LanguageChanged()
    {
        // Translated properties resolve again.
        m_languageChanged.Notify();

        foreach (SceneRoot root in m_roots)
        {
            // :lang may match otherwise, and the language's direction may differ.
            root.DirectionChanged();
        }
    }

    /// One service a library finds through the GUI.
    ///
    /// THE BEEF HELD A `void*` HERE and the port holds an object, which is the same contract at
    /// the same looseness: neither side names the other's types, and the GUI keeps it alive no
    /// longer than the host does.
    private partial class ServiceEntry
    {
        public string Key { get; set; } = string.Empty;

        public object? Service { get; set; }
    }
}
