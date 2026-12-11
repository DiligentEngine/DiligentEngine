using System;
using Diligent.Runtime;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Scenes.Tests;

/// The application level scene driver: an owner registers its OWN manager, the subsystem
/// assembles every scene from the composition, fans the observer stages, and ticks each manager
/// on the subsystem lane.
public sealed class SceneSubsystemTests
{
    [Fact]
    public void TheCompositionAssemblesASceneAndReadyObserversThenWire()
    {
        using SubsystemManager context = new SubsystemManager();
        SceneSubsystem scenes = context.AddSubsystem<SceneSubsystem>();
        FakeRenderSubsystem render = context.AddSubsystem<FakeRenderSubsystem>();

        // OnReady is where the observer registers.
        context.Startup();
        scenes.SetComposition(SceneComposition.Build([RenderModule()]));

        // The OWNER creates the manager: there is no shared default.
        using SceneManager manager = new SceneManager();
        scenes.RegisterManager(manager);

        Scene level = manager.CreateScene("level");
        Assert.NotNull(level);
        Assert.NotNull(level.GetSystem<RenderSceneSystem>());
        Assert.Equal(1, render.ReadyCount);
        Assert.Equal(0, render.DestroyedCount);
        Assert.Equal(1, manager.ActiveScenes.Length);

        scenes.UnregisterManager(manager);
        context.Shutdown();
    }

    [Fact]
    public void TheSubsystemTicksItsScenesEachContextUpdate()
    {
        using SubsystemManager context = new SubsystemManager();
        SceneSubsystem scenes = context.AddSubsystem<SceneSubsystem>();
        context.Startup();
        scenes.SetComposition(SceneComposition.Build([RenderModule()]));

        using SceneManager manager = new SceneManager();
        scenes.RegisterManager(manager);

        Scene level = manager.CreateScene();
        RenderSceneSystem? system = level.GetSystem<RenderSceneSystem>();
        Assert.NotNull(system);

        context.Update(0.016f);
        context.Update(0.016f);
        Assert.Equal(2, system.Ticks);

        scenes.UnregisterManager(manager);
        context.Shutdown();
    }

    [Fact]
    public void DestroyingASceneFiresDestroyingAndDropsItFromTheActiveList()
    {
        using SubsystemManager context = new SubsystemManager();
        SceneSubsystem scenes = context.AddSubsystem<SceneSubsystem>();
        FakeRenderSubsystem render = context.AddSubsystem<FakeRenderSubsystem>();
        context.Startup();
        scenes.SetComposition(SceneComposition.Build([RenderModule()]));

        using SceneManager manager = new SceneManager();
        scenes.RegisterManager(manager);

        Scene a = manager.CreateScene("a");
        Scene b = manager.CreateScene("b");
        Assert.Equal(2, manager.ActiveScenes.Length);
        Assert.Equal(2, render.ReadyCount);

        manager.DestroyScene(a);
        Assert.Equal(1, render.DestroyedCount);
        Assert.Equal(1, manager.ActiveScenes.Length);
        Assert.Null(manager.GetScene("a"));
        Assert.Same(b, manager.GetScene("b"));

        scenes.UnregisterManager(manager);
        context.Shutdown();
    }

    /// Per scene time: a scale isolates one scene, and a pause stops it without the other.
    [Fact]
    public void SceneScalesIsolateAndAPauseStopsOnlyItsOwnScene()
    {
        using SubsystemManager context = new SubsystemManager();
        SceneSubsystem scenes = context.AddSubsystem<SceneSubsystem>();
        context.Startup();

        using SceneManager manager = new SceneManager();
        scenes.RegisterManager(manager);

        Scene normal = manager.CreateScene("normal");
        Scene slow = manager.CreateScene("slow");
        TimeProbeSystem normalProbe = normal.AddSystem<TimeProbeSystem>();
        TimeProbeSystem slowProbe = slow.AddSystem<TimeProbeSystem>();
        slow.TimeScale = 0.5f;

        // Driven through the REAL lanes: BeginFrame steps, Update ticks.
        for (int i = 0; i < 60; i++)
        {
            context.BeginFrame(1.0f / 60.0f);
            context.Update(1.0f / 60.0f);
        }

        Assert.Equal(60u, normalProbe.FixedSteps);
        Assert.Equal(30u, slowProbe.FixedSteps);
        Assert.True(MathF.Abs(normalProbe.AccumulatedUpdate - 1.0f) < 0.001f);
        Assert.True(MathF.Abs(slowProbe.AccumulatedUpdate - 0.5f) < 0.001f);

        // Paused through its own scale: the other keeps stepping.
        slow.TimeScale = 0.0f;
        uint slowBefore = slowProbe.FixedSteps;
        for (int i = 0; i < 30; i++)
        {
            context.BeginFrame(1.0f / 60.0f);
            context.Update(1.0f / 60.0f);
        }

        Assert.Equal(slowBefore, slowProbe.FixedSteps);
        Assert.Equal(90u, normalProbe.FixedSteps);
        Assert.True(MathF.Abs(slowProbe.LastUpdateDelta) < 0.001f);

        // The context scale still multiplies on top of the scene scales.
        slow.TimeScale = 1.0f;
        context.TimeScale = 2.0f;
        for (int i = 0; i < 30; i++)
        {
            context.BeginFrame(1.0f / 60.0f);

            // The host pre scales Update.
            context.Update((1.0f / 60.0f) * context.TimeScale);
        }

        Assert.Equal(150u, normalProbe.FixedSteps);
        Assert.Equal(slowBefore + 60u, slowProbe.FixedSteps);

        scenes.UnregisterManager(manager);
        context.Shutdown();
    }

    /// The fixed alpha is the scene's OWN leftover fraction, not the context's.
    [Fact]
    public void TheFixedAlphaIsTheScenesOwnLeftover()
    {
        using SubsystemManager context = new SubsystemManager();
        SceneSubsystem scenes = context.AddSubsystem<SceneSubsystem>();
        context.Startup();

        using SceneManager manager = new SceneManager();
        scenes.RegisterManager(manager);

        Scene scene = manager.CreateScene("alpha");
        scene.SetFixedTiming(1.0f / 60.0f, 4);

        // A step and a half: one fires, half remains.
        context.BeginFrame(1.5f / 60.0f);
        Assert.True(MathF.Abs(scene.FixedAlpha - 0.5f) < 0.01f);

        // Three quarters more: the second fires, a quarter remains.
        context.BeginFrame(0.75f / 60.0f);
        Assert.True(MathF.Abs(scene.FixedAlpha - 0.25f) < 0.05f);

        scenes.UnregisterManager(manager);
        context.Shutdown();
    }

    /// The module every case composes from, pointing at the shared install.
    private static SceneModule RenderModule() =>
        new SceneModule("render", CompositionProbes.InstallRenderManagers, null);
}
