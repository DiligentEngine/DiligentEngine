using Diligent.Core;
using Diligent.Physics;
using Diligent.Physics.Resource;
using Diligent.Render;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Engine.Physics;

/// The body wireframes.
///
/// The colour says what a body IS at a glance: green is an awake dynamic one, grey a sleeping one,
/// blue static or kinematic, and amber a trigger.
public static class PhysicsDebugDraw
{
    /// A plane draws as a bounded grid patch, which reads far better than one enormous quad.
    private const int PlaneCells = 10;

    private const float PlaneMaxExtent = 25.0f;

    private static readonly Color Trigger = new Color(1.0f, 0.8f, 0.2f, 1.0f);
    private static readonly Color Awake = new Color(0.3f, 1.0f, 0.4f, 1.0f);
    private static readonly Color Asleep = new Color(0.5f, 0.6f, 0.5f, 1.0f);
    private static readonly Color Static = new Color(0.4f, 0.6f, 1.0f, 1.0f);
    private static readonly Color Grounded = new Color(0.2f, 0.9f, 0.9f, 1.0f);
    private static readonly Color Airborne = new Color(0.9f, 0.5f, 0.9f, 1.0f);

    public static void Draw(PhysicsSceneSystem system, DebugDraw draw)
    {
        System.ArgumentNullException.ThrowIfNull(system);
        System.ArgumentNullException.ThrowIfNull(draw);

        IPhysicsWorld? world = system.World;
        Scene? scene = system.OwningScene;
        if ((world == null) || (scene == null))
        {
            return;
        }

        RigidBodyComponentManager? bodies = scene.GetSystem<RigidBodyComponentManager>();
        bodies?.ForEach((ref RigidBodyComponent component, EntityHandle entity) =>
            DrawBody(scene, world, draw, ref component, entity));

        CharacterComponentManager? characters = scene.GetSystem<CharacterComponentManager>();
        characters?.ForEach((ref CharacterComponent component, EntityHandle entity) =>
        {
            if (!component.Character.IsValid)
            {
                return;
            }

            Float3 position = world.CharacterPosition(component.Character);
            Color color = (component.Ground == CharacterGround.OnGround) ? Grounded : Airborne;

            draw.DrawWireSphere(new Float3(position.X, position.Y + component.HalfHeight,
                position.Z), component.Radius, color);
            draw.DrawWireSphere(new Float3(position.X, position.Y - component.HalfHeight,
                position.Z), component.Radius, color);
            draw.DrawWireBoxCenter(position, new Float3(component.Radius, component.HalfHeight,
                component.Radius), color);
        });
    }

    private static void DrawBody(Scene scene, IPhysicsWorld world, DebugDraw draw,
        ref RigidBodyComponent component, EntityHandle entity)
    {
        if (!component.Body.IsValid)
        {
            return;
        }

        world.GetBodyTransform(component.Body, out Float3 position, out Quaternion rotation);

        Color color = component.IsTrigger
            ? Trigger
            : (component.EffectiveMotion == MotionKind.Dynamic)
                ? (world.IsActive(component.Body) ? Awake : Asleep)
                : Static;

        Float4x4 worldMatrix =
            new Transform(position, rotation, new Float3(1, 1, 1)).ToMatrix();

        switch (component.Shape)
        {
            case ShapeKind.Box:
                draw.DrawTransformedBox(new Float3(-component.HalfExtents.X,
                    -component.HalfExtents.Y, -component.HalfExtents.Z), component.HalfExtents,
                    worldMatrix, color);
                break;

            case ShapeKind.Sphere:
                draw.DrawWireSphere(position, component.Radius, color);
                break;

            case ShapeKind.Capsule:
                draw.DrawWireSphere(position, component.Radius, color);
                draw.DrawTransformedBox(
                    new Float3(-component.Radius, -(component.HalfHeight + component.Radius),
                        -component.Radius),
                    new Float3(component.Radius, component.HalfHeight + component.Radius,
                        component.Radius),
                    worldMatrix, color);
                break;

            case ShapeKind.Plane:
                float extent = Min(component.PlaneHalfExtent, PlaneMaxExtent);
                for (int g = -PlaneCells; g <= PlaneCells; g++)
                {
                    float offset = extent * g / PlaneCells;
                    draw.DrawLine(TransformPoint(new Float3(offset, 0, -extent), worldMatrix),
                        TransformPoint(new Float3(offset, 0, extent), worldMatrix), color);
                    draw.DrawLine(TransformPoint(new Float3(-extent, 0, offset), worldMatrix),
                        TransformPoint(new Float3(extent, 0, offset), worldMatrix), color);
                }

                break;

            case ShapeKind.Heightfield:
                // The footprint's BOX rather than a per cell wireframe: honest about where the
                // surface is without walking every sample.
                Heightfield.Heightfield? heightfield = component.Heightfield.Get;
                if (heightfield != null)
                {
                    Float2 size = heightfield.WorldSize;
                    draw.DrawTransformedBox(
                        new Float3(-size.X * 0.5f, heightfield.MinY, -size.Y * 0.5f),
                        new Float3(size.X * 0.5f, heightfield.MaxY, size.Y * 0.5f),
                        worldMatrix, color);
                }

                break;

            case ShapeKind.Cooked:
                CollisionShape? cooked = component.CollisionShape.Get;
                if (cooked != null)
                {
                    // The outline is authored at unit scale, so the entity's scale re-applies.
                    Float4x4 shapeMatrix = Decompose(scene.GetWorldMatrix(entity),
                        out _, out _, out Float3 scale)
                        ? new Transform(position, rotation, scale).ToMatrix()
                        : worldMatrix;

                    for (int t = 0; (t + 2) < cooked.Outline.Count; t += 3)
                    {
                        Float3 a = TransformPoint(cooked.Outline[t + 0], shapeMatrix);
                        Float3 b = TransformPoint(cooked.Outline[t + 1], shapeMatrix);
                        Float3 c = TransformPoint(cooked.Outline[t + 2], shapeMatrix);
                        draw.DrawLine(a, b, color);
                        draw.DrawLine(b, c, color);
                        draw.DrawLine(c, a, color);
                    }
                }

                break;

            default:
                break;
        }
    }
}
