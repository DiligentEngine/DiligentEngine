using System;
using System.Text;
using Diligent.Physics;

namespace Diligent.Engine.Physics;

/// What a backend (with its features) cannot run of a component as authored, said for the log and
/// the inspector, appended; nothing when it runs all of it. A shape kind it lacks leaves the body
/// (or the collider) out; a body asking continuous collision of a backend without it runs without;
/// a character or a joint kind it lacks is not made, so the component does nothing and its script
/// calls return their failure values.
public static class PhysicsUnsupported
{
    /// A shape kind only some backends have, which this one lacks.
    public static bool LacksShape(PhysicsFeatures features, ShapeKind shape) =>
        ((shape == ShapeKind.Heightfield) && !features.Heightfields)
        || ((shape == ShapeKind.Plane) && !features.Planes);

    public static string ShapeName(ShapeKind shape) =>
        (shape == ShapeKind.Plane) ? "plane" : "heightfield";

    public static string JointKindName(JointKind kind) => kind switch
    {
        JointKind.Fixed => "fixed",
        JointKind.Point => "point",
        JointKind.Hinge => "hinge",
        JointKind.Slider => "slider",
        JointKind.Distance => "distance",
        _ => "unknown",
    };

    public static void RigidBody(string backend, PhysicsFeatures features,
        in RigidBodyComponent component, StringBuilder outWhy)
    {
        ArgumentNullException.ThrowIfNull(outWhy);

        if (LacksShape(features, component.Shape))
        {
            _ = outWhy.Append($"The '{backend}' physics backend has no {ShapeName(component.Shape)} shape: this body is left out.");
        }
        else if (component.ContinuousCollision && !features.ContinuousCollision)
        {
            _ = outWhy.Append($"The '{backend}' physics backend has no continuous collision: this body runs without it.");
        }
    }

    public static void Collider(string backend, PhysicsFeatures features,
        in ColliderComponent component, StringBuilder outWhy)
    {
        ArgumentNullException.ThrowIfNull(outWhy);

        if (LacksShape(features, component.Shape))
        {
            _ = outWhy.Append($"The '{backend}' physics backend has no {ShapeName(component.Shape)} shape: this collider is left out.");
        }
    }

    public static void Joint(string backend, PhysicsFeatures features,
        in JointComponent component, StringBuilder outWhy)
    {
        ArgumentNullException.ThrowIfNull(outWhy);

        if (!features.HasJoint(component.Kind))
        {
            _ = outWhy.Append($"The '{backend}' physics backend has no {JointKindName(component.Kind)} joint: this joint is not made.");
        }
    }

    public static void Character(string backend, PhysicsFeatures features, StringBuilder outWhy)
    {
        ArgumentNullException.ThrowIfNull(outWhy);

        if (!features.CharacterController)
        {
            _ = outWhy.Append($"The '{backend}' physics backend has no character controller: this character is not made.");
        }
    }
}
