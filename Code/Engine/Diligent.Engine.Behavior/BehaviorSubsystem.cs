using System;
using System.Collections.Generic;
using Diligent.Engine.Scenes;
using Diligent.Run;
using Diligent.Runtime;
using Diligent.Scenes;

namespace Diligent.Engine.Behavior;

/// Behaviours at runtime: the host each scene's behaviours run on, wired into the scene's system
/// when the scene composes. A scene's RUN holds its host (an application run registers one among
/// its services), so a game's scenes share one context; a scene outside every run uses this
/// subsystem's own default host.
///
/// A host is torn down whenever nothing pins it (no run behaviour holding it, no scene bound to it
/// started and simulating, no live instances): after every scene stop and destroy. So every play
/// starts fresh, its services re-found and its random numbers new, and a run with no behaviours
/// pays nothing.
public sealed class BehaviorSubsystem : Subsystem, ISceneObserver
{
    private readonly List<BehaviorSystem> m_systems = [];

    private readonly BehaviorRunHost m_host = new BehaviorRunHost();

    /// The default host: the scenes outside every run.
    public BehaviorRunHost Host => m_host;

    /// Tears `host` down when nothing pins it: no run behaviour holding it, no scene bound to it
    /// started and simulating, no live instances in those scenes. Per host, so a game's host and
    /// the default one go independently.
    public void MaybeTeardownRunHost(BehaviorRunHost? host)
    {
        if ((host == null) || host.HasRunBehaviorHold)
        {
            return;
        }

        foreach (BehaviorSystem system in m_systems)
        {
            if (!ReferenceEquals(system.Host, host))
            {
                continue;
            }

            Scene? scene = system.Scene;
            if ((scene != null) && scene.SimulationEnabled && (system.InstanceCount > 0))
            {
                return;
            }

            if (system.InstanceCount > 0)
            {
                return;
            }
        }

        host.Teardown();
    }

    /// The host `scene`'s behaviours run on: the one its run holds (a run registers its
    /// BehaviorRunHost among its services), else the default host.
    public BehaviorRunHost RunHostFor(Scene? scene) =>
        RunServices.Get<BehaviorRunHost>(scene?.Run) ?? m_host;

    public void OnSystemsReady(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        BehaviorSystem? system = scene.GetSystem<BehaviorSystem>();
        if (system == null)
        {
            return;
        }

        // The scene's run's host, so its behaviours and its Level share that run's context (a
        // game's); a scene outside every run uses the default host. A scene's run is set before
        // its systems assemble.
        system.SetRunHost(RunHostFor(scene));

        // Each stop asks whether the system's CURRENT host can go.
        system.OnRunStopped = () => MaybeTeardownRunHost(system.Host);
        m_systems.Add(system);
    }

    /// The scene's teardown released its instances (a scene stops before it is destroyed); the
    /// host it was bound to goes too when nothing else pins it.
    public void OnDestroying(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        BehaviorSystem? system = scene.GetSystem<BehaviorSystem>();
        if (system == null)
        {
            return;
        }

        BehaviorRunHost? host = system.Host;
        _ = m_systems.Remove(system);
        system.OnRunStopped = null;
        system.SetRunHost(null);
        MaybeTeardownRunHost(host);
    }

    protected override void OnReady()
    {
        if (Manager == null)
        {
            return;
        }

        m_host.TeardownCheck = MaybeTeardownRunHost;
        m_host.Subsystems = Manager;
        SceneSubsystem? scenes = Manager.GetSubsystem<SceneSubsystem>();
        if (scenes != null)
        {
            scenes.RegisterObserver(this, SceneLifecycleStage.SystemsReady);
            scenes.RegisterObserver(this, SceneLifecycleStage.Destroying);
        }
    }

    protected override void OnShutdown()
    {
        Manager?.GetSubsystem<SceneSubsystem>()?.UnregisterObserver(this);

        // A scene stopped after this must not call back into a subsystem that is gone.
        foreach (BehaviorSystem system in m_systems)
        {
            system.OnRunStopped = null;
        }

        m_systems.Clear();
        m_host.TeardownCheck = null;
        m_host.Teardown();

        // The hosts may outlive the manager (a run goes with its application, after the host's
        // subsystems): none asks it again.
        m_host.Subsystems = null;
        Manager?.RunManager?.ForEachRun(run =>
        {
            BehaviorRunHost? host = RunServices.Get<BehaviorRunHost>(run);
            if (host != null)
            {
                host.Subsystems = null;
            }
        });
    }
}
