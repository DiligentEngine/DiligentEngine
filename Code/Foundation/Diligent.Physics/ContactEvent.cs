using Diligent.Core;

namespace Diligent.Physics;

/// One contact, buffered during a step and drained after it.
public struct ContactEvent
{
    public ContactKind Kind;
    public BodyId BodyA;
    public BodyId BodyB;
    public ulong UserA;
    public ulong UserB;

    /// The contact geometry, which only a Begin or a TriggerEnter carries: an End has no manifold
    /// to read it from. Both are world space, and the normal points from B toward A.
    public Float3 Point;
    public Float3 Normal;

    /// The impact's APPROACH SPEED: the magnitude of the two bodies' relative velocity along the
    /// contact normal, which is how hard they met.
    ///
    /// Deliberately NOT a solver impulse. Jolt does not surface the true impulse cleanly as a
    /// contact is added, so approach speed is the honest measure rather than a guess dressed up
    /// as one.
    public float Speed;

    public ContactEvent()
    {
        Kind = ContactKind.Begin;
        BodyA = new BodyId();
        BodyB = new BodyId();
        UserA = 0;
        UserB = 0;
        Point = new Float3(0, 0, 0);
        Normal = new Float3(0, 0, 0);
        Speed = 0.0f;
    }
}
