using System;

namespace Diligent.Behavior;

/// Where a behaviour finds the services its host offers: the host's own, then its run's, then the
/// application's. An interface rather than the host type itself, so a behaviour, and a test, needs
/// nothing of the engine's run machinery to be driven.
public interface IBehaviorServices
{
    object? FindService(Type type);
}

/// What a behaviour reaches to send a message to an entity's behaviours without naming the engine's
/// system type: the scene's behaviour system implements it.
///
/// The seam exists because the bases live in Foundation, where that system does not. The engine
/// hands it over as it makes the object, so a behaviour never looks it up.
public interface IBehaviorMessageSink
{
    void Send(Diligent.Scenes.EntityHandle target, string message, BehaviorValue payload);
}

/// What a game's own code derives from: a class the engine makes, ticks and tells things.
///
/// THE LIFECYCLE IS METHODS, not named handlers. The Beef dispatched `Invoke("onUpdate", args)`
/// through the script object model, because the module served a script backend first and its
/// native path had to answer the same calls; the host language being the script language, an
/// override is the whole mechanism, and the engine calls it directly. What a behaviour LISTENS for,
/// which is data the engine has to gate and subscribe on, is declared instead (Messages).
///
/// A behaviour overrides what it cares about and nothing else. Every hook here does nothing, so a
/// class with one `OnUpdate` costs one call a frame and no dispatch.
public abstract class Behavior
{
    private IBehaviorServices? m_services;
    private IBehaviorMessageSink? m_messages;
    private string m_faultReason = string.Empty;
    private BehaviorProperties? m_properties;

    /// The messages and bus events this behaviour listens for. Declared in Start, or in the
    /// constructor; the engine reads the set to gate delivery and to subscribe the scene's bus.
    public BehaviorMessages Messages { get; } = new BehaviorMessages();

    /// The tunables an author overrides and a networked entity replicates: the fields its class
    /// marks [BehaviorProperty], and any it declares in code as the messages are. Read by the
    /// engine when it applies an override.
    public BehaviorProperties Properties => m_properties ??= new BehaviorProperties(this);

    /// Why it faulted; empty while it has not.
    public string FaultReason => m_faultReason;

    public bool IsFaulted => m_faultReason.Length != 0;

    /// Disables this behaviour, as a script error did: its hooks stop being called, and `reason`
    /// is what the log and the fault say. For a class that finds its own state broken. It takes
    /// effect as the running hook returns, so the rest of this call still runs.
    public void Fault(string reason)
    {
        if (m_faultReason.Length == 0)
        {
            m_faultReason = string.IsNullOrEmpty(reason) ? "faulted" : reason;
        }
    }

    /// The service of type T its host offers (the host's own, then its run's, then the
    /// application's); null when there is none.
    public T? FindService<T>()
        where T : class => m_services?.FindService(typeof(T)) as T;

    /// Sends `message` to another entity's behaviours, delivered at the TOP OF A TICK rather than
    /// inside this call, so a handler never runs while this one holds the pool it would mutate.
    /// Nothing is sent from a behaviour the engine has not wired a sink into (a bare object in a
    /// test).
    public void Send(Diligent.Scenes.EntityHandle target, string message) =>
        Send(target, message, BehaviorValue.None);

    public void Send(Diligent.Scenes.EntityHandle target, string message, BehaviorValue payload) =>
        m_messages?.Send(target, message, payload);

    /// Called ONCE, as the object is made, before the engine applies anything: where a behaviour
    /// DECLARES what it exposes and what it listens for.
    ///
    /// It is a hook of its own because the order matters. The Beef could apply an authored value
    /// the moment it had an object, since a property was class metadata its cook had harvested;
    /// here the object is the only thing that knows its properties, so it has to say so before
    /// there is anywhere to put those values. Everything a game would reasonably do in a
    /// constructor can go here instead, and the scene and the entity are already set.
    public virtual void OnConfigure()
    {
    }

    /// Called once, before the first update, after the engine has applied the authored property
    /// values: where a behaviour reads its scene, finds its services and does its own setting up.
    public virtual void OnStart()
    {
    }

    /// Called when it starts running, and again after every disable: the enable edge.
    public virtual void OnEnable()
    {
    }

    /// Called when it stops running while it stays attached (its flag cleared, its entity
    /// deactivated).
    public virtual void OnDisable()
    {
    }

    /// Once a frame while it runs. `deltaTime` is the frame's, or the ACCUMULATED time since the
    /// last call for a behaviour with an update interval, so movement integrates correctly at the
    /// lower rate.
    public virtual void OnUpdate(float deltaTime)
    {
    }

    /// Each fixed step while it runs, after it has started: physics time, for anything that must
    /// be deterministic and in step with the simulation.
    public virtual void OnFixedUpdate(float fixedDeltaTime)
    {
    }

    /// Called as it goes: the entity destroyed, the behaviour removed, the scene stopped. Not
    /// called for a behaviour that never started, nor for one that faulted.
    public virtual void OnDestroy()
    {
    }

    /// The host's, as it makes the object. Not for a game to call.
    internal void AttachHost(IBehaviorServices? services, IBehaviorMessageSink? messages)
    {
        m_services = services;
        m_messages = messages;
    }

    /// Clears the fault, which a rebuild does: a reloaded class starts clean.
    internal void ClearFault() => m_faultReason = string.Empty;
}
