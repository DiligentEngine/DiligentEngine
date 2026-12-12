using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Animation;
using Diligent.Animation.Pipeline;
using Diligent.Animation.Resource;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Pipeline.Core;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using GraphId = System.UInt64;
using GraphStateData = Diligent.Animation.Pipeline.GraphState;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Animation.Tests;

/// The animation graph page over its markup (Data/Editor/AnimationGraphPage.xml) and a scratch
/// project, without a host (no preview): the layers and parameters as lists, the chosen layer on the
/// graph view, the grid showing what is chosen (a layer, a parameter, a state, a transition) with
/// each row where what it is uses it, each edit one undo step; a parameter added by its type and
/// removed, a layer added and removed; the preview's parameters a section of the page's own, never
/// the graph's. And the graph's data as the page writes it: the seed, the nested edit model over the
/// flat source and its structural edits, the layout squared to the states, the asset's round trip
/// through the serializer its undo snapshots ride, and the creator.
public class GraphPageTests
{
    [Fact]
    public void TheDefaultSeedIsOneLayerWithAnIdleDefaultAndASpeedParam()
    {
        AnimationGraphAsset asset = new AnimationGraphAsset();
        AnimationCreators.SeedDefaultGraph(asset);

        AnimationGraphSource s = asset.Source;
        Assert.Single(s.ParamName);
        Assert.Equal("Speed", s.ParamName[0]);
        Assert.Equal(0, s.ParamType[0]);
        Assert.Single(s.LayerName);
        Assert.Equal("Base", s.LayerName[0]);
        Assert.Single(s.StateName);
        Assert.Equal("Idle", s.StateName[0]);
        Assert.Equal(0, s.StateNodeKind[0]);
        Assert.Equal(0, s.LayerDefaultState[0]);
        Assert.Empty(s.TransitionSource);
        Assert.Single(asset.LayerLayouts);
        Assert.Single(asset.LayerLayouts[0].StatePositions);
        Assert.Equal(40.0f, asset.LayerLayouts[0].AnyStatePosition.Y);
    }

    [Fact]
    public void TheDocumentRoundTripsTheFlatSourceWithBlendTreesAndTransitions()
    {
        AnimationPipeline.RegisterAll();

        AnimationGraphAsset a = new AnimationGraphAsset();
        AnimationCreators.SeedDefaultGraph(a);

        GraphDocument doc = new GraphDocument();
        doc.Load(a.Source);
        Assert.Single(doc.Params);
        Assert.Single(doc.Layers);
        Assert.Single(doc.Layers[0].States);

        GraphLayer layer = doc.Layers[0];
        GraphStateData run = layer.AddState("Run", 1);
        run.ParamIndex = 0;
        run.EntryClips.Add(new Guid(0xAB, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x12));
        run.EntryThresholds.Add(0.5f);

        GraphTransition t = layer.AddTransition(0, 1);
        t.Duration = 0.15f;
        t.Conditions.Add(new GraphCondition
        {
            ParamIndex = 0,

            // Greater.
            Op = 2,
            Threshold = 0.1f,
        });

        layer.MaskWeights.Add(1.0f);
        layer.MaskWeights.Add(0.5f);
        doc.AddLayer("Upper").Weight = 0.5f;
        doc.Store(a.Source);
        AnimationGraphEdits.SquareLayout(a, doc);
        a.LayerLayouts[0].StatePositions[1] = new Float2(420.0f, 200.0f);
        a.LayerLayouts[0].AnyStatePosition = new Float2(25.0f, 75.0f);

        // The flat runs are laid out in order.
        AnimationGraphSource s = a.Source;
        Assert.Equal(0u, s.LayerStateStart[0]);
        Assert.Equal(2u, s.LayerStateCount[0]);
        Assert.Equal(2u, s.LayerStateStart[1]);
        Assert.Equal(0u, s.LayerStateCount[1]);
        Assert.Equal(0u, s.LayerMaskStart[0]);
        Assert.Equal(2u, s.LayerMaskCount[0]);
        Assert.Equal(2, s.MaskWeight.Count);
        Assert.Equal(0u, s.StateEntryStart[1]);
        Assert.Equal(1u, s.StateEntryCount[1]);
        Assert.Equal(0u, s.TransitionConditionStart[0]);
        Assert.Equal(1u, s.TransitionConditionCount[0]);

        // Through the serializer, the undo blob path, and back into a fresh model.
        AnimationGraphAsset b = new AnimationGraphAsset();
        RoundTrip(a, b);

        GraphDocument back = new GraphDocument();
        back.Load(b.Source);
        Assert.Equal(2, back.Layers.Count);

        GraphLayer l = back.Layers[0];
        Assert.Equal(2, l.States.Count);
        Assert.Equal("Run", l.States[1].Name);
        Assert.Equal(1, l.States[1].NodeKind);
        Assert.Equal(0, l.States[1].ParamIndex);
        Assert.Single(l.States[1].EntryClips);
        Assert.Equal(run.EntryClips[0], l.States[1].EntryClips[0]);
        Assert.True(System.Math.Abs(l.States[1].EntryThresholds[0] - 0.5f) < 1e-6f);
        Assert.Single(l.Transitions);
        Assert.Equal(0, l.Transitions[0].Src);
        Assert.Equal(1, l.Transitions[0].Dst);
        Assert.True(System.Math.Abs(l.Transitions[0].Duration - 0.15f) < 1e-6f);
        Assert.Single(l.Transitions[0].Conditions);
        Assert.Equal(2, l.Transitions[0].Conditions[0].Op);
        Assert.True(System.Math.Abs(l.Transitions[0].Conditions[0].Threshold - 0.1f) < 1e-6f);
        Assert.Equal(2, l.MaskWeights.Count);
        Assert.Equal(0.5f, l.MaskWeights[1]);
        Assert.Equal("Upper", back.Layers[1].Name);
        Assert.Equal(0.5f, back.Layers[1].Weight);
        Assert.Equal(2, b.LayerLayouts.Count);
        Assert.Equal(420.0f, b.LayerLayouts[0].StatePositions[1].X);
        Assert.Equal(75.0f, b.LayerLayouts[0].AnyStatePosition.Y);
    }

    [Fact]
    public void DeletingAStateRepointsTransitionsAndTheDefault()
    {
        GraphDocument doc = new GraphDocument();
        GraphLayer layer = doc.AddLayer("Base");
        _ = layer.AddState("Idle", 0);
        _ = layer.AddState("Walk", 0);
        _ = layer.AddState("Run", 0);
        layer.DefaultState = 2;

        // Any to walk, idle to walk, walk to run, idle to run.
        _ = layer.AddTransition(-1, 1);
        _ = layer.AddTransition(0, 1);
        _ = layer.AddTransition(1, 2);
        _ = layer.AddTransition(0, 2);

        Assert.False(layer.DeleteState(5));
        Assert.True(layer.DeleteState(1));
        Assert.Equal(2, layer.States.Count);
        Assert.Equal("Run", layer.States[1].Name);

        // Everything touching Walk went; the rest slid down; the default followed Run.
        Assert.Single(layer.Transitions);
        Assert.Equal(0, layer.Transitions[0].Src);
        Assert.Equal(1, layer.Transitions[0].Dst);
        Assert.Equal(1, layer.DefaultState);
        Assert.True(layer.DeleteState(1));
        Assert.Equal(0, layer.DefaultState);
        Assert.Empty(layer.Transitions);
        Assert.Equal("Any State", layer.StateLabel(-1));
        Assert.Equal("?", layer.StateLabel(9));
    }

    [Fact]
    public void RemovingAParameterRemapsEveryReference()
    {
        GraphDocument doc = new GraphDocument();
        _ = doc.AddParam("Speed", 0);
        _ = doc.AddParam("Jump", 3);
        _ = doc.AddParam("Dir", 0);

        GraphLayer layer = doc.AddLayer("Base");
        GraphStateData blend = layer.AddState("Move", 2);
        blend.ParamIndexX = 0;
        blend.ParamIndexY = 2;

        GraphStateData one = layer.AddState("Turn", 1);
        one.ParamIndex = 1;

        GraphTransition t = layer.AddTransition(0, 1);
        for (int i = 0; i < 3; i++)
        {
            t.Conditions.Add(new GraphCondition { ParamIndex = i });
        }

        Assert.False(doc.RemoveParam(3));
        Assert.True(doc.RemoveParam(1));
        Assert.Equal(2, doc.Params.Count);
        Assert.Equal("Dir", doc.Params[1].Name);
        Assert.Equal(0, blend.ParamIndexX);
        Assert.Equal(1, blend.ParamIndexY);
        Assert.Equal(-1, one.ParamIndex);
        Assert.Equal(2, t.Conditions.Count);
        Assert.Equal(0, t.Conditions[0].ParamIndex);
        Assert.Equal(1, t.Conditions[1].ParamIndex);

        // The last layer never goes.
        Assert.False(doc.RemoveLayer(0));
        _ = doc.AddLayer("Extra");
        Assert.True(doc.RemoveLayer(1));
        Assert.Single(doc.Layers);
    }

    [Fact]
    public void LayoutsFollowTheModelAndNewStatesLandOnAGrid()
    {
        AnimationGraphAsset asset = new AnimationGraphAsset();
        GraphDocument doc = new GraphDocument();
        GraphLayer layer = doc.AddLayer("Base");
        for (int i = 0; i < 7; i++)
        {
            _ = layer.AddState(string.Create(CultureInfo.InvariantCulture, $"S{i}"), 0);
        }

        _ = doc.AddLayer("Upper");
        AnimationGraphEdits.SquareLayout(asset, doc);
        Assert.Equal(2, asset.LayerLayouts.Count);
        Assert.Equal(7, asset.LayerLayouts[0].StatePositions.Count);

        // Five per row, then the next row down.
        Assert.Equal(new Float2(240.0f, 90.0f), asset.LayerLayouts[0].StatePositions[0]);
        Assert.Equal(new Float2(440.0f, 90.0f), asset.LayerLayouts[0].StatePositions[1]);
        Assert.Equal(new Float2(240.0f, 200.0f), asset.LayerLayouts[0].StatePositions[5]);
        Assert.Empty(asset.LayerLayouts[1].StatePositions);

        // Removing trims; the kept positions stay put.
        asset.LayerLayouts[0].StatePositions[0] = new Float2(1.0f, 2.0f);
        Assert.True(layer.DeleteState(6));
        Assert.True(doc.RemoveLayer(1));
        AnimationGraphEdits.SquareLayout(asset, doc);
        Assert.Single(asset.LayerLayouts);
        Assert.Equal(6, asset.LayerLayouts[0].StatePositions.Count);
        Assert.Equal(new Float2(1.0f, 2.0f), asset.LayerLayouts[0].StatePositions[0]);
    }

    [Fact]
    public void TheCreatorRoundTripsThroughARealProject()
    {
        AnimationPipeline.RegisterAll();

        const string Dir = "scratch_editor_graph_creator_test";
        _ = FileSystem.RemoveDirectoryRecursive(Dir);
        try
        {
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            try
            {
                AssetCreator creator = Creator();
                Assert.Null(creator.Create(null, null, string.Empty));

                Instance? instance = creator.Create(null, project.SourceDb.RootGroup,
                    string.Empty);
                Assert.NotNull(instance);
                Assert.Equal("Animation/AnimationGraph", instance.GetPath());
                Assert.True(AssetTypeNames.Matches(instance.TypeName, "AnimationGraphAsset"));

                AnimationGraphAsset? readBack = instance.ReadObject() as AnimationGraphAsset;
                Assert.NotNull(readBack);
                Assert.Single(readBack.Source.LayerName);
                Assert.Single(readBack.LayerLayouts);

                GraphDocument doc = new GraphDocument();
                doc.Load(readBack.Source);
                Assert.Single(doc.Layers[0].States);
                Assert.Equal("Idle", doc.Layers[0].States[0].Name);
            }
            finally
            {
                project.Dispose();
            }
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }

    // === The page ===

    [Fact]
    public void TheLayersAndParametersAsListsTheChosenLayerOnTheViewALayersRows()
    {
        using Bed bed = new Bed();
        Assert.Equal("Base", bed.Page.LayerList());
        Assert.Equal("Speed  Float", bed.Page.ParameterList());
        Assert.Equal("2", bed.Page.Fact("States"));
        Assert.Equal(GraphChoiceKind.Layer, bed.Page.Chosen.Kind);

        List<GraphId> nodes = [];
        bed.Page.States.GetNodes(nodes);

        // Any State, Idle, Run.
        Assert.Equal(3, nodes.Count);

        Assert.Equal("Base", Text(bed.Page.LayerRows!, "name"));

        PropertyInfo? start = Info(bed.Page.LayerRows!, string.Empty, "start");
        Assert.NotNull(start);

        // The layer's states by name.
        Assert.Equal(2, start.Choices.Count);
        Assert.Equal("Run", start.Choices[1].Name);

        Edit(bed.Page.LayerRows!, "start", new Variant(1L));
        Assert.Equal(1, bed.Page.Doc.Layers[0].DefaultState);
        bed.Page.Commands.Undo();
        Assert.Equal(0, bed.Page.Doc.Layers[0].DefaultState);
    }

    [Fact]
    public void AStatesRowsShownWhereWhatItPlaysUsesThemItsEntriesAListOneStepEach()
    {
        using Bed bed = new Bed();
        bed.Page.Choose(new GraphChoice(GraphChoiceKind.State, 1));
        Assert.Equal("Run", Text(bed.Page.StateRows!, "name"));
        Assert.True(Shown(bed.Page.StateRows!, string.Empty, "clip"));
        Assert.False(Shown(bed.Page.StateRows!, string.Empty, "driver"));
        Assert.False(Shown(bed.Page.StateRows!, string.Empty, "entries"));

        // A blend by one parameter: its driver and entries, each at a threshold.
        Edit(bed.Page.StateRows!, "kind", new Variant(1L));
        Assert.Equal(1, bed.Page.Doc.Layers[0].States[1].NodeKind);
        Assert.False(Shown(bed.Page.StateRows!, string.Empty, "clip"));

        PropertyInfo? driver = Info(bed.Page.StateRows!, string.Empty, "driver");
        Assert.NotNull(driver);
        Assert.True(driver.Visible);

        // Nothing, Speed.
        Assert.Equal(2, driver.Choices.Count);
        Assert.Equal("Speed", driver.Choices[1].Name);

        Edit(bed.Page.StateRows!, "driver", new Variant(0L));
        Assert.True(bed.Page.StateRows!.EditList("entries",
            new ListEdit(ListEdit.ListOp.Insert, 0)));
        Assert.True(bed.Page.StateRows.EditList("entries",
            new ListEdit(ListEdit.ListOp.Insert, 1)));

        GraphStateData state = bed.Page.Doc.Layers[0].States[1];
        Assert.Equal(2, state.EntryClips.Count);

        // A step past the last.
        Assert.True(System.Math.Abs(state.EntryThresholds[1] - 1.0f) < 1e-5f);

        Edit(bed.Page.StateRows, "entries.1.threshold", new Variant(4.0));
        Assert.True(System.Math.Abs(
            bed.Page.Doc.Layers[0].States[1].EntryThresholds[1] - 4.0f) < 1e-5f);
        Assert.True(Shown(bed.Page.StateRows, "entries.0", "threshold"));
        Assert.False(Shown(bed.Page.StateRows, "entries.0", "x"));

        for (int i = 0; i < 5; i++)
        {
            bed.Page.Commands.Undo();
        }

        Assert.Equal(0, bed.Page.Doc.Layers[0].States[1].NodeKind);
        Assert.Empty(bed.Page.Doc.Layers[0].States[1].EntryClips);
    }

    [Fact]
    public void ATransitionMadeOnTheViewIsOneStepItsConditionsAListReadAsWhatTheySay()
    {
        using Bed bed = new Bed();
        GraphLinkInfo link = new GraphLinkInfo
        {
            Kind = GraphLinkKind.Nodes,
            FromNode = bed.Page.States.StateId(0),
            ToNode = bed.Page.States.StateId(1),
        };

        Assert.NotEqual(0ul, bed.Page.States.Connect(link));
        Assert.Single(bed.Page.Doc.Layers[0].Transitions);
        Assert.True(bed.Page.Commands.CanUndo);

        bed.Page.Choose(new GraphChoice(GraphChoiceKind.Transition, 0));
        Assert.Equal("Idle", Text(bed.Page.TransitionRows!, "from"));
        Assert.Equal("Run", Text(bed.Page.TransitionRows!, "to"));
        Assert.False(Shown(bed.Page.TransitionRows!, string.Empty, "exitTime"));
        Edit(bed.Page.TransitionRows!, "exit", new Variant(true));
        Assert.True(Shown(bed.Page.TransitionRows!, string.Empty, "exitTime"));
        Assert.True(bed.Page.TransitionRows!.EditList("conditions",
            new ListEdit(ListEdit.ListOp.Insert, 0)));
        Edit(bed.Page.TransitionRows, "conditions.0.compare", new Variant(2L));
        Edit(bed.Page.TransitionRows, "conditions.0.value", new Variant(0.5));

        GraphCondition condition = bed.Page.Doc.Layers[0].Transitions[0].Conditions[0];
        Assert.Equal(0, condition.ParamIndex);
        Assert.Equal(2, condition.Op);
        Assert.True(System.Math.Abs(condition.Threshold - 0.5f) < 1e-5f);

        PropertyInfo? closed = Info(bed.Page.TransitionRows, "conditions", "0");
        Assert.NotNull(closed);
        Assert.Equal("Speed is above 0.5", closed.Summary);

        for (int i = 0; i < 4; i++)
        {
            bed.Page.Commands.Undo();
        }

        Assert.Empty(bed.Page.Doc.Layers[0].Transitions[0].Conditions);

        // The transition itself.
        bed.Page.Commands.Undo();
        Assert.Empty(bed.Page.Doc.Layers[0].Transitions);

        // What was chosen went with it.
        Assert.Equal(GraphChoiceKind.Layer, bed.Page.Chosen.Kind);
    }

    [Fact]
    public void ParametersAddedByTypeAndRemovedLayersAddedAndRemovedThePreviewsParametersItsOwn()
    {
        using Bed bed = new Bed();
        bed.Page.AddParameter(AnimationParameterType.Trigger);
        Assert.Equal("Speed  Float\nTrigger  Trigger", bed.Page.ParameterList());
        Assert.Equal(GraphChoiceKind.Parameter, bed.Page.Chosen.Kind);
        Assert.Equal(1, bed.Page.Chosen.Index);

        // A trigger has no default.
        Assert.False(Shown(bed.Page.ParameterRows!, string.Empty, "float"));

        PropertyInfo? fire = Info(bed.Page.LiveRows!, string.Empty, "p1");
        Assert.NotNull(fire);
        Assert.Equal("Fire Trigger", fire.DisplayName);

        // The preview's values are never the graph's.
        bool canUndo = bed.Page.Commands.CanUndo;
        bool dirty = bed.Page.IsDirty;
        bed.Page.SetLive(0, 0.75);
        Edit(bed.Page.LiveRows!, "p0", new Variant(0.5));
        Assert.Equal(0.0f, bed.Page.Doc.Params[0].FloatValue);
        Assert.Equal(canUndo, bed.Page.Commands.CanUndo);
        Assert.Equal(dirty, bed.Page.IsDirty);

        // The last step was the parameter added.
        bed.Page.Commands.Undo();
        Assert.Equal("Speed  Float", bed.Page.ParameterList());
        bed.Page.Commands.Redo();

        bed.Page.Choose(new GraphChoice(GraphChoiceKind.Parameter, 0));
        Assert.True(bed.Page.RemoveParameter());
        Assert.Equal("Trigger  Trigger", bed.Page.ParameterList());

        // Made again for one parameter.
        Assert.Null(Info(bed.Page.LiveRows!, string.Empty, "p1"));

        bed.Page.AddLayer();
        Assert.Equal("Base\nLayer", bed.Page.LayerList());
        Assert.Equal(1, bed.Page.Layer);
        Assert.True(bed.Page.RemoveLayer());
        Assert.Equal("Base", bed.Page.LayerList());

        // The last stays.
        Assert.False(bed.Page.RemoveLayer());
    }

    [Fact]
    public void ALayersOrAParametersRowMenuDeletesItTheBonesAndMeshHideEitherThePickKept()
    {
        using Bed bed = new Bed();
        SceneRoot root = new SceneRoot(new GUIContext())
        {
            Size = new Float2(1200.0f, 800.0f),
        };

        _ = root.AddChild(bed.Page.Content);
        root.UpdateLayout();

        // The last layer is never deleted: its Delete is off.
        bed.Page.ShowListMenu(true, 0, bed.Page.Content, new Float2(20.0f, 60.0f));
        Assert.NotNull(bed.Page.ListMenu);

        MenuItem? deleteLayer = ItemOf(bed.Page.ListMenu, "Delete Layer");
        Assert.NotNull(deleteLayer);
        Assert.False(deleteLayer.Enabled);
        bed.Page.ListMenu.Close();

        bed.Page.AddLayer();
        bed.Page.ShowListMenu(true, 1, bed.Page.Content, new Float2(20.0f, 60.0f));
        Assert.NotNull(bed.Page.ListMenu);
        deleteLayer = ItemOf(bed.Page.ListMenu, "Delete Layer");
        Assert.NotNull(deleteLayer);
        Assert.True(deleteLayer.HandleActivate());
        Assert.Equal("Base", bed.Page.LayerList());

        bed.Page.ShowListMenu(false, 0, bed.Page.Content, new Float2(20.0f, 300.0f));

        // The row chosen first.
        Assert.Equal(GraphChoiceKind.Parameter, bed.Page.Chosen.Kind);
        Assert.NotNull(bed.Page.ListMenu);

        MenuItem? deleteParameter = ItemOf(bed.Page.ListMenu, "Delete Parameter");
        Assert.NotNull(deleteParameter);
        Assert.True(deleteParameter.HandleActivate());
        Assert.Equal(string.Empty, bed.Page.ParameterList());

        AnimationPreviewRig? rig = bed.Page.Rig;
        Assert.NotNull(rig);
        Assert.NotNull(rig.BonesButton);
        Assert.NotNull(rig.MeshButton);
        Assert.True(rig.BonesShown);
        Assert.True(rig.MeshShown);

        // A click.
        Assert.True(rig.BonesButton.HandleActivate());
        Assert.False(rig.BonesShown);

        Guid mesh = new Guid(5, 6, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        rig.SetMesh(mesh);
        Assert.True(rig.MeshButton.HandleActivate());
        Assert.False(rig.MeshShown);

        // Hidden, its pick kept.
        Assert.Equal(mesh, rig.MeshId);
        root.RemoveChild(bed.Page.Content);
    }

    // The whole asset through the binary serializer (the undo snapshot's path), into `outAsset`.
    private static void RoundTrip(AnimationGraphAsset asset, AnimationGraphAsset outAsset)
    {
        MemoryStream stream = new MemoryStream();
        BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
        ((ISerializable)asset).Serialize(writer);
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);

        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        ((ISerializable)outAsset).Serialize(reader);
    }

    /// The domain's "Animation Graph" creator, as File > New runs it.
    private static AssetCreator Creator()
    {
        AssetCreatorRegistry creators = new AssetCreatorRegistry();
        AnimationCreators.Register(creators);

        AssetCreator? found = creators.FindByLabel("Animation Graph");
        Assert.NotNull(found);
        return found;
    }

    private static void Edit(PropertyBag rows, string path, Variant value)
    {
        rows.BeginEdit(path);
        rows.CommitEdit(path, new PropertyWrite(value));
    }

    /// The row `name` under `parent`, or null when there is none.
    private static PropertyInfo? Info(PropertyBag rows, string parent, string name)
    {
        List<PropertyInfo> found = [];
        rows.GetProperties(parent, found);
        foreach (PropertyInfo info in found)
        {
            if (info.Name == name)
            {
                return info;
            }
        }

        return null;
    }

    private static bool Shown(PropertyBag rows, string parent, string name)
    {
        PropertyInfo? info = Info(rows, parent, name);
        Assert.NotNull(info);
        return info.Visible;
    }

    /// `rows`' value at `path` as text.
    private static string Text(PropertyBag rows, string path) =>
        rows.GetValue(path, 0).AsString;

    private static MenuItem? ItemOf(Node menu, string text)
    {
        for (int i = 0; i < menu.ChildCount; i++)
        {
            Node node = menu.GetChildAt(i)!;
            if ((node is MenuItem item) && (item.Text == text))
            {
                return item;
            }

            MenuItem? found = ItemOf(node, text);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    /// Markup under the data root, with the elements the editor's window registers.
    private static Node? LoadMarkup(string relative)
    {
        string data = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, data);

        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(CorePath.Join(data, relative), bytes).IsOk);

        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        MarkupLoader loader = new MarkupLoader(ElementSet.All());
        return loader.LoadFromString(System.Text.Encoding.UTF8.GetString([.. bytes]));
    }

    /// A scratch project holding one graph: the seed (Base, Idle, Speed) and a Run state.
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_graph_page_project";

        internal Bed()
        {
            AnimationPipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            Instance? instance = Project.SourceDb.RootGroup.CreateInstance("Hero",
                typeof(AnimationGraphAsset).FullName!);
            Assert.NotNull(instance);

            AnimationGraphAsset asset = new AnimationGraphAsset();
            AnimationCreators.SeedDefaultGraph(asset);
            _ = AnimationGraphEdits.AddState(asset, 0, "Run", AnimationStateKind.Clip,
                new Float2(500.0f, 120.0f));
            Assert.True(instance.WriteObject(asset).IsOk);

            Page = new AnimationGraphEditorPage(Context,
                new AssetPageServices { LoadMarkup = LoadMarkup }, instance);
            Assert.False(Page.LoadFailed);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal AnimationGraphEditorPage Page { get; }

        public void Dispose()
        {
            Page.OnClose();
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
