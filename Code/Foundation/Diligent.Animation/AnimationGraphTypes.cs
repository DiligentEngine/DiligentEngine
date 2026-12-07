using System;
using System.Collections.Generic;

namespace Diligent.Animation;

public enum AnimationParameterType
{
    Float,
    Int,
    Bool,

    /// A bool that CONSUMES itself: set it, and the update that sees it clears it, so one press
    /// fires one transition rather than every frame the button is down.
    Trigger,
}

public enum ComparisonOp
{
    Equal,
    NotEqual,
    Greater,
    Less,
    GreaterEqual,
    LessEqual,
}

/// A named value that drives transitions and blend trees.
public sealed class AnimationGraphParameter
{
    public AnimationGraphParameter()
    {
    }

    public AnimationGraphParameter(string name, AnimationParameterType type)
    {
        Name = name;
        Type = type;
    }

    public string Name { get; set; } = string.Empty;

    public AnimationParameterType Type { get; set; } = AnimationParameterType.Float;

    public float FloatValue { get; set; }

    public int IntValue { get; set; }

    public bool BoolValue { get; set; }

    public void CopyFrom(AnimationGraphParameter other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Name = other.Name;
        Type = other.Type;
        FloatValue = other.FloatValue;
        IntValue = other.IntValue;
        BoolValue = other.BoolValue;
    }

    /// Clears a trigger once it has been seen. Only a trigger: a plain bool is the caller's to
    /// clear.
    public void ConsumeTrigger()
    {
        if (Type == AnimationParameterType.Trigger)
        {
            BoolValue = false;
        }
    }
}

/// One test on a parameter, which a transition holds a set of.
public struct AnimationGraphCondition
{
    public int ParameterIndex;
    public ComparisonOp Op;
    public float Threshold;

    public AnimationGraphCondition(int parameterIndex, ComparisonOp op, float threshold = 0.0f)
    {
        ParameterIndex = parameterIndex;
        Op = op;
        Threshold = threshold;
    }

    /// A missing parameter is FALSE rather than true: a condition that cannot be evaluated must
    /// not let a transition through.
    public readonly bool Evaluate(AnimationGraphParameter? parameter)
    {
        if (parameter == null)
        {
            return false;
        }

        switch (parameter.Type)
        {
            case AnimationParameterType.Float:
                return CompareFloat(parameter.FloatValue);

            case AnimationParameterType.Int:
                return CompareFloat(parameter.IntValue);

            default:
                return Op switch
                {
                    ComparisonOp.Equal => parameter.BoolValue == (Threshold > 0.5f),
                    ComparisonOp.NotEqual => parameter.BoolValue != (Threshold > 0.5f),

                    // An ordering on a boolean means nothing, so it reads as "is it set".
                    _ => parameter.BoolValue,
                };
        }
    }

    private readonly bool CompareFloat(float value) =>
        Op switch
        {
            // Equality on a float is a TOLERANCE, since an authored threshold and a computed
            // value will not land on the same bits.
            ComparisonOp.Equal => System.Math.Abs(value - Threshold) < 0.0001f,
            ComparisonOp.NotEqual => System.Math.Abs(value - Threshold) >= 0.0001f,
            ComparisonOp.Greater => value > Threshold,
            ComparisonOp.Less => value < Threshold,
            ComparisonOp.GreaterEqual => value >= Threshold,
            _ => value <= Threshold,
        };
}

/// A move from one state to another, taken when every condition holds.
public sealed class AnimationGraphTransition
{
    /// Minus one is ANY state, which is how a death or a hit reaction is reached from wherever the
    /// character happened to be.
    public int SourceStateIndex { get; set; } = -1;

    public int DestStateIndex { get; set; }

    /// The cross fade, in seconds.
    public float Duration { get; set; } = 0.25f;

    /// Whether the source has to reach a point in its own playback first, which is what keeps a
    /// transition from cutting an attack's swing in half.
    public bool HasExitTime { get; set; }

    public float ExitTime { get; set; } = 1.0f;

    /// LOWER WINS, so a nought priority beats everything and the default set of transitions is
    /// resolved in the order they read.
    public int Priority { get; set; }

    /// While this transition's fade runs, its destination's transitions may fire; one that does
    /// fades on from the pose of that moment. Off, the fade always finishes first.
    public bool Interruptible { get; set; }

    public List<AnimationGraphCondition> Conditions { get; } = [];

    public void AddBoolCondition(int parameterIndex, bool expected = true) =>
        Conditions.Add(new AnimationGraphCondition(parameterIndex, ComparisonOp.Equal,
            expected ? 1.0f : 0.0f));

    public void AddFloatCondition(int parameterIndex, ComparisonOp op, float threshold) =>
        Conditions.Add(new AnimationGraphCondition(parameterIndex, op, threshold));

    public void AddIntCondition(int parameterIndex, ComparisonOp op, int threshold) =>
        Conditions.Add(new AnimationGraphCondition(parameterIndex, op, threshold));

    /// EVERY condition has to hold. An empty set is unconditional, which is how a state that
    /// simply follows another is spelled.
    public bool EvaluateConditions(IReadOnlyList<AnimationGraphParameter> parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        foreach (AnimationGraphCondition condition in Conditions)
        {
            if ((condition.ParameterIndex < 0) || (condition.ParameterIndex >= parameters.Count))
            {
                return false;
            }

            if (!condition.Evaluate(parameters[condition.ParameterIndex]))
            {
                return false;
            }
        }

        return true;
    }
}

/// Anything that produces a pose: a clip, or a blend tree over several.
///
/// A caller that needs the concrete node asks for it with a cast; there is no kind tag to keep in
/// agreement with the class.
public interface IAnimationStateNode
{
    /// The length in seconds of whatever this would play right now.
    float Duration { get; }

    /// Evaluates at a NORMALISED time, nought to one, so a state machine can cross fade two clips
    /// of different lengths without knowing either one's duration.
    void Evaluate(Skeleton skeleton, float normalizedTime, Span<BoneTransform> outPoses);

    /// Fires whatever the span crossed, both times NORMALISED.
    void FireEvents(float prevNormalizedTime, float currentNormalizedTime, bool looping,
        AnimationEventHandler? handler);

    /// The root motion the node carries from `from` to `to`, normalized and UNWRAPPED (past one is
    /// a later loop), blended as the node blends its poses. None by default.
    ///
    /// A DEFAULT INTERFACE MEMBER, as the Beef's was. It is reachable only through the interface,
    /// which is how every caller here reaches it.
    RootMotionDelta RootMotion(float fromNormalized, float toNormalized, bool looping) => default;
}

/// A state that plays ONE clip, which is BORROWED.
public sealed class ClipStateNode : IAnimationStateNode
{
    public ClipStateNode(AnimationClip? clip) => Clip = clip;

    public AnimationClip? Clip { get; }

    public float Duration => Clip?.Duration ?? 0.0f;

    public void Evaluate(Skeleton skeleton, float normalizedTime, Span<BoneTransform> outPoses)
    {
        if (Clip == null)
        {
            return;
        }

        AnimationSampler.SampleClip(Clip, skeleton, normalizedTime * Clip.Duration, outPoses);
    }

    public RootMotionDelta RootMotion(float fromNormalized, float toNormalized, bool looping) =>
        Animation.RootMotion.ClipRootMotionNormalized(Clip, fromNormalized, toNormalized, looping);

    public void FireEvents(float prevNormalizedTime, float currentNormalizedTime, bool looping,
        AnimationEventHandler? handler) =>
        ClipEvents.Fire(Clip, prevNormalizedTime, currentNormalizedTime, looping, handler);
}

/// A state: one node, and how it is played.
///
/// The Beef carried an `ownsNode` flag and a destructor that deleted the node when it was set, so
/// a graph built in one place and handed over could own what it made. The collector owns it either
/// way, so the flag and the second constructor are gone: a state simply holds its node.
public sealed class AnimationGraphState
{
    public AnimationGraphState(string name, IAnimationStateNode? node)
    {
        Name = name;
        Node = node;
    }

    public string Name { get; set; }

    public IAnimationStateNode? Node { get; }

    public float Speed { get; set; } = 1.0f;

    public bool Loop { get; set; } = true;

    public float Duration => Node?.Duration ?? 0.0f;
}

/// One clip on a blend tree's axis, at the parameter value it plays purely at.
public struct BlendTree1DEntry
{
    public float Threshold;

    /// BORROWED.
    public AnimationClip? Clip;

    public BlendTree1DEntry(float threshold, AnimationClip? clip)
    {
        Threshold = threshold;
        Clip = clip;
    }
}
