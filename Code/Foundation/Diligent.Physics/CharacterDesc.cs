using Diligent.Core;

namespace Diligent.Physics;

/// What one character controller asks for.
///
/// It is NOT a rigid body: a kinematic capsule swept with slope and step handling, which pushes
/// dynamic bodies up to its strength. The CALLER owns the velocity policy, folding gravity and
/// jumping into the velocity it sets each step.
public struct CharacterDesc
{
    public float CapsuleRadius;

    /// The cylinder's half length, so the total height is twice this plus twice the radius.
    public float CapsuleHalfHeight;

    public float MaxSlopeDegrees;

    /// In kilograms, which is what the impulses given to a pushed body are scaled by.
    public float Mass;

    /// The most it can push with, in newtons.
    public float MaxStrength;

    /// How high a stair it climbs in one step.
    public float StepUp;

    /// How far below it scans to stay stuck to the floor.
    public float StepDown;

    public Float3 Position;
    public ulong UserData;

    public CharacterDesc()
    {
        CapsuleRadius = 0.35f;
        CapsuleHalfHeight = 0.55f;
        MaxSlopeDegrees = 50.0f;
        Mass = 70.0f;
        MaxStrength = 100.0f;
        StepUp = 0.4f;
        StepDown = 0.5f;
        Position = new Float3(0, 0, 0);
        UserData = 0;
    }
}
