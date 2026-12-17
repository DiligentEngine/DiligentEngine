using System;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Engine.Animation;
using Diligent.Engine.Behavior;
using Diligent.Engine.Physics;
using Diligent.Physics;
using Diligent.Engine.Render;
using Diligent.Engine.Scenes;
using Diligent.Run;
using Diligent.Runtime;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Integration.Tests;

/// A context with the scene subsystem, one domain's subsystem and the behaviour subsystem started,
/// and a live scene, acting as its OWN composition root: the domain posts its entity events to the
/// scene and the scene's behaviour system hears them, with nothing between the two, as in a real
/// run.
///
/// THE BEEF STOOD UP ANGELSCRIPT HERE. Its two fixtures (ContactWorld and AnimationWorld) each
/// registered the script backend, populated the script surface, handed every runtime a bind of it,
/// then COMPILED and HARVESTED a class per case and read the results back through
/// `runtime.GetProperty`. A behaviour is a type in this assembly now, so a fixture registers it and
/// reads its fields: the integration being measured (a domain's event reaching a behaviour) is the
/// same, and the language in between is gone. The two fixtures are one here, since what differed
/// between them was only which domain's subsystem they added.
public sealed class DomainEventWorld : IDisposable
{
    private readonly BehaviorRegistry m_registry = new BehaviorRegistry();
    private readonly SceneModule m_behaviorModule;
    private readonly SceneModule m_domainModule;

    /// `withAnimation` adds the animation domain and its subsystem, otherwise the physics one: a
    /// case needs the domain whose events it is waiting for, and nothing else.
    public DomainEventWorld(bool withAnimation)
    {
        Scenes = Context.AddSubsystem<SceneSubsystem>();
        if (withAnimation)
        {
            _ = Context.AddSubsystem<AnimationSubsystem>();
        }
        else
        {
            _ = Context.AddSubsystem<PhysicsSubsystem>();
        }

        Behaviors = Context.AddSubsystem<BehaviorSubsystem>();
        m_behaviorModule = new SceneModule("behavior",
            BehaviorDomain.AddBehaviorSceneManagers, null);
        if (!withAnimation)
        {
            // The backend a host's physics_jolt plugin registers.
            JoltPhysics.Register();
        }

        m_domainModule = withAnimation
            ? new SceneModule("animation", AnimationScene.AddAnimationSceneManagers, null)
            : new SceneModule("physics", PhysicsScene.AddPhysicsSceneManagers, null);
        Scenes.SetComposition(SceneComposition.Build([m_behaviorModule, m_domainModule]));
        Context.Startup();

        Scenes.RegisterManager(Manager);

        // Before the scene is made: its systems bind to the run's bus.
        Manager.SetSceneRun(SceneRun);
        Scene = Manager.CreateScene("level");

        // The animators feed meshes, and tick only beside a mesh manager.
        if (withAnimation)
        {
            _ = Scene.AddSystem<MeshComponentManager>();
        }

        Behaviors.Host.SetClasses(m_registry);
    }

    public SubsystemManager Context { get; } = new SubsystemManager();

    public SceneSubsystem Scenes { get; }

    public BehaviorSubsystem Behaviors { get; }

    public SceneManager Manager { get; } = new SceneManager();

    /// The scene's run: its bus is the scene's.
    public RunBase SceneRun { get; } = new RunBase("domain-events");

    public Scene Scene { get; }

    /// Registers `T` under `name` and answers the asset that names it, as a cook would have
    /// produced.
    public BehaviorClass Class<T>(string name)
        where T : Diligent.Behavior.Behavior, new()
    {
        m_registry.Register<T>(name);
        return new BehaviorClass
        {
            ClassName = name,
            Kind = BehaviorKind.Entity,
            SourceName = $"{name}.cs",
            ProfileName = $"Behavior {name}",
        };
    }

    public void Attach(EntityHandle entity, BehaviorClass behaviorClass)
    {
        BehaviorComponentManager components = Scene.GetSystem<BehaviorComponentManager>()!;
        if (!components.Has(entity))
        {
            _ = components.Add(entity);
        }

        ref BehaviorComponent component = ref components.Edit(entity);
        component.Behaviors ??= [];
        AttachedBehavior attached = new AttachedBehavior();
        attached.BehaviorClass.SetDirect(behaviorClass);
        component.Behaviors.Add(attached);
    }

    public AttachedBehavior BehaviorOf(EntityHandle entity) =>
        Scene.GetSystem<BehaviorComponentManager>()!.Get(entity).Behaviors![0];

    /// The live object of an entity's behaviour, as the class it is.
    public T Instance<T>(EntityHandle entity)
        where T : Diligent.Behavior.Behavior
    {
        Diligent.Behavior.Behavior? instance = BehaviorOf(entity).Instance;
        Assert.NotNull(instance);
        return Assert.IsType<T>(instance);
    }

    public EntityHandle AddBody(string name, Float3 position, MotionKind motion,
        Float3 halfExtents, bool trigger = false)
    {
        EntityHandle entity = Scene.CreateEntity(name);
        Scene.SetLocalPosition(entity, position);
        ref RigidBodyComponent body = ref Scene.GetSystem<RigidBodyComponentManager>()!.Add(entity);
        body.Motion = motion;
        body.Layer = (motion == MotionKind.Static)
            ? PhysicsLayer.Static
            : ((motion == MotionKind.Kinematic) ? PhysicsLayer.Kinematic : PhysicsLayer.Dynamic);
        body.HalfExtents = halfExtents;
        body.IsTrigger = trigger;
        return entity;
    }

    /// Starts the scene and runs `frames` context frames: fixed steps push a domain's events onto
    /// the behaviour queue, the scene tick drains them.
    public void Play(int frames)
    {
        Scene.UpdateTransforms();
        Scene.Start();
        Scene.SetSimulationEnabled(true);
        Step(frames);
    }

    public void Step(int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            Context.BeginFrame(1.0f / 60.0f);
            Context.Update(1.0f / 60.0f);
            Context.PostUpdate(1.0f / 60.0f);
            Context.EndFrame();
        }
    }

    /// The scenes before the host they run on, and before their manager is unregistered (which
    /// takes away the uninstaller that tells the behaviour subsystem they are gone).
    public void Dispose()
    {
        Manager.Clear();
        Scenes.UnregisterManager(Manager);
        Context.Shutdown();
        Manager.Dispose();
        Context.Dispose();
        SceneRun.Dispose();
    }
}
