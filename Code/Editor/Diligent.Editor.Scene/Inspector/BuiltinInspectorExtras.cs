using System;
using System.Text;
using Diligent.Editor.Core;
using Diligent.Engine.Animation;
using Diligent.Engine.Behavior;
using Diligent.Engine.Physics;
using Diligent.Engine.Sequencing;
using Diligent.Physics;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

// The inspector's extras for the engine's own components and settings blocks, registered by type
// into the inspector's registry by SceneEditor.Register:
//   - a rigid body whose shape is Cooked with no collision shape set has no collider: said under
//     its header while it is so (it follows an edit, not only a rebuild);
//   - a behavior component's behaviours, a source of their own (BehaviorsSource);
//   - a navigation zone's Bake: the in-zone static geometry baked and written into the zone's
//     asset, the outcome said. It runs at once on the main thread, as the bake's interface is one
//     call; a bake as a job waits for that call to be split (collect here, bake on a worker);
//   - the physics block's collision groups and the scene behavior block's level properties, sources
//     of their own (SettingsExtraSources);
//   - a property animator's Edit Clip: its clip in the page's animation panel, animating its
//     entity.
public static class BuiltinInspectorExtras
{
    public const string NoColliderText =
        "Shape is Cooked but no collision shape is set - this body has no collider. Assign one "
        + "(import a mesh with Generate collision, or create a Collision Shape asset).";

    private static bool s_registered;

    /// Registers them once (the registry is the editor's one, a test's host asks again).
    public static void Register()
    {
        if (s_registered)
        {
            return;
        }

        s_registered = true;
        InspectorExtrasRegistry.Register(typeof(RigidBodyComponent), AddNoCollider);
        InspectorExtrasRegistry.Register(typeof(BehaviorComponent), AddBehaviors);
        InspectorExtrasRegistry.Register(typeof(PhysicsSceneSettings), AddCollisionGroups);
        InspectorExtrasRegistry.Register(typeof(SceneBehaviorSettings), AddLevelProperties);
        InspectorExtrasRegistry.Register(typeof(PropertyAnimatorComponent), AddEditClip);
        InspectorExtrasRegistry.Register(typeof(SequenceComponent), AddEditSequence);
    }

    // A behavior component's behaviours: a source of their own (reflection does not show them).
    private static void AddBehaviors(InspectorExtras extras)
    {
        BehaviorsSource source = new BehaviorsSource(extras.Edit, extras.Context,
            extras.Entities);
        extras.AddSection(source, source.Refresh);
    }

    // The physics block's collision groups (reflection does not show them).
    private static void AddCollisionGroups(InspectorExtras extras)
    {
        CollisionGroupsSource source = new CollisionGroupsSource(extras.Edit);
        extras.AddSection(source, source.Refresh);
    }

    // The scene script block's Level class's properties (its overrides are not reflected).
    private static void AddLevelProperties(InspectorExtras extras)
    {
        LevelScriptSource source = new LevelScriptSource(extras.Edit, extras.Context);
        extras.AddSection(source, source.Refresh);
    }

    // An animator's clip in the page's animation panel, animating its entity (no clip: the panel
    // bound to it, to make one).
    private static void AddEditClip(InspectorExtras extras)
    {
        ArgumentNullException.ThrowIfNull(extras);

        extras.AddAction("Animation", "Edit Clip",
            "Open the clip in the animation panel under the viewport, animating this entity",
            () =>
            {
                if ((extras.Context?.ActivePage is not ISceneEditorPage page)
                    || extras.Entities.IsEmpty)
                {
                    return;
                }

                SceneEditContext edit = extras.Edit;
                Guid entity = extras.Entities[0];
                PropertyAnimatorComponentManager? animators =
                    edit.Scene.GetSystem<PropertyAnimatorComponentManager>();
                EntityHandle handle = edit.Resolve(entity);
                Guid clip = (ComponentFieldAccess.Box(animators, handle)
                    is PropertyAnimatorComponent animator) ? animator.Clip.Id : Guid.Empty;
                page.EditAnimationClip(clip, entity);
            });
    }

    // A sequence component's sequence in the page's sequence panel, its cast filled from the
    // component's.
    private static void AddEditSequence(InspectorExtras extras)
    {
        ArgumentNullException.ThrowIfNull(extras);

        extras.AddAction("Sequence", "Edit Sequence",
            "Open the sequence in the sequence panel under the viewport, cast as this component "
            + "casts it",
            () =>
            {
                if ((extras.Context?.ActivePage is not ISceneEditorPage page)
                    || extras.Entities.IsEmpty)
                {
                    return;
                }

                SceneEditContext edit = extras.Edit;
                Guid entity = extras.Entities[0];
                SequenceComponentManager? components =
                    edit.Scene.GetSystem<SequenceComponentManager>();
                EntityHandle handle = edit.Resolve(entity);
                Guid sequence = (ComponentFieldAccess.Box(components, handle)
                    is SequenceComponent component) ? component.Sequence.Id : Guid.Empty;
                page.EditSequence(sequence, entity);
            });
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
}
