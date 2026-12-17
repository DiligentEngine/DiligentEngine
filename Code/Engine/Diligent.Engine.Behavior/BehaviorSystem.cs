using System;
using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Messaging;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Profiling.GlobalProfiler;

namespace Diligent.Engine.Behavior;

/// A scene's behaviours: the Level, then every entity's, ticked in the order they were attached,
/// with the messages they send each other delivered at the top of a tick and the scene's bus events
/// broadcast to whoever listens.
///
/// WHAT A HANDLER MAY DO IS WHY THE LOOPS LOOK LIKE THIS. A behaviour may spawn entities, destroy
/// them, add or remove behaviours, or stop the scene, so the owners are snapshotted before a pass
/// and the component is re-resolved per behaviour: a swap remove moves pool slots under anything
/// that held a reference. Messages are queued rather than delivered inside the sender, so no
/// handler ever runs while another holds the pool.
///
/// Inert until a host is wired in (SetRunHost), which the subsystem does when the scene composes
/// and a headless test does by hand.
public sealed class BehaviorSystem : SceneSystem, IEntityEventSink, IBehaviorMessageSink
{
    /// After the behaviours' own place in the Beef (-110) and before the systems that act on what
    /// a behaviour writes (animation at -2 and -1), so a destination set in an update takes effect
    /// that frame.
    public const int BehaviorUpdateOrder = -110;

    /// A runaway send loop is broken rather than hanging the frame.
    private const int MaxMessagesPerDrain = 4096;

    private readonly List<EntityHandle> m_tickOwners = [];

    /// BORROWED, from the last resolve: what the behaviours' assets bind through. Null until then.
    private ResourceManager? m_resources;

    private readonly List<PendingMessage> m_messages = [];

    /// The bus subscriptions, one per event name anything in this scene listens for.
    private readonly Dictionary<string, uint> m_subscriptions =
        new Dictionary<string, uint>(StringComparer.Ordinal);

    private readonly SceneBehaviorSettings m_settings = new SceneBehaviorSettings();

    /// BORROWED: the subsystem's, or a test's.
    private BehaviorRunHost? m_host;

    /// The Level: the scene's own behaviour.
    private SceneBehavior? m_level;

    private BehaviorClass? m_levelClass;
    private ResourceHold? m_levelHold;
    private bool m_levelStarted;
    private bool m_levelFaulted;

    public override int UpdateOrder => BehaviorUpdateOrder;

    public override bool IsSimulationOnly => true;

    public override Type? SettingsType => typeof(SceneBehaviorSettings);

    public override object? Settings => m_settings;

    /// The block's stable id on disk. Without one the record is written under the empty string,
    /// which nothing claims on the way back in: the scene's behaviour and its property overrides
    /// would be stored and then read as an unresolved record of a system this build does not have.
    public override string SettingsId => "sceneBehavior";

    /// Called at the end of every stop, once the instances are gone: the subsystem asks there
    /// whether the run host can go.
    public Action? OnRunStopped { get; set; }

    /// The live Level, or null.
    public SceneBehavior? Level => m_level;

    /// The last delivered frame time.
    public float DeltaTime { get; private set; }

    /// Simulated seconds since the scene started.
    public double Elapsed { get; private set; }

    /// Live instances, for the subsystem's teardown accounting.
    public int InstanceCount
    {
        get
        {
            int count = (m_level != null) ? 1 : 0;
            BehaviorComponentManager? components = Scene?.GetSystem<BehaviorComponentManager>();
            components?.ForEach((in BehaviorComponent component, EntityHandle entity) =>
            {
                if (component.Behaviors == null)
                {
                    return;
                }

                foreach (AttachedBehavior behavior in component.Behaviors)
                {
                    if (behavior.Instance != null)
                    {
                        count++;
                    }
                }
            });
            return count;
        }
    }

    /// "heal" becomes the message a behaviour subscribed to under that name. The Beef mapped it to
    /// a handler name ("onHeal") because its dispatch was by name; a subscription is by the
    /// message's own name, so there is nothing to map.
    public override void OnSceneCreate(Scene scene)
    {
        base.OnSceneCreate(scene);
        scene.GetSystem<BehaviorComponentManager>()?.SetBehaviorSystem(this);
        scene.AddEntityEventSink(this);
    }

    /// The subsystem, or a headless test, wires the run host in.
    public void SetRunHost(BehaviorRunHost? host) => m_host = host;

    public BehaviorRunHost? Host => m_host;

    public override void OnSceneStarted()
    {
        Elapsed = 0.0;
    }

    /// Every instance goes with its destroy, the Level with its stop, and the subscriptions are
    /// dropped: a stopped scene's behaviours hear nothing.
    public override void OnSceneStopped()
    {
        DestroyAllInstances();
        StopLevel(true);
        ClearSubscriptions();
        m_messages.Clear();
        OnRunStopped?.Invoke();
    }

    public override void ResolveResources(ResourceManager manager)
    {
        m_resources = manager;
        m_settings.BehaviorClass.Bind(manager);
    }

    /// The Level's asset-valued overrides, which a behaviour binds itself.
    public override void CollectUnboundReferences(List<Guid> outIds) =>
        BehaviorPropertyOverride.CollectAssetIds(m_settings.Overrides, outIds);

    /// The Level's class and the assets its overrides name: held while the scene is loaded.
    public override void CollectResourceIds(HashSet<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);

        if (m_settings.BehaviorClass.Id != Guid.Empty)
        {
            _ = outIds.Add(m_settings.BehaviorClass.Id);
        }

        List<Guid> assets = [];
        BehaviorPropertyOverride.CollectAssetIds(m_settings.Overrides, assets);
        foreach (Guid id in assets)
        {
            if (id != Guid.Empty)
            {
                _ = outIds.Add(id);
            }
        }
    }

    public override void SerializeSettings(Core.Serialization.ISerializer ar) =>
        m_settings.Serialize(ar);

    /// An entity event for this scene's behaviours: queued under the event's own name with its
    /// first value as the payload. Only queued, onto the same deferred queue as a send, drained at
    /// the tick's top level, because the domain posts from inside its own step.
    public void OnEntityEvent(Scene scene, EntityEvent entityEvent)
    {
        // EVERY argument, not only the first: physics posts a contact with the other entity, the
        // point, the normal and the speed, and a behaviour that hears only the first knows that it
        // was hit and nothing about how hard. The Beef's script path passed them all.
        BehaviorValue[]? args = null;
        if (!entityEvent.Args.IsEmpty)
        {
            args = new BehaviorValue[entityEvent.Args.Length];
            for (int i = 0; i < entityEvent.Args.Length; i++)
            {
                args[i] = ValueOf(entityEvent.Args[i]);
            }
        }

        m_messages.Add(new PendingMessage(entityEvent.Target, entityEvent.Name, args));
    }

    /// Sends `message` to `target`'s behaviours, delivered at the tick's top level rather than
    /// inside the caller.
    public void Send(EntityHandle target, string message, BehaviorValue payload) =>
        m_messages.Add(new PendingMessage(target, message, payload));

    public void Send(EntityHandle target, string message) =>
        Send(target, message, BehaviorValue.None);

    /// Publishes an event on the scene's bus: everything in the scene listening for that name
    /// hears it when the bus drains.
    public void Emit(string eventName) => Emit(eventName, BehaviorValue.None);

    public void Emit(string eventName, BehaviorValue payload)
    {
        EventBus? bus = Scene?.Events;
        if (bus == null)
        {
            // Outside a run there is no bus: the event reaches nothing, as the Beef's did.
            return;
        }

        bus.Publish(new StringHash(eventName), new BehaviorEvent(eventName, payload));
    }

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if ((phase != ScenePhase.Update) || (Scene == null) || (m_host == null))
        {
            return;
        }

        DeltaTime = deltaTime;
        Elapsed += deltaTime;
        using (ProfileScope("Behavior.Tick"))
        {
            TickLevel(deltaTime);
            TickBehaviors(deltaTime);

            // The top level: no handler is running, so the deferred work is safe here.
            DrainMessages();
        }
    }

    public override void OnFixedUpdate(float fixedDeltaTime)
    {
        if ((Scene == null) || (m_host == null))
        {
            return;
        }

        if ((m_level != null) && !m_levelFaulted && m_settings.Enabled && m_levelStarted)
        {
            InvokeLevel(level => level.OnFixedUpdate(fixedDeltaTime), "OnFixedUpdate");
        }

        FixedTickBehaviors(fixedDeltaTime);
    }

    /// The destroy hooks for one component's behaviours: entity or component removal.
    public void ReleaseComponentInstances(ref BehaviorComponent component, EntityHandle entity)
    {
        if ((m_host == null) || (component.Behaviors == null))
        {
            return;
        }

        foreach (AttachedBehavior behavior in component.Behaviors)
        {
            StopBehavior(behavior, entity, true);
        }
    }

    /// Reads a property of the live Level (a playtest probes a level's state with it); false with
    /// no Level live or no such property.
    public bool TryGetLevelProperty(string name, out BehaviorValue value)
    {
        if (m_level == null)
        {
            value = BehaviorValue.None;
            return false;
        }

        return m_level.Properties.TryRead(name, out value);
    }

    /// One value of an entity event as a behaviour payload: the kinds a domain posts.
    private static BehaviorValue ValueOf(EntityEventArg arg) => arg.Kind switch
    {
        EntityEventArgKind.Bool => BehaviorValue.FromBool(arg.Bool),
        EntityEventArgKind.Int => BehaviorValue.FromInt(arg.Int),
        EntityEventArgKind.Float => BehaviorValue.FromFloat((float)arg.Float),
        EntityEventArgKind.String => BehaviorValue.FromText(arg.String),
        EntityEventArgKind.Guid => BehaviorValue.FromAsset(arg.Guid),
        EntityEventArgKind.Float3 => BehaviorValue.FromFloat3(arg.Float3),
        EntityEventArgKind.Entity => BehaviorValue.FromEntity(arg.Entity),
        _ => BehaviorValue.None,
    };

    private void TickBehaviors(float deltaTime)
    {
        BehaviorComponentManager? components = Scene!.GetSystem<BehaviorComponentManager>();
        if ((components == null) || (components.ComponentCount == 0))
        {
            return;
        }

        // Snapshot the owners: a behaviour may destroy entities (a swap remove moves pool slots)
        // or spawn new ones (picked up next tick, the deferred start).
        m_tickOwners.Clear();
        components.ForEach((in BehaviorComponent component, EntityHandle owner) =>
            m_tickOwners.Add(owner));

        foreach (EntityHandle entity in m_tickOwners)
        {
            // Re-resolve per behaviour: any dispatch can mutate the pool.
            for (int i = 0; ; i++)
            {
                if (!components.Has(entity))
                {
                    break;
                }

                List<AttachedBehavior>? attached = components.Get(entity).Behaviors;
                if ((attached == null) || (i >= attached.Count))
                {
                    break;
                }

                TickBehavior(attached[i], entity, deltaTime);
            }
        }
    }

    private void TickBehavior(AttachedBehavior behavior, EntityHandle entity, float deltaTime)
    {
        // An inactive entity's behaviours FREEZE: nothing fires, the start waits for the first
        // active tick, and the disable edge is delivered once.
        if (!Scene!.IsEffectivelyActive(entity))
        {
            if (!behavior.EntitySuspended)
            {
                behavior.EntitySuspended = true;
                if ((behavior.Instance != null) && behavior.Active)
                {
                    behavior.Active = false;
                    Invoke(behavior, entity, b => b.OnDisable(), "OnDisable");
                }
            }

            return;
        }

        behavior.EntitySuspended = false;

        BehaviorClass? behaviorClass = behavior.BehaviorClass.Get;
        if (behaviorClass == null)
        {
            if (behavior.Instance != null)
            {
                StopBehavior(behavior, entity, true);
            }

            return;
        }

        // A reload: the handle swapped its product. Rebuild, and re-apply below.
        if ((behavior.Instance != null) && !ReferenceEquals(behavior.BoundClass, behaviorClass))
        {
            StopBehavior(behavior, entity, false);
            behavior.Faulted = false;
        }

        if (!behavior.Enabled)
        {
            if ((behavior.Instance != null) && behavior.Active)
            {
                // Set before the dispatch: no re-dispatch on a fault.
                behavior.Active = false;
                Invoke(behavior, entity, b => b.OnDisable(), "OnDisable");
            }

            return;
        }

        if (behavior.Faulted)
        {
            return;
        }

        if (behavior.Instance == null)
        {
            InstantiateBehavior(behavior, entity, behaviorClass);
            if (behavior.Instance == null)
            {
                return;
            }
        }

        if (!behavior.Active)
        {
            behavior.Active = true;
            if (!Invoke(behavior, entity, b => b.OnEnable(), "OnEnable"))
            {
                return;
            }
        }

        if (!behavior.Started)
        {
            behavior.Started = true;
            if (!Invoke(behavior, entity, b => b.OnStart(), "OnStart"))
            {
                return;
            }

            // A start may subscribe to more than the configure did.
            SubscribeListener(behavior.Instance!);
        }

        // Throttled: bank time and deliver the ACCUMULATED dt once the interval elapses.
        if (behavior.UpdateInterval > 0.0f)
        {
            behavior.UpdateAccumulator += deltaTime;
            if ((behavior.UpdateAccumulator + 1e-6f) >= behavior.UpdateInterval)
            {
                float banked = behavior.UpdateAccumulator;
                behavior.UpdateAccumulator = 0.0f;
                _ = Invoke(behavior, entity, static (b, time) => b.OnUpdate(time), banked,
                    "OnUpdate");
            }
        }
        else
        {
            _ = Invoke(behavior, entity, static (b, time) => b.OnUpdate(time), deltaTime,
                "OnUpdate");
        }
    }

    /// Each fixed step, the fixed update reaches every behaviour that has started and is running
    /// (enabled, not faulted, its entity active). Starting stays with the frame's tick, so a
    /// behaviour's first fixed step comes after its start.
    private void FixedTickBehaviors(float fixedDeltaTime)
    {
        BehaviorComponentManager? components = Scene!.GetSystem<BehaviorComponentManager>();
        if ((components == null) || (components.ComponentCount == 0))
        {
            return;
        }

        m_tickOwners.Clear();
        components.ForEach((in BehaviorComponent component, EntityHandle owner) =>
            m_tickOwners.Add(owner));

        foreach (EntityHandle entity in m_tickOwners)
        {
            if (!Scene.IsEffectivelyActive(entity))
            {
                continue;
            }

            for (int i = 0; ; i++)
            {
                if (!components.Has(entity))
                {
                    break;
                }

                List<AttachedBehavior>? attached = components.Get(entity).Behaviors;
                if ((attached == null) || (i >= attached.Count))
                {
                    break;
                }

                AttachedBehavior behavior = attached[i];
                if ((behavior.Instance == null) || !behavior.Enabled || behavior.Faulted
                    || !behavior.Started || !behavior.Active)
                {
                    continue;
                }

                _ = Invoke(behavior, entity, static (b, time) => b.OnFixedUpdate(time),
                    fixedDeltaTime, "OnFixedUpdate");
            }
        }
    }

    private void InstantiateBehavior(AttachedBehavior behavior, EntityHandle entity,
        BehaviorClass behaviorClass)
    {
        // The class stays loaded while what was built from it lives, whatever the reference names
        // meanwhile.
        ResourceHold.Replace(ref behavior.BoundHold, behavior.BehaviorClass.Handle);
        if (behaviorClass.IsModule)
        {
            // An asset that names no class: nothing to instantiate, not an error.
            behavior.BoundClass = behaviorClass;
            return;
        }

        using (ProfileScope(behaviorClass.ProfileName))
        {
            behavior.Instance = m_host!.Instantiate(behaviorClass, BehaviorKind.Entity);
        }

        behavior.BoundClass = behaviorClass;
        behavior.Started = false;
        behavior.Active = false;
        behavior.UpdateAccumulator = 0.0f;
        if (behavior.Instance == null)
        {
            behavior.Faulted = true;
            GlobalLogger.Log(LogLevel.Error,
                $"Behavior: '{Scene!.GetEntityName(entity)}': '{behaviorClass.ClassName}' failed to instantiate; disabled");
            return;
        }

        // What the object knows of its place, and where it finds services and sends messages.
        ((EntityBehavior)behavior.Instance).AttachEntity(Scene!, entity);
        behavior.Instance.AttachHost(m_host, this);

        // Declared, then the author's values, then started: the object says what it exposes before
        // there is anywhere to put those values, and its start sees them in place.
        if (!Invoke(behavior, entity, b => b.OnConfigure(), "OnConfigure"))
        {
            return;
        }

        BehaviorApply.All(behavior.Instance, behaviorClass, behavior.Overrides, Scene,
            m_resources, Scene!.GetEntityName(entity));
        SubscribeListener(behavior.Instance);
    }

    /// One dispatch. A fault disables this behaviour and is logged; true when it may go on.
    private bool Invoke(AttachedBehavior behavior, EntityHandle entity,
        Action<Diligent.Behavior.Behavior> call, string what) =>
        Invoke(behavior, entity, static (b, only) => only(b), call, what);

    /// One dispatch with what it passes on handed over as `state`, so a call made every frame need
    /// not capture it: a capture is a new closure and delegate a behaviour a frame.
    private bool Invoke<TState>(AttachedBehavior behavior, EntityHandle entity,
        Action<Diligent.Behavior.Behavior, TState> call, TState state, string what)
    {
        Diligent.Behavior.Behavior? instance = behavior.Instance;
        if (instance == null)
        {
            return true;
        }

        // A GAME'S OWN CODE IS CALLED INSIDE A CATCH, because it is authored outside the engine
        // and rebuilt constantly: a null reference in one entity's OnUpdate must disable that
        // behaviour, not take down the editor the author is working in, or the player the game
        // ships as. Found by playing a sample whose behaviour named a type its host did not have:
        // the TypeLoadException came out through here and ended the editor.
        //
        // The fault is reported through the behaviour's own Fault, so there is ONE disable path
        // rather than two: what follows cannot tell a polite fault from an exception, and should
        // not have to.
        try
        {
            using (ProfileScope(behavior.BoundClass?.ProfileName ?? "Behavior"))
            {
                call(instance, state);
            }
        }
        catch (Exception e)
        {
            // The whole exception once, since a behaviour that throws every frame would otherwise
            // fill the log with the same stack: it is disabled below and never called again.
            GlobalLogger.Log(LogLevel.Error,
                $"Behavior: '{behavior.BoundClass?.ClassName}' threw in {what}: {e}");
            instance.Fault($"threw in {what}: {e.GetType().Name}: {e.Message}");
        }

        if (!instance.IsFaulted)
        {
            return true;
        }

        behavior.Faulted = true;
        GlobalLogger.Log(LogLevel.Error,
            $"Behavior: '{Scene!.GetEntityName(entity)}': '{behavior.BoundClass?.ClassName}' faulted in {what}: {instance.FaultReason}; disabled");
        return false;
    }

    /// Whether `bound` is no longer the product of the resource `hold` keeps: reloaded or released
    /// since. A class set directly, with no resource, is never stale.
    private static bool IsStale(ResourceHold? hold, BehaviorClass? bound)
    {
        ResourceHandle? handle = hold?.Handle;
        return (handle != null) && (bound != null) && !ReferenceEquals(handle.Product, bound);
    }

    private void StopBehavior(AttachedBehavior behavior, EntityHandle entity, bool invokeDestroy)
    {
        // A class its resource no longer has (reloaded since the instance was built, while the
        // entity was frozen) is no longer read: that product may be gone.
        if (IsStale(behavior.BoundHold, behavior.BoundClass))
        {
            behavior.BoundClass = null;
        }

        if ((behavior.Instance != null) && invokeDestroy && behavior.Started
            && (behavior.BoundClass != null) && !behavior.Faulted)
        {
            _ = Invoke(behavior, entity, b => b.OnDestroy(), "OnDestroy");
        }

        behavior.Instance = null;
        behavior.BoundClass = null;
        ResourceHold.Drop(ref behavior.BoundHold);
        behavior.Started = false;
        behavior.Active = false;
    }

    private void DestroyAllInstances()
    {
        BehaviorComponentManager? components = Scene?.GetSystem<BehaviorComponentManager>();
        components?.ForEach((in BehaviorComponent component, EntityHandle entity) =>
        {
            if (component.Behaviors == null)
            {
                return;
            }

            foreach (AttachedBehavior behavior in component.Behaviors)
            {
                StopBehavior(behavior, entity, true);
            }
        });
    }

    // ---- messages ----

    /// Drains at the tick's top level. A handler may send again; those go in the same pass, capped
    /// to break a runaway loop.
    private void DrainMessages()
    {
        int delivered = 0;
        while ((m_messages.Count != 0) && (delivered < MaxMessagesPerDrain))
        {
            PendingMessage pending = m_messages[0];
            m_messages.RemoveAt(0);
            delivered++;
            DeliverMessage(pending);
        }

        if (m_messages.Count != 0)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Behavior: {m_messages.Count} messages dropped after {MaxMessagesPerDrain} in one drain; a send loop?");
            m_messages.Clear();
        }
    }

    private void DeliverMessage(PendingMessage pending)
    {
        BehaviorComponentManager? components = Scene!.GetSystem<BehaviorComponentManager>();
        if ((components == null) || !Scene.IsValid(pending.Target))
        {
            return;
        }

        // An inactive entity receives nothing: neither messages nor contacts, which share this
        // queue.
        if (!Scene.IsEffectivelyActive(pending.Target))
        {
            return;
        }

        for (int i = 0; ; i++)
        {
            if (!components.Has(pending.Target))
            {
                break;
            }

            List<AttachedBehavior>? attached = components.Get(pending.Target).Behaviors;
            if ((attached == null) || (i >= attached.Count))
            {
                break;
            }

            AttachedBehavior behavior = attached[i];
            if ((behavior.Instance == null) || !behavior.Enabled || behavior.Faulted
                || !behavior.Active || !behavior.Instance.Messages.Handles(pending.Name))
            {
                continue;
            }

            _ = Invoke(behavior, pending.Target,
                static (b, message) => b.Messages.Deliver(message.Name, message.Args), pending,
                pending.Name);
        }
    }

    // ---- events ----

    /// Subscribes this scene's bus to every name `listener` listens for, once per name.
    private void SubscribeListener(Diligent.Behavior.Behavior listener)
    {
        EventBus? bus = Scene?.Events;
        if (bus == null)
        {
            return;
        }

        foreach (string name in listener.Messages.Names)
        {
            if (m_subscriptions.ContainsKey(name))
            {
                continue;
            }

            m_subscriptions[name] = bus.Subscribe(new StringHash(name),
                payload => BroadcastEvent(payload));
        }
    }

    private void ClearSubscriptions()
    {
        EventBus? bus = Scene?.Events;
        if (bus != null)
        {
            foreach (KeyValuePair<string, uint> entry in m_subscriptions)
            {
                // The bus drops each callback once it is not running: this may be a handler
                // stopping its own scene.
                bus.Unsubscribe(entry.Value);
            }
        }

        m_subscriptions.Clear();
    }

    /// The bus drains at the scene tick's top level, so this dispatches directly: the Level and
    /// every running behaviour listening for the name. Owners are snapshotted first, since a
    /// handler may spawn or destroy.
    private void BroadcastEvent(object? payload)
    {
        if (payload is not BehaviorEvent published)
        {
            // Something else published under a name a behaviour listens for: the engine's own
            // events carry their own payload types, and a behaviour's subscription is by name
            // alone, so the name is delivered with no value rather than refused.
            return;
        }

        if ((m_level != null) && !m_levelFaulted && (m_levelClass != null)
            && m_level.Messages.Handles(published.Name))
        {
            InvokeLevel(level => level.Messages.Deliver(published.Name, published.Payload),
                published.Name);
        }

        BehaviorComponentManager? components = Scene?.GetSystem<BehaviorComponentManager>();
        if (components == null)
        {
            return;
        }

        m_tickOwners.Clear();
        components.ForEach((in BehaviorComponent component, EntityHandle owner) =>
            m_tickOwners.Add(owner));
        foreach (EntityHandle entity in m_tickOwners)
        {
            // An inactive entity receives no bus events.
            if (!Scene!.IsEffectivelyActive(entity))
            {
                continue;
            }

            for (int i = 0; ; i++)
            {
                if (!components.Has(entity))
                {
                    break;
                }

                List<AttachedBehavior>? attached = components.Get(entity).Behaviors;
                if ((attached == null) || (i >= attached.Count))
                {
                    break;
                }

                AttachedBehavior behavior = attached[i];
                if ((behavior.Instance == null) || !behavior.Enabled || behavior.Faulted
                    || !behavior.Active || !behavior.Instance.Messages.Handles(published.Name))
                {
                    continue;
                }

                _ = Invoke(behavior, entity,
                    static (b, message) => b.Messages.Deliver(message.Name, message.Payload),
                    published, published.Name);
            }
        }
    }

    // ---- the Level ----

    private void TickLevel(float deltaTime)
    {
        if (!m_settings.Enabled)
        {
            if (m_level != null)
            {
                StopLevel(true);
            }

            return;
        }

        BehaviorClass? levelClass = m_settings.BehaviorClass.Get;
        if (levelClass == null)
        {
            if (m_level != null)
            {
                StopLevel(true);
            }

            return;
        }

        if ((m_level != null) && !ReferenceEquals(m_levelClass, levelClass))
        {
            StopLevel(false);
            m_levelFaulted = false;
        }

        if (m_levelFaulted)
        {
            return;
        }

        if (m_level == null)
        {
            m_level = m_host!.Instantiate(levelClass, BehaviorKind.Scene) as SceneBehavior;
            m_levelClass = levelClass;
            ResourceHold.Replace(ref m_levelHold, m_settings.BehaviorClass.Handle);
            m_levelStarted = false;
            if (m_level == null)
            {
                m_levelFaulted = true;
                GlobalLogger.Log(LogLevel.Error,
                    $"Behavior: scene '{Scene!.Name}': the Level '{levelClass.ClassName}' failed to instantiate; disabled");
                return;
            }

            m_level.AttachScene(Scene!);
            m_level.AttachHost(m_host, this);
            if (!InvokeLevel(level => level.OnConfigure(), "OnConfigure"))
            {
                return;
            }

            BehaviorApply.All(m_level, levelClass, m_settings.Overrides, Scene, m_resources,
                Scene!.Name);
            SubscribeListener(m_level);
        }

        if (!m_levelStarted)
        {
            m_levelStarted = true;
            if (!InvokeLevel(level => level.OnStart(), "OnStart"))
            {
                return;
            }

            SubscribeListener(m_level);
        }

        _ = InvokeLevel(level => level.OnUpdate(deltaTime), "OnUpdate");
    }

    private bool InvokeLevel(Action<SceneBehavior> call, string what)
    {
        SceneBehavior? level = m_level;
        if ((level == null) || (m_levelClass == null))
        {
            return true;
        }

        using (ProfileScope(m_levelClass.ProfileName))
        {
            call(level);
        }

        if (!level.IsFaulted)
        {
            return true;
        }

        m_levelFaulted = true;
        GlobalLogger.Log(LogLevel.Error,
            $"Behavior: scene '{Scene!.Name}': the Level faulted in {what}: {level.FaultReason}; disabled");
        return false;
    }

    private void StopLevel(bool invokeStop)
    {
        if (m_level == null)
        {
            return;
        }

        // A class its resource no longer has (reloaded while play was paused) is no longer read.
        if (IsStale(m_levelHold, m_levelClass))
        {
            m_levelClass = null;
        }

        if (invokeStop && m_levelStarted && !m_levelFaulted)
        {
            _ = InvokeLevel(level => level.OnStop(), "OnStop");
        }

        m_level = null;
        m_levelClass = null;
        ResourceHold.Drop(ref m_levelHold);
        m_levelStarted = false;
    }

    /// One queued message: who it is for, its name, and its value.
    private readonly struct PendingMessage
    {
        private readonly BehaviorValue[]? m_args;

        public PendingMessage(EntityHandle target, string name, BehaviorValue payload)
        {
            Target = target;
            Name = name;
            Payload = payload;
            m_args = null;
        }

        /// A message carrying SEVERAL values (a domain's entity event). `args` null is a message
        /// with none.
        public PendingMessage(EntityHandle target, string name, BehaviorValue[]? args)
        {
            Target = target;
            Name = name;
            Payload = ((args != null) && (args.Length != 0)) ? args[0] : BehaviorValue.None;
            m_args = args;
        }

        public EntityHandle Target { get; }

        public string Name { get; }

        public BehaviorValue Payload { get; }

        /// What the handler is given: every value when the message carried several.
        public BehaviorArgs Args =>
            (m_args != null) ? new BehaviorArgs(m_args) : new BehaviorArgs(Payload);
    }

}
