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

    /// Registers `T` under `name` and answers the asset that names it, as a cook would have
    /// produced: the class name, its kind, and whatever defaults the test wants recorded.
    public BehaviorClass Class<T>(string name, BehaviorKind kind = BehaviorKind.Entity,
        params (string Name, BehaviorValue Value)[] defaults)
        where T : Diligent.Behavior.Behavior, new()
    {
        m_registry.Register<T>(name);
        BehaviorClass made = new BehaviorClass
        {
            ClassName = name,
            Kind = kind,
            SourceName = $"{name}.cs",
            ProfileName = $"Behavior {name}",
        };
        foreach ((string Name, BehaviorValue Value) entry in defaults)
        {
            made.Properties.Add(new BehaviorPropertyDescriptor
            {
                Name = entry.Name,
                Hash = BehaviorPropertyNames.HashOf(entry.Name),
                Kind = entry.Value.Kind,
                Default = entry.Value,
                Replicated = true,
            });
        }

        return made;
    }

    /// An asset naming a class nothing registered, which is what a game whose assembly did not
    /// build leaves behind.
    public static BehaviorClass MissingClass(string name) => new BehaviorClass
    {
        ClassName = name,
        Kind = BehaviorKind.Entity,
        SourceName = $"{name}.cs",
        ProfileName = $"Behavior {name}",
    };

    /// An entity carrying `behaviorClass`, by name, with the class set DIRECTLY: a cooked asset in
    /// a database is the pipeline's business, and the system reads a resolved reference either way.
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
        AttachedBehavior attached = new AttachedBehavior();
        attached.BehaviorClass.SetDirect(behaviorClass);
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

    /// The scene's Level, by the asset that names it.
    public void SetLevel(BehaviorClass? levelClass, bool enabled = true)
    {
        SceneBehaviorSettings settings = (SceneBehaviorSettings)Behaviors.Settings!;
        if (levelClass != null)
        {
            settings.BehaviorClass.SetDirect(levelClass);
        }
        else
        {
            settings.BehaviorClass.SetDirect(null);
        }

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
