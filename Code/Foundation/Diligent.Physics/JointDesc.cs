using Diligent.Core;

namespace Diligent.Physics;

/// What one joint asks for.
public struct JointDesc
{
    public JointKind Kind;

    /// Required.
    public BodyId BodyA;

    /// Invalid anchors the joint to the WORLD.
    public BodyId BodyB;

    /// The world space pivot, which is the hinge, point and slider origin.
    public Float3 Anchor;

    /// The world space hinge rotation or slider travel axis.
    public Float3 Axis;

    /// A hinge's limits in radians, the minimum within minus pi to nought and the maximum within
    /// nought to pi; a slider's in metres around the rest point. A minimum ABOVE the maximum is
    /// unlimited.
    public float LimitMin;
    public float LimitMax;

    /// A distance joint's range. Below nought keeps the distance it started at.
    public float MinDistance;
    public float MaxDistance;

    /// The velocity motor: radians per second and a torque limit for a hinge, metres per second
    /// and a force limit for a slider.
    public bool MotorEnabled;
    public float MotorTargetVelocity;
    public float MotorLimit;

    public JointDesc()
    {
        Kind = JointKind.Fixed;
        BodyA = new BodyId();
        BodyB = new BodyId();
        Anchor = new Float3(0, 0, 0);
        Axis = new Float3(0, 1, 0);
        LimitMin = 1.0f;
        LimitMax = -1.0f;
        MinDistance = -1.0f;
        MaxDistance = -1.0f;
        MotorEnabled = false;
        MotorTargetVelocity = 0.0f;
        MotorLimit = 3.4e38f;
    }
}
