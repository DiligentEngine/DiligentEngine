using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Animation;

/// One layer of a graph: its states, its transitions, and the mask that confines it.
///
/// Layer nought is the BASE and writes the pose outright; every layer above it blends on top, in
/// order.
public sealed class AnimationLayer
{
    public AnimationLayer(string name) => Name = name;

    public string Name { get; set; }

    public int DefaultStateIndex { get; set; }

    public LayerBlendMode BlendMode { get; set; } = LayerBlendMode.Override;

    public float Weight { get; set; } = 1.0f;

    public List<AnimationGraphState> States { get; } = [];

    public List<AnimationGraphTransition> Transitions { get; } = [];

    /// The Beef's SetMask deleted whatever was there; here it is an ordinary property, since the
    /// collector reclaims the one replaced.
    public BoneMask? Mask { get; set; }

    /// Answers the index, which is what a transition points at.
    public int AddState(AnimationGraphState state)
    {
        int index = States.Count;
        States.Add(state);
        return index;
    }

    public void AddTransition(AnimationGraphTransition transition) => Transitions.Add(transition);

    public AnimationGraphState? GetState(int index) =>
        ((index >= 0) && (index < States.Count)) ? States[index] : null;

    public int FindStateIndex(string name)
    {
        for (int i = 0; i < States.Count; i++)
        {
            if (string.Equals(States[i].Name, name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}

/// The SHARED definition: the parameters and the layers. Several players run one graph, each with
/// its own parameter values.
public sealed class AnimationGraph
{
    public List<AnimationGraphParameter> Parameters { get; } = [];

    public List<AnimationLayer> Layers { get; } = [];

    /// Answers the index, which is what a condition and a blend tree point at: a name is resolved
    /// ONCE when the graph is built rather than on every comparison.
    public int AddParameter(string name, AnimationParameterType type)
    {
        int index = Parameters.Count;
        Parameters.Add(new AnimationGraphParameter(name, type));
        return index;
    }

    public int FindParameter(string name)
    {
        for (int i = 0; i < Parameters.Count; i++)
        {
            if (string.Equals(Parameters[i].Name, name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    public AnimationGraphParameter? GetParameter(int index) =>
        ((index >= 0) && (index < Parameters.Count)) ? Parameters[index] : null;

    public int AddLayer(AnimationLayer layer)
    {
        int index = Layers.Count;
        Layers.Add(layer);
        return index;
    }
}

/// One layer's per instance state: where it is, what it is fading from, and the poses it evaluated
/// into.
///
/// The scratch poses live HERE rather than in the player, because a layer is evaluated on its own
/// and then combined: they all need to exist at once.
public sealed class AnimationGraphLayerRuntime
{
    private readonly List<BoneTransform> m_poses = [];
    private readonly List<BoneTransform> m_prevPoses = [];

    public int CurrentStateIndex { get; set; } = -1;

    public float CurrentTime { get; set; }

    public int PreviousStateIndex { get; set; } = -1;

    public float PreviousTime { get; set; }

    public float TransitionElapsed { get; set; }

    public float TransitionDuration { get; set; }

    public bool IsTransitioning { get; set; }

    /// The running fade's transition may be interrupted by its destination's transitions.
    public bool Interruptible { get; set; }

    /// The fade starts from PrevPoses as held: the pose an interrupted fade showed.
    public bool FadeFromFrozen { get; set; }

    public Span<BoneTransform> Poses => CollectionsMarshal.AsSpan(m_poses);

    public Span<BoneTransform> PrevPoses => CollectionsMarshal.AsSpan(m_prevPoses);

    public void Init(int boneCount)
    {
        Resize(m_poses, boneCount);
        Resize(m_prevPoses, boneCount);
    }

    public void Reset(int defaultStateIndex)
    {
        CurrentStateIndex = defaultStateIndex;
        CurrentTime = 0.0f;
        PreviousStateIndex = -1;
        PreviousTime = 0.0f;
        TransitionElapsed = 0.0f;
        TransitionDuration = 0.0f;
        IsTransitioning = false;
        Interruptible = false;
        FadeFromFrozen = false;
    }

    private static void Resize(List<BoneTransform> list, int count)
    {
        while (list.Count < count)
        {
            list.Add(default);
        }

        if (list.Count > count)
        {
            list.RemoveRange(count, list.Count - count);
        }
    }
}
