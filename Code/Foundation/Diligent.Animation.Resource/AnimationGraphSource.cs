using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Diligent.Animation.Resource;

/// The cooked WIRE for a graph: FLAT PARALLEL ARRAYS all the way down, so the serializer never
/// nests.
///
/// A layer indexes runs of the state and transition pools, a state indexes a run of the blend
/// entry pool, and a transition indexes a run of the condition pool: arrays of structs holding
/// arrays, flattened into what this serializer can carry.
///
/// The graph is AUTHORED, unlike a skeleton or a clip which are captured from a model, so this
/// record is the authoritative form rather than a derived one.
[Serialized]
public sealed partial class AnimationGraphSource
{
    // The parameters.
    public List<string> ParamName = [];
    public List<byte> ParamType = [];
    public List<float> ParamFloat = [];
    public List<int> ParamInt = [];
    public List<bool> ParamBool = [];

    // The layers.
    public List<string> LayerName = [];
    public List<int> LayerDefaultState = [];
    public List<byte> LayerBlendModeValue = [];
    public List<float> LayerWeight = [];
    public List<uint> LayerMaskStart = [];

    /// Nought is NO MASK, which is a layer that reaches every bone.
    public List<uint> LayerMaskCount = [];
    public List<uint> LayerStateStart = [];
    public List<uint> LayerStateCount = [];
    public List<uint> LayerTransitionStart = [];
    public List<uint> LayerTransitionCount = [];

    /// The shared mask weight pool.
    public List<float> MaskWeight = [];

    // The state pool.
    public List<string> StateName = [];
    public List<float> StateSpeed = [];
    public List<bool> StateLoop = [];

    /// Nought is a clip, one a one dimensional tree, two a two dimensional one.
    public List<byte> StateNodeKind = [];
    public List<Guid> StateNodeClip = [];
    public List<int> StateNodeParamIndex = [];
    public List<int> StateNodeParamIndexX = [];
    public List<int> StateNodeParamIndexY = [];
    public List<uint> StateEntryStart = [];
    public List<uint> StateEntryCount = [];

    // The blend entry pool. A one dimensional tree reads the threshold and a two dimensional one
    // the position; both read the clip.
    public List<float> EntryThreshold = [];
    public List<Float2> EntryPosition = [];
    public List<Guid> EntryClip = [];

    // The transition pool.
    public List<int> TransitionSource = [];
    public List<int> TransitionDest = [];
    public List<float> TransitionDuration = [];
    public List<bool> TransitionHasExitTime = [];
    public List<float> TransitionExitTime = [];
    public List<int> TransitionPriority = [];
    public List<uint> TransitionConditionStart = [];
    public List<uint> TransitionConditionCount = [];

    // The condition pool.
    public List<int> ConditionParamIndex = [];
    public List<byte> ConditionOp = [];
    public List<float> ConditionThreshold = [];

    /// Whether each transition's fade may be cut short by its destination's transitions.
    /// [Appended]: a graph written without it reads with every fade uninterruptible; cooked graphs
    /// recook (the graph builder's version).
    [Appended]
    public List<bool> TransitionInterruptible = [];

    /// Builds a runtime graph, resolving each clip through the manager.
    ///
    /// The BIND is what records the graph to clip edge, which is what keeps a clip alive while the
    /// graph is bound: a node holds its clip BORROWED.
    public void BuildInto(ResourceManager manager, AnimationGraph graph)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(graph);

        BuildParameters(graph);

        int layerCount = System.Math.Min(System.Math.Min(LayerName.Count, LayerDefaultState.Count),
            System.Math.Min(LayerStateStart.Count, LayerStateCount.Count));

        for (int i = 0; i < layerCount; i++)
        {
            AnimationLayer layer = new AnimationLayer(LayerName[i])
            {
                DefaultStateIndex = LayerDefaultState[i],
            };
            byte blendModeValue = (i < LayerBlendModeValue.Count)
                ? LayerBlendModeValue[i] : (byte)0;
            layer.BlendMode = (LayerBlendMode)blendModeValue;
            layer.Weight = (i < LayerWeight.Count) ? LayerWeight[i] : 1.0f;

            BuildMask(layer, i);
            BuildStates(manager, layer, i);
            BuildTransitions(layer, i);

            _ = graph.AddLayer(layer);
        }
    }

    /// A nil id is a node with NO clip, which evaluates to nothing rather than failing the whole
    /// graph: an authored gap is not an error.
    private static AnimationClip? ResolveClip(ResourceManager manager, Guid id) =>
        (id == Guid.Empty) ? null : manager.Bind<AnimationClip>(id).Get;

    private void BuildParameters(AnimationGraph graph)
    {
        for (int i = 0; i < ParamName.Count; i++)
        {
            byte typeValue = (i < ParamType.Count) ? ParamType[i] : (byte)0;
            AnimationParameterType type = (AnimationParameterType)typeValue;
            int index = graph.AddParameter(ParamName[i], type);

            AnimationGraphParameter? parameter = graph.GetParameter(index);
            if (parameter == null)
            {
                continue;
            }

            // The defaults, so a graph starts where it was authored to rather than at zero.
            if (i < ParamFloat.Count)
            {
                parameter.FloatValue = ParamFloat[i];
            }

            if (i < ParamInt.Count)
            {
                parameter.IntValue = ParamInt[i];
            }

            if (i < ParamBool.Count)
            {
                parameter.BoolValue = ParamBool[i];
            }
        }
    }

    private void BuildMask(AnimationLayer layer, int layerIndex)
    {
        if ((layerIndex >= LayerMaskStart.Count) || (layerIndex >= LayerMaskCount.Count))
        {
            return;
        }

        int from = System.Math.Min((int)LayerMaskStart[layerIndex], MaskWeight.Count);
        int to = System.Math.Min(from + (int)LayerMaskCount[layerIndex], MaskWeight.Count);
        if (to <= from)
        {
            return;
        }

        // Built at NOUGHT and filled, so a mask shorter than the skeleton confines the layer
        // rather than opening it up.
        BoneMask mask = new BoneMask(to - from, 0.0f);
        for (int b = from; b < to; b++)
        {
            mask.SetWeight(b - from, MaskWeight[b]);
        }

        layer.Mask = mask;
    }

    private void BuildStates(ResourceManager manager, AnimationLayer layer, int layerIndex)
    {
        int pool = System.Math.Min(System.Math.Min(StateName.Count, StateNodeKind.Count),
            StateEntryStart.Count);
        int from = System.Math.Min((int)LayerStateStart[layerIndex], pool);
        int to = System.Math.Min(from + (int)LayerStateCount[layerIndex], pool);

        for (int s = from; s < to; s++)
        {
            // The Beef passed `true` for an `ownsNode` flag; the C# state has no such flag, the
            // collector owning what nothing else refers to.
            AnimationGraphState state =
                new AnimationGraphState(StateName[s], BuildNode(manager, s))
                {
                    Speed = (s < StateSpeed.Count) ? StateSpeed[s] : 1.0f,
                    Loop = (s >= StateLoop.Count) || StateLoop[s],
                };
            _ = layer.AddState(state);
        }
    }

    private IAnimationStateNode BuildNode(ResourceManager manager, int stateIndex)
    {
        byte kind = StateNodeKind[stateIndex];

        // The clip is the one field every entry must have, so the pool is as long as that array
        // and a missing threshold or position falls back rather than truncating.
        int from = System.Math.Min((int)StateEntryStart[stateIndex], EntryClip.Count);
        int to = System.Math.Min(from + ((stateIndex < StateEntryCount.Count)
            ? (int)StateEntryCount[stateIndex] : 0), EntryClip.Count);

        if (kind == 1)
        {
            BlendTree1D tree = new BlendTree1D
            {
                ParameterIndex = (stateIndex < StateNodeParamIndex.Count)
                    ? StateNodeParamIndex[stateIndex] : -1,
            };
            for (int i = from; i < to; i++)
            {
                tree.AddEntry((i < EntryThreshold.Count) ? EntryThreshold[i] : 0.0f,
                    ResolveClip(manager, EntryClip[i]));
            }

            return tree;
        }

        if (kind == 2)
        {
            BlendTree2D tree = new BlendTree2D
            {
                ParameterIndexX = (stateIndex < StateNodeParamIndexX.Count)
                    ? StateNodeParamIndexX[stateIndex] : -1,
                ParameterIndexY = (stateIndex < StateNodeParamIndexY.Count)
                    ? StateNodeParamIndexY[stateIndex] : -1,
            };
            for (int i = from; i < to; i++)
            {
                tree.AddEntry((i < EntryPosition.Count) ? EntryPosition[i] : new Float2(0, 0),
                    ResolveClip(manager, EntryClip[i]));
            }

            return tree;
        }

        Guid clipId = (stateIndex < StateNodeClip.Count) ? StateNodeClip[stateIndex] : Guid.Empty;
        return new ClipStateNode(ResolveClip(manager, clipId));
    }

    private void BuildTransitions(AnimationLayer layer, int layerIndex)
    {
        if ((layerIndex >= LayerTransitionStart.Count)
            || (layerIndex >= LayerTransitionCount.Count))
        {
            return;
        }

        int pool = System.Math.Min(System.Math.Min(TransitionSource.Count, TransitionDest.Count),
            System.Math.Min(TransitionConditionStart.Count, TransitionConditionCount.Count));
        int from = System.Math.Min((int)LayerTransitionStart[layerIndex], pool);
        int to = System.Math.Min(from + (int)LayerTransitionCount[layerIndex], pool);

        int conditionPool = System.Math.Min(System.Math.Min(ConditionParamIndex.Count, ConditionOp.Count),
            ConditionThreshold.Count);

        for (int t = from; t < to; t++)
        {
            AnimationGraphTransition transition = new AnimationGraphTransition
            {
                SourceStateIndex = TransitionSource[t],
                DestStateIndex = TransitionDest[t],
                Duration = (t < TransitionDuration.Count) ? TransitionDuration[t] : 0.25f,
                HasExitTime = (t < TransitionHasExitTime.Count) && TransitionHasExitTime[t],
                ExitTime = (t < TransitionExitTime.Count) ? TransitionExitTime[t] : 1.0f,
                Priority = (t < TransitionPriority.Count) ? TransitionPriority[t] : 0,
                Interruptible = (t < TransitionInterruptible.Count)
                    && TransitionInterruptible[t],
            };

            int conditionFrom = System.Math.Min((int)TransitionConditionStart[t], conditionPool);
            int conditionTo = System.Math.Min(conditionFrom + (int)TransitionConditionCount[t],
                conditionPool);
            for (int c = conditionFrom; c < conditionTo; c++)
            {
                transition.Conditions.Add(new AnimationGraphCondition(ConditionParamIndex[c],
                    (ComparisonOp)ConditionOp[c], ConditionThreshold[c]));
            }

            layer.AddTransition(transition);
        }
    }
}
