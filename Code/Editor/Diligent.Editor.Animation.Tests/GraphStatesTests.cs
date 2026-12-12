using System.Collections.Generic;
using Diligent.Animation;
using Diligent.Animation.Pipeline;
using Diligent.Core;
using Diligent.GUI;
using Xunit;
using GraphId = System.UInt64;

namespace Diligent.Editor.Animation.Tests;

/// An animation graph as a graph source (AnimationGraphStates), no widgets: a layer's states and Any
/// State its nodes, its transitions node links; a transition into Any State or into its own state
/// refused; each change one edit; a state deleted taking its transitions and moving the indices
/// after it down while every other id stays; a layer keeping one state; a move one step, a cancelled
/// one none; and the graph edits the page's lists share (a parameter removed, a layer added and
/// removed).
public class GraphStatesTests
{
    [Fact]
    public void TheStatesAndAnyStateAreTheNodesTheTransitionsNodeLinks()
    {
        Bed bed = new Bed();

        List<GraphId> nodes = [];
        bed.States.GetNodes(nodes);
        Assert.Equal(4, nodes.Count);
        Assert.Equal(AnimationGraphStates.AnyState, nodes[0]);

        GraphNodeInfo? any = bed.States.GetNode(AnimationGraphStates.AnyState);
        Assert.NotNull(any);
        Assert.Equal("Any State", any.Title);
        Assert.False(any.Deletable);

        GraphNodeInfo? locomotion = bed.States.GetNode(bed.States.StateId(0));
        Assert.NotNull(locomotion);
        Assert.Equal("Locomotion", locomotion.Title);
        Assert.Equal("Starts here · Blends 0 by Speed", locomotion.Subtitle);
        Assert.True(Near(locomotion.Position.X, 300.0f));
        Assert.Equal("No clip", bed.States.GetNode(bed.States.StateId(1))!.Subtitle);

        List<GraphLinkInfo> links = [];
        bed.States.GetLinks(links);
        Assert.Equal(3, links.Count);
        Assert.Equal(GraphLinkKind.Nodes, links[0].Kind);
        Assert.Equal(bed.States.StateId(0), links[0].FromNode);
        Assert.Equal(bed.States.StateId(1), links[0].ToNode);
        Assert.Equal(AnimationGraphStates.AnyState, links[2].FromNode);
        Assert.Equal(bed.States.StateId(2), links[2].ToNode);
    }

    [Fact]
    public void ATransitionIntoAnyStateOrItsOwnStateIsRefusedOneMadeIsOneEdit()
    {
        Bed bed = new Bed();
        GraphId die = bed.States.StateId(2);
        GraphId attack = bed.States.StateId(1);

        // One may begin at a state.
        Assert.True(bed.Allowed(Bed.NodeLink(die, 0)));
        Assert.True(bed.Allowed(Bed.NodeLink(AnimationGraphStates.AnyState, 0)));
        Assert.False(bed.Allowed(Bed.NodeLink(die, AnimationGraphStates.AnyState)));
        Assert.False(bed.Allowed(Bed.NodeLink(die, die)));
        Assert.Equal(0ul, bed.States.Connect(Bed.NodeLink(die, die)));
        Assert.Equal(0, bed.Edits);

        GraphId made = bed.States.Connect(Bed.NodeLink(die, bed.States.StateId(0)));
        Assert.NotEqual(0ul, made);
        Assert.Equal(1, bed.Edits);
        Assert.Equal(4, bed.Layer.Transitions.Count);
        Assert.Equal(2, bed.Layer.Transitions[3].Src);
        Assert.Equal(0, bed.Layer.Transitions[3].Dst);
        Assert.Equal(3, bed.States.TransitionOf(made));

        // Relinked: its ends move, its id stays.
        Assert.True(bed.States.Relink(made, Bed.NodeLink(attack, die)));
        Assert.Equal(1, bed.Layer.Transitions[3].Src);
        Assert.Equal(2, bed.Layer.Transitions[3].Dst);
        Assert.Equal(3, bed.States.TransitionOf(made));

        // Taken away: the others keep their ids.
        GraphId first = bed.States.TransitionId(0);
        Assert.True(bed.States.Disconnect([bed.States.TransitionId(1)]));
        Assert.Equal(3, bed.Layer.Transitions.Count);
        Assert.Equal(0, bed.States.TransitionOf(first));
        Assert.Equal(2, bed.States.TransitionOf(made));
        Assert.Equal(3, bed.Edits);
    }

    [Fact]
    public void AStateDeletedTakesItsTransitionsAndMovesThoseAfterItDownALayerKeepsOne()
    {
        Bed bed = new Bed();
        GraphId locomotion = bed.States.StateId(0);
        GraphId attack = bed.States.StateId(1);
        GraphId die = bed.States.StateId(2);
        GraphId toDie = bed.States.TransitionId(2);

        Assert.True(bed.States.DeleteNodes([attack]));
        Assert.Equal(1, bed.Edits);
        Assert.Equal(2, bed.Layer.States.Count);
        Assert.Equal("Die", bed.Layer.States[1].Name);

        // Both of Attack's went.
        Assert.Single(bed.Layer.Transitions);
        Assert.Equal(-1, bed.Layer.Transitions[0].Src);

        // Die moved down, its id with it.
        Assert.Equal(1, bed.Layer.Transitions[0].Dst);
        Assert.Equal(1, bed.States.StateOf(die));
        Assert.Equal(0, bed.States.StateOf(locomotion));
        Assert.Equal(0, bed.States.TransitionOf(toDie));
        Assert.Equal(2, bed.Positions.Count);
        Assert.True(Near(bed.Positions[1].X, 60.0f));

        // Any State is never deleted; nor is a layer's last state.
        Assert.True(bed.States.DeleteNodes([AnimationGraphStates.AnyState, locomotion, die]));
        Assert.Single(bed.Layer.States);
        Assert.Equal("Locomotion", bed.Layer.States[0].Name);
        Assert.Equal(0, bed.Layer.DefaultState);
        Assert.Empty(bed.Layer.Transitions);
        Assert.False(bed.States.DeleteNodes([locomotion]));
    }

    [Fact]
    public void AMoveIsOneStepACancelledOneNoneANewStateNamedApart()
    {
        Bed bed = new Bed();
        GraphId attack = bed.States.StateId(1);
        GraphId[] moving = [attack, AnimationGraphStates.AnyState];

        bed.States.BeginMove();
        bed.States.PreviewMove(moving, [], new Float2(10.0f, 5.0f));
        bed.States.PreviewMove(moving, [], new Float2(20.0f, 15.0f));

        // Live.
        Assert.True(Near(bed.States.GetNode(attack)!.Position.X, 620.0f));
        Assert.Equal(0, bed.Edits);

        bed.States.CommitMove();
        Assert.Equal(1, bed.Edits);
        Assert.True(Near(bed.Positions[1].X, 620.0f));
        Assert.True(Near(bed.Positions[1].Y, 95.0f));
        Assert.True(Near(bed.Asset.LayerLayouts[0].AnyStatePosition.X, 60.0f));

        bed.States.BeginMove();
        bed.States.PreviewMove([attack], [], new Float2(100.0f, 0.0f));
        bed.States.CancelMove();
        Assert.True(Near(bed.Positions[1].X, 620.0f));
        Assert.Equal(1, bed.Edits);

        GraphId made = bed.States.CreateNode("clip", new Float2(50.0f, 60.0f), 0);
        Assert.NotEqual(0ul, made);
        Assert.NotEqual(0ul, bed.States.CreateNode("clip", new Float2(90.0f, 60.0f), 0));
        Assert.NotEqual(0ul, bed.States.CreateNode("blend1d", new Float2(90.0f, 60.0f), 0));
        Assert.Equal(0ul, bed.States.CreateNode("something else", new Float2(0.0f, 0.0f), 0));
        Assert.Equal(6, bed.Layer.States.Count);
        Assert.Equal("State", bed.Layer.States[3].Name);
        Assert.Equal("State 2", bed.Layer.States[4].Name);
        Assert.Equal("Blend", bed.Layer.States[5].Name);
        Assert.Equal((byte)AnimationStateKind.Blend1D, bed.Layer.States[5].NodeKind);
        Assert.Equal(3, bed.States.StateOf(made));
        Assert.True(Near(bed.Positions[3].X, 50.0f));
    }

    [Fact]
    public void AParameterRemovedTakesItsConditionsAndDriversLayersAddedAndRemoved()
    {
        Bed bed = new Bed();

        // Speed: the blend's driver.
        Assert.True(AnimationGraphEdits.RemoveParameter(bed.Asset, 0));
        Assert.Equal(2, bed.Asset.Source.ParamName.Count);
        Assert.Equal(2, bed.Asset.Source.ParamType.Count);
        Assert.Equal(-1, bed.Layer.States[0].ParamIndex);

        // Attack and Dead each moved down.
        Assert.Equal(0, bed.Layer.Transitions[0].Conditions[0].ParamIndex);
        Assert.Equal(1, bed.Layer.Transitions[2].Conditions[0].ParamIndex);

        // Attack: its condition goes.
        Assert.True(AnimationGraphEdits.RemoveParameter(bed.Asset, 0));
        Assert.Empty(bed.Layer.Transitions[0].Conditions);
        Assert.Equal(0, bed.Layer.Transitions[2].Conditions[0].ParamIndex);
        Assert.Equal(1, AnimationGraphEdits.AddParameter(bed.Asset, "Dead",
            AnimationParameterType.Bool));
        Assert.Equal("Dead 2", bed.Asset.Source.ParamName[1]);

        Assert.Equal(1, AnimationGraphEdits.AddLayer(bed.Asset, "Base"));
        Assert.Equal("Base 2", bed.Read().Layers[1].Name);
        Assert.Single(bed.Read().Layers[1].States);
        Assert.Equal(2, bed.Asset.LayerLayouts.Count);
        Assert.True(AnimationGraphEdits.RemoveLayer(bed.Asset, 0));
        Assert.Equal("Base 2", bed.Read().Layers[0].Name);

        // The last stays.
        Assert.False(AnimationGraphEdits.RemoveLayer(bed.Asset, 0));
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) <= 1e-4f;

    /// Locomotion (the default), Attack and Die; Locomotion to Attack on the Attack trigger, Attack
    /// back at its end, Any State to Die while Dead; Speed drives nothing yet.
    private sealed class Bed
    {
        /// The asset's source as nested objects, read again by Read.
        private readonly GraphDocument m_doc = new GraphDocument();

        internal Bed()
        {
            _ = AnimationGraphEdits.AddParameter(Asset, "Speed", AnimationParameterType.Float);
            _ = AnimationGraphEdits.AddParameter(Asset, "Attack", AnimationParameterType.Trigger);
            _ = AnimationGraphEdits.AddParameter(Asset, "Dead", AnimationParameterType.Bool);
            AnimationGraphEdits.Edit(Asset, doc => doc.AddLayer("Base"));
            _ = AnimationGraphEdits.AddState(Asset, 0, "Locomotion", AnimationStateKind.Blend1D,
                new Float2(300.0f, 200.0f));
            _ = AnimationGraphEdits.AddState(Asset, 0, "Attack", AnimationStateKind.Clip,
                new Float2(600.0f, 80.0f));
            _ = AnimationGraphEdits.AddState(Asset, 0, "Die", AnimationStateKind.Clip,
                new Float2(60.0f, 320.0f));
            AnimationGraphEdits.Edit(Asset, doc =>
            {
                GraphLayer layer = doc.Layers[0];
                layer.States[0].ParamIndex = 0;
                Transition(layer, 0, 1, 1);
                Transition(layer, 1, 0, -1);
                Transition(layer, -1, 2, 2);
            });

            States = new AnimationGraphStates(() => Asset, (typeId, mutate) =>
            {
                Edits++;
                mutate(Asset);
            });
        }

        internal AnimationGraphAsset Asset { get; } = new AnimationGraphAsset();

        internal int Edits { get; private set; }

        internal AnimationGraphStates States { get; }

        internal GraphLayer Layer => Read().Layers[0];

        internal List<Float2> Positions => Asset.LayerLayouts[0].StatePositions;

        internal static GraphLinkInfo NodeLink(GraphId from, GraphId to) => new GraphLinkInfo
        {
            Kind = GraphLinkKind.Nodes,
            FromNode = from,
            ToNode = to,
        };

        /// The asset's source as it is now.
        internal GraphDocument Read()
        {
            m_doc.Load(Asset.Source);
            return m_doc;
        }

        internal bool Allowed(GraphLinkInfo link)
        {
            GraphLinkCheck check = new GraphLinkCheck();
            States.CheckLink(link, check);
            return check.Allowed;
        }

        private static void Transition(GraphLayer layer, int src, int dst, int parameter)
        {
            GraphTransition transition = layer.AddTransition(src, dst);
            if (parameter >= 0)
            {
                transition.Conditions.Add(new GraphCondition
                {
                    ParamIndex = parameter,
                    Threshold = 1.0f,
                });
            }
        }
    }
}
