using System;
using System.Collections.Generic;
using System.Text;
using Xunit;

namespace Diligent.Scenes.Tests;

/// The xunit collection the suites that touch PROCESS WIDE state belong to.
///
/// The Beef ran its tests one at a time, so its only hazard was one suite leaving a contribution
/// behind, which each test clears for itself. xunit runs test CLASSES in parallel, so the probes
/// below and SceneModuleContributions.Global would be raced over. One collection serialises them,
/// and the clearing each test already does then means what it meant.
[CollectionDefinition(SceneGlobals.Name)]
public sealed class SceneGlobals
{
    public const string Name = "scene process wide state";
}

/// A counter shared by reference, where the Beef shared an `int*` to a local.
public sealed class Counter
{
    public int Value { get; set; }
}

/// Shared state the composition probes write into.
///
/// A module's install and reflection hooks carry no capture in the Beef, being FUNCTION pointers,
/// so a file local counter and an order string were the only way to observe them. A C# delegate
/// could capture, but the probes stay as they are: the tests read them, and changing the mechanism
/// would change what the tests are about.
public static class CompositionProbes
{
    public static StringBuilder InstallOrder { get; } = new StringBuilder();

    public static StringBuilder ObserverOrder { get; } = new StringBuilder();

    public static int Reflections { get; set; }

    public static void Reset()
    {
        _ = InstallOrder.Clear();
        _ = ObserverOrder.Clear();
        Reflections = 0;
    }

    public static void InstallA(Scene scene) => InstallOrder.Append('a');

    public static void InstallB(Scene scene) => InstallOrder.Append('b');

    public static void ReflectA() => Reflections++;

    public static void ReflectB() => Reflections++;

    public static void InstallContribution(Scene scene) => scene.AddSystem<ContributedSystem>();
}

/// One per scene settings block, which is what a system with no per entity state carries.
///
/// A CLASS, where the Beef had a struct the system handed out by address. `SceneSystem.Settings`
/// is an object rather than a `void*`, so a block an inspector writes through has to be one.
public sealed class ContributedSettings
{
    public int Value { get; set; } = 7;
}

/// A system a plugin would contribute, carrying a settings block, since a contributed system may
/// be a plain system as easily as a manager.
public class ContributedSystem : SceneSystem
{
    private readonly ContributedSettings m_settings = new ContributedSettings();

    public override Type SettingsType => typeof(ContributedSettings);

    public override object? Settings => m_settings;

    public override string SettingsId => "contrib";
}

/// Records which phases and notifications it received, in order.
public class RecordingSystem : SceneSystem
{
    public List<ScenePhase> Phases { get; } = [];

    public int Started { get; private set; }

    public int Stopped { get; private set; }

    public int EntitiesDestroyed { get; private set; }

    public int ActiveChanges { get; private set; }

    public int FixedUpdates { get; private set; }

    public override void OnUpdate(ScenePhase phase, float deltaTime) => Phases.Add(phase);

    public override void OnFixedUpdate(float fixedDeltaTime) => FixedUpdates++;

    public override void OnSceneStarted() => Started++;

    public override void OnSceneStopped() => Stopped++;

    public override void OnEntityDestroyed(EntityHandle entity) => EntitiesDestroyed++;

    public override void OnEntityActiveChanged(EntityHandle entity, bool active) =>
        ActiveChanges++;
}

/// Logs its own order when the Update phase runs, so the run order is observable.
public class OrderedSystem : SceneSystem
{
    public int Order { get; set; }

    /// BORROWED: the test owns the log.
    public List<int>? Log { get; set; }

    public override int UpdateOrder => Order;

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if (phase == ScenePhase.Update)
        {
            Log?.Add(Order);
        }
    }
}

/// A system that only runs while the simulation does, which is what edit mode gates.
public class SimulationOnlySystem : SceneSystem
{
    public int Updates { get; private set; }

    public override bool IsSimulationOnly => true;

    public override void OnUpdate(ScenePhase phase, float deltaTime) => Updates++;
}

/// Records the delta its variable lane saw and how many fixed steps ran, which is how the composed
/// time chain is checked at the far end rather than at the near one.
public class DeltaProbeSystem : SceneSystem
{
    public float LastUpdate { get; private set; }

    public uint FixedSteps { get; private set; }

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if (phase == ScenePhase.Update)
        {
            LastUpdate = deltaTime;
        }
    }

    public override void OnFixedUpdate(float fixedDeltaTime) => FixedSteps++;
}

/// Destroys its target from inside the Update phase, which is the case deferred destruction exists
/// for.
public class DestroyerSystem : SceneSystem
{
    private Scene? m_scene;

    public EntityHandle Target { get; set; } = EntityHandle.Invalid;

    public bool TargetWasValidDuringUpdate { get; private set; }

    public override void OnSceneCreate(Scene scene) => m_scene = scene;

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if ((phase != ScenePhase.Update) || (m_scene == null))
        {
            return;
        }

        TargetWasValidDuringUpdate = m_scene.IsValid(Target);
        m_scene.DestroyEntity(Target);
    }
}

/// Counts the stage callbacks it receives, and logs its tag on the destroying stage so the ORDER
/// observers ran in is observable and not merely their count.
public class RecordingObserver : ISceneObserver
{
    public RecordingObserver(char tag, int order = 0)
    {
        Tag = tag;
        ObserverOrder = order;
    }

    public int Composing { get; private set; }

    public int Ready { get; private set; }

    public int Destroying { get; private set; }

    public int ObserverOrder { get; }

    public char Tag { get; }

    public int Order => ObserverOrder;

    public void OnComposing(Scene scene) => Composing++;

    public void OnSystemsReady(Scene scene) => Ready++;

    public void OnDestroying(Scene scene)
    {
        Destroying++;
        _ = CompositionProbes.ObserverOrder.Append(Tag);
    }
}
