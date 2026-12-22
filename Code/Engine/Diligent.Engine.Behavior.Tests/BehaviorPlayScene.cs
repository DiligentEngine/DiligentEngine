using System;
using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Run;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Behavior.Tests;

/// A scene with the behaviour managers, a host of its own, and classes registered by hand.
///
/// THE BEEF'S FIXTURE WAS `ScriptPlayScene`, and it stood up an AngelScript runtime: it called
/// `AngelScriptBackend.Register()` and `EnsureRuntime`, and every suite but one went through it.
/// That is why the Beef's behaviour suite could not be translated (decision 30) and why this one is
/// written (decision 34). What it stands up instead is the whole of what the port needs: classes
/// are types in this assembly, so a fixture registers them and the host makes them with nothing
/// else in the way.
public sealed class BehaviorPlayScene : IDisposable
{
    private readonly BehaviorRegistry m_registry = new BehaviorRegistry();

    public BehaviorPlayScene(string name = "behaviors")
    {
        World = new Scene(name);
        World.SetRun(Run);
        BehaviorDomain.AddBehaviorSceneManagers(World);
        Components = World.GetSystem<BehaviorComponentManager>()!;
        Behaviors = World.GetSystem<BehaviorSystem>()!;
        Host.SetClasses(m_registry);
        Behaviors.SetRunHost(Host);
    }

    public RunBase Run { get; } = new RunBase("behaviors");

    public Scene World { get; }

    public BehaviorRunHost Host { get; } = new BehaviorRunHost();

    public BehaviorComponentManager Components { get; }

    public BehaviorSystem Behaviors { get; }

    /// Registers `T` under `name` and answers the class as the host describes it. Registering
    /// again is a rebuilt game: the class is described afresh.
    public BehaviorClass Class<T>(string name)
        where T : Diligent.Behavior.Behavior, new()
    {
        m_registry.Register<T>(name);
        BehaviorClass? described = Host.FindClass(name);
        Assert.NotNull(described);
        return described!;
    }

    /// A class nothing registered, which is what a game whose code did not build leaves behind.
    public static BehaviorClass MissingClass(string name) => new BehaviorClass { ClassName = name };

    /// An entity carrying a behaviour of `behaviorClass`, by its name.
    public EntityHandle Add(BehaviorClass behaviorClass, string entityName = "e")
    {
        EntityHandle entity = World.CreateEntity(entityName);
        Attach(entity, behaviorClass);
        return entity;
    }

    /// One more behaviour on an entity that may already carry some.
    public AttachedBehavior Attach(EntityHandle entity, BehaviorClass behaviorClass)
    {
        if (!Components.Has(entity))
        {
            _ = Components.Add(entity);
        }

        ref BehaviorComponent component = ref Components.Edit(entity);
        component.Behaviors ??= [];
        AttachedBehavior attached = new AttachedBehavior { BehaviorClass = behaviorClass.ClassName };
        component.Behaviors.Add(attached);
        return attached;
    }

    public AttachedBehavior AttachedTo(EntityHandle entity, int index = 0)
    {
        Assert.True(Components.Has(entity));
        List<AttachedBehavior> attached = Components.Get(entity).Behaviors!;
        Assert.True(index < attached.Count);
        return attached[index];
    }

    /// The live object of an entity's behaviour, as the class it is.
    public T Instance<T>(EntityHandle entity, int index = 0)
        where T : Diligent.Behavior.Behavior
    {
        Diligent.Behavior.Behavior? instance = AttachedTo(entity, index).Instance;
        Assert.NotNull(instance);
        return Assert.IsType<T>(instance);
    }

    /// The scene's Level, by its class's name; null for none.
    public void SetLevel(BehaviorClass? levelClass, bool enabled = true)
    {
        SceneBehaviorSettings settings = (SceneBehaviorSettings)Behaviors.Settings!;
        settings.BehaviorClass = levelClass?.ClassName ?? string.Empty;

        settings.Enabled = enabled;
    }

    public SceneBehaviorSettings Settings => (SceneBehaviorSettings)Behaviors.Settings!;

    public void Start()
    {
        World.Start();
        World.SetSimulationEnabled(true);
    }

    /// `frames` frames of `dt`, with the run's bus drained after each, as a host's frame does.
    public void Step(int frames = 1, float dt = 1.0f / 60.0f)
    {
        for (int i = 0; i < frames; i++)
        {
            World.Update(dt);
            Run.Events.Drain();
        }
    }

    public void FixedStep(float dt = 1.0f / 60.0f) => World.FixedUpdate(dt);

    public void Stop() => World.Stop();

    /// The scene goes before the run it reports into.
    public void Dispose()
    {
        World.Dispose();
        Run.Dispose();
    }
}
