using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Diligent.Animation;
using Diligent.Animation.Pipeline;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Runtime.Client;
using GraphId = System.UInt64;
using GraphStateData = Diligent.Animation.Pipeline.GraphState;
using ItemId = System.UInt64;
using PropertyInfo = Diligent.GUI.PropertyInfo;
using static Diligent.Core.Math;

namespace Diligent.Editor.Animation;

/// What the graph page's grid shows.
public enum GraphChoiceKind : byte
{
    Layer,
    Parameter,
    State,
    Transition,
}

public struct GraphChoice : IEquatable<GraphChoice>
{
    public GraphChoiceKind Kind;

    /// The parameter's, the state's or the transition's (in the layer shown).
    public int Index;

    public GraphChoice(GraphChoiceKind kind, int index)
    {
        Kind = kind;
        Index = index;
    }

    public static bool operator ==(GraphChoice a, GraphChoice b) => a.Equals(b);

    public static bool operator !=(GraphChoice a, GraphChoice b) => !a.Equals(b);

    public bool Equals(GraphChoice other) => (Kind == other.Kind) && (Index == other.Index);

    public override bool Equals(object? obj) => (obj is GraphChoice other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Kind, Index);
}

/// An animation graph on the GUI from its markup (Data/Editor/AnimationGraphPage.xml). The graph's
/// layers and parameters are lists, each with its bar (a parameter added by its type); the chosen
/// layer is on the graph view (AnimationGraphStates: its states the nodes, Any State one more, its
/// transitions arrows; a state added from the view's menu, a transition dragged from a state's
/// edge); under it the preview plays the graph on the rig the clip page has (a skeleton and a
/// skinned mesh, kept per graph; never shown before, the skeleton its first clip's import names),
/// with the kit's transport, the state it plays lit on the graph and named beside the transport.
///
/// The grid shows what is chosen: a layer (its name, blend, weight and the state it starts in), a
/// parameter (its name, type and default), a state (its name, speed, looping and what it plays: a
/// clip, or a blend by one or two parameters of entries, each a clip at a threshold or a place) or a
/// transition (where it goes, its blend time, its exit time, its priority and its conditions, each a
/// parameter compared with a value). The asset keeps its kinds as numbers and its lists in parallel
/// arrays, so the rows are the page's own. Each edit is one undo step of the whole asset. Under
/// them, the preview's parameters: what the graph plays on, set here to try it (a trigger fired),
/// the page's alone and never the graph's.
///
/// The asset's source is flat; the page reads it as a GraphDocument (Doc, read again as the asset
/// changes) and every edit goes through AnimationGraphEdits.Edit.
[SuppressMessage("Design", "CA1001",
    Justification = "The row menu is a GUI node: the tree it opens in owns it, and OnClose closes "
    + "it. A page is closed through OnClose, not disposed.")]
public sealed class AnimationGraphEditorPage : AssetObjectPage, IPlaybackPage
{
    public const string MarkupPath = "Editor/AnimationGraphPage.xml";

    private const string Entries = "entries";
    private const string Conditions = "conditions";

    private static readonly string[] ParameterTypes = ["Float", "Int", "Bool", "Trigger"];
    private static readonly string[] BlendModes = ["Override", "Additive"];

    private static readonly string[] StateKinds =
        ["A clip", "A blend by one parameter", "A blend by two parameters"];

    private static readonly string[] Comparisons =
        ["equals", "differs from", "is above", "is below", "is at least", "is at most"];

    private readonly AnimationGraphStates m_states;

    /// The asset's source as nested objects, read again as it changes.
    private readonly GraphDocument m_doc = new GraphDocument();

    private readonly TreeModel m_layerModel = new TreeModel();
    private readonly TreeModel m_parameterModel = new TreeModel();

    /// The preview's parameter values.
    private readonly List<double> m_live = [];

    // The markup's (its tree holds them).
    private readonly GraphView? m_view;
    private readonly TreeView? m_layerTree;
    private readonly TreeView? m_parameterTree;
    private readonly GUI.Label? m_state;
    private readonly ButtonBase? m_travelButton;
    private readonly PreviewPane? m_pane;
    private readonly AnimationPreviewRig? m_rig;

    private int m_layer;
    private GraphChoice m_chosen;

    /// Choosing from code: not the user's.
    private bool m_showing;

    /// The rows; the base's sections let go of them first (ClearSections).
    private PropertyBag? m_layerRows;
    private PropertyBag? m_parameterRows;
    private PropertyBag? m_stateRows;
    private PropertyBag? m_transitionRows;

    /// Made again as the parameters change.
    private PropertyBag? m_liveRows;

    /// The parameters it was made for.
    private int m_liveCount = -1;

    /// A list row's menu (the tree owns it while it is open).
    private Menu? m_listMenu;
    private readonly uint m_layerMenuListener;
    private readonly uint m_parameterMenuListener;

    /// The player borrows it.
    private AnimationGraph? m_graph;
    private AnimationGraphPlayer? m_player;

    /// What the player was made for.
    private Skeleton? m_playerSkeleton;

    /// The graph changed: a new player.
    private bool m_rebuild = true;
    private bool m_playing = true;
    private bool m_travel;
    private Float3 m_travelPosition;
    private float m_travelYaw;

    /// The node lit as the state played.
    private GraphId m_lit;

    /// The view framed to the layer's states, once it has a size.
    private bool m_graphFramed;

    /// It takes `services`.
    [RequiresUnreferencedCode("Reads the asset's fields by reflection.")]
    public AnimationGraphEditorPage(EditorContext context, AssetPageServices services,
        Instance instance)
        : base(context, services, instance, typeof(AnimationGraphAsset), MarkupPath)
    {
        // Parallel arrays and kinds kept as numbers: the rows are the page's own.
        HideAssetRows();
        ReadDoc();

        m_states = new AnimationGraphStates(() => Graph, (typeId, mutate) =>
            EditWhole(typeId, edited => mutate((AnimationGraphAsset)edited)));
        m_states.SetNameOf(ClipName);

        // The clips named on their states.
        m_states.Refresh();
        BuildRows();

        m_layerTree = Find<TreeView>("graph-layers");
        if (m_layerTree != null)
        {
            m_layerTree.Model = m_layerModel;
            m_layerTree.SetOnSelectionChanged(index =>
            {
                if (!m_showing && index.IsValid)
                {
                    ChooseLayer((int)index.InternalId);
                }
            });
        }

        m_parameterTree = Find<TreeView>("graph-parameters");
        if (m_parameterTree != null)
        {
            m_parameterTree.Model = m_parameterModel;
            m_parameterTree.SetOnSelectionChanged(index =>
            {
                if (!m_showing && index.IsValid)
                {
                    Choose(new GraphChoice(GraphChoiceKind.Parameter, (int)index.InternalId));
                }
            });
        }

        // A row's menu: the row chosen, then Delete (the bars' trash does the same).
        if (m_layerTree != null)
        {
            m_layerMenuListener = m_layerTree.AddEventListener(EventType.ContextMenu,
                e => RowMenu(m_layerTree, true, e));
        }

        if (m_parameterTree != null)
        {
            m_parameterMenuListener = m_parameterTree.AddEventListener(EventType.ContextMenu,
                e => RowMenu(m_parameterTree, false, e));
        }

        Find<ButtonBase>("graph-add-layer")?.SetOnClick(AddLayer);
        Find<ButtonBase>("graph-remove-layer")?.SetOnClick(() => _ = RemoveLayer());

        ToolMenuButton? add = Find<ToolMenuButton>("graph-add-parameter");
        if (add != null)
        {
            for (int t = 0; t < 4; t++)
            {
                AnimationParameterType type = (AnimationParameterType)t;
                _ = add.Menu.AddItem(ParameterTypes[t], () => AddParameter(type));
            }
        }

        Find<ButtonBase>("graph-remove-parameter")?.SetOnClick(() => _ = RemoveParameter());

        m_view = Find<GraphView>("graph-view");
        if (m_view != null)
        {
            m_view.Source = m_states;
            m_view.SetOnSelectionChanged(FollowView);
        }

        if (Content != null)
        {
            m_pane = new PreviewPane(Content, Services, "animgraph.preview")
            {
                OnFrame = FramePreview,
            };

            m_rig = new AnimationPreviewRig(Context, Services, m_pane);
            m_rig.SetOnPicked(() =>
            {
                SavePreviewPref();
                m_rebuild = true;
            });

            m_rig.SetOnFirstShown(FramePreview);
            BindAction(Find<ButtonBase>("graph-restart"), "playback.restart");
            BindAction(Find<ButtonBase>("graph-play"), "playback.play");
            BindAction(Find<ButtonBase>("graph-stop"), "playback.stop");
            m_state = Find<GUI.Label>("graph-state");
            m_travelButton = Find<ButtonBase>("graph-travel");
            m_travelButton?.SetOnClick(() =>
            {
                m_travel = !m_travel;
                m_travelButton.Checked = m_travel;
                m_travelPosition = new Float3(0.0f, 0.0f, 0.0f);
                m_travelYaw = 0.0f;
            });
        }

        LoadPreviewPref();
        BuildLiveRows();
        ShowLists();
        Choose(new GraphChoice(GraphChoiceKind.Layer, 0));
        ShowFacts();
    }

    public AnimationGraphAsset? Graph => ObjectAs<AnimationGraphAsset>();

    /// The graph as it is now, as nested objects.
    public GraphDocument Doc => m_doc;

    public int Layer => m_layer;

    public GraphChoice Chosen => m_chosen;

    /// That menu, while it is open.
    public Menu? ListMenu => ((m_listMenu != null) && m_listMenu.IsOpen) ? m_listMenu : null;

    // === For tests ===

    public AnimationGraphStates States => m_states;

    public PropertyBag? LayerRows => m_layerRows;

    public PropertyBag? ParameterRows => m_parameterRows;

    public PropertyBag? StateRows => m_stateRows;

    public PropertyBag? TransitionRows => m_transitionRows;

    public PropertyBag? LiveRows => m_liveRows;

    public AnimationPreviewRig? Rig => m_rig;

    // === IPlaybackPage: the preview's, never the graph's ===

    public bool CanPlay => m_player != null;

    public bool IsPlaying => m_playing;

    public void Play() => m_playing = true;

    public void Pause() => m_playing = false;

    public void StopPlayback()
    {
        // Back to where the graph starts: a player made anew, its parameters as the preview set
        // them.
        m_playing = false;
        m_travelPosition = new Float3(0.0f, 0.0f, 0.0f);
        m_travelYaw = 0.0f;
        m_rebuild = true;
    }

    public void Restart()
    {
        StopPlayback();
        m_playing = true;
    }

    // === Choosing ===

    /// The layer on the graph view.
    public void ChooseLayer(int layer)
    {
        if (m_doc.Layers.Count == 0)
        {
            return;
        }

        m_layer = System.Math.Clamp(layer, 0, m_doc.Layers.Count - 1);
        m_states.SetLayer(m_layer);
        m_lit = 0;

        // Another layer's states, framed once shown.
        m_graphFramed = false;
        Choose(new GraphChoice(GraphChoiceKind.Layer, m_layer));
    }

    /// What the grid shows; the lists and the view follow.
    public void Choose(GraphChoice choice)
    {
        m_chosen = choice;
        if (m_chosen.Kind == GraphChoiceKind.Layer)
        {
            m_chosen.Index = m_layer;
        }

        ShowSections();
        ShowRows();
        ShowLists();

        // The view chooses the state too (a choice from a list or from code).
        if ((m_view != null) && (m_chosen.Kind == GraphChoiceKind.State))
        {
            m_showing = true;
            m_view.SetSelectedLinks([]);
            m_view.SetSelectedNodes([m_states.StateId(m_chosen.Index)]);
            m_showing = false;
        }
    }

    public void AddLayer()
    {
        int made = -1;
        EditWhole("add_animgraph_layer",
            edited => made = AnimationGraphEdits.AddLayer((AnimationGraphAsset)edited, "Layer"));
        if (made >= 0)
        {
            ChooseLayer(made);
        }
    }

    /// A layer's (`layers`) or a parameter's row menu at `at` over `owner` (its list): the row
    /// chosen, then Delete.
    public void ShowListMenu(bool layers, int index, Node owner, Float2 at)
    {
        ArgumentNullException.ThrowIfNull(owner);

        if (layers)
        {
            ChooseLayer(index);
        }
        else
        {
            Choose(new GraphChoice(GraphChoiceKind.Parameter, index));
        }

        if ((m_listMenu != null) && m_listMenu.IsOpen)
        {
            m_listMenu.Close();
        }

        m_listMenu = new Menu();

        MenuItem remove = m_listMenu.AddItem(layers ? "Delete Layer" : "Delete Parameter", () =>
        {
            if (layers)
            {
                _ = RemoveLayer();
            }
            else
            {
                _ = RemoveParameter();
            }
        });

        // The last layer stays.
        remove.Enabled = !layers || (m_doc.Layers.Count > 1);

        // `at` is a pointer's, in world space.
        m_listMenu.Open(owner, owner.RootNode.ConvertToNodeSpace(at));
    }

    public bool RemoveLayer()
    {
        if (m_doc.Layers.Count <= 1)
        {
            return false;
        }

        int layer = m_layer;
        EditWhole("remove_animgraph_layer",
            edited => AnimationGraphEdits.RemoveLayer((AnimationGraphAsset)edited, layer));
        ChooseLayer(System.Math.Max(layer - 1, 0));
        return true;
    }

    public void AddParameter(AnimationParameterType type)
    {
        int made = -1;
        string name = (type == AnimationParameterType.Trigger) ? "Trigger" : "Parameter";
        EditWhole("add_animgraph_parameter", edited =>
            made = AnimationGraphEdits.AddParameter((AnimationGraphAsset)edited, name, type));
        if (made >= 0)
        {
            Choose(new GraphChoice(GraphChoiceKind.Parameter, made));
        }
    }

    public bool RemoveParameter()
    {
        if ((m_chosen.Kind != GraphChoiceKind.Parameter) || !m_doc.HasParam(m_chosen.Index))
        {
            return false;
        }

        int parameter = m_chosen.Index;
        EditWhole("remove_animgraph_parameter",
            edited => AnimationGraphEdits.RemoveParameter((AnimationGraphAsset)edited, parameter));
        Choose(new GraphChoice(GraphChoiceKind.Layer, m_layer));
        return true;
    }

    /// A preview parameter's value, by the parameter's index (a trigger fires): the page's alone.
    public void SetLive(int parameter, double value)
    {
        if ((parameter < 0) || (parameter >= m_live.Count) || !m_doc.HasParam(parameter))
        {
            return;
        }

        if (m_doc.Params[parameter].Type == 3)
        {
            m_player?.SetTrigger(parameter);
            return;
        }

        m_live[parameter] = value;
        ApplyLive();
    }

    /// The layers' list, a name a line.
    public string LayerList()
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        foreach (GraphLayer layer in m_doc.Layers)
        {
            if (text.Length != 0)
            {
                _ = text.Append('\n');
            }

            _ = text.Append(layer.Name);
        }

        return text.ToString();
    }

    /// The parameters' list ("Speed  Float"), one a line.
    public string ParameterList()
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        foreach (GraphParam param in m_doc.Params)
        {
            if (text.Length != 0)
            {
                _ = text.Append('\n');
            }

            _ = text.Append(string.Create(CultureInfo.InvariantCulture,
                $"{param.Name}  {ParameterTypes[System.Math.Min((int)param.Type, 3)]}"));
        }

        return text.ToString();
    }

    public override void OnUpdate(IApplicationHost host, float dt)
    {
        base.OnUpdate(host, dt);

        // The layer's states in view once the view has its size (the first frame it is laid out).
        if (!m_graphFramed && (m_view != null) && (m_view.ContentBounds.Width > 0.0f))
        {
            m_graphFramed = true;
            m_view.FrameAll();
        }

        Pose(dt);
        ShowTransport();
        m_pane?.Update(dt);
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame) =>
        m_pane?.Render(ref frame);

    public override void OnClose()
    {
        if (m_view != null)
        {
            m_view.Source = null;
        }

        if ((m_listMenu != null) && m_listMenu.IsOpen)
        {
            m_listMenu.Close();
        }

        if (m_layerTree != null)
        {
            m_layerTree.RemoveEventListener(m_layerMenuListener);
            m_layerTree.Model = null;
        }

        if (m_parameterTree != null)
        {
            m_parameterTree.RemoveEventListener(m_parameterMenuListener);
            m_parameterTree.Model = null;
        }

        // Let go in order: the player borrows the graph; the rig before its pane.
        m_player = null;
        m_graph = null;
        m_rig?.Close();
        m_pane?.Close();

        // The grid's sections let go of the rows before the page does (the base's outlive these).
        ClearSections();
        m_layerRows = null;
        m_parameterRows = null;
        m_stateRows = null;
        m_transitionRows = null;
        m_liveRows = null;
        base.OnClose();
    }

    protected override void OnObjectChanged()
    {
        // An edit, its undo or redo: the view, the lists and the rows read again, the preview made
        // anew.
        ReadDoc();
        if ((m_doc.Layers.Count != 0) && (m_layer >= m_doc.Layers.Count))
        {
            m_layer = m_doc.Layers.Count - 1;
            m_states.SetLayer(m_layer);
        }

        m_states.Refresh();

        // What was chosen may be gone.
        GraphLayer? layer = m_doc.Layer(m_layer);
        if (layer != null)
        {
            int count = (m_chosen.Kind == GraphChoiceKind.Parameter) ? m_doc.Params.Count
                : (m_chosen.Kind == GraphChoiceKind.State) ? layer.States.Count
                : (m_chosen.Kind == GraphChoiceKind.Transition) ? layer.Transitions.Count
                : m_doc.Layers.Count;
            if ((m_chosen.Index < 0) || (m_chosen.Index >= count))
            {
                m_chosen = new GraphChoice(GraphChoiceKind.Layer, m_layer);
            }
        }

        BuildLiveRows();
        ShowSections();
        ShowLists();
        ShowRows();
        ShowFacts();
        m_rebuild = true;
    }

    // === Helpers ===

    private static string StateName(GraphLayer layer, int state)
    {
        if (state < 0)
        {
            return "Any State";
        }

        return layer.HasState(state) ? layer.States[state].Name : "Nothing";
    }

    private static PropertyInfo Row(PropertyBag rows, string path, PropertyKind kind,
        Variant value, string shown, string about)
    {
        PropertyInfo info = rows.Add(path, kind, value);
        info.DisplayName = shown;
        info.Description = about;
        return info;
    }

    private static void Choices(PropertyInfo info, ReadOnlySpan<string> names)
    {
        info.Choices.Clear();
        for (int i = 0; i < names.Length; i++)
        {
            info.AddChoice(names[i], i);
        }
    }

    private static string GuidText(Guid id) => (id != Guid.Empty) ? id.ToString() : string.Empty;

    private static Guid GuidOf(string text)
    {
        string trimmed = text.Trim();
        return ((trimmed.Length != 0) && Guid.TryParse(trimmed, out Guid id)) ? id : Guid.Empty;
    }

    private static string LastSegment(string path)
    {
        int dot = path.LastIndexOf('.');
        return (dot >= 0) ? path[(dot + 1)..] : path;
    }

    // The element a path is in ("entries.2.clip" in "entries": 2), or -1.
    private static int ElementOf(string path, string list)
    {
        if (!path.StartsWith(list, StringComparison.Ordinal) || (path.Length <= (list.Length + 1))
            || (path[list.Length] != '.'))
        {
            return -1;
        }

        string rest = path[(list.Length + 1)..];
        int dot = rest.IndexOf('.', StringComparison.Ordinal);
        if (dot >= 0)
        {
            rest = rest[..dot];
        }

        return int.TryParse(rest, CultureInfo.InvariantCulture, out int index) && (index >= 0)
            ? index
            : -1;
    }

    private void RowMenu(TreeView tree, bool layers, Event e)
    {
        Float2 at = ((MouseEvent)e).Position;
        int item = tree.ItemAt(at);
        if (item < 0)
        {
            return;
        }

        ShowListMenu(layers, (int)tree.GetItemIndex(item).InternalId, tree, at);
        e.Handled = true;
    }

    // === The rows ===

    private void BuildRows()
    {
        m_layerRows = new PropertyBag();
        _ = Row(m_layerRows, "name", PropertyKind.String, new Variant(string.Empty), "Name",
            "What the layer is called");
        Choices(Row(m_layerRows, "blend", PropertyKind.Enum, new Variant(0L), "Blend",
            "Over the layers under it (Override), or added to them (Additive)"), BlendModes);

        PropertyInfo weight = Row(m_layerRows, "weight", PropertyKind.Float, new Variant(1.0),
            "Weight", "How much of it shows over the layers under it");
        weight.HasRange = true;
        weight.Min = 0.0;
        weight.Max = 1.0;
        weight.Step = 0.01;
        weight.Hint = "slider";

        _ = Row(m_layerRows, "start", PropertyKind.Enum, new Variant(0L), "Starts in",
            "The state the layer plays first");
        m_layerRows.SetOnDescribe((path, info) =>
        {
            if (path != "start")
            {
                return;
            }

            info.Choices.Clear();

            GraphLayer? layer = m_doc.Layer(m_layer);
            if (layer == null)
            {
                return;
            }

            for (int s = 0; s < layer.States.Count; s++)
            {
                info.AddChoice(layer.States[s].Name, s);
            }
        });

        m_parameterRows = new PropertyBag();
        _ = Row(m_parameterRows, "name", PropertyKind.String, new Variant(string.Empty), "Name",
            "What a script sets it by");
        Choices(Row(m_parameterRows, "type", PropertyKind.Enum, new Variant(0L), "Type",
            "A number, a whole number, on or off, or a trigger (on for one step, then off)"),
            ParameterTypes);
        _ = Row(m_parameterRows, "float", PropertyKind.Float, new Variant(0.0), "Default",
            "Its value when the graph starts");
        _ = Row(m_parameterRows, "int", PropertyKind.Integer, new Variant(0L), "Default",
            "Its value when the graph starts");
        _ = Row(m_parameterRows, "bool", PropertyKind.Bool, new Variant(false), "Default",
            "Its value when the graph starts");
        m_parameterRows.SetOnDescribe((path, info) =>
        {
            // The default of its type alone; a trigger has none.
            int type = m_doc.HasParam(m_chosen.Index) ? m_doc.Params[m_chosen.Index].Type : 0;
            if (path == "float")
            {
                info.Visible = type == 0;
            }
            else if (path == "int")
            {
                info.Visible = type == 1;
            }
            else if (path == "bool")
            {
                info.Visible = type == 2;
            }
        });

        BuildStateRows();
        BuildTransitionRows();

        foreach (PropertyBag rows in (PropertyBag[])[m_layerRows, m_parameterRows, m_stateRows!,
            m_transitionRows!])
        {
            rows.SetOnCommit(commit =>
            {
                if (commit.After.Count > 0)
                {
                    Committed(rows, commit.Path, commit.After[0]);
                }
            });

            rows.SetOnListEdited((path, edit) => ListEdited(rows, path, edit));

            // Add told the grid before the rows' names were set.
            rows.PropertiesChanged();
        }
    }

    private void BuildStateRows()
    {
        m_stateRows = new PropertyBag();
        _ = Row(m_stateRows, "name", PropertyKind.String, new Variant(string.Empty), "Name",
            "What the state is called");
        Row(m_stateRows, "speed", PropertyKind.Float, new Variant(1.0), "Speed",
            "How fast it plays (1: as authored)").Step = 0.05;
        _ = Row(m_stateRows, "loop", PropertyKind.Bool, new Variant(true), "Loops",
            "Whether it plays again from its start when it ends; else it holds its last pose");
        Choices(Row(m_stateRows, "kind", PropertyKind.Enum, new Variant(0L), "Plays",
            "One clip, or a blend of clips by one parameter or by two"), StateKinds);
        Row(m_stateRows, "clip", PropertyKind.Reference, new Variant(string.Empty), "Clip",
            "The clip it plays").ReferenceType = typeof(AnimationClip);
        _ = Row(m_stateRows, "driver", PropertyKind.Enum, new Variant(-1L), "By",
            "The parameter the blend follows");
        _ = Row(m_stateRows, "driverX", PropertyKind.Enum, new Variant(-1L), "Across by",
            "The parameter across the blend's plane");
        _ = Row(m_stateRows, "driverY", PropertyKind.Enum, new Variant(-1L), "Up by",
            "The parameter up the blend's plane");

        PropertyInfo entries = m_stateRows.AddList(Entries, PropertyKind.Group, new Variant());
        entries.DisplayName = "Entries";
        entries.Description = "The clips it blends between, each where it plays alone";
        entries.ListOps = Toolkit.PropertyListAdd | Toolkit.PropertyListRemove;

        PropertyInfo? clip = m_stateRows.AddElementField(Entries, "clip", PropertyKind.Reference,
            new Variant(string.Empty));
        if (clip != null)
        {
            clip.DisplayName = "Clip";
            clip.ReferenceType = typeof(AnimationClip);
        }

        PropertyInfo? threshold = m_stateRows.AddElementField(Entries, "threshold",
            PropertyKind.Float, new Variant(0.0));
        if (threshold != null)
        {
            threshold.DisplayName = "At";
            threshold.Description = "The parameter's value where this clip plays alone";
        }

        PropertyInfo? x = m_stateRows.AddElementField(Entries, "x", PropertyKind.Float,
            new Variant(0.0));
        if (x != null)
        {
            x.DisplayName = "Across";
        }

        PropertyInfo? y = m_stateRows.AddElementField(Entries, "y", PropertyKind.Float,
            new Variant(0.0));
        if (y != null)
        {
            y.DisplayName = "Up";
        }

        m_stateRows.SetOnDescribe(DescribeStateRow);
    }

    private void DescribeStateRow(string path, PropertyInfo info)
    {
        GraphStateData? state = (m_chosen.Kind == GraphChoiceKind.State)
            ? m_doc.State(m_layer, m_chosen.Index)
            : null;
        int kind = (state != null) ? state.NodeKind : 0;

        // Each row shown where what it plays uses it.
        if (path == "clip")
        {
            info.Visible = kind == 0;
        }
        else if (path == "driver")
        {
            info.Visible = kind == 1;
        }
        else if ((path == "driverX") || (path == "driverY"))
        {
            info.Visible = kind == 2;
        }
        else if (path == Entries)
        {
            info.Visible = kind != 0;
        }

        if (path.StartsWith("driver", StringComparison.Ordinal))
        {
            info.Choices.Clear();
            info.AddChoice("Nothing", -1);
            for (int p = 0; p < m_doc.Params.Count; p++)
            {
                info.AddChoice(m_doc.Params[p].Name, p);
            }
        }

        int entry = ElementOf(path, Entries);
        if ((entry < 0) || (state == null))
        {
            return;
        }

        string field = LastSegment(path);
        if (field == "threshold")
        {
            info.Visible = kind == 1;
        }
        else if ((field == "x") || (field == "y"))
        {
            info.Visible = kind == 2;
        }
        else if (Toolkit.ParentPropertyPath(path).SequenceEqual(Entries)
            && (entry < state.EntryClips.Count))
        {
            // Closed, an entry says its clip and where it plays alone.
            Guid id = state.EntryClips[entry];
            info.DisplayName = (id == Guid.Empty)
                ? string.Create(CultureInfo.InvariantCulture, $"Entry {entry + 1}")
                : ClipName(id);
            if ((kind == 1) && (entry < state.EntryThresholds.Count))
            {
                info.Summary = string.Create(CultureInfo.InvariantCulture,
                    $"at {state.EntryThresholds[entry]}");
            }
        }
    }

    private void BuildTransitionRows()
    {
        m_transitionRows = new PropertyBag();
        Row(m_transitionRows, "from", PropertyKind.String, new Variant(string.Empty), "From",
            "The state it leaves (Any State: every state)").ReadOnly = true;
        Row(m_transitionRows, "to", PropertyKind.String, new Variant(string.Empty), "To",
            "The state it goes to").ReadOnly = true;
        Row(m_transitionRows, "duration", PropertyKind.Float, new Variant(0.25), "Blend time",
            "How long the two states are blended across, in seconds").Step = 0.05;
        _ = Row(m_transitionRows, "exit", PropertyKind.Bool, new Variant(false), "Waits to exit",
            "Whether it waits for the state to play so far before it may go (with its conditions, "
            + "if any)");

        PropertyInfo exitTime = Row(m_transitionRows, "exitTime", PropertyKind.Float,
            new Variant(1.0), "Exits at",
            "How far through the state it may go, from 0 (its start) to 1 (its end)");
        exitTime.HasRange = true;
        exitTime.Min = 0.0;
        exitTime.Max = 1.0;
        exitTime.Step = 0.01;
        exitTime.Hint = "slider";

        _ = Row(m_transitionRows, "priority", PropertyKind.Integer, new Variant(0L), "Priority",
            "Which goes when several could: the lowest first");
        _ = Row(m_transitionRows, "interruptible", PropertyKind.Bool, new Variant(false),
            "Interruptible",
            "Whether, while it blends, the state it goes to may leave already, blending on from "
            + "the pose of that moment");

        PropertyInfo conditions = m_transitionRows.AddList(Conditions, PropertyKind.Group,
            new Variant());
        conditions.DisplayName = "Conditions";
        conditions.Description =
            "What must all hold for it to go (none: it goes as soon as it may)";
        conditions.ListOps = Toolkit.PropertyListAdd | Toolkit.PropertyListRemove;

        PropertyInfo? parameter = m_transitionRows.AddElementField(Conditions, "parameter",
            PropertyKind.Enum, new Variant(0L));
        if (parameter != null)
        {
            parameter.DisplayName = "Parameter";
        }

        PropertyInfo? compare = m_transitionRows.AddElementField(Conditions, "compare",
            PropertyKind.Enum, new Variant(0L));
        if (compare != null)
        {
            compare.DisplayName = "Holds when it";
            Choices(compare, Comparisons);
        }

        PropertyInfo? value = m_transitionRows.AddElementField(Conditions, "value",
            PropertyKind.Float, new Variant(1.0));
        if (value != null)
        {
            value.DisplayName = "Value";
            value.Description = "What it is compared with (on and off: 1 and 0)";
        }

        m_transitionRows.SetOnDescribe(DescribeTransitionRow);
    }

    private void DescribeTransitionRow(string path, PropertyInfo info)
    {
        if (path == "exitTime")
        {
            info.Visible = m_transitionRows!.GetValue("exit", 0).AsBool;
            return;
        }

        int condition = ElementOf(path, Conditions);
        if (condition < 0)
        {
            return;
        }

        if (LastSegment(path) == "parameter")
        {
            info.Choices.Clear();
            for (int p = 0; p < m_doc.Params.Count; p++)
            {
                info.AddChoice(m_doc.Params[p].Name, p);
            }

            return;
        }

        if (!Toolkit.ParentPropertyPath(path).SequenceEqual(Conditions))
        {
            return;
        }

        // Closed, a condition reads as what it says ("Speed is above 0.5").
        int parameter = (int)m_transitionRows!
            .GetValue(Toolkit.JoinPropertyPath(path, "parameter"), 0).AsInt;
        long op = m_transitionRows.GetValue(Toolkit.JoinPropertyPath(path, "compare"), 0).AsInt;
        double value = m_transitionRows.GetValue(Toolkit.JoinPropertyPath(path, "value"), 0)
            .AsFloat;

        info.DisplayName = string.Create(CultureInfo.InvariantCulture,
            $"Condition {condition + 1}");

        string named = m_doc.HasParam(parameter) ? m_doc.Params[parameter].Name : "Nothing";
        info.Summary = string.Create(CultureInfo.InvariantCulture,
            $"{named} {Comparisons[(int)System.Math.Clamp(op, 0, 5)]} {value}");
    }

    private void BuildLiveRows()
    {
        // Made again whenever the parameters change: a row a parameter, by its type.
        int count = m_doc.Params.Count;
        if ((count == m_liveCount) && (m_liveRows != null))
        {
            return;
        }

        m_liveCount = count;

        // The grid lets the old rows go before they do.
        ClearSections();
        m_liveRows = new PropertyBag();

        while (m_live.Count > count)
        {
            m_live.RemoveAt(m_live.Count - 1);
        }

        while (m_live.Count < count)
        {
            m_live.Add(0.0);
        }

        for (int p = 0; p < count; p++)
        {
            GraphParam param = m_doc.Params[p];
            int type = param.Type;
            m_live[p] = (type == 0) ? param.FloatValue
                : (type == 1) ? param.IntValue
                : ((type == 2) && param.BoolValue) ? 1.0 : 0.0;

            string path = string.Create(CultureInfo.InvariantCulture, $"p{p}");
            PropertyKind kind = (type == 0) ? PropertyKind.Float
                : (type == 1) ? PropertyKind.Integer : PropertyKind.Bool;
            Variant value = (type == 0) ? new Variant(m_live[p])
                : (type == 1) ? new Variant((long)m_live[p]) : new Variant(m_live[p] != 0.0);

            PropertyInfo info = m_liveRows.Add(path, kind, value);
            info.DisplayName = (type == 3)
                ? string.Create(CultureInfo.InvariantCulture, $"Fire {param.Name}")
                : param.Name;
            info.Description = (type == 3)
                ? "Ticked, the trigger fires once in the preview"
                : "Its value in the preview: this page's alone, never the graph's";
            if (type == 0)
            {
                info.Step = 0.05;
            }
        }

        m_liveRows.SetOnCommit(commit =>
        {
            if (commit.After.Count > 0)
            {
                LiveCommitted(commit.Path, commit.After[0]);
            }
        });

        m_liveRows.PropertiesChanged();
        ShowSections();
    }

    private void ShowSections()
    {
        ClearSections();
        switch (m_chosen.Kind)
        {
            case GraphChoiceKind.Layer:
                AddSection("layer", "Layer", m_layerRows!);
                break;

            case GraphChoiceKind.Parameter:
                AddSection("parameter", "Parameter", m_parameterRows!);
                break;

            case GraphChoiceKind.State:
                AddSection("state", "State", m_stateRows!);
                break;

            case GraphChoiceKind.Transition:
                AddSection("transition", "Transition", m_transitionRows!);
                break;

            default:
                break;
        }

        if (m_liveRows != null)
        {
            AddSection("preview", "Preview parameters", m_liveRows);
        }
    }

    private void ShowRows()
    {
        GraphLayer? layer = m_doc.Layer(m_layer);
        if (layer == null)
        {
            return;
        }

        switch (m_chosen.Kind)
        {
            case GraphChoiceKind.Layer:
                m_layerRows!.SetValue("name", 0, new Variant(layer.Name));
                m_layerRows.SetValue("blend", 0, new Variant((long)layer.BlendMode));
                m_layerRows.SetValue("weight", 0, new Variant((double)layer.Weight));
                m_layerRows.SetValue("start", 0, new Variant((long)layer.DefaultState));
                m_layerRows.PropertiesChanged();
                break;

            case GraphChoiceKind.Parameter:
                ShowParameterRows();
                break;

            case GraphChoiceKind.State:
                ShowStateRows();
                break;

            case GraphChoiceKind.Transition:
                ShowTransitionRows(layer);
                break;

            default:
                break;
        }
    }

    private void ShowParameterRows()
    {
        if (!m_doc.HasParam(m_chosen.Index))
        {
            return;
        }

        GraphParam param = m_doc.Params[m_chosen.Index];
        m_parameterRows!.SetValue("name", 0, new Variant(param.Name));
        m_parameterRows.SetValue("type", 0, new Variant((long)param.Type));
        m_parameterRows.SetValue("float", 0, new Variant((double)param.FloatValue));
        m_parameterRows.SetValue("int", 0, new Variant((long)param.IntValue));
        m_parameterRows.SetValue("bool", 0, new Variant(param.BoolValue));
        m_parameterRows.PropertiesChanged();
    }

    private void ShowStateRows()
    {
        GraphStateData? state = m_doc.State(m_layer, m_chosen.Index);
        if (state == null)
        {
            return;
        }

        state.NormalizeEntries();
        m_stateRows!.SetValue("name", 0, new Variant(state.Name));
        m_stateRows.SetValue("speed", 0, new Variant((double)state.Speed));
        m_stateRows.SetValue("loop", 0, new Variant(state.Loop));
        m_stateRows.SetValue("kind", 0, new Variant((long)state.NodeKind));
        m_stateRows.SetValue("clip", 0, new Variant(GuidText(state.ClipRef)));
        m_stateRows.SetValue("driver", 0, new Variant((long)state.ParamIndex));
        m_stateRows.SetValue("driverX", 0, new Variant((long)state.ParamIndexX));
        m_stateRows.SetValue("driverY", 0, new Variant((long)state.ParamIndexY));
        m_stateRows.ResizeList(Entries, 0, state.EntryClips.Count);
        for (int e = 0; e < state.EntryClips.Count; e++)
        {
            m_stateRows.SetValue(
                string.Create(CultureInfo.InvariantCulture, $"{Entries}.{e}.clip"), 0,
                new Variant(GuidText(state.EntryClips[e])));
            m_stateRows.SetValue(
                string.Create(CultureInfo.InvariantCulture, $"{Entries}.{e}.threshold"), 0,
                new Variant((double)state.EntryThresholds[e]));
            m_stateRows.SetValue(
                string.Create(CultureInfo.InvariantCulture, $"{Entries}.{e}.x"), 0,
                new Variant((double)state.EntryPositions[e].X));
            m_stateRows.SetValue(
                string.Create(CultureInfo.InvariantCulture, $"{Entries}.{e}.y"), 0,
                new Variant((double)state.EntryPositions[e].Y));
        }

        m_stateRows.PropertiesChanged();
    }

    private void ShowTransitionRows(GraphLayer layer)
    {
        GraphTransition? transition = m_doc.Transition(m_layer, m_chosen.Index);
        if (transition == null)
        {
            return;
        }

        m_transitionRows!.SetValue("from", 0, new Variant(StateName(layer, transition.Src)));
        m_transitionRows.SetValue("to", 0, new Variant(StateName(layer, transition.Dst)));
        m_transitionRows.SetValue("duration", 0, new Variant((double)transition.Duration));
        m_transitionRows.SetValue("exit", 0, new Variant(transition.HasExitTime));
        m_transitionRows.SetValue("exitTime", 0, new Variant((double)transition.ExitTime));
        m_transitionRows.SetValue("priority", 0, new Variant((long)transition.Priority));
        m_transitionRows.SetValue("interruptible", 0, new Variant(transition.Interruptible));
        m_transitionRows.ResizeList(Conditions, 0, transition.Conditions.Count);
        for (int c = 0; c < transition.Conditions.Count; c++)
        {
            GraphCondition condition = transition.Conditions[c];
            m_transitionRows.SetValue(
                string.Create(CultureInfo.InvariantCulture, $"{Conditions}.{c}.parameter"), 0,
                new Variant((long)condition.ParamIndex));
            m_transitionRows.SetValue(
                string.Create(CultureInfo.InvariantCulture, $"{Conditions}.{c}.compare"), 0,
                new Variant((long)condition.Op));
            m_transitionRows.SetValue(
                string.Create(CultureInfo.InvariantCulture, $"{Conditions}.{c}.value"), 0,
                new Variant((double)condition.Threshold));
        }

        m_transitionRows.PropertiesChanged();
    }

    private void ShowFacts()
    {
        int states = 0;
        int transitions = 0;
        foreach (GraphLayer layer in m_doc.Layers)
        {
            states += layer.States.Count;
            transitions += layer.Transitions.Count;
        }

        SetFact("Layers", m_doc.Layers.Count.ToString(CultureInfo.InvariantCulture));
        SetFact("States", states.ToString(CultureInfo.InvariantCulture));
        SetFact("Transitions", transitions.ToString(CultureInfo.InvariantCulture));
        SetFact("Parameters", m_doc.Params.Count.ToString(CultureInfo.InvariantCulture));
    }

    private void Committed(PropertyBag rows, string path, Variant value)
    {
        if (Graph == null)
        {
            return;
        }

        int l = m_layer;
        int at = System.Math.Max(m_chosen.Index, 0);
        string text = value.AsString;
        long number = value.AsInt;
        double real = value.AsFloat;
        bool on = value.AsBool;

        if (ReferenceEquals(rows, m_layerRows))
        {
            Edit("edit_animgraph_layer", doc =>
            {
                GraphLayer layer = doc.Layers[l];
                if (path == "name")
                {
                    layer.Name = text;
                }
                else if (path == "blend")
                {
                    layer.BlendMode = (byte)System.Math.Clamp(number, 0, 1);
                }
                else if (path == "weight")
                {
                    layer.Weight = (float)System.Math.Clamp(real, 0.0, 1.0);
                }
                else if (path == "start")
                {
                    layer.DefaultState =
                        (int)System.Math.Clamp(number, 0, layer.States.Count - 1);
                }
            });

            return;
        }

        if (ReferenceEquals(rows, m_parameterRows))
        {
            if (!m_doc.HasParam(at))
            {
                return;
            }

            Edit("edit_animgraph_parameter", doc =>
            {
                GraphParam param = doc.Params[at];
                if (path == "name")
                {
                    param.Name = text;
                }
                else if (path == "type")
                {
                    param.Type = (byte)System.Math.Clamp(number, 0, 3);
                }
                else if (path == "float")
                {
                    param.FloatValue = (float)real;
                }
                else if (path == "int")
                {
                    param.IntValue = (int)number;
                }
                else if (path == "bool")
                {
                    param.BoolValue = on;
                }
            });

            return;
        }

        if (ReferenceEquals(rows, m_stateRows))
        {
            CommitState(path, l, at, text, number, real, on);
            return;
        }

        if (ReferenceEquals(rows, m_transitionRows))
        {
            CommitTransition(path, l, at, number, real, on);
        }
    }

    private void CommitState(string path, int l, int at, string text, long number, double real,
        bool on)
    {
        if (m_doc.State(l, at) == null)
        {
            return;
        }

        Guid id = GuidOf(text);
        int entry = ElementOf(path, Entries);
        string field = LastSegment(path);
        Edit("edit_animgraph_state", doc =>
        {
            GraphStateData state = doc.Layers[l].States[at];
            if (entry >= 0)
            {
                state.NormalizeEntries();
                if (entry >= state.EntryClips.Count)
                {
                    return;
                }

                if (field == "clip")
                {
                    state.EntryClips[entry] = id;
                }
                else if (field == "threshold")
                {
                    state.EntryThresholds[entry] = (float)real;
                }
                else if (field == "x")
                {
                    state.EntryPositions[entry] =
                        new Float2((float)real, state.EntryPositions[entry].Y);
                }
                else if (field == "y")
                {
                    state.EntryPositions[entry] =
                        new Float2(state.EntryPositions[entry].X, (float)real);
                }

                return;
            }

            if (path == "name")
            {
                state.Name = text;
            }
            else if (path == "speed")
            {
                state.Speed = (float)real;
            }
            else if (path == "loop")
            {
                state.Loop = on;
            }
            else if (path == "kind")
            {
                state.NodeKind = (byte)System.Math.Clamp(number, 0, 2);
            }
            else if (path == "clip")
            {
                state.ClipRef = id;
            }
            else if (path == "driver")
            {
                state.ParamIndex = (int)number;
            }
            else if (path == "driverX")
            {
                state.ParamIndexX = (int)number;
            }
            else if (path == "driverY")
            {
                state.ParamIndexY = (int)number;
            }
        });
    }

    private void CommitTransition(string path, int l, int at, long number, double real, bool on)
    {
        if (m_doc.Transition(l, at) == null)
        {
            return;
        }

        int condition = ElementOf(path, Conditions);
        string field = LastSegment(path);
        Edit("edit_animgraph_transition", doc =>
        {
            GraphTransition transition = doc.Layers[l].Transitions[at];
            if (condition >= 0)
            {
                if (condition >= transition.Conditions.Count)
                {
                    return;
                }

                GraphCondition changed = transition.Conditions[condition];
                if (field == "parameter")
                {
                    changed.ParamIndex = (int)number;
                }
                else if (field == "compare")
                {
                    changed.Op = (byte)System.Math.Clamp(number, 0, 5);
                }
                else if (field == "value")
                {
                    changed.Threshold = (float)real;
                }

                return;
            }

            if (path == "duration")
            {
                transition.Duration = (float)System.Math.Max(real, 0.0);
            }
            else if (path == "exit")
            {
                transition.HasExitTime = on;
            }
            else if (path == "exitTime")
            {
                transition.ExitTime = (float)System.Math.Clamp(real, 0.0, 1.0);
            }
            else if (path == "priority")
            {
                transition.Priority = (int)number;
            }
            else if (path == "interruptible")
            {
                transition.Interruptible = on;
            }
        });
    }

    private void ListEdited(PropertyBag rows, string path, ListEdit edit)
    {
        int l = m_layer;
        int at = System.Math.Max(m_chosen.Index, 0);
        bool insert = edit.Kind == ListEdit.ListOp.Insert;
        int index = edit.Index;

        if (ReferenceEquals(rows, m_stateRows) && (path == Entries)
            && (m_doc.State(l, at) != null))
        {
            if (!insert && (edit.Kind != ListEdit.ListOp.Remove))
            {
                return;
            }

            Edit("edit_animgraph_state", doc =>
            {
                GraphStateData state = doc.Layers[l].States[at];
                state.NormalizeEntries();
                if (insert)
                {
                    // After the last, a step past it.
                    float threshold = (state.EntryThresholds.Count == 0)
                        ? 0.0f
                        : state.EntryThresholds[^1] + 1.0f;
                    state.AddEntry();
                    state.EntryThresholds[state.EntryThresholds.Count - 1] = threshold;
                }
                else
                {
                    _ = state.RemoveEntry(index);
                }
            });
        }
        else if (ReferenceEquals(rows, m_transitionRows) && (path == Conditions)
            && (m_doc.Transition(l, at) != null))
        {
            if (!insert && (edit.Kind != ListEdit.ListOp.Remove))
            {
                return;
            }

            Edit("edit_animgraph_transition", doc =>
            {
                List<GraphCondition> conditions = doc.Layers[l].Transitions[at].Conditions;
                if (insert)
                {
                    conditions.Add(new GraphCondition
                    {
                        ParamIndex = 0,
                        Threshold = 1.0f,
                    });
                }
                else if ((index >= 0) && (index < conditions.Count))
                {
                    conditions.RemoveAt(index);
                }
            });
        }

        // The list as the graph holds it (a move, which these lists do not offer, goes back).
        ShowRows();
    }

    private void LiveCommitted(string path, Variant value)
    {
        if (!path.StartsWith('p'))
        {
            return;
        }

        if (!int.TryParse(path[1..], CultureInfo.InvariantCulture, out int p) || (p < 0)
            || !m_doc.HasParam(p))
        {
            return;
        }

        int type = m_doc.Params[p].Type;
        if (type == 3)
        {
            if (value.AsBool)
            {
                SetLive(p, 1.0);
            }

            // Ready to fire again.
            m_liveRows!.SetValue(path, 0, new Variant(false));
            return;
        }

        SetLive(p, (type == 2) ? (value.AsBool ? 1.0 : 0.0)
            : (type == 1) ? value.AsInt : value.AsFloat);
    }

    /// `mutate` over the graph as nested objects: one undo step of the whole asset.
    private void Edit(string typeId, System.Action<GraphDocument> mutate) =>
        EditWhole(typeId,
            edited => AnimationGraphEdits.Edit((AnimationGraphAsset)edited, mutate));

    // === The lists and the view ===

    private void ShowLists()
    {
        m_showing = true;
        m_layerModel.Clear();
        foreach (GraphLayer layer in m_doc.Layers)
        {
            int node = m_layerModel.AddNode(TreeModel.Root,
                (layer.Name.Length != 0) ? layer.Name : "Layer");
            m_layerModel.SetIcon(node, "Editor/Icons/layers.svg");
        }

        m_parameterModel.Clear();
        foreach (GraphParam param in m_doc.Params)
        {
            _ = m_parameterModel.AddNode(TreeModel.Root, string.Create(
                CultureInfo.InvariantCulture,
                $"{param.Name}   {ParameterTypes[System.Math.Min((int)param.Type, 3)]}"));
        }

        m_layerTree?.SetSelectedIds([(ItemId)m_layer]);

        if (m_parameterTree != null)
        {
            if (m_chosen.Kind == GraphChoiceKind.Parameter)
            {
                m_parameterTree.SetSelectedIds([(ItemId)m_chosen.Index]);
            }
            else
            {
                m_parameterTree.SetSelectedIds([]);
            }
        }

        m_showing = false;
    }

    private void FollowView()
    {
        if (m_showing || (m_view == null))
        {
            return;
        }

        IReadOnlyList<GraphId> nodes = m_view.SelectedNodes;
        IReadOnlyList<GraphId> links = m_view.SelectedLinks;
        if ((nodes.Count == 1) && (links.Count == 0) && (m_states.StateOf(nodes[0]) >= 0))
        {
            Choose(new GraphChoice(GraphChoiceKind.State, m_states.StateOf(nodes[0])));
        }
        else if ((links.Count == 1) && (nodes.Count == 0)
            && (m_states.TransitionOf(links[0]) >= 0))
        {
            Choose(new GraphChoice(GraphChoiceKind.Transition, m_states.TransitionOf(links[0])));
        }
        else if ((nodes.Count == 0) && (links.Count == 0))
        {
            Choose(new GraphChoice(GraphChoiceKind.Layer, m_layer));
        }
    }

    // === The preview ===

    private void LoadPreviewPref()
    {
        if (m_rig == null)
        {
            return;
        }

        Guid skeleton = Guid.Empty;
        Guid mesh = Guid.Empty;
        if (GraphPreviewPrefs.Load(Context.ProjectEditorSettings, InstanceId, ref skeleton,
            ref mesh))
        {
            m_rig.SetSkeleton(skeleton);
            m_rig.SetMesh(mesh);
            return;
        }

        // Never shown before: on the skeleton its first clip's import names.
        skeleton = Guid.Empty;
        foreach (GraphLayer layer in m_doc.Layers)
        {
            foreach (GraphStateData state in layer.States)
            {
                if (skeleton == Guid.Empty)
                {
                    skeleton = SkeletonOf(state.ClipRef);
                }

                foreach (Guid entry in state.EntryClips)
                {
                    if (skeleton == Guid.Empty)
                    {
                        skeleton = SkeletonOf(entry);
                    }
                }
            }
        }

        m_rig.SetSkeleton(skeleton);
        m_rig.SetMesh(Guid.Empty);
    }

    private void SavePreviewPref()
    {
        if ((m_rig != null) && GraphPreviewPrefs.Save(Context.ProjectEditorSettings, InstanceId,
            m_rig.SkeletonId, m_rig.MeshId))
        {
            Context.RequestProjectEditorSettingsSave();
        }
    }

    // The skeleton a clip's import names (empty: none, or no such clip).
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads a clip asset's fields by reflection; the editor is not trimmed.")]
    private Guid SkeletonOf(Guid clip)
    {
        Instance? instance = (clip != Guid.Empty)
            ? Context.Project?.SourceDb.GetInstance(clip)
            : null;
        return (instance?.ReadObject() is AnimationClipAsset asset) ? asset.Skeleton : Guid.Empty;
    }

    private void RebuildPlayer()
    {
        // Let go in order: the player borrows the graph and the skeleton.
        m_player = null;
        m_graph = null;
        m_playerSkeleton = m_rig?.CookedSkeleton;
        m_lit = 0;

        AnimationGraphAsset? asset = Graph;
        if ((asset == null) || (Context.Resources == null) || (m_playerSkeleton == null)
            || (m_playerSkeleton.BoneCount <= 0))
        {
            return;
        }

        m_graph = new AnimationGraph();

        // The clips bound by their guids, as the game binds them.
        asset.Source.BuildInto(Context.Resources, m_graph);
        if (m_graph.Layers.Count == 0)
        {
            return;
        }

        m_player = new AnimationGraphPlayer(m_graph, m_playerSkeleton);
        ApplyLive();
    }

    private void ApplyLive()
    {
        if (m_player == null)
        {
            return;
        }

        for (int p = 0; (p < m_live.Count) && (p < m_doc.Params.Count); p++)
        {
            int type = m_doc.Params[p].Type;
            if (type == 0)
            {
                m_player.SetFloat(p, (float)m_live[p]);
            }
            else if (type == 1)
            {
                m_player.SetInt(p, (int)m_live[p]);
            }
            else if (type == 2)
            {
                m_player.SetBool(p, m_live[p] != 0.0);
            }
        }
    }

    private void Pose(float dt)
    {
        if (m_rig == null)
        {
            return;
        }

        if (m_rebuild || !ReferenceEquals(m_rig.CookedSkeleton, m_playerSkeleton))
        {
            m_rebuild = false;
            RebuildPlayer();
        }

        if (m_pane != null)
        {
            if (m_rig.CookedSkeleton == null)
            {
                m_pane.ShowEmpty("No skeleton to play it on",
                    "Pick the skeleton its clips belong to on the preview's bar.");
            }
            else
            {
                m_pane.Show();
            }
        }

        if (m_player == null)
        {
            m_rig.Show([], Float4x4.Identity());
            return;
        }

        if (m_playing)
        {
            m_player.Update(dt);
        }

        // Its root motion read every frame, so it never piles up; applied while it travels, and
        // back to the middle once it has gone a few metres.
        RootMotionDelta moved = m_player.ConsumeRootMotion();
        if (m_travel)
        {
            m_travelPosition += RotateVector(
                Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f), m_travelYaw),
                moved.Translation);
            m_travelYaw += moved.Yaw;
            if (Length(new Float3(m_travelPosition.X, 0.0f, m_travelPosition.Z)) > 6.0f)
            {
                m_travelPosition = new Float3(0.0f, 0.0f, 0.0f);
            }
        }

        Float4x4 placement = new Transform(m_travelPosition,
            Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f), m_travelYaw),
            new Float3(1.0f, 1.0f, 1.0f)).ToMatrix();
        m_rig.Show(m_player.GetLocalPoses(), placement);

        // The state it plays lit on the graph.
        int layers = m_graph!.Layers.Count;
        int current = m_player.GetCurrentStateIndex(System.Math.Min(m_layer, layers - 1));
        GraphId lit = (current >= 0) ? m_states.StateId(current) : 0;
        if ((lit != m_lit) && (m_view != null))
        {
            m_lit = lit;
            m_view.SetHighlightedNodes((lit != 0) ? [m_lit] : []);
        }
    }

    private void ShowTransport()
    {
        if (m_state == null)
        {
            return;
        }

        string text;
        if (m_player == null)
        {
            text = ((m_rig != null) && (m_rig.CookedSkeleton == null))
                ? "No skeleton"
                : "Not cooked yet";
        }
        else
        {
            int layers = m_graph!.Layers.Count;
            int layer = System.Math.Min(m_layer, layers - 1);
            int current = m_player.GetCurrentStateIndex(layer);
            GraphStateData? state = m_doc.State(m_layer, current);
            text = (state != null) ? state.Name : "No state";
            if (m_player.IsTransitioning(layer))
            {
                text += " (blending in)";
            }
        }

        if (m_state.Text != text)
        {
            m_state.Text = text;
        }

        if (m_playing)
        {
            m_state.AddClass("playing");
            m_state.RemoveClass("paused");
        }
        else
        {
            m_state.AddClass("paused");
            m_state.RemoveClass("playing");
        }
    }

    private void FramePreview()
    {
        if ((m_rig != null) && m_rig.Frame())
        {
            return;
        }

        if (m_pane?.Viewport != null)
        {
            m_pane.Viewport.Camera.Position = new Float3(0.0f, 1.4f, 3.2f);
            m_pane.Viewport.Camera.LookAt(new Float3(0.0f, 0.9f, 0.0f));
        }
    }

    private void ReadDoc()
    {
        AnimationGraphAsset? graph = Graph;
        if (graph != null)
        {
            m_doc.Load(graph.Source);
        }
        else
        {
            m_doc.Clear();
        }
    }

    // What a clip's guid is called (its asset's name).
    private string ClipName(Guid id)
    {
        Instance? instance = Context.Project?.SourceDb.GetInstance(id);
        return (instance != null) ? instance.Name : "A missing clip";
    }
}
