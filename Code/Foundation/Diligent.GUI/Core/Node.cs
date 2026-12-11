using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.GUI;

/// What a focus scope does when navigation reaches its edge: not a scope; pass to the neighbours
/// outside it (the default for a scope); wrap around to its other side (menus, carousels); or
/// contain focus (a dialog).
public enum NavScope : byte
{
    None,
    Pass,
    Wrap,
    Contain,
}

/// One GUI's element table: what a script's handle to a node resolves through, a slot and a
/// generation, so the tree owns its nodes and a script only ever holds them weakly. Each GUI owns
/// one, so two GUIs never share slots and a handle survives its node moving between roots. Handles
/// hold a reference to the table: when its GUI goes, the table is closed and every handle into it
/// reads as gone, never as freed memory. A slot does not hold its node: a node frees its slot as
/// it is destroyed.
/// THE FIRST STAGE OF Node.bf, which is 3,838 lines and comes over in pieces. ElementTable is the
/// one type in that file that stands alone: it NAMES Node without reaching a single member of it,
/// so it could come before the node itself. Node.bf stays until the rest follows, as GuiReflect.bf
/// and StyleValue.bf did before it.
///
/// The Beef's reference counting goes with the collector; CLOSE STAYS, because a closed table is
/// not about memory. A handle into a GUI that has gone must read as gone rather than resolve to a
/// node still alive somewhere else, and that is a decision about identity which no collector
/// makes. It is the same reasoning that kept Action's weak target.
///
/// A SLOT HOLDS ITS NODE WEAKLY, which is what makes the sentence above true. The Beef's slot held
/// a plain pointer and the node's destructor freed the slot, so a slot never kept a node alive; a
/// strong reference here would, and three things that ask "is it gone?" would never hear yes:
/// Element&lt;T&gt;, an action's weak target, and StyleManager's sweep. So the question is answered
/// twice over, as the Beef answered it twice over: Node.Dispose frees the slot there and then,
/// which is the deterministic half the Beef got from the last ReleaseRef, and the collector
/// reclaiming an unreachable node is the other half, which the Beef got from a refcount reaching
/// zero on its own. Either way a handle reads gone, and the slot goes back for another node under
/// a new generation.
public partial class ElementTable
{
    private readonly List<Slot> m_slots = [];
    private readonly List<uint> m_free = [];
    private bool m_closed;

    public bool IsClosed => m_closed;

    /// A slot for `node`, counted from 1, reusing a freed one under a new generation.
    public uint Take(Node node)
    {
        if (m_free.Count == 0)
        {
            // Nothing freed by hand: the collector may have taken nodes whose slots nobody freed,
            // and those slots are free too. Reclaiming them is what keeps the table bounded in a
            // GUI that builds and drops widgets without disposing them.
            ReclaimCollected();
        }

        uint slot;
        if (m_free.Count != 0)
        {
            slot = m_free[^1];
            m_free.RemoveAt(m_free.Count - 1);
        }
        else
        {
            m_slots.Add(new Slot());
            slot = (uint)m_slots.Count;
        }

        // A struct in a List cannot be changed through the indexer in C#, where the Beef wrote
        // `mSlots[i].Node = node` in place; the span is the same memory.
        CollectionsMarshal.AsSpan(m_slots)[(int)slot - 1].Node = new WeakReference<Node>(node);
        return slot;
    }

    /// The node is gone: its handles stop resolving and the slot is free for another.
    public void Free(uint slot)
    {
        if ((slot == 0) || (slot > (uint)m_slots.Count))
        {
            return;
        }

        Span<Slot> slots = CollectionsMarshal.AsSpan(m_slots);
        slots[(int)slot - 1].Node = null;
        slots[(int)slot - 1].Generation++;
        if (!m_closed)
        {
            m_free.Add(slot);
        }
    }

    /// The node in `slot` if `generation` is still its, else null.
    public Node? Resolve(uint slot, uint generation)
    {
        if (m_closed || (slot == 0) || (slot > (uint)m_slots.Count))
        {
            return null;
        }

        Slot entry = m_slots[(int)slot - 1];
        if (entry.Generation != generation)
        {
            return null;
        }

        return ((entry.Node != null) && entry.Node.TryGetTarget(out Node? node)) ? node : null;
    }

    public object? ResolveWeak(uint slot, uint generation) => Resolve(slot, generation);

    public uint Generation(uint slot) =>
        ((slot != 0) && (slot <= (uint)m_slots.Count)) ? m_slots[(int)slot - 1].Generation : 0;

    /// The owning GUI is going: every handle into this table reads as gone from now on.
    public void Close() => m_closed = true;

    /// Frees every slot whose node the collector has taken, each under a new generation: a node
    /// nobody disposed and nobody holds is gone by any measure, and its slot is free.
    private void ReclaimCollected()
    {
        Span<Slot> slots = CollectionsMarshal.AsSpan(m_slots);
        for (int i = 0; i < slots.Length; i++)
        {
            WeakReference<Node>? held = slots[i].Node;
            if ((held == null) || held.TryGetTarget(out Node? _))
            {
                continue;
            }

            slots[i].Node = null;
            slots[i].Generation++;
            if (!m_closed)
            {
                m_free.Add((uint)(i + 1));
            }
        }
    }

    private partial struct Slot
    {
        /// A generation starts at 1, so a handle made from a zeroed reference, whose generation is
        /// 0, never resolves. This struct must be MADE rather than defaulted for that reason, and
        /// Take makes one.
        public Slot()
        {
        }

        /// Weak: see the type's comment. Null for a slot nothing holds.
        public WeakReference<Node>? Node { get; set; }

        public uint Generation { get; set; } = 1;
    }
}

// IRefCounted AND IScriptWeaklyHeld BOTH GO. The Beef declared Node as
// `class Node : Transformable, IRefCounted, IScriptWeaklyHeld`: the first of those interfaces was
// manual reference counting, which is what a collector is, and the second was the script layer's
// weak handle, which the no-scripting decision dropped. Transformable is the one that carries
// behaviour, and it stays.
//
// [GuiReflect] WITH NO CREATOR, as the Beef had it. Node is abstract in all but name: markup
// builds widgets, never a bare node, so there is no tag for a constructor to answer. What the
// attribute is here for is the TABLE: a sheet, a markup attribute and a binding all reach a
// widget's properties by name through GuiType, and a derived type's table chains to this one, so
// every widget's `visible` or `tab-index` resolves to the property declared here rather than
// being redeclared for each widget.
[GuiReflect]
public partial class Node : Transformable
{
    /// Its own reflected table; an instance answers for its most derived reflected type.
    ///
    /// HAND-WRITTEN, WHERE EVERY DERIVED TYPE HAS THIS GENERATED. The generator emits an override
    /// of it only for a type with a reflected BASE to chain to, and Node is the root of that
    /// chain, so the virtual those overrides attach to has to be declared here. The Beef declared
    /// it by hand in Node.bf for the same reason.
    public virtual GuiTypeInfo GuiType => StaticGuiType;

    /// Where a weak reference to a node resolves: its GUI's table, a slot and a generation.
    ///
    /// A DEFAULTED ONE NAMES NOTHING, which is the point of it: its generation is 0 and a table
    /// hands out generations from 1, so a reference left zeroed never resolves to a node. That is
    /// why this one does NOT need to be made rather than defaulted, unlike the table's own Slot:
    /// here zero is the meaningful answer.
    public partial struct ElementRef
    {
        public ElementRef()
        {
        }

        public ElementRef(ElementTable? table, uint slot, uint generation)
        {
            Table = table;
            Slot = slot;
            Generation = generation;
        }

        public ElementTable? Table { get; set; }

        public uint Slot { get; set; }

        public uint Generation { get; set; }

        /// The node it names, or null once that node is gone, its GUI has gone, or it names
        /// nothing at all.
        public readonly Node? Resolve() => Table?.Resolve(Slot, Generation);

        /// Whether it names anything: a table and a generation it handed out.
        public readonly bool IsEmpty => (Table == null) || (Generation == 0);
    }

    // Overrides where the geometry is wrong (`nav-up`, `nav-down`, `nav-left`, `nav-right`,
    // `nav-next`, `nav-prev`): a widget's id to go to, `none` to stop, or `auto` (or empty) for the
    // picker or the tab order. Reflected with their CSS names, so sheets, markup and scripts set
    // them alike; a scope's kind (`nav-scope`: pass, wrap, contain, none) and default focus
    // (`nav-default`) likewise.
    public enum NavOverride : byte
    {
        Up,
        Down,
        Left,
        Right,
        Next,
        Previous,
        Count,
    }

    /// Which way its content runs: as what holds it does (the top of a GUI: its language's, as the
    /// Localization's tables say), left to right, or right to left (CSS's `direction`). Auto
    /// (HTML's dir="auto"): its text's paragraphs each run as their first strong character reads,
    /// typed or translated; its boxes run as what holds it does.
    public enum LayoutDirection : byte
    {
        Inherit,
        LeftToRight,
        RightToLeft,
        Auto,
    }

    /// Whether its translated properties resolve their keys: as what holds it does (the root
    /// does), always, or never (a key then shows as written).
    public enum AutoTranslate : byte
    {
        Inherit,
        Always,
        Off,
    }

    /// The node's own values, captured when a sheet first styles it. A class: it owns a layout
    /// style.
    public partial class UnstyledValues
    {
        public bool Captured { get; set; }

        public float Alpha { get; set; } = 1.0f;

        public Thickness Padding { get; set; }

        public LayoutStyle Layout { get; } = new LayoutStyle();

        public bool Visible { get; set; } = true;

        public bool Enabled { get; set; } = true;

        public bool ClipChildren { get; set; }
    }

    /// While one is open, the node's setters write without pinning: what a sheet applies, and a
    /// widget's defaults (set in its constructor, the values a sheet returns to). Held by `using`,
    /// so it ends with its block.
    ///
    /// IDISPOSABLE STAYS HERE, where it went everywhere else in this port: the Beef's `~this`
    /// pattern was usually about freeing memory, and this one is not. Disposing restores the flag
    /// it found, so the scopes NEST, and a collector cannot do that at the right moment. A scope
    /// made without `using` would leave the node pinning nothing for the rest of its life.
    public partial struct StyleWriteScope : IDisposable
    {
        private readonly Node m_node;
        private readonly bool m_was;

        public StyleWriteScope(Node node)
        {
            ArgumentNullException.ThrowIfNull(node);

            m_node = node;
            m_was = node.m_styleWriting;
            node.m_styleWriting = true;
        }

        public void Dispose() => m_node.m_styleWriting = m_was;
    }

    /// One argument of a translated text: a literal, or a value of the GUI's data by name.
    public partial class TranslationArgument
    {
        public string Text { get; set; } = string.Empty;

        public bool IsName { get; set; }

        public void Set(TranslationArgument other)
        {
            ArgumentNullException.ThrowIfNull(other);

            Text = other.Text;
            IsName = other.IsName;
        }
    }

    /// Whether the node's setters are writing on the sheet's behalf rather than code's, which is
    /// what StyleWriteScope turns on. The rest of Node, and the pinning this decides, comes with
    /// the stages still to land.
    private bool m_styleWriting;

    /// What a scope turned on, for the suite to read.
    ///
    /// A SEAM, AND A TEMPORARY ONE. The Beef's scope is observable through the node's setters,
    /// since a pinned property is one a sheet then leaves alone; none of those setters has landed
    /// yet, so nothing public can see whether a scope took effect. Rather than land the scope
    /// untested, this says so out loud. It goes when the setters arrive and the suite can watch a
    /// property being pinned instead.
    internal bool IsStyleWriting => m_styleWriting;

    /// How many quiet invalidations are open: inside them, a change that only repaints the node
    /// marks it alone and asks for no frame.
    private byte m_quietInvalidations;

    /// Its parent, or null when it is in no tree.
    ///
    /// A PROPERTY WITH A PRIVATE SETTER, where the Beef had an mParent field read directly all
    /// over the class. Two of this stage's three values have no writer yet: the tree that sets a
    /// parent is AddChild and RemoveChild, which come with the stage that can tell a dispatcher a
    /// subtree is leaving, and the frame number is written by the draw pass. As fields they were
    /// four build ERRORS, since this port treats IDE0044 and CS0649 as errors and the analyzer was
    /// right that nothing assigned them. A private setter is the C# shape for a value its own
    /// class writes, so it says what a field plus a suppression would have said, without the
    /// suppression to remember to remove.
    ///
    /// Until the tree lands a node's parent is always null, which is what a node in no tree has,
    /// and the members below that walk upward answer correctly for that case.
    public Node? Parent { get; private set; }

    /// The host's frame it was last drawn in; 0 means not yet. One hidden or culled keeps an
    /// older one.
    public uint DrawnFrame { get; private set; }

    /// The host's last drawn frame, as its root counts them; 0 outside a GUI or before one.
    public virtual uint LastDrawnFrame => (Parent != null) ? Parent.LastDrawnFrame : 0;

    /// Not drawn in the host's last frame: hidden, culled, or under something culled.
    public bool WasOutOfView
    {
        get
        {
            uint last = LastDrawnFrame;
            return (last != 0) && (DrawnFrame != last);
        }
    }

    /// Open quiet invalidations, for the suite to read.
    ///
    /// THE SECOND TEMPORARY SEAM, for the same reason as the first: what this counter decides is
    /// read by the invalidation path, which has not landed, so nothing public can see that a
    /// bracket took effect. The action manager's quiet write is the behaviour that depends on it
    /// and is testable through this. It goes when the invalidation path arrives.
    internal int QuietInvalidations => m_quietInvalidations;

    /// Between these, its invalidations mark it alone, as a hidden node's do: a change that only
    /// paints it differently, made while it is out of view, asks for no frame, since it shows when
    /// something brings it into view, which redraws on its own.
    public void BeginQuietInvalidation() => m_quietInvalidations++;

    public void EndQuietInvalidation() => m_quietInvalidations--;

    /// One registered event listener. A class, so marking it Removed from inside its own callback
    /// is seen by the loop running it.
    protected partial class Listener
    {
        public uint Id { get; set; }

        public EventType Type { get; set; }

        public EventCallback Callback { get; set; } = static _ => { };

        public bool Capture { get; set; }

        /// Removed while listeners run; it goes once they return.
        public bool Removed { get; set; }
    }

    // Where each child's drawing reaches, in this node's children's space, ordered along the axis
    // they spread on, with the farthest reach so far at each place.
    /// Where each child's drawing reaches, in this node's children's space, ordered along the
    /// axis they spread on, with the farthest reach so far at each place.
    ///
    /// Order and Reach are settable because the merge sort that builds Order swaps the two lists
    /// it works between on each pass, as the Beef's Swap! did.
    private partial class ChildIndex
    {
        /// By child.
        public List<Rect> Rects { get; } = [];

        /// Children by where they start along the axis.
        public List<uint> Order { get; set; } = [];

        /// The farthest end along the axis of Order[0 to i].
        public List<float> Reach { get; set; } = [];

        /// Around every child's reach.
        public Rect Bounds { get; set; }

        public bool Vertical { get; set; } = true;

        public bool Built { get; set; }
    }

    /// One registered command handler, by id and phase.
    private partial class CommandHandlerEntry
    {
        public string Id { get; set; } = string.Empty;

        public CommandPhase Phase { get; set; }

        public CommandHandler Handler { get; set; } = static (ref CommandEvent _) => { };

        public uint Token { get; set; }

        /// Removed while handlers run; it goes once they return.
        public bool Removed { get; set; }
    }

    /// Which binding is a given reflected property's, so binding it again can replace it.
    private partial struct PropertyBinding
    {
        public PropertyBinding(GuiPropertyInfo property, bool back, Effect bound)
        {
            Property = property;
            Back = back;
            Bound = bound;
        }

        /// The property bound, which is its table's record.
        public GuiPropertyInfo Property { get; }

        /// The write-back from it.
        public bool Back { get; }

        /// One of m_bindings.
        public Effect Bound { get; }
    }

    /// A property a translation binding bound, and the key it resolves.
    private partial class TranslatedProperty
    {
        public string Property { get; set; } = string.Empty;

        public string Key { get; set; } = string.Empty;
    }

    // The last few measures, by the constraints each was for. One slot is not enough: a flex item
    // is measured for its base size and again at its resolved size, and with one slot each level of
    // nesting would measure what it holds twice (2^depth).
    /// One cached measure: the question and its answer.
    private readonly partial struct MeasureEntry
    {
        public MeasureEntry(LayoutConstraints key, Float2 size)
        {
            Key = key;
            Size = size;
        }

        public LayoutConstraints Key { get; }

        public Float2 Size { get; }
    }
}

/// What Node.bf keeps out of the public surface.
/// What Node keeps out of its public surface.
///
/// THE SCROLL CONSTANTS CAME FROM THE BEEF'S LAYOUTIMPLDETAIL, not from its NodeDetail. They sit
/// here because the members that read them are Node's, and the rest of LayoutImpl stays behind as
/// a partial port; keeping one detail class per TYPE rather than per Beef file is what the module
/// has done throughout.
internal static partial class NodeDetail
{
    /// A thumb is never shorter than this, however long its content.
    public const float MinThumb = 20.0f;

    /// Seconds an overlay's bars stay after they were last wanted, before fading.
    public const float OverlayLinger = 0.8f;

    /// Seconds an overlay's bars take to fade out.
    public const float OverlayFade = 0.3f;

    /// The time constant a smooth scroll eases on, in seconds.
    public const float SmoothTau = 0.06f;

    /// touch-action's text for each of the bits' combinations.
    public static readonly string[] TouchActionNames =
    [
        "none", "pan-x", "pan-y", "pan-x pan-y",
        "pinch-zoom", "pan-x pinch-zoom", "pan-y pinch-zoom", "auto",
    ];

    public static bool Scrolls(Overflow o) => (o == Overflow.Scroll) || (o == Overflow.Auto);

    /// Whether an axis shows a bar: always when it scrolls, and when auto has somewhere to go.
    public static bool ShowsBar(Overflow o, float range) =>
        (o == Overflow.Scroll) || ((o == Overflow.Auto) && (range > 0.0f));

    /// A bar's thickness in logical units, which is `scrollbar-width`; none shows no bars.
    public static float BarThickness(ScrollbarWidth width) =>
        (width == ScrollbarWidth.None) ? 0.0f : ((width == ScrollbarWidth.Thin) ? 5.0f : 8.0f);
}
