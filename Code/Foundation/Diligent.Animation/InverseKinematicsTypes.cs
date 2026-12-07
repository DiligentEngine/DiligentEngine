using Diligent.Core;

namespace Diligent.Animation;

/// What a solve did: whether the chain's end reached its target, and how far it missed (a distance
/// for a two bone chain, an angle in radians for an aim). Valid is false when the bones do not
/// form the chain (a bad index, or a bone not below the one before it); nothing changed then.
/// BeyondLimits is an aim's: the target lies past its turn or its tilt from the animated direction
/// (reported at any weight, nought included, so a caller that fades an aim out beyond its limits
/// can tell when the target comes back).
public struct IkResult
{
    public bool Valid;
    public bool Reached;
    public bool BeyondLimits;
    public float Error;
}

/// A two bone chain (a thigh, a shin, a foot; an upper arm, a forearm, a hand). Each bone must be
/// below the one before it; twist bones between them are carried along.
public struct TwoBoneIkChain
{
    public int Start;
    public int Mid;
    public int End;

    public TwoBoneIkChain()
    {
        Start = -1;
        Mid = -1;
        End = -1;
    }

    public TwoBoneIkChain(int start, int mid, int end)
    {
        Start = start;
        Mid = mid;
        End = end;
    }
}

/// CONSTRUCT IT WITH `new`: TargetRotation defaults to the identity and Weight to one, so a
/// defaulted one carries a zero quaternion and no weight at all.
public struct TwoBoneIkSettings
{
    /// Model space.
    public Float3 Target;

    /// Turn the end bone to TargetRotation as well.
    public bool MatchRotation;

    /// Model space.
    public Quaternion TargetRotation;

    /// The bend plane, first that applies: a pole (the mid joint bends toward it), the animated
    /// chain's own bend, the bind pose's bend, then HingeAxis. A knee and an elbow bend opposite
    /// ways, so the hinge has no default: it is the mid joint's rotation axis in the START bone's
    /// local space (the mid moves toward cross(hinge, chain direction)).
    public bool HasPole;

    /// Model space.
    public Float3 Pole;

    public Float3 HingeAxis;

    /// Nought leaves the pose as it was, byte for byte.
    public float Weight;

    /// A DETACHED end (an end bone not below the mid: asset pack rigs export feet and hands as IK
    /// target bones off the root, the shin or forearm with no child) is moved to the target itself
    /// (blended by the weight, turned with MatchRotation), and the chain bends all the way to meet
    /// it with its tip: the point of the mid bone that met the end, by default where the pose this
    /// solve receives has them (keeping any gap the baked rig left), or Tip (in the mid bone's
    /// space) with UseTip. With no end bone (minus one) and UseTip, the tip is the end.
    public bool UseTip;

    public Float3 Tip;

    public TwoBoneIkSettings()
    {
        TargetRotation = Quaternion.Identity;
        Weight = 1.0f;
    }
}

/// An aim (a head, a spine sharing a turn, a weapon): the last bone's aim axis points at the
/// target, each bone taking its share of the swing still to go. Its reach is two limits from the
/// animated aim, as a neck has: a turn to either side (about the animated up axis) and a tilt up
/// or down. A target past them is held at them, turned toward its side: a target behind turns the
/// aim as far as it goes to that side, never up and over the top.
///
/// CONSTRUCT IT WITH `new`: five of its fields default non-zero, so a defaulted one aims along no
/// axis with no reach and no weight.
public struct AimIkSettings
{
    /// Model space.
    public Float3 Target;

    /// In the last bone's local space.
    public Float3 AimAxis;

    /// In the last bone's local space.
    public Float3 UpAxis;

    /// The direction the up axis leans toward after the swing; without one, the animated up is
    /// kept (no roll drifts in from the swing).
    public bool HasUp;

    /// Model space.
    public Float3 Up;

    /// To either side of the animated aim.
    public float MaxTurn;

    /// Above or below the animated aim.
    public float MaxTilt;

    public float Weight;

    public AimIkSettings()
    {
        AimAxis = new Float3(0, 0, 1);
        UpAxis = new Float3(0, 1, 0);
        MaxTurn = 60.0f * Core.Math.DegToRad;
        MaxTilt = 45.0f * Core.Math.DegToRad;
        Weight = 1.0f;
    }
}

/// One leg of a foot solve: its two bone chain (the end bone is the foot) and the hinge for a
/// straight chain with a straight bind pose.
public struct FootIkLeg
{
    public TwoBoneIkChain Chain;
    public Float3 HingeAxis;

    public FootIkLeg() => Chain = new TwoBoneIkChain();

    public FootIkLeg(TwoBoneIkChain chain, Float3 hingeAxis)
    {
        Chain = chain;
        HingeAxis = hingeAxis;
    }
}

/// What is under a foot, found by the caller (a physics probe, in the engine): model space.
public struct FootGround
{
    public bool Hit;
    public Float3 Point;
    public Float3 Normal;

    public FootGround() => Normal = new Float3(0, 1, 0);

    public FootGround(Float3 point, Float3 normal)
    {
        Hit = true;
        Point = point;
        Normal = normal;
    }
}

/// CONSTRUCT IT WITH `new`: every rate and limit defaults non-zero.
public struct FootIkSettings
{
    /// Model space.
    public Float3 Up;

    /// The height along up of the ground the animation was made on: nought when the model's
    /// origin is at its feet (every imported sample rig); a rig whose origin is elsewhere says
    /// where.
    public float GroundHeight;

    /// The most the pelvis lowers to let the lower foot reach.
    public float PelvisDropMax;

    /// A foot turns to its ground's slope up to this.
    public float MaxTilt;

    /// A foot animated higher than this is swinging: it fades out by twice it.
    public float LiftHeight;

    /// Easing per second while a foot or the pelvis rises.
    public float RaiseRate;

    /// And while it lowers: slower, a foot settles onto the ground.
    public float LowerRate;

    public float Weight;

    public FootIkSettings()
    {
        Up = new Float3(0, 1, 0);
        PelvisDropMax = 0.3f;
        MaxTilt = 30.0f * Core.Math.DegToRad;
        LiftHeight = 0.15f;
        RaiseRate = 20.0f;
        LowerRate = 8.0f;
        Weight = 1.0f;
    }
}

/// The eased corrections a foot solve carries from one frame to the next (the caller keeps one per
/// character). The first solve takes its goals at once.
///
/// The Beef declared `float[InverseKinematics.MaxFootIkLegs]`, a fixed buffer in the struct;
/// Core's Buffer4 is C#'s counterpart and the same four floats inline.
public struct FootIkState
{
    public bool Primed;
    public float Pelvis;

    /// How far each foot rises (or falls) to its ground.
    public Buffer4<float> Offset;

    /// How planted each foot is: nought swinging or with no ground, one down.
    public Buffer4<float> Plant;
}

public struct FootIkResult
{
    public bool Valid;

    /// Along up, nought or below.
    public float PelvisOffset;

    /// Each foot's miss after its solve.
    public Buffer4<float> FootError;
}
