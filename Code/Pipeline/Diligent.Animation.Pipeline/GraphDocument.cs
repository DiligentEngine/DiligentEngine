using System;
using System.Collections.Generic;
using Diligent.Animation.Resource;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.Animation.Pipeline;

/// The animation graph as nested objects, what the page edits. The authored record is
/// AnimationGraphSource, flat parallel arrays with index runs, which is the right wire and the wrong
/// thing to insert into; this loads from it and stores back to it around every snapshot, so the flat
/// form is always what is saved and undone.
public sealed class GraphDocument
{
    public List<GraphParam> Params = [];

    public List<GraphLayer> Layers = [];

    public bool HasLayer(int index) => (index >= 0) && (index < Layers.Count);

    public bool HasParam(int index) => (index >= 0) && (index < Params.Count);

    public GraphLayer? Layer(int index) => HasLayer(index) ? Layers[index] : null;

    public GraphState? State(int layer, int state)
    {
        GraphLayer? found = Layer(layer);
        return ((found != null) && found.HasState(state)) ? found.States[state] : null;
    }

    public GraphTransition? Transition(int layer, int transition)
    {
        GraphLayer? found = Layer(layer);
        return ((found != null) && found.HasTransition(transition))
            ? found.Transitions[transition]
            : null;
    }

    public void Clear()
    {
        Params.Clear();
        Layers.Clear();
    }

    public GraphLayer AddLayer(string name)
    {
        GraphLayer layer = new GraphLayer
        {
            Name = name,
        };
        Layers.Add(layer);
        return layer;
    }

    /// Never the last one.
    public bool RemoveLayer(int index)
    {
        if (!HasLayer(index) || (Layers.Count <= 1))
        {
            return false;
        }

        Layers.RemoveAt(index);
        return true;
    }

    public GraphParam AddParam(string name, byte type = 0)
    {
        GraphParam param = new GraphParam
        {
            Name = name,
            Type = type,
        };
        Params.Add(param);
        return param;
    }

    /// Removes a parameter and re-points every reference: a blend tree on it loses its parameter, a
    /// condition on it goes, and higher indices shift down.
    public bool RemoveParam(int index)
    {
        if (!HasParam(index))
        {
            return false;
        }

        Params.RemoveAt(index);
        foreach (GraphLayer layer in Layers)
        {
            foreach (GraphState state in layer.States)
            {
                Remap(ref state.ParamIndex, index);
                Remap(ref state.ParamIndexX, index);
                Remap(ref state.ParamIndexY, index);
            }

            foreach (GraphTransition transition in layer.Transitions)
            {
                for (int c = transition.Conditions.Count - 1; c >= 0; c--)
                {
                    GraphCondition condition = transition.Conditions[c];
                    if (condition.ParamIndex == index)
                    {
                        transition.Conditions.RemoveAt(c);
                    }
                    else if (condition.ParamIndex > index)
                    {
                        condition.ParamIndex--;
                    }
                }
            }
        }

        return true;
    }

    /// Rebuilds the model from the flat source. A run is clamped to its pool, as the runtime build
    /// clamps, so a hand edited record loads rather than trips.
    public void Load(AnimationGraphSource s)
    {
        ArgumentNullException.ThrowIfNull(s);

        Clear();
        for (int i = 0; i < s.ParamName.Count; i++)
        {
            GraphParam param = AddParam(s.ParamName[i], At(s.ParamType, i, (byte)0));
            param.FloatValue = At(s.ParamFloat, i, 0.0f);
            param.IntValue = At(s.ParamInt, i, 0);
            param.BoolValue = At(s.ParamBool, i, false);
        }

        int layerCount = Min(Min(s.LayerName.Count, s.LayerDefaultState.Count),
            Min(s.LayerStateStart.Count, s.LayerStateCount.Count));
        for (int l = 0; l < layerCount; l++)
        {
            GraphLayer layer = AddLayer(s.LayerName[l]);
            layer.DefaultState = s.LayerDefaultState[l];
            layer.BlendMode = At(s.LayerBlendModeValue, l, (byte)0);
            layer.Weight = At(s.LayerWeight, l, 1.0f);

            if ((l < s.LayerMaskStart.Count) && (l < s.LayerMaskCount.Count))
            {
                int from = Min((int)s.LayerMaskStart[l], s.MaskWeight.Count);
                int to = Min(from + (int)s.LayerMaskCount[l], s.MaskWeight.Count);
                for (int b = from; b < to; b++)
                {
                    layer.MaskWeights.Add(s.MaskWeight[b]);
                }
            }

            int statePool = Min(Min(s.StateName.Count, s.StateNodeKind.Count),
                s.StateEntryStart.Count);
            int stateFrom = Min((int)s.LayerStateStart[l], statePool);
            int stateTo = Min(stateFrom + (int)s.LayerStateCount[l], statePool);
            for (int i = stateFrom; i < stateTo; i++)
            {
                GraphState state = layer.AddState(s.StateName[i], s.StateNodeKind[i]);
                state.Speed = At(s.StateSpeed, i, 1.0f);
                state.Loop = At(s.StateLoop, i, true);
                state.ClipRef = At(s.StateNodeClip, i, default);
                state.ParamIndex = At(s.StateNodeParamIndex, i, -1);
                state.ParamIndexX = At(s.StateNodeParamIndexX, i, -1);
                state.ParamIndexY = At(s.StateNodeParamIndexY, i, -1);
                int entryFrom = Min((int)s.StateEntryStart[i], s.EntryClip.Count);
                int entryTo = Min(entryFrom + (int)At(s.StateEntryCount, i, 0u),
                    s.EntryClip.Count);
                for (int e = entryFrom; e < entryTo; e++)
                {
                    state.EntryClips.Add(s.EntryClip[e]);
                    state.EntryThresholds.Add(At(s.EntryThreshold, e, 0.0f));
                    state.EntryPositions.Add(At(s.EntryPosition, e, new Float2(0, 0)));
                }
            }

            if ((l < s.LayerTransitionStart.Count) && (l < s.LayerTransitionCount.Count))
            {
                int pool = Min(Min(s.TransitionSource.Count, s.TransitionDest.Count),
                    Min(s.TransitionConditionStart.Count, s.TransitionConditionCount.Count));
                int from = Min((int)s.LayerTransitionStart[l], pool);
                int to = Min(from + (int)s.LayerTransitionCount[l], pool);
                int conditionPool = Min(Min(s.ConditionParamIndex.Count, s.ConditionOp.Count),
                    s.ConditionThreshold.Count);
                for (int t = from; t < to; t++)
                {
                    GraphTransition transition =
                        layer.AddTransition(s.TransitionSource[t], s.TransitionDest[t]);
                    transition.Duration = At(s.TransitionDuration, t, 0.25f);
                    transition.HasExitTime = At(s.TransitionHasExitTime, t, false);
                    transition.ExitTime = At(s.TransitionExitTime, t, 1.0f);
                    transition.Priority = At(s.TransitionPriority, t, 0);
                    transition.Interruptible = At(s.TransitionInterruptible, t, false);
                    int cFrom = Min((int)s.TransitionConditionStart[t], conditionPool);
                    int cTo = Min(cFrom + (int)s.TransitionConditionCount[t], conditionPool);
                    for (int c = cFrom; c < cTo; c++)
                    {
                        transition.Conditions.Add(new GraphCondition
                        {
                            ParamIndex = s.ConditionParamIndex[c],
                            Op = s.ConditionOp[c],
                            Threshold = s.ConditionThreshold[c],
                        });
                    }
                }
            }
        }
    }

    /// Writes the model over the flat source, every run laid out in order.
    public void Store(AnimationGraphSource s)
    {
        ArgumentNullException.ThrowIfNull(s);

        s.ParamName.Clear();
        s.ParamType.Clear();
        s.ParamFloat.Clear();
        s.ParamInt.Clear();
        s.ParamBool.Clear();
        foreach (GraphParam param in Params)
        {
            s.ParamName.Add(param.Name);
            s.ParamType.Add(param.Type);
            s.ParamFloat.Add(param.FloatValue);
            s.ParamInt.Add(param.IntValue);
            s.ParamBool.Add(param.BoolValue);
        }

        s.LayerName.Clear();
        s.LayerDefaultState.Clear();
        s.LayerBlendModeValue.Clear();
        s.LayerWeight.Clear();
        s.LayerMaskStart.Clear();
        s.LayerMaskCount.Clear();
        s.LayerStateStart.Clear();
        s.LayerStateCount.Clear();
        s.LayerTransitionStart.Clear();
        s.LayerTransitionCount.Clear();
        s.MaskWeight.Clear();
        s.StateName.Clear();
        s.StateSpeed.Clear();
        s.StateLoop.Clear();
        s.StateNodeKind.Clear();
        s.StateNodeClip.Clear();
        s.StateNodeParamIndex.Clear();
        s.StateNodeParamIndexX.Clear();
        s.StateNodeParamIndexY.Clear();
        s.StateEntryStart.Clear();
        s.StateEntryCount.Clear();
        s.EntryThreshold.Clear();
        s.EntryPosition.Clear();
        s.EntryClip.Clear();
        s.TransitionSource.Clear();
        s.TransitionDest.Clear();
        s.TransitionDuration.Clear();
        s.TransitionHasExitTime.Clear();
        s.TransitionExitTime.Clear();
        s.TransitionPriority.Clear();
        s.TransitionInterruptible.Clear();
        s.TransitionConditionStart.Clear();
        s.TransitionConditionCount.Clear();
        s.ConditionParamIndex.Clear();
        s.ConditionOp.Clear();
        s.ConditionThreshold.Clear();

        foreach (GraphLayer layer in Layers)
        {
            s.LayerName.Add(layer.Name);
            s.LayerDefaultState.Add(layer.DefaultState);
            s.LayerBlendModeValue.Add(layer.BlendMode);
            s.LayerWeight.Add(layer.Weight);
            s.LayerMaskStart.Add((uint)s.MaskWeight.Count);
            s.LayerMaskCount.Add((uint)layer.MaskWeights.Count);
            s.MaskWeight.AddRange(layer.MaskWeights);

            s.LayerStateStart.Add((uint)s.StateName.Count);
            s.LayerStateCount.Add((uint)layer.States.Count);
            foreach (GraphState state in layer.States)
            {
                state.NormalizeEntries();
                s.StateName.Add(state.Name);
                s.StateSpeed.Add(state.Speed);
                s.StateLoop.Add(state.Loop);
                s.StateNodeKind.Add(state.NodeKind);
                s.StateNodeClip.Add(state.ClipRef);
                s.StateNodeParamIndex.Add(state.ParamIndex);
                s.StateNodeParamIndexX.Add(state.ParamIndexX);
                s.StateNodeParamIndexY.Add(state.ParamIndexY);
                s.StateEntryStart.Add((uint)s.EntryClip.Count);
                s.StateEntryCount.Add((uint)state.EntryClips.Count);
                for (int e = 0; e < state.EntryClips.Count; e++)
                {
                    s.EntryClip.Add(state.EntryClips[e]);
                    s.EntryThreshold.Add(state.EntryThresholds[e]);
                    s.EntryPosition.Add(state.EntryPositions[e]);
                }
            }

            s.LayerTransitionStart.Add((uint)s.TransitionSource.Count);
            s.LayerTransitionCount.Add((uint)layer.Transitions.Count);
            foreach (GraphTransition transition in layer.Transitions)
            {
                s.TransitionSource.Add(transition.Src);
                s.TransitionDest.Add(transition.Dst);
                s.TransitionDuration.Add(transition.Duration);
                s.TransitionHasExitTime.Add(transition.HasExitTime);
                s.TransitionExitTime.Add(transition.ExitTime);
                s.TransitionPriority.Add(transition.Priority);
                s.TransitionInterruptible.Add(transition.Interruptible);
                s.TransitionConditionStart.Add((uint)s.ConditionParamIndex.Count);
                s.TransitionConditionCount.Add((uint)transition.Conditions.Count);
                foreach (GraphCondition condition in transition.Conditions)
                {
                    s.ConditionParamIndex.Add(condition.ParamIndex);
                    s.ConditionOp.Add(condition.Op);
                    s.ConditionThreshold.Add(condition.Threshold);
                }
            }
        }
    }

    private static void Remap(ref int paramIndex, int removed)
    {
        if (paramIndex == removed)
        {
            paramIndex = -1;
        }
        else if (paramIndex > removed)
        {
            paramIndex--;
        }
    }

    private static T At<T>(List<T> list, int index, T fallback) =>
        (index < list.Count) ? list[index] : fallback;
}
