using System;
using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Engine.Behavior;
using Diligent.Input;
using Diligent.Resource;
using Diligent.Run;
using Diligent.Scenes;

namespace Diligent.Engine.Run;

// The run behaviour: the game's own orchestrator, which drives boot and level flow. It lives for
// the run, across scene loads, and hears the run bus as a scene's behaviours hear their scene's.
//
// THE BEEF CALLED IT THE GAME SCRIPT and reached it through the script object model: `Invoke`,
// `HasMethod`, named handlers harvested at cook time. A hook is an override here (decision 34), so
// an update is a call and a bus event is a delivery to what the behaviour subscribed to. Its debug
// pause is gone with the script debugger, which the port has not got: every gate on
// `IsDebugPaused` goes, and a host that wants to hold a run holds it with the run's own pause.

public sealed partial class ApplicationRun
{
    /// Publishes on the run bus, which every scene of this run shares: the run behaviour and every
    /// behaviour of its scenes listening for the name hear it when the bus drains.
    public void Emit(string eventName) => Emit(eventName, BehaviorValue.None);

    public void Emit(string eventName, BehaviorValue payload) =>
        Events.Publish(new StringHash(eventName), new BehaviorEvent(eventName, payload));

    public void Emit(string eventName, float payload) =>
        Emit(eventName, BehaviorValue.FromFloat(payload));

    public void Emit(string eventName, int payload) =>
        Emit(eventName, BehaviorValue.FromInt(payload));

    public void Emit(string eventName, bool payload) =>
        Emit(eventName, BehaviorValue.FromBool(payload));

    public void Emit(string eventName, string payload) =>
        Emit(eventName, BehaviorValue.FromText(payload));

    public void Emit(string eventName, EntityHandle payload) =>
        Emit(eventName, BehaviorValue.FromEntity(payload));

    public void Emit(string eventName, Float3 payload) =>
        Emit(eventName, BehaviorValue.FromFloat3(payload));

    public void Emit(string eventName, Float4 payload) =>
        Emit(eventName, BehaviorValue.FromFloat4(payload));

    /// Starts the run behaviour of the class `className` (its registered name): its configure, then
    /// its start. Each tick calls its update, and the stop calls its stop; what it subscribed to is
    /// subscribed on the run bus. False when no such class is registered, or it did not
    /// instantiate, logged. A class of another kind is refused, the fault
    /// saying which kind it is. A second start stops the first. The assets its references name are
    /// bound through `resources` before it starts; null leaves them unbound.
    public bool StartRunBehavior(string className, ResourceManager? resources)
    {
        ArgumentNullException.ThrowIfNull(className);
        StopRunBehavior();
        m_behaviorFault = string.Empty;
        if (className.Length == 0)
        {
            return false;
        }

        BehaviorClass? behaviorClass = m_runHost.FindClass(className);
        if (behaviorClass == null)
        {
            m_behaviorFault = $"no behavior class '{className}' is registered in this build";
            GlobalLogger.Log(LogLevel.Error, $"Run: {m_behaviorFault}");
            return false;
        }

        if (behaviorClass.Kind != BehaviorKind.Run)
        {
            m_behaviorFault = (behaviorClass.Kind == BehaviorKind.None)
                ? $"'{behaviorClass.ClassName}' derives from no behavior base: the run behavior derives from RunBehavior"
                : $"'{behaviorClass.ClassName}' derives from {BehaviorKinds.TypeName(behaviorClass.Kind)}: the run behavior derives from RunBehavior";
            GlobalLogger.Log(LogLevel.Error, $"Run: {m_behaviorFault}");
            return false;
        }

        if (m_runHost.Instantiate(behaviorClass, BehaviorKind.Run) is not RunBehavior behavior)
        {
            string why = m_runHost.TakeLastError();
            m_behaviorFault = (why.Length == 0)
                ? $"the run behavior '{behaviorClass.ClassName}' did not start"
                : $"the run behavior '{behaviorClass.ClassName}' did not start: {why}";
            GlobalLogger.Log(LogLevel.Error, $"Run: {m_behaviorFault}");
            return false;
        }

        m_behavior = behavior;
        m_behaviorClass = behaviorClass;
        m_runHost.HasRunBehaviorHold = true;
        behavior.AttachHost(m_runHost, null);

        // Declared, then the author's values, then started: the same order a scene's behaviours
        // get, so a start reads the values in place.
        if (!InvokeBehavior(b => b.OnConfigure(), "OnConfigure"))
        {
            return false;
        }

        BehaviorApplyRun(behavior, behaviorClass);
        behavior.Properties.BindAssets(resources);
        SubscribeBehaviorHandlers(behavior);
        _ = InvokeBehavior(b => b.OnStart(), "OnStart");
        if (m_behavior != null)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Run: run behavior '{behaviorClass.ClassName}' launched");
        }

        return m_behavior != null;
    }

    /// Its stop, then release. Idempotent; the fault path lands here too.
    public void StopRunBehavior()
    {
        ClearBehaviorSubscriptions();

        // Any rumble the game started ends with it: no pad is left buzzing after its run.
        if (m_inputSource != null)
        {
            ActionRuntime.StopAllRumble(m_inputSource);
        }

        // So does a pointer it locked: none is left held after its run, and the next run starts
        // unlocked.
        if ((m_inputSource != null) && m_inputRuntime.PointerLockApplied)
        {
            ActionRuntime.ReleasePointerLock(m_inputSource);
        }

        m_inputRuntime.ResetPointerLock();

        // What the game saved and did not write yet is kept: the run writes it as it ends. A slot
        // written at its save points keeps only what its own flush wrote.
        _ = m_saves.Flush();
        if (m_behavior != null)
        {
            _ = InvokeBehavior(b => b.OnStop(), "OnStop");
            m_behavior = null;
            m_behaviorClass = null;

            // The behaviour held the host; it may go now, when no scene of the run still pins it.
            m_runHost.HasRunBehaviorHold = false;
            m_runHost.CheckTeardown();

            // Networking belongs to the game's run: what it hosted or joined closes with it, after
            // its stop had the chance to say goodbye. An editor's Game tab stopped and started
            // again would otherwise come back still a server, its port still held. Only a game's
            // stop: a start stops first, and an app's startup preset hosts or joins before the
            // behaviour launches.
            m_network.StopNetworking();

            // And the handlers the game registered, which hold the game.
            m_network.ForgetGameHandlers();
        }

        // So do its HTTP requests: no answer reaches code that has stopped.
        m_http.Reset();

        // A rebinding the game left listening ends with it.
        m_bindings.CancelCapture();
    }

    /// Ticks the run behaviour and moves the run's clock: once per frame, before the run bus
    /// drains. A faulting update stops THIS run's behaviour, not the run.
    ///
    /// The orchestrator's update is the host's delta through the context's and the current scene's
    /// scales, NOT the run's: the game sets that scale to pause or slow its scenes, and the timers
    /// it keeps over them (a celebration, a countdown on a frozen screen) go on in real time. The
    /// run's behaviours advance by gameplay time, the run's scale included, so a pause holds them.
    public void TickBehavior(float hostDeltaTime, float contextTimeScale)
    {
        // What the behaviour asks to destroy or replace waits until its update returns.
        Mutations.Enter();
        TickBehaviorDeferred(hostDeltaTime, contextTimeScale);
        Mutations.Leave();
        Mutations.Flush();
    }

    /// TickBehavior's body, run with the run's mutations deferred.
    private void TickBehaviorDeferred(float hostDeltaTime, float contextTimeScale)
    {
        // The host's pause (the editor's toolbar) holds the game still with its scene: no update
        // for the orchestrator, the run's clock not counting, and its HTTP answers waiting. A
        // game's own pause (time scale nought) is the game's business and still ticks it.
        if (State == RunState.Paused)
        {
            return;
        }

        float sceneScale = m_scene?.TimeScale ?? 1.0f;
        float orchestrator =
            new FrameTime(hostDeltaTime, contextTimeScale, 1.0f, sceneScale).SceneDelta;
        float gameplay = new FrameTime(hostDeltaTime, contextTimeScale, m_sceneManager.TimeScale,
            sceneScale).SceneDelta;
        m_runTime += hostDeltaTime;
        m_realDelta = hostDeltaTime;

        // Answers to the run's HTTP requests reach their handlers here, on the game's thread,
        // whether the orchestrator or a scene's behaviours sent them.
        m_http.Pump();

        // The run's services step with its gameplay time, whether or not a behaviour runs.
        UpdateServices(gameplay);
        if (m_behavior != null)
        {
            _ = InvokeBehavior(b => b.OnUpdate(orchestrator), "OnUpdate");
        }
    }

    /// The class's recorded defaults and the author's overrides onto the run behaviour.
    ///
    /// A run behaviour has no attached record to carry overrides (that is an entity's component and
    /// a scene's settings block), so the class's own defaults are all there is to apply.
    private static void BehaviorApplyRun(RunBehavior behavior, BehaviorClass behaviorClass)
    {
        foreach (BehaviorPropertyDescriptor property in behaviorClass.Properties)
        {
            if (property.Default.IsNone)
            {
                continue;
            }

            BehaviorPropertyBinding? binding = behavior.Properties.FindByHash(property.Hash);
            binding?.Write(property.Default);
        }
    }

    /// A call on the orchestrator. A fault stops the behaviour; true when it may go on.
    private bool InvokeBehavior(Action<RunBehavior> call, string what)
    {
        RunBehavior? behavior = m_behavior;
        if (behavior == null)
        {
            return false;
        }

        call(behavior);
        if (!behavior.IsFaulted)
        {
            return true;
        }

        m_behaviorFault = $"faulted in {what}: {behavior.FaultReason}";
        GlobalLogger.Log(LogLevel.Error,
            $"Run: the run behavior faulted in {what}: {behavior.FaultReason}; stopped");
        m_behavior = null;
        m_behaviorClass = null;
        m_runHost.HasRunBehaviorHold = false;
        ClearBehaviorSubscriptions();
        return false;
    }

    /// Subscribes the run bus to every name the behaviour listens for, once per name.
    private void SubscribeBehaviorHandlers(RunBehavior behavior)
    {
        foreach (string name in behavior.Messages.Names)
        {
            if (m_behaviorSubscriptions.ContainsKey(name))
            {
                continue;
            }

            m_behaviorSubscriptions[name] =
                Events.Subscribe(new StringHash(name), payload => DispatchBehaviorEvent(payload));
        }
    }

    /// A run bus event into the orchestrator. At drain time, no call of its own active, so it
    /// dispatches directly.
    private void DispatchBehaviorEvent(object? payload)
    {
        if ((m_behavior == null) || (payload is not BehaviorEvent published))
        {
            return;
        }

        if (!m_behavior.Messages.Handles(published.Name))
        {
            return;
        }

        _ = InvokeBehavior(b => b.Messages.Deliver(published.Name, published.Payload),
            published.Name);
    }

    private void ClearBehaviorSubscriptions()
    {
        foreach (KeyValuePair<string, uint> entry in m_behaviorSubscriptions)
        {
            // The bus drops each callback once it is not running: this may be a handler faulting
            // the behaviour.
            Events.Unsubscribe(entry.Value);
        }

        m_behaviorSubscriptions.Clear();
    }
}
