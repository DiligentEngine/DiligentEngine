using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.Serialization;
using CoreMath = Diligent.Core.Math;
using GraphId = System.UInt64;

namespace Diligent.GUI;

// What a graph view reads: nodes, their pins, links and frames, each by a stable id the source
// gives, so nothing shifts when one goes. Edits are requests the source applies, as the property
// and curve sources' are: a move is a gesture (begun, previewed, committed once or cancelled);
// connecting, relinking, disconnecting, deleting, creating a node and a frame's edits are one
// change each; copying writes the source's text and pasting reads it back. The undo is the
// application's.
//
// A link is asked for before it is made: the source says whether it may be and why not, and which
// links it would replace, so a view can light the pins that fit while one is dragged. Links join
// two pins (dataflow) or two nodes (a state machine's transitions).
//
// GraphSet is a source of its own graph in memory: what tests and a page without a graph of its own
// edit, each change told to whoever keeps the undo as the graph before and after.

public enum GraphPinDirection : byte
{
    Input,
    Output,
}

/// A pin of a node. A class: it owns its text; Set copies another into it.
public sealed class GraphPinInfo
{
    public GraphPinInfo()
    {
    }

    public GraphPinInfo(string name, GraphPinDirection direction, string type = "",
        bool many = false)
    {
        Name = name;
        Direction = direction;
        Type = type;
        Many = many;
    }

    public GraphId Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public GraphPinDirection Direction { get; set; } = GraphPinDirection.Input;

    /// What it carries ("float", "color"); empty: anything.
    public string Type { get; set; } = string.Empty;

    public Color TypeColor { get; set; } = new Color(0.7f, 0.7f, 0.75f, 1.0f);

    /// It takes several links (an output, as a rule); else one.
    public bool Many { get; set; }

    public void Set(GraphPinInfo other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Id = other.Id;
        Name = other.Name;
        Direction = other.Direction;
        Type = other.Type;
        TypeColor = other.TypeColor;
        Many = other.Many;
    }
}

/// A node. A class: it owns its text and its pins; Set copies another into it.
public sealed class GraphNodeInfo
{
    public GraphId Id { get; set; }

    /// The kind of node it is, one of the source's node types.
    public string Type { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Subtitle { get; set; } = string.Empty;

    /// Its top-left in the graph's space.
    public Float2 Position { get; set; }

    public Color HeaderColor { get; set; } = new Color(0.27f, 0.47f, 0.73f, 1.0f);

    public bool Movable { get; set; } = true;

    public bool Deletable { get; set; } = true;

    /// Inputs and outputs, each in its order.
    public List<GraphPinInfo> Pins { get; } = [];

    /// Adds a pin (a copy of `pin` kept).
    public void AddPin(GraphPinInfo pin)
    {
        GraphPinInfo copy = new GraphPinInfo();
        copy.Set(pin);
        Pins.Add(copy);
    }

    public void Set(GraphNodeInfo other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Id = other.Id;
        Type = other.Type;
        Title = other.Title;
        Subtitle = other.Subtitle;
        Position = other.Position;
        HeaderColor = other.HeaderColor;
        Movable = other.Movable;
        Deletable = other.Deletable;
        Pins.Clear();
        foreach (GraphPinInfo pin in other.Pins)
        {
            AddPin(pin);
        }
    }
}

public enum GraphLinkKind : byte
{
    /// An output pin to an input pin (dataflow).
    Pins,

    /// A node to a node (a state machine's transition).
    Nodes,
}

public struct GraphLinkInfo : IEquatable<GraphLinkInfo>
{
    public GraphId Id { get; set; }

    public GraphLinkKind Kind { get; set; }

    public GraphId FromNode { get; set; }

    /// None for a node link.
    public GraphId FromPin { get; set; }

    public GraphId ToNode { get; set; }

    public GraphId ToPin { get; set; }

    public static bool operator ==(GraphLinkInfo a, GraphLinkInfo b) => a.Equals(b);

    public static bool operator !=(GraphLinkInfo a, GraphLinkInfo b) => !a.Equals(b);

    public bool Equals(GraphLinkInfo other) =>
        (Id == other.Id) && (Kind == other.Kind) && (FromNode == other.FromNode)
            && (FromPin == other.FromPin) && (ToNode == other.ToNode) && (ToPin == other.ToPin);

    public override bool Equals(object? obj) => (obj is GraphLinkInfo other) && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(Id, Kind, FromNode, FromPin, ToNode, ToPin);
}

/// A titled, coloured rectangle behind nodes (with a body: a comment). A class: it owns its text;
/// Set copies another into it.
public sealed class GraphFrameInfo
{
    public GraphId Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public Float2 Position { get; set; }

    public Float2 Size { get; set; } = new Float2(200.0f, 120.0f);

    public Color Tint { get; set; } = new Color(0.35f, 0.4f, 0.5f, 0.35f);

    public void Set(GraphFrameInfo other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Id = other.Id;
        Title = other.Title;
        Body = other.Body;
        Position = other.Position;
        Size = other.Size;
        Tint = other.Tint;
    }
}

/// What a source says of a link asked for.
public sealed class GraphLinkCheck
{
    public bool Allowed { get; set; }

    /// Why not, when it is not.
    public string Reason { get; set; } = string.Empty;

    /// The links it would take the place of.
    public List<GraphId> Replaces { get; } = [];

    public void Clear()
    {
        Allowed = false;
        Reason = string.Empty;
        Replaces.Clear();
    }
}

/// A kind of node the source can make, for a view's menu. A class: it owns its text; Set copies
/// another into it.
public sealed class GraphNodeType
{
    public GraphNodeType()
    {
    }

    public GraphNodeType(string type, string name, string category = "")
    {
        Type = type;
        Name = name;
        Category = category;
    }

    public string Type { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public void Set(GraphNodeType other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Type = other.Type;
        Name = other.Name;
        Category = other.Category;
    }
}

public interface IGraphSourceClient
{
    /// Nodes, pins, links or frames changed: read them again.
    void OnGraphChanged();
}

public abstract class IGraphSource
{
    // Not owned: each view leaves as it goes.
    private readonly List<IGraphSourceClient> m_clients = [];

    /// Its nodes' ids, into `outNodes` (emptied first).
    public abstract void GetNodes(List<GraphId> outNodes);

    /// The node `node` (the source's own: read it, never change it); null when there is none.
    public abstract GraphNodeInfo? GetNode(GraphId node);

    /// Its links, into `outLinks` (emptied first).
    public abstract void GetLinks(List<GraphLinkInfo> outLinks);

    /// Copies of its frames, into `outFrames` (emptied first).
    public abstract void GetFrames(List<GraphFrameInfo> outFrames);

    /// A move begins: where the nodes and frames are now is what a preview moves from.
    public abstract void BeginMove();

    /// `nodes` and `frames` by `delta` from where they were at the beginning, live.
    public abstract void PreviewMove(ReadOnlySpan<GraphId> nodes, ReadOnlySpan<GraphId> frames,
        Float2 delta);

    public abstract void CommitMove();

    public abstract void CancelMove();

    /// Whether `link` (its id unset) may be made, and what it would replace, into `outCheck`. With
    /// no `To` end (ToNode 0): whether a link may begin at its `From` end, a pin of either
    /// direction or, for a node link, a node (what a view asks before it lets one be dragged from
    /// there).
    public abstract void CheckLink(GraphLinkInfo link, GraphLinkCheck outCheck);

    /// Makes `link` as CheckLink said (taking the place of what it replaces), one change; its id,
    /// 0 when it may not be.
    public abstract GraphId Connect(GraphLinkInfo link);

    /// Moves link `link`'s ends to `moved`'s, one change; false when it may not be. (The Beef
    /// called the parameter `to`, which C# keeps for the language.)
    public abstract bool Relink(GraphId link, GraphLinkInfo moved);

    /// Removes `links`, one change; false when none went.
    public abstract bool Disconnect(ReadOnlySpan<GraphId> links);

    /// Deletes `nodes` (the deletable among them) and their links, one change; false when none
    /// went.
    public abstract bool DeleteNodes(ReadOnlySpan<GraphId> nodes);

    /// The kinds of node it makes, copies into `outTypes` (emptied first); with `fittingPin`, a
    /// pin, only those with a pin a link from it may reach.
    public abstract void GetNodeTypes(GraphId fittingPin, List<GraphNodeType> outTypes);

    /// Makes a node of `type` at `at`; with `linkFrom`, a pin, links it to the new node's first pin
    /// that fits, in the same change. Its id, 0 when it cannot.
    public abstract GraphId CreateNode(ReadOnlySpan<char> type, Float2 at, GraphId linkFrom);

    /// Makes a frame, one change; its id.
    public abstract GraphId CreateFrame(GraphFrameInfo frame);

    /// Sets a frame's title, body, place, size and tint, one change; false when nothing changed.
    public abstract bool EditFrame(GraphFrameInfo frame);

    public abstract bool DeleteFrames(ReadOnlySpan<GraphId> frames);

    /// `nodes` and the links among them as the source's text; empty when it cannot copy.
    public abstract string CopyNodes(ReadOnlySpan<GraphId> nodes);

    /// Reads `text` (CopyNodes') back as new nodes, their top-left at `at`, one change; `made` the
    /// new nodes' ids (emptied first). False when it is not the source's.
    public abstract bool PasteNodes(ReadOnlySpan<char> text, Float2 at, List<GraphId> made);

    public void AddGraphClient(IGraphSourceClient client) => m_clients.Add(client);

    public void RemoveGraphClient(IGraphSourceClient client)
    {
        for (int i = 0; i < m_clients.Count; i++)
        {
            if (ReferenceEquals(m_clients[i], client))
            {
                m_clients.RemoveAt(i);
                return;
            }
        }
    }

    protected void NotifyGraphChanged()
    {
        for (int i = 0; i < m_clients.Count; i++)
        {
            m_clients[i].OnGraphChanged();
        }
    }
}

/// A graph's whole state: what a GraphSet change holds before and after. A class: it owns its
/// nodes and frames; Set copies another into it.
public sealed class GraphState
{
    public List<GraphNodeInfo> Nodes { get; } = [];

    public List<GraphLinkInfo> Links { get; } = [];

    public List<GraphFrameInfo> Frames { get; } = [];

    public GraphId NextId { get; set; } = 1;

    public void Set(GraphState other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Nodes.Clear();
        foreach (GraphNodeInfo node in other.Nodes)
        {
            GraphNodeInfo copy = new GraphNodeInfo();
            copy.Set(node);
            Nodes.Add(copy);
        }

        Links.Clear();
        Links.AddRange(other.Links);
        Frames.Clear();
        foreach (GraphFrameInfo frame in other.Frames)
        {
            GraphFrameInfo copy = new GraphFrameInfo();
            copy.Set(frame);
            Frames.Add(copy);
        }

        NextId = other.NextId;
    }
}

/// One change: what (in words), and the graph before and after it.
public sealed class GraphChange
{
    public string Words { get; set; } = string.Empty;

    public GraphState Before { get; } = new GraphState();

    public GraphState After { get; } = new GraphState();

    public void Set(GraphChange other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Words = other.Words;
        Before.Set(other.Before);
        After.Set(other.After);
    }
}

/// A graph of its own, in memory. Its node types are templates the page adds; a pin's type decides
/// what links to it (the same type, or either empty); an input takes one link unless it says many,
/// a new one replacing the old. Its nodes link to each other only where the page says.
public sealed class GraphSet : IGraphSource
{
    private readonly GraphState m_state = new();

    // The graph when a move began.
    private readonly GraphState m_before = new();
    private readonly List<Template> m_types = [];

    private bool m_moving;
    private bool m_nodeLinks;

    // Not owned.
    private IPropertyTextFormat? m_format;
    private System.Action<GraphChange>? m_onChange;

    /// Its graph (its own: read it, never change it).
    public GraphState State => m_state;

    /// Whether its nodes link to each other (a state machine's transitions), not only its pins.
    public bool NodeLinks
    {
        get => m_nodeLinks;
        set => m_nodeLinks = value;
    }

    /// The application's serializer for copies (not owned; null: no copying).
    public IPropertyTextFormat? TextFormat
    {
        get => m_format;
        set => m_format = value;
    }

    /// A kind of node it makes: a template whose pins (ids unset) each new node copies (copies of
    /// both kept).
    public void AddNodeType(GraphNodeType type, GraphNodeInfo node)
    {
        Template made = new Template();
        made.Type.Set(type);
        made.Node.Set(node);
        m_types.Add(made);
    }

    /// Adds a node from code (a copy, its pins given ids here), no change told; its id.
    public GraphId AddNode(GraphNodeInfo node)
    {
        GraphNodeInfo copy = new GraphNodeInfo();
        copy.Set(node);
        copy.Id = Next();
        foreach (GraphPinInfo pin in copy.Pins)
        {
            pin.Id = Next();
        }

        m_state.Nodes.Add(copy);
        NotifyGraphChanged();
        return copy.Id;
    }

    /// Adds a link from code, unchecked, no change told; its id.
    public GraphId AddLink(GraphLinkInfo link)
    {
        GraphLinkInfo made = link;
        made.Id = Next();
        m_state.Links.Add(made);
        NotifyGraphChanged();
        return made.Id;
    }

    /// A pin of a node by its name; 0 when none.
    public GraphId FindPin(GraphId node, ReadOnlySpan<char> name, GraphPinDirection direction)
    {
        GraphNodeInfo? found = GetNode(node);
        if (found != null)
        {
            foreach (GraphPinInfo pin in found.Pins)
            {
                if (name.Equals(pin.Name, StringComparison.Ordinal)
                    && (pin.Direction == direction))
                {
                    return pin.Id;
                }
            }
        }

        return 0;
    }

    /// Each change, for whoever keeps the undo.
    public void SetOnChange(System.Action<GraphChange>? callback) => m_onChange = callback;

    /// Puts a change's graph back (`undo`: before it; else after), no change told.
    public void Apply(GraphChange change, bool undo)
    {
        ArgumentNullException.ThrowIfNull(change);

        m_state.Set(undo ? change.Before : change.After);
        NotifyGraphChanged();
    }

    public override void GetNodes(List<GraphId> outNodes)
    {
        ArgumentNullException.ThrowIfNull(outNodes);

        outNodes.Clear();
        foreach (GraphNodeInfo node in m_state.Nodes)
        {
            outNodes.Add(node.Id);
        }
    }

    public override GraphNodeInfo? GetNode(GraphId node)
    {
        foreach (GraphNodeInfo at in m_state.Nodes)
        {
            if (at.Id == node)
            {
                return at;
            }
        }

        return null;
    }

    public override void GetLinks(List<GraphLinkInfo> outLinks)
    {
        ArgumentNullException.ThrowIfNull(outLinks);

        outLinks.Clear();
        outLinks.AddRange(m_state.Links);
    }

    public override void GetFrames(List<GraphFrameInfo> outFrames)
    {
        ArgumentNullException.ThrowIfNull(outFrames);

        outFrames.Clear();
        foreach (GraphFrameInfo frame in m_state.Frames)
        {
            GraphFrameInfo copy = new GraphFrameInfo();
            copy.Set(frame);
            outFrames.Add(copy);
        }
    }

    public override void BeginMove()
    {
        m_moving = true;
        m_before.Set(m_state);
    }

    public override void PreviewMove(ReadOnlySpan<GraphId> nodes, ReadOnlySpan<GraphId> frames,
        Float2 delta)
    {
        if (!m_moving)
        {
            return;
        }

        for (int i = 0; (i < m_state.Nodes.Count) && (i < m_before.Nodes.Count); i++)
        {
            if (Holds(nodes, m_state.Nodes[i].Id) && m_state.Nodes[i].Movable)
            {
                m_state.Nodes[i].Position = new Float2(
                    m_before.Nodes[i].Position.X + delta.X,
                    m_before.Nodes[i].Position.Y + delta.Y);
            }
        }

        for (int i = 0; (i < m_state.Frames.Count) && (i < m_before.Frames.Count); i++)
        {
            if (Holds(frames, m_state.Frames[i].Id))
            {
                m_state.Frames[i].Position = new Float2(
                    m_before.Frames[i].Position.X + delta.X,
                    m_before.Frames[i].Position.Y + delta.Y);
            }
        }

        NotifyGraphChanged();
    }

    public override void CommitMove()
    {
        if (!m_moving)
        {
            return;
        }

        m_moving = false;
        Told("Moved", m_before);
    }

    public override void CancelMove()
    {
        if (!m_moving)
        {
            return;
        }

        m_moving = false;
        m_state.Set(m_before);
        NotifyGraphChanged();
    }

    public override void CheckLink(GraphLinkInfo link, GraphLinkCheck outCheck)
    {
        ArgumentNullException.ThrowIfNull(outCheck);

        outCheck.Clear();
        GraphNodeInfo? from = GetNode(link.FromNode);
        GraphNodeInfo? to = GetNode(link.ToNode);
        if ((from == null) || ((to == null) && (link.ToNode != 0)))
        {
            outCheck.Reason = "No such node";
            return;
        }

        if (link.Kind == GraphLinkKind.Nodes)
        {
            // A state machine's transitions: any two nodes, a node to itself, several.
            outCheck.Allowed = m_nodeLinks;
            if (!m_nodeLinks)
            {
                outCheck.Reason = "This graph links pins, not nodes";
            }

            return;
        }

        if (to == null)
        {
            // Where a link begins: any pin.
            outCheck.Allowed = PinOf(from, link.FromPin) != null;
            if (!outCheck.Allowed)
            {
                outCheck.Reason = "No such pin";
            }

            return;
        }

        GraphPinInfo? output = PinOf(from, link.FromPin);
        GraphPinInfo? input = PinOf(to, link.ToPin);
        if ((output == null) || (input == null))
        {
            outCheck.Reason = "No such pin";
            return;
        }

        if ((output.Direction != GraphPinDirection.Output)
            || (input.Direction != GraphPinDirection.Input))
        {
            outCheck.Reason = "A link goes from an output to an input";
            return;
        }

        if (from.Id == to.Id)
        {
            outCheck.Reason = "A node does not feed itself";
            return;
        }

        if ((output.Type.Length != 0) && (input.Type.Length != 0)
            && !string.Equals(output.Type, input.Type, StringComparison.Ordinal))
        {
            outCheck.Reason = string.Create(
                CultureInfo.InvariantCulture,
                $"A {output.Type} does not go into a {input.Type}");
            return;
        }

        foreach (GraphLinkInfo at in m_state.Links)
        {
            if (at.Kind != GraphLinkKind.Pins)
            {
                continue;
            }

            if ((at.FromPin == link.FromPin) && (at.ToPin == link.ToPin))
            {
                outCheck.Reason = "They are linked already";
                return;
            }

            if ((at.ToPin == link.ToPin) && !input.Many)
            {
                outCheck.Replaces.Add(at.Id);
            }

            if ((at.FromPin == link.FromPin) && !output.Many)
            {
                outCheck.Replaces.Add(at.Id);
            }
        }

        outCheck.Allowed = true;
    }

    public override GraphId Connect(GraphLinkInfo link)
    {
        GraphLinkCheck check = new GraphLinkCheck();
        CheckLink(link, check);
        if (!check.Allowed)
        {
            return 0;
        }

        GraphState before = new GraphState();
        before.Set(m_state);
        foreach (GraphId gone in check.Replaces)
        {
            _ = RemoveLink(gone);
        }

        GraphLinkInfo made = link;
        made.Id = Next();
        m_state.Links.Add(made);
        Told("Linked", before);
        return made.Id;
    }

    public override bool Relink(GraphId link, GraphLinkInfo moved)
    {
        int found = FindLink(link);
        if (found < 0)
        {
            return false;
        }

        GraphState before = new GraphState();
        before.Set(m_state);
        GraphLinkInfo old = m_state.Links[found];

        // Asked without it, so it does not refuse or replace itself.
        _ = RemoveLink(link);
        GraphLinkCheck check = new GraphLinkCheck();
        CheckLink(moved, check);
        if (!check.Allowed)
        {
            m_state.Set(before);
            return false;
        }

        foreach (GraphId gone in check.Replaces)
        {
            _ = RemoveLink(gone);
        }

        GraphLinkInfo made = moved;
        made.Id = old.Id;
        made.Kind = old.Kind;
        m_state.Links.Add(made);
        Told("Relinked", before);
        return true;
    }

    public override bool Disconnect(ReadOnlySpan<GraphId> links)
    {
        GraphState before = new GraphState();
        before.Set(m_state);
        bool any = false;
        foreach (GraphId link in links)
        {
            any = RemoveLink(link) || any;
        }

        if (any)
        {
            Told("Unlinked", before);
        }

        return any;
    }

    public override bool DeleteNodes(ReadOnlySpan<GraphId> nodes)
    {
        GraphState before = new GraphState();
        before.Set(m_state);
        bool any = false;
        for (int i = m_state.Nodes.Count - 1; i >= 0; i--)
        {
            GraphNodeInfo node = m_state.Nodes[i];
            if (!Holds(nodes, node.Id) || !node.Deletable)
            {
                continue;
            }

            GraphId id = node.Id;
            for (int l = m_state.Links.Count - 1; l >= 0; l--)
            {
                if ((m_state.Links[l].FromNode == id) || (m_state.Links[l].ToNode == id))
                {
                    m_state.Links.RemoveAt(l);
                }
            }

            m_state.Nodes.RemoveAt(i);
            any = true;
        }

        if (any)
        {
            Told("Deleted", before);
        }

        return any;
    }

    public override void GetNodeTypes(GraphId fittingPin, List<GraphNodeType> outTypes)
    {
        ArgumentNullException.ThrowIfNull(outTypes);

        outTypes.Clear();
        GraphPinInfo? from = (fittingPin != 0) ? FindPinAnywhere(fittingPin) : null;
        foreach (Template type in m_types)
        {
            if ((fittingPin == 0)
                || ((from != null) && (FirstFitting(type.Node, from) >= 0)))
            {
                GraphNodeType copy = new GraphNodeType();
                copy.Set(type.Type);
                outTypes.Add(copy);
            }
        }
    }

    public override GraphId CreateNode(ReadOnlySpan<char> type, Float2 at, GraphId linkFrom)
    {
        Template? chosen = null;
        foreach (Template t in m_types)
        {
            if (type.Equals(t.Type.Type, StringComparison.Ordinal))
            {
                chosen = t;
            }
        }

        if (chosen == null)
        {
            return 0;
        }

        GraphState before = new GraphState();
        before.Set(m_state);
        GraphNodeInfo node = new GraphNodeInfo();
        node.Set(chosen.Node);
        node.Type = new string(type);
        node.Position = at;
        node.Id = Next();
        foreach (GraphPinInfo pin in node.Pins)
        {
            pin.Id = Next();
        }

        m_state.Nodes.Add(node);
        if (linkFrom != 0)
        {
            GraphPinInfo? from = FindPinAnywhere(linkFrom);
            if (from != null)
            {
                int fit = FirstFitting(node, from);
                if (fit >= 0)
                {
                    bool fromOut = from.Direction == GraphPinDirection.Output;
                    GraphId fromNode = NodeOfPin(linkFrom);
                    GraphLinkInfo link = new GraphLinkInfo
                    {
                        Kind = GraphLinkKind.Pins,
                        FromNode = fromOut ? fromNode : node.Id,
                        FromPin = fromOut ? linkFrom : node.Pins[fit].Id,
                        ToNode = fromOut ? node.Id : fromNode,
                        ToPin = fromOut ? node.Pins[fit].Id : linkFrom,
                    };

                    GraphLinkCheck check = new GraphLinkCheck();
                    CheckLink(link, check);
                    if (check.Allowed)
                    {
                        foreach (GraphId gone in check.Replaces)
                        {
                            _ = RemoveLink(gone);
                        }

                        link.Id = Next();
                        m_state.Links.Add(link);
                    }
                }
            }
        }

        Told(
            string.Create(CultureInfo.InvariantCulture, $"Added {chosen.Type.Name}"), before);
        return node.Id;
    }

    public override GraphId CreateFrame(GraphFrameInfo frame)
    {
        GraphState before = new GraphState();
        before.Set(m_state);
        GraphFrameInfo made = new GraphFrameInfo();
        made.Set(frame);
        made.Id = Next();
        m_state.Frames.Add(made);
        Told("Framed", before);
        return made.Id;
    }

    public override bool EditFrame(GraphFrameInfo frame)
    {
        ArgumentNullException.ThrowIfNull(frame);

        foreach (GraphFrameInfo at in m_state.Frames)
        {
            if (at.Id != frame.Id)
            {
                continue;
            }

            if (string.Equals(at.Title, frame.Title, StringComparison.Ordinal)
                && string.Equals(at.Body, frame.Body, StringComparison.Ordinal)
                && (at.Position.X == frame.Position.X)
                && (at.Position.Y == frame.Position.Y) && (at.Size.X == frame.Size.X)
                && (at.Size.Y == frame.Size.Y) && (at.Tint == frame.Tint))
            {
                return false;
            }

            GraphState before = new GraphState();
            before.Set(m_state);
            at.Set(frame);
            Told("Edited a frame", before);
            return true;
        }

        return false;
    }

    public override bool DeleteFrames(ReadOnlySpan<GraphId> frames)
    {
        GraphState before = new GraphState();
        before.Set(m_state);
        bool any = false;
        for (int i = m_state.Frames.Count - 1; i >= 0; i--)
        {
            if (Holds(frames, m_state.Frames[i].Id))
            {
                m_state.Frames.RemoveAt(i);
                any = true;
            }
        }

        if (any)
        {
            Told("Deleted a frame", before);
        }

        return any;
    }

    // The nodes (type, title, place from their top-left) and the links among them, by their places
    // in the copy, written with the application's serializer.
    public override string CopyNodes(ReadOnlySpan<GraphId> nodes)
    {
        if ((m_format == null) || nodes.IsEmpty)
        {
            return string.Empty;
        }

        List<GraphNodeInfo> chosen = [];
        foreach (GraphNodeInfo node in m_state.Nodes)
        {
            if (Holds(nodes, node.Id))
            {
                chosen.Add(node);
            }
        }

        if (chosen.Count == 0)
        {
            return string.Empty;
        }

        Float2 origin = chosen[0].Position;
        foreach (GraphNodeInfo node in chosen)
        {
            origin = new Float2(
                CoreMath.Min(origin.X, node.Position.X),
                CoreMath.Min(origin.Y, node.Position.Y));
        }

        return m_format.Write(ar =>
        {
            string shape = "graph nodes";
            Serializing.Serialize(ar, "shape", ref shape);
            long count = chosen.Count;
            Serializing.SerializeValue(ar, "count", ref count);
            for (int i = 0; i < chosen.Count; i++)
            {
                ar.Key(Key('n', i));
                ar.BeginObject();
                string type = chosen[i].Type;
                Serializing.Serialize(ar, "type", ref type);
                string title = chosen[i].Title;
                Serializing.Serialize(ar, "title", ref title);
                Float2 at = new Float2(
                    chosen[i].Position.X - origin.X, chosen[i].Position.Y - origin.Y);
                ar.Key("at");
                Serializing.Serialize(ar, ref at);
                ar.EndObject();
            }

            // Links among them: by node place and pin place, so the copies link alike.
            long links = 0;
            List<long> rows = [];
            foreach (GraphLinkInfo link in m_state.Links)
            {
                long from = Place(chosen, link.FromNode);
                long to = Place(chosen, link.ToNode);
                if ((from < 0) || (to < 0))
                {
                    continue;
                }

                rows.Add((long)link.Kind);
                rows.Add(from);
                rows.Add(PinPlace(chosen[(int)from], link.FromPin));
                rows.Add(to);
                rows.Add(PinPlace(chosen[(int)to], link.ToPin));
                links++;
            }

            Serializing.SerializeValue(ar, "links", ref links);
            for (int i = 0; i < rows.Count; i++)
            {
                long row = rows[i];
                Serializing.SerializeValue(ar, Key('l', i), ref row);
            }
        });
    }

    public override bool PasteNodes(ReadOnlySpan<char> text, Float2 at, List<GraphId> made)
    {
        ArgumentNullException.ThrowIfNull(made);

        made.Clear();
        if (m_format == null)
        {
            return false;
        }

        List<ReadNode> nodes = [];
        List<long> rows = [];
        bool ours = false;
        bool read = m_format.Read(text, ar =>
        {
            string shape = string.Empty;
            Serializing.Serialize(ar, "shape", ref shape);
            ours = string.Equals(shape, "graph nodes", StringComparison.Ordinal);
            if (!ours)
            {
                return;
            }

            long count = 0;
            Serializing.SerializeValue(ar, "count", ref count);
            for (long i = 0; i < System.Math.Clamp(count, 0L, 4096L); i++)
            {
                ReadNode node = new ReadNode();
                ar.Key(Key('n', (int)i));
                ar.BeginObject();
                string type = node.Type;
                Serializing.Serialize(ar, "type", ref type);
                node.Type = type;
                string title = node.Title;
                Serializing.Serialize(ar, "title", ref title);
                node.Title = title;
                Float2 place = node.At;
                ar.Key("at");
                Serializing.Serialize(ar, ref place);
                node.At = place;
                ar.EndObject();
                nodes.Add(node);
            }

            long links = 0;
            Serializing.SerializeValue(ar, "links", ref links);
            for (long i = 0; i < (System.Math.Clamp(links, 0L, 4096L) * 5); i++)
            {
                long value = 0;
                Serializing.SerializeValue(ar, Key('l', (int)i), ref value);
                rows.Add(value);
            }
        });

        if (!read || !ours || (nodes.Count == 0))
        {
            return false;
        }

        GraphState before = new GraphState();
        before.Set(m_state);
        foreach (ReadNode node in nodes)
        {
            Template? chosen = null;
            foreach (Template t in m_types)
            {
                if (string.Equals(t.Type.Type, node.Type, StringComparison.Ordinal))
                {
                    chosen = t;
                }
            }

            if (chosen == null)
            {
                made.Add(0);
                continue;
            }

            GraphNodeInfo copy = new GraphNodeInfo();
            copy.Set(chosen.Node);
            copy.Type = node.Type;
            copy.Title = node.Title;
            copy.Position = new Float2(at.X + node.At.X, at.Y + node.At.Y);
            copy.Id = Next();
            foreach (GraphPinInfo pin in copy.Pins)
            {
                pin.Id = Next();
            }

            m_state.Nodes.Add(copy);
            made.Add(copy.Id);
        }

        GraphLinkCheck check = new GraphLinkCheck();
        for (int r = 0; (r + 4) < rows.Count; r += 5)
        {
            int from = (int)rows[r + 1];
            int to = (int)rows[r + 3];
            if ((from < 0) || (to < 0) || (from >= made.Count) || (to >= made.Count)
                || (made[from] == 0) || (made[to] == 0))
            {
                continue;
            }

            GraphLinkInfo link = new GraphLinkInfo
            {
                Kind = (GraphLinkKind)rows[r],
                FromNode = made[from],
                ToNode = made[to],
                FromPin = PinAt(GetNode(made[from]), rows[r + 2]),
                ToPin = PinAt(GetNode(made[to]), rows[r + 4]),
            };

            CheckLink(link, check);
            if (check.Allowed)
            {
                link.Id = Next();
                m_state.Links.Add(link);
            }
        }

        for (int i = made.Count - 1; i >= 0; i--)
        {
            if (made[i] == 0)
            {
                made.RemoveAt(i);
            }
        }

        if (made.Count == 0)
        {
            // None of a kind it makes: no change.
            m_state.Set(before);
            return false;
        }

        Told("Pasted", before);
        return true;
    }

    private static bool Holds(ReadOnlySpan<GraphId> ids, GraphId id)
    {
        foreach (GraphId at in ids)
        {
            if (at == id)
            {
                return true;
            }
        }

        return false;
    }

    private static GraphPinInfo? PinOf(GraphNodeInfo node, GraphId pin)
    {
        foreach (GraphPinInfo at in node.Pins)
        {
            if (at.Id == pin)
            {
                return at;
            }
        }

        return null;
    }

    // The first pin of `node` a link from `from` may reach (the other direction, a type that
    // fits); -1: none.
    private static int FirstFitting(GraphNodeInfo node, GraphPinInfo from)
    {
        for (int i = 0; i < node.Pins.Count; i++)
        {
            GraphPinInfo pin = node.Pins[i];
            if (pin.Direction == from.Direction)
            {
                continue;
            }

            if ((pin.Type.Length == 0) || (from.Type.Length == 0)
                || string.Equals(pin.Type, from.Type, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private static long Place(List<GraphNodeInfo> nodes, GraphId id)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            if (nodes[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    private static long PinPlace(GraphNodeInfo node, GraphId pin)
    {
        for (int i = 0; i < node.Pins.Count; i++)
        {
            if (node.Pins[i].Id == pin)
            {
                return i;
            }
        }

        return -1;
    }

    private static GraphId PinAt(GraphNodeInfo? node, long place) =>
        ((node != null) && (place >= 0) && (place < node.Pins.Count))
            ? node.Pins[(int)place].Id
            : 0;

    // "n3", "l12": `prefix` and the index.
    private static string Key(char prefix, int index) =>
        string.Create(CultureInfo.InvariantCulture, $"{prefix}{index}");

    private GraphId Next()
    {
        GraphId id = m_state.NextId;
        m_state.NextId = id + 1;
        return id;
    }

    private void Told(string words, GraphState before)
    {
        NotifyGraphChanged();
        if (m_onChange != null)
        {
            GraphChange change = new GraphChange
            {
                Words = words,
            };

            change.Before.Set(before);
            change.After.Set(m_state);
            m_onChange(change);
        }
    }

    private GraphPinInfo? FindPinAnywhere(GraphId pin)
    {
        foreach (GraphNodeInfo node in m_state.Nodes)
        {
            GraphPinInfo? found = PinOf(node, pin);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    private GraphId NodeOfPin(GraphId pin)
    {
        foreach (GraphNodeInfo node in m_state.Nodes)
        {
            if (PinOf(node, pin) != null)
            {
                return node.Id;
            }
        }

        return 0;
    }

    // The link's place among the links; -1: none.
    private int FindLink(GraphId link)
    {
        for (int i = 0; i < m_state.Links.Count; i++)
        {
            if (m_state.Links[i].Id == link)
            {
                return i;
            }
        }

        return -1;
    }

    private bool RemoveLink(GraphId link)
    {
        for (int i = 0; i < m_state.Links.Count; i++)
        {
            if (m_state.Links[i].Id == link)
            {
                m_state.Links.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    private sealed class Template
    {
        public GraphNodeType Type { get; } = new GraphNodeType();

        public GraphNodeInfo Node { get; } = new GraphNodeInfo();
    }

    private sealed class ReadNode
    {
        public string Type { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        public Float2 At { get; set; }
    }
}
