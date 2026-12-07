using System.Collections.Generic;
using Xunit;

namespace Diligent.Scenes.Tests;

/// The declarative assembly layer: the time chain, the topological build, the observers, the
/// manager registry and the runtime contributions.
[Collection(SceneGlobals.Name)]
public class SceneCompositionTests
{
    /// One FrameTime carries the whole chain, which is what stops the terms being hand multiplied
    /// in several places and drifting apart.
    [Fact]
    public void FrameTimeFoldsTheWholeChain()
    {
        FrameTime identity = new FrameTime(0.016f);
        Assert.True(Near(identity.RawDelta, 0.016f));
        Assert.True(Near(identity.ContextScale, 1.0f));
        Assert.True(Near(identity.GroupScale, 1.0f));
        Assert.True(Near(identity.SceneDelta, 0.016f), "identity terms change nothing");

        FrameTime scaled = new FrameTime(0.016f, 2.0f, 0.5f, 0.25f);
        Assert.True(Near(scaled.ContextDelta, 0.032f), "host by context");
        Assert.True(Near(scaled.SceneDelta, 0.004f), "and then group and scene");
    }

    [Fact]
    public void BuildSortsModulesByTheirDependencies()
    {
        CompositionProbes.Reset();

        SceneModule moduleA = new SceneModule("a", CompositionProbes.InstallA,
            CompositionProbes.ReflectA);
        SceneModule moduleB = new SceneModule("b", CompositionProbes.InstallB,
            CompositionProbes.ReflectB, [moduleA]);

        // Deliberately handed in REVERSED, so a build that merely preserved input order would
        // fail this.
        SceneComposition composition = SceneComposition.Build([moduleB, moduleA]);
        Assert.Equal(2, composition.ModuleCount);

        using Scene scene = new Scene("probe");
        composition.Instantiate(scene);
        Assert.Equal("ab", CompositionProbes.InstallOrder.ToString());

        composition.RegisterReflection();
        Assert.Equal(2, CompositionProbes.Reflections);
    }

    /// A dependency that is not in the set is OUT OF SCOPE for this composition, not missing from
    /// it, so it is treated as satisfied rather than blocking the build.
    [Fact]
    public void ADependencyOutsideTheSetIsTreatedAsSatisfied()
    {
        CompositionProbes.Reset();

        SceneModule moduleA = new SceneModule("a", CompositionProbes.InstallA,
            CompositionProbes.ReflectA);
        SceneModule moduleB = new SceneModule("b", CompositionProbes.InstallB,
            CompositionProbes.ReflectB, [moduleA]);

        SceneComposition composition = SceneComposition.Build([moduleB]);
        Assert.Equal(1, composition.ModuleCount);

        using Scene scene = new Scene("probe");
        composition.Instantiate(scene);
        Assert.Equal("b", CompositionProbes.InstallOrder.ToString());
    }

    /// A CYCLE must not hang the build. It is broken loudly instead: every module is still emitted
    /// exactly once, one of them out of order, and the log says which.
    [Fact]
    public void ADependencyCycleDoesNotHangTheBuild()
    {
        CompositionProbes.Reset();

        // Built through a list filled afterwards, because at x's construction y does not exist
        // yet. The Beef did the same with an array of pointers.
        List<SceneModule> xDependencies = [];
        List<SceneModule> yDependencies = [];
        SceneModule x = new SceneModule("x", CompositionProbes.InstallA, null, xDependencies);
        SceneModule y = new SceneModule("y", CompositionProbes.InstallB, null, yDependencies);
        xDependencies.Add(y);
        yDependencies.Add(x);

        SceneComposition composition = SceneComposition.Build([x, y]);
        Assert.Equal(2, composition.ModuleCount);

        using Scene scene = new Scene("probe");
        composition.Instantiate(scene);
        Assert.True(CompositionProbes.InstallOrder.Length == 2, "every module, exactly once");
    }

    /// A module with no install is a reflection only module, which is legal: it declares types
    /// without adding a system.
    [Fact]
    public void AModuleWithNoInstallIsSkippedSafely()
    {
        SceneModule moduleNoInstall = new SceneModule("meta", null, CompositionProbes.ReflectA);
        SceneComposition composition = SceneComposition.Build([moduleNoInstall]);

        using Scene scene = new Scene("probe");
        composition.Instantiate(scene);

        CompositionProbes.Reset();
        composition.RegisterReflection();
        Assert.Equal(1, CompositionProbes.Reflections);
    }

    /// A composition keeps the SORTED ORDER it built, whatever becomes of the modules the caller
    /// handed in.
    ///
    /// The Beef pinned a harder thing here: its modules were structs a caller could hold on the
    /// stack, its first version stored those pointers, and instantiation then dereferenced a dead
    /// stack module. One compiler caught it and the other passed on stack layout luck. A C#
    /// module is a reference the composition keeps alive, so that bug cannot be written; what is
    /// left to check, and what this checks, is that the order survived the build.
    [Fact]
    public void ACompositionKeepsTheOrderItBuilt()
    {
        CompositionProbes.Reset();

        SceneComposition composition;
        {
            SceneModule localA = new SceneModule("a", CompositionProbes.InstallA,
                CompositionProbes.ReflectA);
            SceneModule localB = new SceneModule("b", CompositionProbes.InstallB,
                CompositionProbes.ReflectB, [localA]);
            composition = SceneComposition.Build([localB, localA]);
        }

        Assert.Equal(2, composition.ModuleCount);

        using Scene scene = new Scene("lifetime");
        composition.Instantiate(scene);
        Assert.True(CompositionProbes.InstallOrder.ToString() == "ab",
            "the sorted order survived the build");

        composition.RegisterReflection();
        Assert.Equal(2, CompositionProbes.Reflections);
    }

    [Fact]
    public void ObserversFireAtTheirStageLowestOrderFirst()
    {
        SceneRegistry registry = new SceneRegistry();
        RecordingObserver a = new RecordingObserver('a', 10);
        RecordingObserver b = new RecordingObserver('b', -10);

        registry.AddObserver(a, SceneLifecycleStage.Destroying);
        registry.AddObserver(b, SceneLifecycleStage.Destroying);

        // Registering the same pair again must not deliver twice.
        registry.AddObserver(a, SceneLifecycleStage.Destroying);

        using Scene scene = new Scene("s");
        CompositionProbes.Reset();
        registry.Notify(SceneLifecycleStage.Destroying, scene);

        Assert.Equal(1, a.Destroying);
        Assert.Equal(1, b.Destroying);
        Assert.True(CompositionProbes.ObserverOrder.ToString() == "ba", "lower Order ran first");

        // A different stage does not reach observers registered for this one.
        registry.Notify(SceneLifecycleStage.SystemsReady, scene);
        Assert.Equal(0, a.Ready);
        Assert.Equal(0, b.Ready);

        registry.RemoveObserver(a);
        _ = CompositionProbes.ObserverOrder.Clear();
        registry.Notify(SceneLifecycleStage.Destroying, scene);
        Assert.True(a.Destroying == 1, "unregistered");
        Assert.Equal(2, b.Destroying);
        Assert.Equal("b", CompositionProbes.ObserverOrder.ToString());
    }

    [Fact]
    public void TheManagerRegistryDedupsAndSweepsEveryScene()
    {
        SceneRegistry registry = new SceneRegistry();
        using SceneManager first = new SceneManager();
        using SceneManager second = new SceneManager();

        registry.RegisterManager(first);
        registry.RegisterManager(first);
        registry.RegisterManager(second);
        Assert.True(registry.ManagerCount == 2, "registering twice adds once");

        _ = first.CreateScene("A");
        _ = first.CreateScene("B");
        _ = second.CreateScene("C");

        int sweeps = 0;
        registry.ForEachScene(scene => sweeps++);
        Assert.Equal(3, sweeps);

        registry.UnregisterManager(first);
        Assert.Equal(1, registry.ManagerCount);

        sweeps = 0;
        registry.ForEachScene(scene => sweeps++);
        Assert.Equal(1, sweeps);
    }

    [Fact]
    public void TheLaneFanOutTicksEveryRegisteredManagersScenes()
    {
        SceneRegistry registry = new SceneRegistry();
        using SceneManager first = new SceneManager();
        using SceneManager second = new SceneManager();
        registry.RegisterManager(first);
        registry.RegisterManager(second);

        Scene a = first.CreateScene("A");
        Scene b = second.CreateScene("B");
        a.SetFixedTiming(1.0f / 60.0f, 4);
        b.SetFixedTiming(1.0f / 60.0f, 4);
        DeltaProbeSystem probeA = a.AddSystem<DeltaProbeSystem>();
        DeltaProbeSystem probeB = b.AddSystem<DeltaProbeSystem>();

        registry.BeginFrame(new FrameTime(1.0f / 60.0f, 1.0f, 1.0f, 1.0f, 1.0f / 60.0f));
        registry.Update(new FrameTime(1.0f / 60.0f));

        Assert.Equal(1u, probeA.FixedSteps);
        Assert.Equal(1u, probeB.FixedSteps);
        Assert.True(Near(probeA.LastUpdate, 1.0f / 60.0f));
        Assert.True(Near(probeB.LastUpdate, 1.0f / 60.0f));
    }

    /// The full chain, checked where it lands: the bridge builds ONE FrameTime carrying host and
    /// context, the manager folds in the group term and the scene its own.
    [Fact]
    public void TheManagerLanesFoldTheFullChainFromOneFrameTime()
    {
        using SceneManager manager = new SceneManager();
        manager.TimeScale = 0.5f;

        Scene scene = manager.CreateScene("chain");
        scene.Start();
        scene.SetSimulationEnabled(true);
        scene.TimeScale = 0.5f;
        DeltaProbeSystem probe = scene.AddSystem<DeltaProbeSystem>();

        FrameTime time = new FrameTime(0.032f, 0.5f, 1.0f, 1.0f, 1.0f / 250.0f);
        manager.BeginFrame(time);
        manager.Update(time);

        // 0.032 by 0.5 context by 0.5 group by 0.5 scene.
        Assert.True(Near(probe.LastUpdate, 0.004f));

        // Four milliseconds of scene time at a four millisecond step is exactly one.
        Assert.Equal(1u, probe.FixedSteps);
        Assert.True(Near(scene.FixedTimeStep, 1.0f / 250.0f),
            "seeded from the lane's configuration");
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-4f;
}
