using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Animation;

public enum InterpolationMode
{
    Step,
    Linear,
    CubicSpline,
}

public enum PlaybackState
{
    Stopped,
    Playing,
    Paused,
}

public enum LayerBlendMode
{
    /// Replaces what is underneath, weighted.
    Override,

    /// ADDS its difference from the bind pose, so a lean or a breath rides on top of whatever is
    /// playing rather than replacing it.
    Additive,
}

/// What a fired event is delivered to: its name, and the time in the clip it was placed at.
///
/// The Beef passed a StringView BORROWED for the call, so a handler that kept the name copied it.
/// A C# string is a reference the collector keeps alive, so a handler may simply keep it.
public delegate void AnimationEventHandler(string name, float time);

/// One keyed value at a time. The tangents are read only by a cubic spline.
public struct Keyframe<T>
    where T : struct
{
    public float Time;
    public T Value;
    public T InTangent;
    public T OutTangent;

    public Keyframe(float time, T value)
    {
        Time = time;
        Value = value;
    }

    public Keyframe(float time, T value, T inTangent, T outTangent)
    {
        Time = time;
        Value = value;
        InTangent = inTangent;
        OutTangent = outTangent;
    }
}

/// The pair of keyframes a sample time falls between, and how far along it sits.
public struct KeyframeLookup
{
    public int Prev;
    public int Next;
    public float T;

    public KeyframeLookup()
    {
        Prev = -1;
        Next = -1;
    }

    public KeyframeLookup(int prev, int next, float t)
    {
        Prev = prev;
        Next = next;
        T = t;
    }

    public readonly bool IsValid => Prev >= 0;
}

/// One node of a skeleton.
///
/// A class owned by the skeleton's bone list: the children list makes it own storage, and a value
/// type holding one would copy that list on every read.
public sealed class Bone
{
    public string Name { get; set; } = string.Empty;

    public int Index { get; set; }

    /// Minus one is a root.
    public int ParentIndex { get; set; } = -1;

    /// Where it sits relative to its parent when nothing is animating it.
    public BoneTransform LocalBindPose = new BoneTransform();

    /// Model space into bone space.
    public Float4x4 InverseBindPose = Float4x4.Identity();

    /// The transform of the ancestors an import DID NOT bring across, which is where an axis
    /// convention from the source file ends up. Applied to a root in place of a parent.
    public Float4x4 RootCorrection = Float4x4.Identity();

    public List<int> Children { get; } = [];
}

/// A named moment in a clip, which fires as playback crosses it.
public sealed class AnimationEvent
{
    public AnimationEvent()
    {
    }

    public AnimationEvent(float time, string name)
    {
        Time = time;
        Name = name;
    }

    public float Time { get; set; }

    public string Name { get; set; } = string.Empty;
}

/// One evaluated pose: a NON OWNING view over per bone local transforms, and the morph weights
/// beside them.
///
/// The arrays it points at must outlive it. A pose is passed down an evaluation chain many times
/// per frame, and copying the bones at each step would be the most expensive thing in the graph.
///
/// A REF STRUCT, which is what makes that promise in C#: a struct holding a Span cannot be a
/// field, boxed or captured, so the compiler refuses the one mistake the Beef's comment could only
/// ask a reader not to make. Nothing in the module stored a pose, so nothing is given up.
public readonly ref struct AnimationPose
{
    public AnimationPose(Span<BoneTransform> bones) => BoneTransforms = bones;

    public AnimationPose(Span<BoneTransform> bones, Span<float> morphs)
    {
        BoneTransforms = bones;
        MorphWeights = morphs;
    }

    public Span<BoneTransform> BoneTransforms { get; }

    /// Per morph target. Empty until a clip carries any.
    public Span<float> MorphWeights { get; }

    public int BoneCount => BoneTransforms.Length;

    public bool HasMorphWeights => MorphWeights.Length > 0;
}

/// The easing curves, one for one with Core's family of them.
///
/// THE ORDER IS THE SERIALIZED VALUE, and several tools index by it, so a new curve is appended
/// rather than inserted.
public enum EasingType
{
    Linear = 0,
    EaseInQuadratic,
    EaseOutQuadratic,
    EaseInOutQuadratic,
    EaseInCubic,
    EaseOutCubic,
    EaseInOutCubic,
    EaseInQuartic,
    EaseOutQuartic,
    EaseInOutQuartic,
    EaseInQuintic,
    EaseOutQuintic,
    EaseInOutQuintic,
    EaseInSin,
    EaseOutSin,
    EaseInOutSin,
    EaseInExponential,
    EaseOutExponential,
    EaseInOutExponential,
    EaseInCircular,
    EaseOutCircular,
    EaseInOutCircular,
    EaseInBack,
    EaseOutBack,
    EaseInOutBack,
    EaseInElastic,
    EaseOutElastic,
    EaseInOutElastic,
    EaseInBounce,
    EaseOutBounce,
    EaseInOutBounce,
}

/// The bridge from the serializable curve name to the maths.
public static class Easing
{
    /// How many curves there are. The Beef put this on the enum itself, which C# cannot do.
    public const int Count = 31;

    /// The function a type names. NEVER null: an unknown value is linear, because a curve that
    /// cannot be resolved should play straight rather than not at all.
    public static EasingFunction ToFunction(EasingType type) =>
        type switch
        {
            EasingType.EaseInQuadratic => Core.Math.EaseInQuadratic,
            EasingType.EaseOutQuadratic => Core.Math.EaseOutQuadratic,
            EasingType.EaseInOutQuadratic => Core.Math.EaseInOutQuadratic,
            EasingType.EaseInCubic => Core.Math.EaseInCubic,
            EasingType.EaseOutCubic => Core.Math.EaseOutCubic,
            EasingType.EaseInOutCubic => Core.Math.EaseInOutCubic,
            EasingType.EaseInQuartic => Core.Math.EaseInQuartic,
            EasingType.EaseOutQuartic => Core.Math.EaseOutQuartic,
            EasingType.EaseInOutQuartic => Core.Math.EaseInOutQuartic,
            EasingType.EaseInQuintic => Core.Math.EaseInQuintic,
            EasingType.EaseOutQuintic => Core.Math.EaseOutQuintic,
            EasingType.EaseInOutQuintic => Core.Math.EaseInOutQuintic,
            EasingType.EaseInSin => Core.Math.EaseInSin,
            EasingType.EaseOutSin => Core.Math.EaseOutSin,
            EasingType.EaseInOutSin => Core.Math.EaseInOutSin,
            EasingType.EaseInExponential => Core.Math.EaseInExponential,
            EasingType.EaseOutExponential => Core.Math.EaseOutExponential,
            EasingType.EaseInOutExponential => Core.Math.EaseInOutExponential,
            EasingType.EaseInCircular => Core.Math.EaseInCircular,
            EasingType.EaseOutCircular => Core.Math.EaseOutCircular,
            EasingType.EaseInOutCircular => Core.Math.EaseInOutCircular,
            EasingType.EaseInBack => Core.Math.EaseInBack,
            EasingType.EaseOutBack => Core.Math.EaseOutBack,
            EasingType.EaseInOutBack => Core.Math.EaseInOutBack,
            EasingType.EaseInElastic => Core.Math.EaseInElastic,
            EasingType.EaseOutElastic => Core.Math.EaseOutElastic,
            EasingType.EaseInOutElastic => Core.Math.EaseInOutElastic,
            EasingType.EaseInBounce => Core.Math.EaseInBounce,
            EasingType.EaseOutBounce => Core.Math.EaseOutBounce,
            EasingType.EaseInOutBounce => Core.Math.EaseInOutBounce,

            // Linear, and anything unrecognised.
            _ => Core.Math.EaseInLinear,
        };

    /// Shapes an interpolation factor. Linear short circuits, since it is by far the most common
    /// and a call through a delegate to return the argument is waste.
    public static float Apply(EasingType type, float t) =>
        (type == EasingType.Linear) ? t : ToFunction(type)(t);
}

/// The keyframes for ONE property of ONE bone.
public sealed class AnimationTrack<T>
    where T : struct
{
    public int BoneIndex { get; set; }

    public InterpolationMode Interpolation { get; set; } = InterpolationMode.Linear;

    public List<Keyframe<T>> Keyframes { get; } = [];

    public void AddKeyframe(float time, T value) => Keyframes.Add(new Keyframe<T>(time, value));

    public void AddKeyframe(float time, T value, T inTangent, T outTangent) =>
        Keyframes.Add(new Keyframe<T>(time, value, inTangent, outTangent));

    /// A STABLE insertion sort, which is the right one here: keyframes arrive from an import
    /// already in time order, so this is a linear pass that touches nothing, and two keys at the
    /// same time keep the order they were authored in.
    ///
    /// List.Sort would have been shorter and is NOT a replacement: it is unstable, so two keys at
    /// one time could swap, and a clip that already arrives sorted would still pay for a quicksort.
    public void SortKeyframes()
    {
        for (int i = 1; i < Keyframes.Count; i++)
        {
            Keyframe<T> key = Keyframes[i];
            int j = i;
            while ((j > 0) && (Keyframes[j - 1].Time > key.Time))
            {
                Keyframes[j] = Keyframes[j - 1];
                j--;
            }

            Keyframes[j] = key;
        }
    }

    /// The interval around a time, CLAMPED at both ends: before the first key and after the last
    /// one both hold, rather than extrapolating off the end of the animation.
    public KeyframeLookup FindKeyframes(float time)
    {
        int count = Keyframes.Count;
        if (count == 0)
        {
            return new KeyframeLookup(-1, -1, 0.0f);
        }

        if ((count == 1) || (time <= Keyframes[0].Time))
        {
            return new KeyframeLookup(0, 0, 0.0f);
        }

        if (time >= Keyframes[count - 1].Time)
        {
            return new KeyframeLookup(count - 1, count - 1, 0.0f);
        }

        // A binary search rather than a walk: a long clip scrubbed to an arbitrary time is the
        // editor's normal case, not a rare one.
        int low = 0;
        int high = count - 1;
        while (low < (high - 1))
        {
            int mid = (low + high) / 2;
            if (Keyframes[mid].Time <= time)
            {
                low = mid;
            }
            else
            {
                high = mid;
            }
        }

        float span = Keyframes[high].Time - Keyframes[low].Time;
        float t = (span > 0.0f) ? ((time - Keyframes[low].Time) / span) : 0.0f;
        return new KeyframeLookup(low, high, t);
    }
}
