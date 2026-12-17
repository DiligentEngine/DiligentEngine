using System;
using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Scenes;

namespace Diligent.Engine.Behavior.Tests;

/// A service of the run a behaviour finds, as the Beef's native case found a clock.
public sealed class TestClock
{
    public double Now = 3.25;
}

/// An entity's behaviour with a tunable of its own, a field that is not one, a service it finds
/// through its run, and two messages it listens for.
///
/// This is the Beef's `NativeTestOrb`, which is the one test class in its suite that had a shape to
/// carry over: the names are its names, and what it records is what its case asserted.
public sealed class TestOrb : EntityBehavior
{
    public float Worth = 5.0f;

    public float Spin = 1.0f;

    public int Starts;

    public int Enables;

    public int Disables;

    public int Destroys;

    public float LastDelta;

    public int FixedSteps;

    public double StartedAt = -1.0;

    public int Pinged;

    public string Named = string.Empty;

    public override void OnConfigure()
    {
        Properties.Bind("worth", () => Worth, value => Worth = value, replicated: true);
        Messages.Subscribe("ping", value => Pinged += (int)value.AsInt());
        Messages.Subscribe("hurt", value =>
        {
            if (value.AsInt() > 10)
            {
                Fault("hurt past mending");
            }
        });
    }

    public override void OnStart()
    {
        Starts++;
        TestClock? clock = FindService<TestClock>();
        StartedAt = (clock != null) ? clock.Now : -2.0;
        Named = (Scene != null) ? Scene.GetEntityName(Entity) : string.Empty;
    }

    public override void OnEnable() => Enables++;

    public override void OnDisable() => Disables++;

    public override void OnUpdate(float deltaTime) => LastDelta = deltaTime;

    public override void OnFixedUpdate(float fixedDeltaTime) => FixedSteps++;

    public override void OnDestroy() => Destroys++;
}

/// Counts its updates and does nothing else.
public sealed class TestCounter : EntityBehavior
{
    public int Updates;

    public override void OnUpdate(float deltaTime) => Updates++;
}

/// Sends to another entity from its update, once: the deferred delivery is what this proves.
public sealed class TestSender : EntityBehavior
{
    public EntityHandle Target = EntityHandle.Invalid;

    /// Set by the test once it has the live objects: the behaviour is made, started and updated in
    /// the same tick, so there is no earlier moment to wire it from.
    public bool Armed;

    public int Sends;

    /// What the target's counter read at the moment of the send: a delivery inside the send would
    /// show here.
    public int SeenAtSend = -1;

    public TestOrb? Watching;

    public override void OnUpdate(float deltaTime)
    {
        if (!Armed || (Sends != 0))
        {
            return;
        }

        Sends++;
        SeenAtSend = Watching?.Pinged ?? -1;
        Send(Target, "ping", BehaviorValue.FromInt(3));
    }
}

/// Sends to itself every update: the runaway loop the drain caps.
public sealed class TestLooper : EntityBehavior
{
    public int Heard;

    public override void OnConfigure() =>
        Messages.Subscribe("again", _ =>
        {
            Heard++;
            Send(Entity, "again");
        });

    public override void OnUpdate(float deltaTime)
    {
        if (Heard == 0)
        {
            Send(Entity, "again");
        }
    }
}

/// A scene's Level: its own tunable, its lifecycle, and an event it listens for.
public sealed class TestLevel : SceneBehavior
{
    public int Starts;

    public int Updates;

    public int Stops;

    public float Elapsed;

    public string Title = "untitled";

    public List<string> Heard { get; } = [];

    public override void OnConfigure()
    {
        Properties.Bind("title", () => Title, value => Title = value);
        Messages.Subscribe("orbCollected", value => Heard.Add(value.AsText()));
    }

    public override void OnStart() => Starts++;

    public override void OnUpdate(float deltaTime)
    {
        Updates++;
        Elapsed += deltaTime;
    }

    public override void OnStop() => Stops++;
}

/// A run's behaviour, for the host's accounting.
public sealed class TestRunner : RunBehavior
{
    public int Stops;

    public override void OnStop() => Stops++;
}

/// Listens for a bus event and for an entity event a domain posts.
public sealed class TestListener : EntityBehavior
{
    public List<string> Events { get; } = [];

    public List<string> Contacts { get; } = [];

    public override void OnConfigure()
    {
        Messages.Subscribe("orbCollected", value => Events.Add(value.AsText()));
        Messages.Subscribe("contactBegin", value => Contacts.Add(value.AsText()));
    }
}

/// Faults as soon as it starts: the instantiate-then-fault path.
public sealed class TestFaulter : EntityBehavior
{
    public int Updates;

    public override void OnStart() => Fault("broken on arrival");

    public override void OnUpdate(float deltaTime) => Updates++;
}

/// Holds an entity reference as a tunable, so an authored guid has somewhere to resolve into.
public sealed class TestPointer : EntityBehavior
{
    public EntityHandle Friend = EntityHandle.Invalid;

    public override void OnConfigure() =>
        Properties.Bind("friend", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(Friend),
            value => Friend = value.AsEntity());
}

/// A behaviour that THROWS rather than faulting politely: a game's own code with a bug in it,
/// which is the ordinary case the engine has to survive.
public sealed class TestThrower : EntityBehavior
{
    public int Updates;

    public bool ThrowOnStart;

    public override void OnStart()
    {
        if (ThrowOnStart)
        {
            throw new InvalidOperationException("a game's OnStart went wrong");
        }
    }

    public override void OnUpdate(float deltaTime)
    {
        Updates++;
        throw new InvalidOperationException("a game's OnUpdate went wrong");
    }
}
