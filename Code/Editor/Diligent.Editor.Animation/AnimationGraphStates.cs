using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Animation;
using Diligent.Animation.Pipeline;
using Diligent.Core;
using Diligent.GUI;
using GraphId = System.UInt64;
using GraphStateData = Diligent.Animation.Pipeline.GraphState;

namespace Diligent.Editor.Animation;

// An animation graph as a graph view reads it, no widget of its own. AnimationGraphStates is a
// graph source over one layer of an AnimationGraphAsset: its states are the nodes, and Any State a
// node of its own that only begins a transition; its transitions are node links (a state machine's,
// which the view draws as arrows between borders); where each sits is the asset's, as the old page
// kept it. Ids stay with what they name while states and transitions come and go (the asset
// addresses both by place, and a removal shifts the rest), so a view's selection survives an edit.
//
// Every change is one edit of the whole asset, through the page's Edit (its undo step); a move is a
// gesture, previewed in the asset and taken as one step when it ends. A state deleted takes its
// transitions with it and moves the indices after it down; a layer keeps one state. The graph edits
// that are not the view's (a layer or a parameter added or removed, the layout squared to the
// states) are AnimationGraphEdits', so the page's lists share them: a parameter removed takes the
// conditions on it away and clears the blend drivers that read it, those after it moving down.
//
// The asset's source is flat (parallel arrays with index runs); every edit goes through a
// GraphDocument loaded from it and stored back, and the source reads a document of its own, loaded
// again on each Refresh.

/// The node kinds a state may have, as the asset keeps them (GraphState.NodeKind).
public enum AnimationStateKind : byte
{
    Clip = 0,
    Blend1D = 1,
    Blend2D = 2,
}

/// The graph edits the page's lists and the graph source share, each on the whole asset.
public static class AnimationGraphEdits
{
    /// `mutate` over the asset's source as nested objects (a document loaded from it), stored back.
    public static void Edit(AnimationGraphAsset asset, System.Action<GraphDocument> mutate)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(mutate);

        GraphDocument doc = new GraphDocument();
        doc.Load(asset.Source);
        mutate(doc);
        doc.Store(asset.Source);
    }

    /// Every layer's positions as many as its states (a new state placed beside the last), and one
    /// Any State place per layer.
    public static void SquareLayout(AnimationGraphAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        GraphDocument doc = new GraphDocument();
        doc.Load(asset.Source);
        SquareLayout(asset, doc);
    }

    /// The same against `doc`, the asset's source as it is being edited.
    public static void SquareLayout(AnimationGraphAsset asset, GraphDocument doc)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(doc);

        List<AnimationGraphLayerLayout> layouts = asset.LayerLayouts;
        while (layouts.Count < doc.Layers.Count)
        {
            layouts.Add(new AnimationGraphLayerLayout
            {
                AnyStatePosition = new Float2(40.0f, 40.0f),
            });
        }

        while (layouts.Count > doc.Layers.Count)
        {
            layouts.RemoveAt(layouts.Count - 1);
        }

        for (int l = 0; l < doc.Layers.Count; l++)
        {
            List<Float2> positions = layouts[l].StatePositions;

            // A state with no place yet fans out to the right, five to a row.
            while (positions.Count < doc.Layers[l].States.Count)
            {
                positions.Add(new Float2(240.0f + (200.0f * (positions.Count % 5)),
                    90.0f + (110.0f * (positions.Count / 5))));
            }

            while (positions.Count > doc.Layers[l].States.Count)
            {
                positions.RemoveAt(positions.Count - 1);
            }
        }
    }

    /// A name among the layer's states not taken: `wanted`, else `wanted 2`, `wanted 3`...
    public static string UniqueStateName(GraphLayer layer, string wanted)
    {
        ArgumentNullException.ThrowIfNull(layer);

        return Unique(wanted, name =>
        {
            foreach (GraphStateData state in layer.States)
            {
                if (state.Name == name)
                {
                    return true;
                }
            }

            return false;
        });
    }

    /// Adds a state of `kind` named `name` at `at` to `layer`; its index (-1: no such layer).
    public static int AddState(AnimationGraphAsset asset, int layer, string name,
        AnimationStateKind kind, Float2 at)
    {
        int made = -1;
        Edit(asset, doc => made = AddState(asset, doc, layer, name, kind, at));
        return made;
    }

    public static int AddState(AnimationGraphAsset asset, GraphDocument doc, int layer, string name,
        AnimationStateKind kind, Float2 at)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(doc);

        GraphLayer? data = doc.Layer(layer);
        if (data == null)
        {
            return -1;
        }

        SquareLayout(asset, doc);
        _ = data.AddState(UniqueStateName(data, name), (byte)kind);
        asset.LayerLayouts[layer].StatePositions.Add(at);
        return data.States.Count - 1;
    }

    /// Removes `state` from `layer`: its transitions with it, the indices after it moved down (the
    /// transitions', the default state's, the positions'). False when it is the last.
    public static bool RemoveState(AnimationGraphAsset asset, int layer, int state)
    {
        bool removed = false;
        Edit(asset, doc => removed = RemoveState(asset, doc, layer, state));
        return removed;
    }

    public static bool RemoveState(AnimationGraphAsset asset, GraphDocument doc, int layer,
        int state)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(doc);

        GraphLayer? data = doc.Layer(layer);
        if ((data == null) || !data.HasState(state) || (data.States.Count <= 1))
        {
            return false;
        }

        SquareLayout(asset, doc);
        _ = data.DeleteState(state);
        asset.LayerLayouts[layer].StatePositions.RemoveAt(state);
        return true;
    }

    /// Adds a parameter of `type` named `name` (made unique); its index.
    public static int AddParameter(AnimationGraphAsset asset, string name,
        AnimationParameterType type)
    {
        int made = -1;
        Edit(asset, doc =>
        {
            string unique = Unique(name, candidate =>
            {
                foreach (GraphParam taken in doc.Params)
                {
                    if (taken.Name == candidate)
                    {
                        return true;
                    }
                }

                return false;
            });

            _ = doc.AddParam(unique, (byte)type);
            made = doc.Params.Count - 1;
        });

        return made;
    }

    /// Removes `parameter`: conditions on it go, blend drivers reading it clear, those after it
    /// move down.
    public static bool RemoveParameter(AnimationGraphAsset asset, int parameter)
    {
        bool removed = false;
        Edit(asset, doc => removed = doc.RemoveParam(parameter));
        return removed;
    }

    /// Adds a layer named `name` (made unique) with one clip state; its index.
    public static int AddLayer(AnimationGraphAsset asset, string name)
    {
        int made = -1;
        Edit(asset, doc =>
        {
            SquareLayout(asset, doc);

            string unique = Unique(name, candidate =>
            {
                foreach (GraphLayer taken in doc.Layers)
                {
                    if (taken.Name == candidate)
                    {
                        return true;
                    }
                }

                return false;
            });

            GraphLayer layer = doc.AddLayer(unique);
            _ = layer.AddState("State", (byte)AnimationStateKind.Clip);
            SquareLayout(asset, doc);
            made = doc.Layers.Count - 1;
        });

        return made;
    }

    /// Removes `layer` and its places; false when it is the last.
    public static bool RemoveLayer(AnimationGraphAsset asset, int layer)
    {
        ArgumentNullException.ThrowIfNull(asset);

        bool removed = false;
        Edit(asset, doc =>
        {
            if (!doc.HasLayer(layer) || (doc.Layers.Count <= 1))
            {
                return;
            }

            SquareLayout(asset, doc);
            _ = doc.RemoveLayer(layer);
            asset.LayerLayouts.RemoveAt(layer);
            removed = true;
        });

        return removed;
    }

    // `wanted`, else `wanted 2`, `wanted 3`... the first `taken` says is free.
    private static string Unique(string wanted, Func<string, bool> taken)
    {
        if (!taken(wanted))
        {
            return wanted;
        }

        for (int n = 2; ; n++)
        {
            string name = string.Create(CultureInfo.InvariantCulture, $"{wanted} {n}");
            if (!taken(name))
            {
                return name;
            }
        }
    }
}

/// A graph source over one layer of an animation graph asset (see the file's head).
public sealed class AnimationGraphStates : IGraphSource
{
    /// Any State's node id, in every layer.
    public const GraphId AnyState = 1;

    private readonly Func<AnimationGraphAsset?>? m_asset;
    private readonly System.Action<string, System.Action<AnimationGraphAsset>>? m_edit;

    /// The asset's source as read at the last Refresh.
    private readonly GraphDocument m_doc = new GraphDocument();

    /// By state index, in the layer shown.
    private readonly List<GraphId> m_stateIds = [];

    /// By transition index.
    private readonly List<GraphId> m_transitionIds = [];

    /// Any State, then the states.
    private readonly List<GraphNodeInfo> m_nodes = [];

    /// A move's: Any State's place, then each state's.
    private readonly List<Float2> m_before = [];

    private int m_layer;
    private GraphId m_next = AnyState + 1;
    private bool m_moving;
    private Func<Guid, string>? m_nameOf;

    /// Over the asset `asset` returns (asked each time: an undo makes it anew), changed through
    /// `edit` (the page's undo step, the action applied to the asset); without one, changed in
    /// place.
    public AnimationGraphStates(Func<AnimationGraphAsset?>? asset,
        System.Action<string, System.Action<AnimationGraphAsset>>? edit)
    {
        m_asset = asset;
        m_edit = edit;
        Refresh();
    }

    /// The layer it shows (kept within the asset's).
    public int Layer => m_layer;

    /// What a clip's guid is called on a state's node ("idle"); unset: the guid unnamed.
    public void SetNameOf(Func<Guid, string>? nameOf) => m_nameOf = nameOf;

    public void SetLayer(int layer)
    {
        if (layer == m_layer)
        {
            return;
        }

        m_layer = layer;

        // Another layer's states: ids of their own.
        m_stateIds.Clear();
        m_transitionIds.Clear();
        Refresh();
    }

    /// The asset changed behind it (an undo, an edit of the page's): read again, the ids kept by
    /// place where the counts still match.
    public void Refresh()
    {
        AnimationGraphAsset? asset = m_asset?.Invoke();
        if (asset != null)
        {
            m_doc.Load(asset.Source);
            m_layer = System.Math.Clamp(m_layer, 0, System.Math.Max(m_doc.Layers.Count - 1, 0));

            // A place for each state before one is drawn.
            AnimationGraphEdits.SquareLayout(asset, m_doc);
        }
        else
        {
            m_doc.Clear();
        }

        GraphLayer? layer = LayerData;
        int states = (layer != null) ? layer.States.Count : 0;
        int transitions = (layer != null) ? layer.Transitions.Count : 0;

        // Kept by place: this source's own edits keep the tables in step before they change the
        // asset; another's (an undo) may leave a count off, made good at the end.
        while (m_stateIds.Count > states)
        {
            m_stateIds.RemoveAt(m_stateIds.Count - 1);
        }

        while (m_stateIds.Count < states)
        {
            m_stateIds.Add(Next());
        }

        while (m_transitionIds.Count > transitions)
        {
            m_transitionIds.RemoveAt(m_transitionIds.Count - 1);
        }

        while (m_transitionIds.Count < transitions)
        {
            m_transitionIds.Add(Next());
        }

        Build();
        NotifyGraphChanged();
    }

    public GraphId StateId(int state) =>
        ((state >= 0) && (state < m_stateIds.Count)) ? m_stateIds[state] : 0;

    /// A state's index by its node id (-1: Any State, or none).
    public int StateOf(GraphId node)
    {
        for (int s = 0; s < m_stateIds.Count; s++)
        {
            if (m_stateIds[s] == node)
            {
                return s;
            }
        }

        return -1;
    }

    public GraphId TransitionId(int transition) =>
        ((transition >= 0) && (transition < m_transitionIds.Count))
            ? m_transitionIds[transition]
            : 0;

    /// A transition's index by its link id (-1: none).
    public int TransitionOf(GraphId link)
    {
        for (int t = 0; t < m_transitionIds.Count; t++)
        {
            if (m_transitionIds[t] == link)
            {
                return t;
            }
        }

        return -1;
    }

    // === What there is ===

    public override void GetNodes(List<GraphId> outNodes)
    {
        ArgumentNullException.ThrowIfNull(outNodes);

        outNodes.Clear();
        foreach (GraphNodeInfo node in m_nodes)
        {
            outNodes.Add(node.Id);
        }
    }

    public override GraphNodeInfo? GetNode(GraphId node)
    {
        foreach (GraphNodeInfo at in m_nodes)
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

        GraphLayer? layer = LayerData;
        if (layer == null)
        {
            return;
        }

        for (int t = 0; (t < layer.Transitions.Count) && (t < m_transitionIds.Count); t++)
        {
            GraphTransition transition = layer.Transitions[t];
            GraphLinkInfo link = new GraphLinkInfo
            {
                Id = m_transitionIds[t],
                Kind = GraphLinkKind.Nodes,
                FromNode = (transition.Src < 0) ? AnyState : StateId(transition.Src),
                ToNode = StateId(transition.Dst),
            };

            if ((link.FromNode != 0) && (link.ToNode != 0))
            {
                outLinks.Add(link);
            }
        }
    }

    /// A state machine keeps none.
    public override void GetFrames(List<GraphFrameInfo> outFrames)
    {
        ArgumentNullException.ThrowIfNull(outFrames);

        outFrames.Clear();
    }

    // === Moving ===

    public override void BeginMove()
    {
        AnimationGraphLayerLayout? layout = Layout;
        if (layout == null)
        {
            return;
        }

        m_moving = true;
        m_before.Clear();
        m_before.Add(layout.AnyStatePosition);
        m_before.AddRange(layout.StatePositions);
    }

    public override void PreviewMove(ReadOnlySpan<GraphId> nodes, ReadOnlySpan<GraphId> frames,
        Float2 delta)
    {
        AnimationGraphLayerLayout? layout = Layout;
        if (!m_moving || (layout == null))
        {
            return;
        }

        // Live in the asset, each from where it was when the move began.
        foreach (GraphId id in nodes)
        {
            if (id == AnyState)
            {
                layout.AnyStatePosition = m_before[0] + delta;
                continue;
            }

            int s = StateOf(id);
            if ((s >= 0) && ((s + 1) < m_before.Count) && (s < layout.StatePositions.Count))
            {
                layout.StatePositions[s] = m_before[s + 1] + delta;
            }
        }

        Build();
        NotifyGraphChanged();
    }

    public override void CommitMove()
    {
        AnimationGraphLayerLayout? layout = Layout;
        if (!m_moving || (layout == null))
        {
            return;
        }

        m_moving = false;
        int l = m_layer;

        // The step's before is where the move began; its after, where it ended.
        Float2 anyAfter = layout.AnyStatePosition;
        List<Float2> statesAfter = [.. layout.StatePositions];
        layout.AnyStatePosition = m_before[0];
        for (int s = 0; (s < statesAfter.Count) && ((s + 1) < m_before.Count); s++)
        {
            layout.StatePositions[s] = m_before[s + 1];
        }

        Change("move_animgraph_states", (asset, doc) =>
        {
            AnimationGraphLayerLayout changed = asset.LayerLayouts[l];
            changed.AnyStatePosition = anyAfter;
            changed.StatePositions.Clear();
            changed.StatePositions.AddRange(statesAfter);
        });
    }

    public override void CancelMove()
    {
        AnimationGraphLayerLayout? layout = Layout;
        if (!m_moving || (layout == null))
        {
            return;
        }

        m_moving = false;
        layout.AnyStatePosition = m_before[0];
        for (int s = 0; (s < layout.StatePositions.Count) && ((s + 1) < m_before.Count); s++)
        {
            layout.StatePositions[s] = m_before[s + 1];
        }

        Build();
        NotifyGraphChanged();
    }

    // === Transitions ===

    public override void CheckLink(GraphLinkInfo link, GraphLinkCheck outCheck)
    {
        ArgumentNullException.ThrowIfNull(outCheck);

        outCheck.Clear();
        if (link.Kind != GraphLinkKind.Nodes)
        {
            outCheck.Reason = "A transition goes from a state to a state";
            return;
        }

        bool fromAny = link.FromNode == AnyState;
        if (!fromAny && (StateOf(link.FromNode) < 0))
        {
            outCheck.Reason = "Not a state of this layer";
            return;
        }

        if (link.ToNode == 0)
        {
            // One may begin here.
            outCheck.Allowed = true;
            return;
        }

        if (link.ToNode == AnyState)
        {
            outCheck.Reason = "Any State only begins transitions: nothing goes into it";
            return;
        }

        if (StateOf(link.ToNode) < 0)
        {
            outCheck.Reason = "Not a state of this layer";
            return;
        }

        if (link.ToNode == link.FromNode)
        {
            outCheck.Reason = "A state cannot go into itself: it is already there";
            return;
        }

        outCheck.Allowed = true;
    }

    public override GraphId Connect(GraphLinkInfo link)
    {
        if (!Allowed(link) || (link.ToNode == 0))
        {
            return 0;
        }

        int src = (link.FromNode == AnyState) ? -1 : StateOf(link.FromNode);
        int dst = StateOf(link.ToNode);
        int layer = m_layer;
        GraphId id = Next();

        // In step before the asset changes.
        m_transitionIds.Add(id);
        Change("add_animgraph_transition",
            (asset, doc) => doc.Layers[layer].AddTransition(src, dst));
        return id;
    }

    public override bool Relink(GraphId link, GraphLinkInfo moved)
    {
        int transition = TransitionOf(link);
        if ((transition < 0) || !Allowed(moved) || (moved.ToNode == 0))
        {
            return false;
        }

        int src = (moved.FromNode == AnyState) ? -1 : StateOf(moved.FromNode);
        int dst = StateOf(moved.ToNode);
        int layer = m_layer;
        Change("edit_animgraph_transition", (asset, doc) =>
        {
            GraphTransition changed = doc.Layers[layer].Transitions[transition];
            changed.Src = src;
            changed.Dst = dst;
        });

        return true;
    }

    public override bool Disconnect(ReadOnlySpan<GraphId> links)
    {
        List<int> gone = [];
        foreach (GraphId link in links)
        {
            int t = TransitionOf(link);
            if (t >= 0)
            {
                gone.Add(t);
            }
        }

        if (gone.Count == 0)
        {
            return false;
        }

        // Highest first, so each removal leaves the others' places as they were.
        gone.Sort((a, b) => b.CompareTo(a));
        foreach (int t in gone)
        {
            m_transitionIds.RemoveAt(t);
        }

        int layer = m_layer;
        Change("remove_animgraph_transition", (asset, doc) =>
        {
            foreach (int t in gone)
            {
                _ = doc.Layers[layer].RemoveTransition(t);
            }
        });

        return true;
    }

    // === States ===

    public override bool DeleteNodes(ReadOnlySpan<GraphId> nodes)
    {
        GraphLayer? layer = LayerData;
        if (layer == null)
        {
            return false;
        }

        List<int> gone = [];
        foreach (GraphId node in nodes)
        {
            int s = StateOf(node);
            if (s >= 0)
            {
                gone.Add(s);
            }
        }

        gone.Sort((a, b) => b.CompareTo(a));

        // A layer keeps one state: the first of them stays when all were asked for.
        while ((gone.Count != 0) && (gone.Count >= layer.States.Count))
        {
            gone.RemoveAt(gone.Count - 1);
        }

        if (gone.Count == 0)
        {
            return false;
        }

        // The ids in step: the states', and the transitions' that go with them.
        for (int t = layer.Transitions.Count - 1; t >= 0; t--)
        {
            bool goes = false;
            foreach (int s in gone)
            {
                goes = goes || (layer.Transitions[t].Src == s) || (layer.Transitions[t].Dst == s);
            }

            if (goes && (t < m_transitionIds.Count))
            {
                m_transitionIds.RemoveAt(t);
            }
        }

        foreach (int s in gone)
        {
            m_stateIds.RemoveAt(s);
        }

        int index = m_layer;
        Change("remove_animgraph_state", (asset, doc) =>
        {
            foreach (int s in gone)
            {
                _ = AnimationGraphEdits.RemoveState(asset, doc, index, s);
            }
        });

        return true;
    }

    public override void GetNodeTypes(GraphId fittingPin, List<GraphNodeType> outTypes)
    {
        ArgumentNullException.ThrowIfNull(outTypes);

        outTypes.Clear();
        outTypes.Add(new GraphNodeType("clip", "Clip State", "States"));
        outTypes.Add(new GraphNodeType("blend1d", "Blend by One Parameter", "States"));
        outTypes.Add(new GraphNodeType("blend2d", "Blend by Two Parameters", "States"));
    }

    public override GraphId CreateNode(ReadOnlySpan<char> type, Float2 at, GraphId linkFrom)
    {
        if (LayerData == null)
        {
            return 0;
        }

        AnimationStateKind kind;
        if (type.SequenceEqual("blend1d"))
        {
            kind = AnimationStateKind.Blend1D;
        }
        else if (type.SequenceEqual("blend2d"))
        {
            kind = AnimationStateKind.Blend2D;
        }
        else if (type.SequenceEqual("clip"))
        {
            kind = AnimationStateKind.Clip;
        }
        else
        {
            return 0;
        }

        string name = (kind == AnimationStateKind.Clip) ? "State" : "Blend";
        int index = m_layer;
        GraphId id = Next();

        // In step before the asset changes.
        m_stateIds.Add(id);
        Change("add_animgraph_state",
            (asset, doc) => AnimationGraphEdits.AddState(asset, doc, index, name, kind, at));
        return id;
    }

    public override GraphId CreateFrame(GraphFrameInfo frame) => 0;

    public override bool EditFrame(GraphFrameInfo frame) => false;

    public override bool DeleteFrames(ReadOnlySpan<GraphId> frames) => false;

    // Copying states is not offered: a state copied without the transitions and parameters it reads
    // would say little, and the page's own Add makes one.
    public override string CopyNodes(ReadOnlySpan<GraphId> nodes) => string.Empty;

    public override bool PasteNodes(ReadOnlySpan<char> text, Float2 at, List<GraphId> made) => false;

    // === Inside ===

    private GraphLayer? LayerData => m_doc.Layer(m_layer);

    private AnimationGraphLayerLayout? Layout
    {
        get
        {
            AnimationGraphAsset? asset = m_asset?.Invoke();
            return ((asset == null) || (LayerData == null) || (m_layer >= asset.LayerLayouts.Count))
                ? null
                : asset.LayerLayouts[m_layer];
        }
    }

    private GraphId Next() => m_next++;

    private bool Allowed(GraphLinkInfo link)
    {
        GraphLinkCheck check = new GraphLinkCheck();
        CheckLink(link, check);
        return check.Allowed;
    }

    private void Change(string typeId, System.Action<AnimationGraphAsset, GraphDocument> mutate)
    {
        AnimationGraphAsset? current = m_asset?.Invoke();
        if (current == null)
        {
            return;
        }

        void Apply(AnimationGraphAsset asset) =>
            AnimationGraphEdits.Edit(asset, doc => mutate(asset, doc));

        if (m_edit != null)
        {
            // The page's step; it refreshes this after.
            m_edit(typeId, Apply);
        }
        else
        {
            Apply(current);
        }

        Refresh();
    }

    private void Build()
    {
        m_nodes.Clear();

        AnimationGraphAsset? asset = m_asset?.Invoke();
        GraphLayer? layer = LayerData;
        if ((asset == null) || (layer == null))
        {
            return;
        }

        AnimationGraphLayerLayout? layout = (m_layer < asset.LayerLayouts.Count)
            ? asset.LayerLayouts[m_layer]
            : null;

        m_nodes.Add(new GraphNodeInfo
        {
            Id = AnyState,
            Type = "any",
            Title = "Any State",
            Subtitle = "Its transitions start from every state",
            Position = (layout != null) ? layout.AnyStatePosition : new Float2(40.0f, 40.0f),
            HeaderColor = new Color(0.42f, 0.43f, 0.5f, 1.0f),
            Deletable = false,
        });

        for (int s = 0; s < layer.States.Count; s++)
        {
            GraphStateData state = layer.States[s];
            GraphNodeInfo node = new GraphNodeInfo
            {
                Id = m_stateIds[s],
                Title = (state.Name.Length != 0)
                    ? state.Name
                    : string.Create(CultureInfo.InvariantCulture, $"State {s + 1}"),
            };

            switch ((AnimationStateKind)state.NodeKind)
            {
                case AnimationStateKind.Blend1D:
                    node.Type = "blend1d";
                    node.Subtitle = string.Create(CultureInfo.InvariantCulture,
                        $"Blends {state.EntryClips.Count} by {ParameterName(state.ParamIndex)}");
                    break;

                case AnimationStateKind.Blend2D:
                    node.Type = "blend2d";
                    node.Subtitle = string.Create(CultureInfo.InvariantCulture,
                        $"Blends {state.EntryClips.Count} by {ParameterName(state.ParamIndexX)} and {ParameterName(state.ParamIndexY)}");
                    break;

                default:
                    node.Type = "clip";
                    node.Subtitle = (state.ClipRef == Guid.Empty)
                        ? "No clip"
                        : ((m_nameOf != null) ? m_nameOf(state.ClipRef) : "A clip");
                    break;
            }

            // The state the layer starts in, apart from the rest.
            if (s == layer.DefaultState)
            {
                node.Subtitle = "Starts here · " + node.Subtitle;
                node.HeaderColor = new Color(0.24f, 0.55f, 0.36f, 1.0f);
            }

            node.Position = ((layout != null) && (s < layout.StatePositions.Count))
                ? layout.StatePositions[s]
                : new Float2(0.0f, 0.0f);
            m_nodes.Add(node);
        }
    }

    private string ParameterName(int index) =>
        m_doc.HasParam(index) ? m_doc.Params[index].Name : "nothing";
}
