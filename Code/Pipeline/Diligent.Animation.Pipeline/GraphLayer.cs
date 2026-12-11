using System.Collections.Generic;

namespace Diligent.Animation.Pipeline;

/// One layer in the edit model: its states, its transitions and an optional bone mask.
public sealed class GraphLayer
{
    public string Name = string.Empty;

    public int DefaultState;

    /// LayerBlendMode: 0 override, 1 additive.
    public byte BlendMode;

    public float Weight = 1.0f;

    /// Empty is no mask.
    public List<float> MaskWeights = [];

    public List<GraphState> States = [];

    public List<GraphTransition> Transitions = [];

    public bool HasState(int index) => (index >= 0) && (index < States.Count);

    public bool HasTransition(int index) => (index >= 0) && (index < Transitions.Count);

    /// A state's name for a route label; Any State for -1.
    public string StateLabel(int index)
    {
        if (index < 0)
        {
            return "Any State";
        }

        return HasState(index) ? States[index].Name : "?";
    }

    public GraphState AddState(string name, byte kind)
    {
        GraphState state = new GraphState
        {
            Name = name,
            NodeKind = kind,
        };
        States.Add(state);
        return state;
    }

    /// Removes a state along with every transition touching it, re-pointing the rest and the
    /// default; false when the index is out of range.
    public bool DeleteState(int index)
    {
        if (!HasState(index))
        {
            return false;
        }

        States.RemoveAt(index);
        for (int t = Transitions.Count - 1; t >= 0; t--)
        {
            GraphTransition transition = Transitions[t];
            if ((transition.Src == index) || (transition.Dst == index))
            {
                Transitions.RemoveAt(t);
                continue;
            }

            if (transition.Src > index)
            {
                transition.Src--;
            }

            if (transition.Dst > index)
            {
                transition.Dst--;
            }
        }

        if (DefaultState == index)
        {
            DefaultState = 0;
        }
        else if (DefaultState > index)
        {
            DefaultState--;
        }

        return true;
    }

    public GraphTransition AddTransition(int src, int dst)
    {
        GraphTransition transition = new GraphTransition
        {
            Src = src,
            Dst = dst,
        };
        Transitions.Add(transition);
        return transition;
    }

    public bool RemoveTransition(int index)
    {
        if (!HasTransition(index))
        {
            return false;
        }

        Transitions.RemoveAt(index);
        return true;
    }
}
