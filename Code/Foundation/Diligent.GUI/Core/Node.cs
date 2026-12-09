using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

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
public partial class ElementTable
{
    private readonly List<Slot> m_slots = [];
    private readonly List<uint> m_free = [];
    private bool m_closed;

    public bool IsClosed => m_closed;

    /// A slot for `node`, counted from 1, reusing a freed one under a new generation.
    public uint Take(Node node)
    {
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
        CollectionsMarshal.AsSpan(m_slots)[(int)slot - 1].Node = node;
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
        return (entry.Generation == generation) ? entry.Node : null;
    }

    public object? ResolveWeak(uint slot, uint generation) => Resolve(slot, generation);

    public uint Generation(uint slot) =>
        ((slot != 0) && (slot <= (uint)m_slots.Count)) ? m_slots[(int)slot - 1].Generation : 0;

    /// The owning GUI is going: every handle into this table reads as gone from now on.
    public void Close() => m_closed = true;

    private partial struct Slot
    {
        /// A generation starts at 1, so a handle made from a zeroed reference, whose generation is
        /// 0, never resolves. This struct must be MADE rather than defaulted for that reason, and
        /// Take makes one.
        public Slot()
        {
        }

        public Node? Node { get; set; }

        public uint Generation { get; set; } = 1;
    }
}

public partial class Node
{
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

    protected partial class Listener
    {
    }

    // Where each child's drawing reaches, in this node's children's space, ordered along the axis
    // they spread on, with the farthest reach so far at each place.
    private partial class ChildIndex
    {
    }

    private partial class CommandHandlerEntry
    {
    }

    private partial struct PropertyBinding
    {
    }

    private partial class TranslatedProperty
    {
    }

    // The last few measures, by the constraints each was for. One slot is not enough: a flex item
    // is measured for its base size and again at its resolved size, and with one slot each level of
    // nesting would measure what it holds twice (2^depth).
    private partial struct MeasureEntry
    {
    }
}

/// What Node.bf keeps out of the public surface.
internal static partial class NodeDetail
{
}
