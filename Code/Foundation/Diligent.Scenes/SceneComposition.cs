using System;
using System.Collections.Generic;
using Diligent.Core.Logging;

namespace Diligent.Scenes;

/// The modules a game's native plugin contributes at RUNTIME.
///
/// Every instantiation appends the contributed modules after its own order, so the runtime path
/// and a headless tool see the same set, and scenes ALREADY ALIVE get them through the live scene
/// sink a driver installs.
///
/// Process wide, like the logger and the job system: a plugin loading has to reach the one list
/// every scene consults, and threading it through would mean threading it through everything.
public sealed class SceneModuleContributions
{
    private readonly List<SceneModuleContribution> m_contributions = [];

    /// Visits every live scene. A driver installs one over its registry; null means there are
    /// none, as in a headless tool.
    private Action<Action<Scene>>? m_liveSceneSink;

    /// After a contribution installs into a LIVE scene: the owner's chance to resolve records that
    /// were preserved for it. A hook, because this layer knows nothing of resources.
    private Action<Scene>? m_liveInstallHook;

    /// The recording hook a plugin host uses to reverse a load. Fires only on a real insert.
    private Action<Type>? m_registrationObserver;

    public static SceneModuleContributions Global { get; } = new SceneModuleContributions();

    public int Count => m_contributions.Count;

    public bool Contains(Type? systemType)
    {
        if (systemType == null)
        {
            return false;
        }

        foreach (SceneModuleContribution contribution in m_contributions)
        {
            if (contribution.SystemType == systemType)
            {
                return true;
            }
        }

        return false;
    }

    /// Adds a contribution, IDEMPOTENT by system type.
    ///
    /// Applies to live scenes when a sink is installed, and fires the observer only when something
    /// was actually inserted.
    public void Add(SceneModuleContribution contribution)
    {
        if ((contribution.SystemType == null) || (contribution.Install == null)
            || Contains(contribution.SystemType))
        {
            return;
        }

        m_contributions.Add(contribution);
        contribution.RegisterReflection?.Invoke();

        // A scene already alive gets the manager NOW, which is what makes opening a project and
        // hot reloading behave the same, and the owner then resolves any preserved records of its
        // type into it.
        m_liveSceneSink?.Invoke(scene =>
        {
            contribution.Install(scene);
            m_liveInstallHook?.Invoke(scene);
        });

        m_registrationObserver?.Invoke(contribution.SystemType);
    }

    /// Removes from live scenes FIRST, so the manager goes while the code that built it is still
    /// loaded, and only then forgets the contribution.
    public void Remove(Type? systemType)
    {
        if (systemType == null)
        {
            return;
        }

        for (int i = 0; i < m_contributions.Count; i++)
        {
            if (m_contributions[i].SystemType != systemType)
            {
                continue;
            }

            m_liveSceneSink?.Invoke(scene => scene.RemoveSystem(systemType));

            m_contributions.RemoveAt(i);
            return;
        }
    }

    /// Appends every contribution's systems to scene: the tail of an instantiation.
    public void InstallAll(Scene scene)
    {
        foreach (SceneModuleContribution contribution in m_contributions)
        {
            contribution.Install?.Invoke(scene);
        }
    }

    public void RegisterAllReflection()
    {
        foreach (SceneModuleContribution contribution in m_contributions)
        {
            contribution.RegisterReflection?.Invoke();
        }
    }

    public void SetLiveSceneSink(Action<Action<Scene>>? sink) => m_liveSceneSink = sink;

    public void SetLiveInstallHook(Action<Scene>? hook) => m_liveInstallHook = hook;

    public void SetRegistrationObserver(Action<Type>? observer) =>
        m_registrationObserver = observer;
}

/// The blueprint: a topologically sorted module order, built once.
public sealed class SceneComposition
{
    private readonly List<SceneModule> m_order = [];

    public int ModuleCount => m_order.Count;

    /// Builds the sorted order from modules.
    ///
    /// A module whose dependency is not in modules treats it as satisfied: it is out of scope for
    /// this composition, not missing from it.
    ///
    /// A dependency CYCLE is broken LOUDLY. The first remaining module is emitted anyway with an
    /// error naming it, so this always terminates and always contains every module exactly once,
    /// and the authoring mistake is visible rather than silent.
    public static SceneComposition Build(IReadOnlyList<SceneModule> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);

        SceneComposition composition = new SceneComposition();

        List<SceneModule> remaining = [.. modules];
        HashSet<SceneModule> placed = [];
        HashSet<SceneModule> inSet = [.. modules];

        while (remaining.Count != 0)
        {
            // The count itself is the "nothing is ready" sentinel.
            int pick = remaining.Count;
            for (int i = 0; i < remaining.Count; i++)
            {
                bool ready = true;
                foreach (SceneModule dependency in remaining[i].DependsOn)
                {
                    if (inSet.Contains(dependency) && !placed.Contains(dependency))
                    {
                        ready = false;
                        break;
                    }
                }

                if (ready)
                {
                    pick = i;
                    break;
                }
            }

            if (pick == remaining.Count)
            {
                pick = 0;
                string cycled = remaining[0].Id;
                GlobalLogger.Log(LogLevel.Error,
                    $"SceneComposition: a module dependency CYCLE, emitting '{cycled}' out of order");
            }

            SceneModule source = remaining[pick];
            _ = placed.Add(source);
            composition.m_order.Add(source);
            remaining.RemoveAt(pick);
        }

        return composition;
    }

    /// Adds every module's systems to scene in dependency order, then every runtime contribution.
    public void Instantiate(Scene scene)
    {
        foreach (SceneModule module in m_order)
        {
            module.Install(scene);
        }

        SceneModuleContributions.Global.InstallAll(scene);
    }

    /// Registers every module's component reflection, contributions included. Idempotent, and
    /// meant to be called once at startup.
    public void RegisterReflection()
    {
        foreach (SceneModule module in m_order)
        {
            module.RegisterReflection();
        }

        SceneModuleContributions.Global.RegisterAllReflection();
    }
}
