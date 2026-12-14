using Diligent.Editor.Physics;
using Diligent.Engine.Composition;
using Diligent.Engine.Physics;
using Diligent.Physics;
using Diligent.Physics.Resource;
using Diligent.Scenes;

namespace Diligent.Editor.Scene.Tests;

/// What loading the physics plugins does to an editor, for the scene editor's tests: the Jolt
/// backend registered (physics_jolt's Engine part), physics' types, its domain and its managers
/// added to every scene through the scene contributions (physics' Engine part), and its gizmos and
/// inspector extras (its Editor part). The tests build their own editor, with no plugin host. Once
/// per process, however often asked; a test that touches physics asks first (static constructors
/// run in an order nothing controls, so not from one).
internal static class PhysicsAsLoaded
{
    private static readonly object Gate = new object();
    private static bool s_enabled;

    public static void Enable()
    {
        // xunit runs the suite's classes in parallel, where the Beef's runner took one case at a
        // time: the first to ask does the work, and the rest wait for it.
        lock (Gate)
        {
            if (s_enabled)
            {
                return;
            }

            JoltPhysics.Register();
            PhysicsResources.RegisterAll();
            _ = EngineComposition.AddPluginDomain(PhysicsDomain.Module);
            AddManager<RigidBodyComponentManager>("physics.bodies");
            AddManager<ColliderComponentManager>("physics.colliders");
            AddManager<JointComponentManager>("physics.joints");
            AddManager<CharacterComponentManager>("physics.characters");
            AddManager<PhysicsSceneSystem>("physics.scene");
            PhysicsSceneEditor.Register();
            s_enabled = true;
        }
    }

    private static void AddManager<T>(string id)
        where T : SceneSystem, new() =>
        SceneModuleContributions.Global.Add(new SceneModuleContribution
        {
            Id = id,
            Install = scene => _ = scene.AddSystem<T>(),
            SystemType = typeof(T),
        });
}
