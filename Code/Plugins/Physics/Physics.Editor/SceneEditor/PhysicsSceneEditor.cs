using System;
using System.Runtime.CompilerServices;
using System.Text;
using Diligent.Editor.Scene;
using Diligent.Engine.Physics;
using Diligent.Physics;
using Diligent.Scenes;

namespace Diligent.Editor.Physics;

/// What physics adds to the scene editor, registered through the editor's gizmo providers and
/// inspector extras so the scene editor names no physics:
///   - the collider gizmos under Show Colliders: a rigid body's shape, a compound child's, a
///     character's capsule and a joint's anchor and axis, drawn from component data with no world;
///   - the physics block's collision groups, a section of the scene's settings
///     (CollisionGroupsSource);
///   - notes under a component's header: a rigid body whose shape is Cooked with no collision
///     shape set has no collider, and a physics component the active backend cannot run as
///     authored (a character with no character controller, a joint kind, a plane or heightfield
///     shape, continuous collision) says what happens to it instead. Each follows an edit, not
///     only a rebuild.
public static class PhysicsSceneEditor
{
    /// The note under a rigid body whose shape is Cooked with no collision shape set.
    public const string NoColliderText =
        "Shape is Cooked but no collision shape is set - this body has no collider. Assign one "
        + "(import a mesh with Generate collision, or create a Collision Shape asset).";

    /// The name of the note on what the active backend cannot run.
    public const string BackendNoticeName = "Physics backend";

    private static bool s_registered;

    /// What one entity's component of a kind is that the backend cannot run, appended.
    public delegate void UnsupportedCheck(Diligent.Scenes.Scene scene, EntityHandle e,
        string backend, PhysicsFeatures features, StringBuilder outWhy);

    /// Registers what physics adds to the scene editor (idempotent): the gizmo provider and the
    /// inspector extras, in the editor's own registries.
    public static void Register()
    {
        if (s_registered)
        {
            return;
        }

        s_registered = true;
        GizmoRendererProviders.Register(AddGizmos);
        RegisterInspectorExtras();
    }

    /// Takes it out again.
    public static void Unregister()
    {
        if (!s_registered)
        {
            return;
        }

        s_registered = false;
        GizmoRendererProviders.Unregister(AddGizmos);
        RemoveInspectorExtras();
    }

    /// The physics gizmos, into a scene page's registry (a GizmoRendererProviders provider).
    public static void AddGizmos(GizmoRendererRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        registry.Register(new PhysicsColliderGizmoRenderer());
        registry.Register(new ChildColliderGizmoRenderer());
        registry.Register(new CharacterColliderGizmoRenderer());
        registry.Register(new JointGizmoRenderer());
    }

    /// The physics notes and the collision groups section, into the inspector's registry.
    public static void RegisterInspectorExtras()
    {
        InspectorExtrasRegistry.Register(typeof(RigidBodyComponent), AddNoCollider);
        InspectorExtrasRegistry.Register(typeof(RigidBodyComponent), extras => AddUnsupported(
            extras, (scene, e, backend, features, outWhy) =>
            {
                RigidBodyComponentManager? manager = scene.GetSystem<RigidBodyComponentManager>();
                if (manager != null)
                {
                    ref readonly RigidBodyComponent c = ref manager.Get(e);
                    if (!Unsafe.IsNullRef(in c))
                    {
                        PhysicsUnsupported.RigidBody(backend, features, c, outWhy);
                    }
                }
            }));
        InspectorExtrasRegistry.Register(typeof(ColliderComponent), extras => AddUnsupported(
            extras, (scene, e, backend, features, outWhy) =>
            {
                ColliderComponentManager? manager = scene.GetSystem<ColliderComponentManager>();
                if (manager != null)
                {
                    ref readonly ColliderComponent c = ref manager.Get(e);
                    if (!Unsafe.IsNullRef(in c))
                    {
                        PhysicsUnsupported.Collider(backend, features, c, outWhy);
                    }
                }
            }));
        InspectorExtrasRegistry.Register(typeof(JointComponent), extras => AddUnsupported(
            extras, (scene, e, backend, features, outWhy) =>
            {
                JointComponentManager? manager = scene.GetSystem<JointComponentManager>();
                if (manager != null)
                {
                    ref readonly JointComponent c = ref manager.Get(e);
                    if (!Unsafe.IsNullRef(in c))
                    {
                        PhysicsUnsupported.Joint(backend, features, c, outWhy);
                    }
                }
            }));
        InspectorExtrasRegistry.Register(typeof(CharacterComponent), extras => AddUnsupported(
            extras, (scene, e, backend, features, outWhy) =>
            {
                CharacterComponentManager? manager = scene.GetSystem<CharacterComponentManager>();
                if ((manager != null) && manager.HasComponent(e))
                {
                    PhysicsUnsupported.Character(backend, features, outWhy);
                }
            }));
        InspectorExtrasRegistry.Register(typeof(PhysicsSceneSettings), AddCollisionGroups);
    }

    /// Takes them out of the inspector's registry again.
    public static void RemoveInspectorExtras()
    {
        InspectorExtrasRegistry.Remove(typeof(RigidBodyComponent));
        InspectorExtrasRegistry.Remove(typeof(ColliderComponent));
        InspectorExtrasRegistry.Remove(typeof(JointComponent));
        InspectorExtrasRegistry.Remove(typeof(CharacterComponent));
        InspectorExtrasRegistry.Remove(typeof(PhysicsSceneSettings));
    }

    // The physics block's collision groups (reflection does not show them).
    private static void AddCollisionGroups(InspectorExtras extras)
    {
        CollisionGroupsSource source = new CollisionGroupsSource(extras.Edit);
        extras.AddSection(source, source.Refresh);
    }

    private static void AddNoCollider(InspectorExtras extras)
    {
        ArgumentNullException.ThrowIfNull(extras);

        extras.AddNotice("Collision", outMessage =>
        {
            SceneEditContext edit = extras.Edit;
            RigidBodyComponentManager? bodies = edit.Scene.GetSystem<RigidBodyComponentManager>();
            foreach (Guid id in extras.Entities)
            {
                EntityHandle e = edit.Resolve(id);
                if ((ComponentFieldAccess.Box(bodies, e) is RigidBodyComponent body)
                    && (body.Shape == ShapeKind.Cooked) && (body.CollisionShape.Id == Guid.Empty))
                {
                    _ = outMessage.Clear().Append(NoColliderText);
                    return;
                }
            }
        });
    }

    // What the active physics backend cannot run of the component, while that holds.
    private static void AddUnsupported(InspectorExtras extras, UnsupportedCheck check)
    {
        ArgumentNullException.ThrowIfNull(extras);

        extras.AddNotice(BackendNoticeName, outMessage =>
        {
            IPhysicsBackend? backend = PhysicsScene.ActiveBackend();
            if (backend == null)
            {
                return;
            }

            PhysicsFeatures features = backend.Features;
            SceneEditContext edit = extras.Edit;
            foreach (Guid id in extras.Entities)
            {
                EntityHandle e = edit.Resolve(id);
                if (!e.IsAssigned)
                {
                    continue;
                }

                check(edit.Scene, e, backend.Id, features, outMessage);
                if (outMessage.Length != 0)
                {
                    return;
                }
            }
        });
    }
}
