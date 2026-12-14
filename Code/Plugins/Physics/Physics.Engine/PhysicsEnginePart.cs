using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Engine.Composition;
using Diligent.Physics.Resource;
using Diligent.Runtime;
using Diligent.Scenes;

namespace Diligent.Engine.Physics;

/// Physics.Engine: the Engine part of the engine's official physics package, loaded by every host
/// whose project enables it. Its load registers the cooked collision shape's and physical
/// material's types in every host (a cook reads them as a player does) and, where the engine offers
/// its service, adds the body, collider, joint, character and physics managers to every scene, live
/// ones included, and the physics domain (the shape's and the material's factories). Every host
/// gets the PhysicsSubsystem. A scene's world comes from the active backend, which the
/// physics.backend slot's provider registers and loads first. What it adds through the service is
/// recorded and taken out when the plugin unloads; Unload takes the subsystem back, which the
/// recording does not hold.
///
/// THE SCRIPT SURFACE IS GONE with the scripting: the Beef also put `scene.Physics` and the
/// components on the process's script surfaces while the plugin was enabled.
public sealed class PhysicsEnginePart : PluginPart
{
    public const string PluginIdentifier = "physics";

    /// The package's manifest, carried as this part's own resource: see ParticlesEnginePart.
    public const string ManifestResource = "Physics.Engine.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => PluginIdentifier;

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    // The managers PhysicsScene.AddPhysicsSceneManagers installs, one contribution each and in its
    // order, so each is taken out of the scenes by its own type.
    private static void InstallBodies(Scene scene) =>
        _ = scene.AddSystem<RigidBodyComponentManager>();

    private static void InstallColliders(Scene scene) =>
        _ = scene.AddSystem<ColliderComponentManager>();

    private static void InstallJoints(Scene scene) => _ = scene.AddSystem<JointComponentManager>();

    private static void InstallCharacters(Scene scene) =>
        _ = scene.AddSystem<CharacterComponentManager>();

    private static void InstallScene(Scene scene) => _ = scene.AddSystem<PhysicsSceneSystem>();

    private static void AddManager<T>(string id, Action<Scene> install) =>
        EnginePluginServices.AddSceneManager(new SceneModuleContribution
        {
            Id = id,
            Install = install,
            SystemType = typeof(T),
        });

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        PhysicsResources.RegisterAll();
        EnginePluginServices? engine = context.Find<EnginePluginServices>();
        if (engine != null)
        {
            // The managers go in STATICALLY, which the composition's own row records: the
            // contributions are global, so the service a part found is what says the host offers
            // one at all.
            AddManager<RigidBodyComponentManager>("physics.bodies", InstallBodies);
            AddManager<ColliderComponentManager>("physics.colliders", InstallColliders);
            AddManager<JointComponentManager>("physics.joints", InstallJoints);
            AddManager<CharacterComponentManager>("physics.characters", InstallCharacters);
            AddManager<PhysicsSceneSystem>("physics.scene", InstallScene);
            _ = engine.AddDomain(PhysicsDomain.Module);
        }

        _ = context.Subsystems?.AddSubsystem<PhysicsSubsystem>();
    }

    public override void Unload(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Subsystems?.RemoveSubsystem<PhysicsSubsystem>();
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new PhysicsEnginePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(PhysicsEnginePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
