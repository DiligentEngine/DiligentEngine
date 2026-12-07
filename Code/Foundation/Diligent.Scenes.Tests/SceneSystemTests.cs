using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Profiling;
using Diligent.Run;
using Xunit;

namespace Diligent.Scenes.Tests;

/// Systems wired into a scene: ownership and lookup, the phase ordered update, deferred
/// destruction, component freeing, the notifications, UpdateOrder and simulation gating.
public class SceneSystemTests
{
    [Fact]
    public void SystemsAreAddedFoundByTypeAndOwnedByTheScene()
    {
        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        Assert.NotNull(manager);
        Assert.Same(manager, scene.GetSystem<HealthManager>());
        Assert.True(scene.HasSystem<HealthManager>());
        Assert.Null(scene.GetSystem<RecordingSystem>());
    }

    /// The phase ORDER is the contract systems depend on, so it is pinned exactly. The transform
    /// recompute sits between PostUpdate and PostTransform, which is what makes final matrices
    /// available to extraction.
    [Fact]
    public void UpdateRunsTheGameplayPhasesInOrder()
    {
        using Scene scene = new Scene();
        RecordingSystem recorder = scene.AddSystem<RecordingSystem>();

        scene.Update(0.016f);

        Assert.Equal(5, recorder.Phases.Count);
        Assert.Equal(ScenePhase.PreUpdate, recorder.Phases[0]);
        Assert.Equal(ScenePhase.Update, recorder.Phases[1]);
        Assert.Equal(ScenePhase.AsyncUpdate, recorder.Phases[2]);
        Assert.Equal(ScenePhase.PostUpdate, recorder.Phases[3]);
        Assert.Equal(ScenePhase.PostTransform, recorder.Phases[4]);
    }

    [Fact]
    public void ComponentInitialisationHappensInTheScenesInitializePhase()
    {
        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle entity = scene.CreateEntity();
        manager.Add(entity).Value = 50.0f;
        Assert.Equal(0, manager.Initialized);

        scene.Update(0.016f);
        Assert.Equal(1, manager.Initialized);
    }

    [Fact]
    public void DestroyingAnEntityFreesItsComponentThroughTheManager()
    {
        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle entity = scene.CreateEntity();
        _ = manager.Add(entity);
        Assert.True(manager.Has(entity));

        // Outside an update, so it happens at once.
        scene.DestroyEntity(entity);
        Assert.False(manager.Has(entity));
        Assert.Equal(1, manager.Destroyed);
    }

    /// A destroy asked for DURING an update is deferred to the frame's cleanup, so the entity is
    /// still there for the rest of the frame and whatever is iterating does not have the ground
    /// move under it.
    [Fact]
    public void ADestroyDuringUpdateIsDeferredToCleanup()
    {
        using Scene scene = new Scene();
        EntityHandle target = scene.CreateEntity();

        DestroyerSystem destroyer = scene.AddSystem<DestroyerSystem>();
        destroyer.Target = target;

        scene.Update(0.016f);

        Assert.True(destroyer.TargetWasValidDuringUpdate, "still alive mid frame");
        Assert.False(scene.IsValid(target), "and gone by the end of it");
    }

    [Fact]
    public void ActiveChangesAndStartStopNotifySystemsAndFixedUpdateTicks()
    {
        using Scene scene = new Scene();
        RecordingSystem recorder = scene.AddSystem<RecordingSystem>();
        EntityHandle entity = scene.CreateEntity();

        scene.SetActive(entity, false);
        Assert.Equal(1, recorder.ActiveChanges);

        scene.Start();
        Assert.Equal(1, recorder.Started);
        Assert.True(scene.IsStarted);

        scene.FixedUpdate(0.02f);
        Assert.Equal(1, recorder.FixedUpdates);

        scene.Stop();
        Assert.Equal(1, recorder.Stopped);
        Assert.False(scene.IsStarted);
    }

    /// Edit mode: a simulation only system stops running while the simulation is off, on both
    /// lanes. A system with mixed work does not declare itself this way and asks the scene instead.
    [Fact]
    public void SimulationOnlySystemsSkipWhileSimulationIsOff()
    {
        using Scene scene = new Scene();
        SimulationOnlySystem system = scene.AddSystem<SimulationOnlySystem>();

        scene.Update(0.016f);
        Assert.True(system.Updates == 5, "five phases while simulating");

        scene.SetSimulationEnabled(false);
        scene.Update(0.016f);
        Assert.True(system.Updates == 5, "skipped on the variable lane");

        scene.FixedUpdate(0.02f);
        Assert.True(system.Updates == 5, "and on the fixed one");
    }

    /// Within a phase, UpdateOrder decides, not the order systems happened to be added in.
    [Fact]
    public void SystemsRunWithinAPhaseInUpdateOrder()
    {
        List<int> order = [];
        using Scene scene = new Scene();

        // Added first, but ordered later.
        OrderedSystem late = scene.AddSystem<OrderedSystem>();
        late.Order = 10;
        late.Log = order;

        OrderedSystem early = scene.AddSystem<OrderedSystem>();
        early.Order = -5;
        early.Log = order;

        scene.Update(0.016f);

        Assert.Equal(2, order.Count);
        Assert.Equal(-5, order[0]);
        Assert.Equal(10, order[1]);
    }

    /// A scene has no bus of its own: its run's is its bus, null outside every run, and the scene
    /// never drains it. Only the run does, at a point where nothing else is in flight, which is
    /// what makes a handler safe to run.
    [Fact]
    public void TheEventBusIsTheRunsNoneOutsideEveryRunAndNeverDrainedByTheScene()
    {
        using Scene scene = new Scene();
        Assert.True(scene.Events == null, "outside every run: nothing to emit into");

        using RunBase run = new RunBase("run");
        scene.SetRun(run);
        Assert.Same(run.Events, scene.Events);

        int fired = 0;
        run.Events.Subscribe(new StringHash("Ping"), payload => fired++);
        scene.Events!.Publish(new StringHash("Ping"), default);

        scene.Update(0.016f);
        Assert.True(fired == 0, "the scene did not drain");
        Assert.True(run.Events.PendingCount == 1, "still queued for the run");

        run.Events.Drain();
        Assert.Equal(1, fired);

        // Leaving the run leaves its bus.
        scene.SetRun(null);
        Assert.Null(scene.Events);
    }

    /// Navigation bakes from every system that answers AsStaticGeometrySource; the rest answer
    /// null.
    [Fact]
    public void ASystemWithStaticGeometryAnswersTheQueryAndOthersAnswerNull()
    {
        using Scene scene = new Scene("geometry");
        _ = scene.AddSystem<HealthManager>();
        _ = scene.AddSystem<FloorSource>();
        List<Float3> triangles = [];
        int sources = 0;
        AABB around = new AABB(new Float3(-5, -1, -5), new Float3(5, 1, 5));
        foreach (SceneSystem system in scene.Systems)
        {
            IStaticGeometrySource? source = system.AsStaticGeometrySource;
            if (source != null)
            {
                sources++;
                source.CollectStaticGeometry(scene, around, 0.3f, triangles);
            }
        }

        Assert.Equal(1, sources);
        Assert.Equal(6, triangles.Count);
    }

    /// The fixed step walks the scene as Update does, so what it destroys waits for the end of the
    /// steps.
    [Fact]
    public void ADestroyAskedInTheFixedStepWaitsForTheEndOfTheSteps()
    {
        using Scene scene = new Scene("fixed");
        FixedDestroyer destroyer = scene.AddSystem<FixedDestroyer>();
        EntityHandle entity = scene.CreateEntity("e");
        destroyer.Target = entity;
        scene.SetFixedTiming(0.25f, 4);
        Assert.Equal(2u, scene.AdvanceTime(0.5f));
        Assert.True(destroyer.ValidAfterAsk, "the step still saw it");
        Assert.False(scene.IsValid(entity), "gone once the steps ended");
    }

    /// A destroy hook that destroys a sibling destroys it after the first is gone, never inside
    /// the first's destroy, and in the same call.
    [Fact]
    public void ADestroyHookThatDestroysASiblingDestroysItAfterTheFirst()
    {
        using Scene scene = new Scene("hooks");
        ChainDestroyer chain = scene.AddSystem<ChainDestroyer>();
        EntityHandle parent = scene.CreateEntity("parent");
        EntityHandle first = scene.CreateEntity("first");
        EntityHandle second = scene.CreateEntity("second");
        scene.SetParent(first, parent);
        scene.SetParent(second, parent);
        chain.Trigger = first;
        chain.Also = second;
        scene.DestroyEntity(first);
        Assert.False(scene.IsValid(first));
        Assert.False(scene.IsValid(second), "destroyed in the same call");
        Assert.False(chain.TriggerAliveAtAlso, "after the first was gone, not inside it");
        Assert.True(scene.IsValid(parent));
        Assert.Equal(2, chain.Seen);

        // The free list is sound.
        EntityHandle next = scene.CreateEntity("next");
        Assert.True(scene.IsValid(next));
        Assert.Equal(2u, scene.EntityCount);
    }

    /// While the scene's run defers its mutations, a destroy waits for the run's flush; a scene
    /// gone before the flush takes its queued destroy with it.
    [Fact]
    public void WhileTheRunDefersADestroyWaitsForItsFlushAndASceneGoneCancelsIt()
    {
        using RunBase run = new RunBase("run");
        using (Scene scene = new Scene("deferred"))
        {
            scene.SetRun(run);
            EntityHandle entity = scene.CreateEntity("e");
            run.Mutations.Enter();
            scene.DestroyEntity(entity);
            Assert.True(scene.IsValid(entity), "waits while the run defers");
            run.Mutations.Leave();
            Assert.True(scene.IsValid(entity), "and until the flush");
            run.Mutations.Flush();
            Assert.False(scene.IsValid(entity));
        }

        {
            Scene scene = new Scene("gone");
            scene.SetRun(run);
            EntityHandle entity = scene.CreateEntity("e");
            run.Mutations.Enter();
            scene.DestroyEntity(entity);
            run.Mutations.Leave();
            Assert.Equal(1, run.Mutations.PendingCount);

            // The scene goes before the flush.
            scene.Dispose();
            Assert.Equal(0, run.Mutations.PendingCount);

            // Nothing reaches the disposed scene.
            run.Mutations.Flush();
        }
    }

    /// A subtree's destroy follows the parent's children as its hooks move them: a sibling moved
    /// away stays, an entity moved in goes with the parent, and no link is left to a freed slot.
    [Fact]
    public void ASubtreesDestroyFollowsItsChildrenAsHooksMoveThem()
    {
        using Scene scene = new Scene("subtree");
        Reparenter hooks = scene.AddSystem<Reparenter>();
        EntityHandle parent = scene.CreateEntity("parent");
        EntityHandle first = scene.CreateEntity("first");
        EntityHandle second = scene.CreateEntity("second");
        EntityHandle outsider = scene.CreateEntity("outsider");
        scene.SetParent(first, parent);
        scene.SetParent(second, parent);
        hooks.Trigger = first;

        // The sibling read before the first went, moved out.
        hooks.Away = second;

        // Moved in while the parent goes.
        hooks.Into = outsider;
        hooks.Parent = parent;
        scene.DestroyEntity(parent);
        Assert.False(scene.IsValid(parent));
        Assert.False(scene.IsValid(first));
        Assert.True(scene.IsValid(second), "no longer a child when its turn would have come");
        Assert.False(scene.GetParent(second).IsAssigned);
        Assert.False(scene.IsValid(outsider), "a child by then: it went with the parent");
        Assert.Equal(1u, scene.EntityCount);

        // The free list is sound.
        EntityHandle next = scene.CreateEntity("next");
        EntityHandle more = scene.CreateEntity("more");
        Assert.NotEqual(next, more);
        Assert.Equal(3u, scene.EntityCount);
    }

    /// An entity parented under one by that one's own destroy hook goes with it, never left naming
    /// the freed slot as its parent.
    [Fact]
    public void AnEntityParentedUnderOneByItsOwnDestroyHookGoesWithIt()
    {
        using Scene scene = new Scene("own hook");
        Reparenter hooks = scene.AddSystem<Reparenter>();
        EntityHandle parent = scene.CreateEntity("parent");
        EntityHandle outsider = scene.CreateEntity("outsider");

        // The parent's own hook moves the outsider in.
        hooks.Trigger = parent;
        hooks.Into = outsider;
        hooks.Parent = parent;
        scene.DestroyEntity(parent);
        Assert.False(scene.IsValid(parent));
        Assert.False(scene.IsValid(outsider), "a child by then: it went with the parent");
        Assert.Equal(0u, scene.EntityCount);

        // Takes a freed slot.
        EntityHandle reused = scene.CreateEntity("reused");
        Assert.False(scene.GetFirstChild(reused).IsAssigned);
        Assert.False(scene.GetParent(reused).IsAssigned);
    }

    /// The scene's own work carries profiler scopes, so a frame profile or a measured run can say
    /// what it costs: the update, each phase it runs, the transform update and the cleanup.
    [Fact]
    public void TheUpdateItsPhasesTransformsAndCleanupCarryProfilerScopes()
    {
        Profiler profiler = new Profiler();
        profiler.Arm();
        GlobalProfiler.Init(profiler);
        try
        {
            using Scene scene = new Scene("profiled");
            _ = scene.CreateEntity("e");
            GlobalProfiler.ProfileFrameBegin();
            scene.Update(0.016f);
            GlobalProfiler.ProfileFrameEnd();

            FrameRecord? frame = profiler.LatestFrame;
            Assert.NotNull(frame);

            List<string> names = [];
            foreach (ThreadFrame thread in frame.Threads)
            {
                foreach (ScopeEvent recorded in thread.Scopes)
                {
                    names.Add(profiler.NameOf(recorded.Name));
                }
            }

            string[] expected =
            [
                "Scene.Update",
                "Scene.Phase.PreUpdate",
                "Scene.Phase.Update",
                "Scene.Phase.AsyncUpdate",
                "Scene.Phase.PostUpdate",
                "Scene.UpdateTransforms",
                "Scene.Phase.PostTransform",
                "Scene.Cleanup",
            ];
            foreach (string want in expected)
            {
                Assert.True(names.Contains(want), $"no {want} scope");
            }
        }
        finally
        {
            GlobalProfiler.Shutdown();
        }
    }

    /// A component removed during a step is gone to every lookup at once, and leaves the pool, its
    /// hook told, at the step's end: swap-removed at once, it moved under whatever walked the pool.
    [Fact]
    public void AComponentRemovedDuringAStepLeavesThePoolAtTheStepsEnd()
    {
        using Scene scene = new Scene("leaving");
        HealthManager health = scene.AddSystem<HealthManager>();
        Remover remover = scene.AddSystem<Remover>();
        remover.Health = health;
        EntityHandle a = scene.CreateEntity("a");
        EntityHandle b = scene.CreateEntity("b");
        health.Add(a).Value = 1.0f;
        health.Add(b).Value = 2.0f;
        remover.Target = a;
        scene.Update(1.0f / 60.0f);
        Assert.True(remover.Had);
        Assert.False(remover.HasAfter);
        Assert.False(remover.GetAfter);
        Assert.True(remover.WalkedAfter == 1, "the walk passes it by");
        Assert.True(remover.DestroyedDuring == 0, "its hook waits for the step's end");
        Assert.Equal(1, health.Destroyed);
        Assert.Equal(1u, health.Count);
        Assert.False(Unsafe.IsNullRef(ref health.Get(b)));
        Assert.Equal(2.0f, health.Get(b).Value);

        // Outside a step it leaves at once.
        Assert.True(scene.RemoveComponent(health, b));
        Assert.Equal(0u, health.Count);
        Assert.Equal(2, health.Destroyed);
        Assert.False(scene.RemoveComponent(health, b), "none to take");
    }

    /// While its run defers (a physics contact handler, the network pump), a component removed is
    /// gone to every lookup at once and leaves the pool at the run's flush.
    [Fact]
    public void WhileItsRunDefersAComponentRemovedLeavesAtTheRunsFlush()
    {
        using RunBase run = new RunBase("run");
        using Scene scene = new Scene("deferred");
        scene.SetRun(run);
        HealthManager health = scene.AddSystem<HealthManager>();
        EntityHandle a = scene.CreateEntity("a");
        health.Add(a).Value = 1.0f;
        run.Mutations.Enter();
        Assert.True(scene.RemoveComponent(health, a));
        Assert.False(health.HasComponent(a), "gone to every lookup at once");
        Assert.True(health.Destroyed == 0, "its hook waits for the flush");
        run.Mutations.Leave();
        Assert.True(health.Destroyed == 0, "and until the flush");
        run.Mutations.Flush();
        Assert.Equal(1, health.Destroyed);
        Assert.Equal(0u, health.Count);
    }

    /// A component removed and given back within a step was never removed: its values kept, its
    /// hook never told.
    [Fact]
    public void AComponentRemovedAndGivenBackWithinAStepWasNeverRemoved()
    {
        using Scene scene = new Scene("given back");
        HealthManager health = scene.AddSystem<HealthManager>();
        Remover remover = scene.AddSystem<Remover>();
        remover.Health = health;
        EntityHandle a = scene.CreateEntity("a");
        health.Add(a).Value = 7.0f;
        remover.Target = a;
        remover.GiveBack = true;
        scene.Update(1.0f / 60.0f);
        Assert.False(Unsafe.IsNullRef(ref health.Get(a)));
        Assert.True(health.Get(a).Value == 7.0f, "its values kept");
        Assert.True(health.Destroyed == 0, "never destroyed");
        Assert.Equal(1u, health.Count);
    }

    [Fact]
    public void EachFixedStepSaysWhichOfItsFramesStepsItIsAndTheFramesSinceTheLast()
    {
        using Scene scene = new Scene("steps");
        StepRecorder recorder = scene.AddSystem<StepRecorder>();
        scene.SetFixedTiming(1.0f / 60.0f, 4);

        // Two steps.
        _ = scene.AdvanceTime((1.0f / 30.0f) + 0.001f);

        // None.
        _ = scene.AdvanceTime(0.0f);

        // One, two frames after the last.
        _ = scene.AdvanceTime(1.0f / 60.0f);
        Assert.True(recorder.Seen.Count == 3, $"{recorder.Seen.Count} steps");
        Assert.True((recorder.Seen[0].Index == 0) && (recorder.Seen[0].FramesSinceLastStep == 1));
        Assert.Equal(1u, recorder.Seen[1].Index);
        Assert.True((recorder.Seen[2].Index == 0) && (recorder.Seen[2].FramesSinceLastStep == 2));
        Assert.True(NoStepRunning(), "only while a step runs");
    }

    private static unsafe bool NoStepRunning() => FixedStepFrames.Current == null;

    /// A system that owns level geometry: one floor quad at height nought, when the box reaches it.
    private sealed class FloorSource : SceneSystem, IStaticGeometrySource
    {
        public override IStaticGeometrySource AsStaticGeometrySource => this;

        public void CollectStaticGeometry(Scene scene, AABB bounds, float detail,
            List<Float3> outTriangles)
        {
            if ((bounds.Min.Y > 0.0f) || (bounds.Max.Y < 0.0f))
            {
                return;
            }

            outTriangles.AddRange(
            [
                new Float3(-1, 0, -1),
                new Float3(-1, 0, 1),
                new Float3(1, 0, 1),
                new Float3(-1, 0, -1),
                new Float3(1, 0, 1),
                new Float3(1, 0, -1),
            ]);
        }
    }

    /// On its first fixed step, destroys Target and notes whether it was still valid after.
    private sealed class FixedDestroyer : SceneSystem
    {
        public EntityHandle Target { get; set; } = EntityHandle.Invalid;

        public bool ValidAfterAsk { get; private set; }

        public override void OnFixedUpdate(float fixedDeltaTime)
        {
            if (!Target.IsAssigned || (Scene == null))
            {
                return;
            }

            Scene.DestroyEntity(Target);
            ValidAfterAsk = Scene.IsValid(Target);
            Target = EntityHandle.Invalid;
        }
    }

    /// Destroying Trigger destroys Also from its hook, as a behaviour's onDestroy might, and notes
    /// whether Trigger was still alive when Also's hooks ran.
    private sealed class ChainDestroyer : SceneSystem
    {
        public EntityHandle Trigger { get; set; } = EntityHandle.Invalid;

        public EntityHandle Also { get; set; } = EntityHandle.Invalid;

        public int Seen { get; private set; }

        public bool TriggerAliveAtAlso { get; private set; }

        public override void OnEntityDestroyed(EntityHandle entity)
        {
            Seen++;
            if (Scene == null)
            {
                return;
            }

            if (entity == Also)
            {
                TriggerAliveAtAlso = Scene.IsValid(Trigger);
            }

            if ((entity == Trigger) && Scene.IsValid(Also))
            {
                Scene.DestroyEntity(Also);
            }
        }
    }

    /// When Trigger is destroyed, moves Away to the roots and Into under Parent, as a behaviour's
    /// onDestroy might.
    private sealed class Reparenter : SceneSystem
    {
        public EntityHandle Trigger { get; set; } = EntityHandle.Invalid;

        public EntityHandle Away { get; set; } = EntityHandle.Invalid;

        public EntityHandle Into { get; set; } = EntityHandle.Invalid;

        public EntityHandle Parent { get; set; } = EntityHandle.Invalid;

        public override void OnEntityDestroyed(EntityHandle entity)
        {
            if ((entity != Trigger) || (Scene == null))
            {
                return;
            }

            Scene.SetParent(Away, EntityHandle.Invalid);
            Scene.SetParent(Into, Parent);
        }
    }

    /// During its update, removes Target's Health and records what the pool shows after.
    private sealed class Remover : SceneSystem
    {
        private Scene? m_scene;

        public HealthManager? Health { get; set; }

        public EntityHandle Target { get; set; } = EntityHandle.Invalid;

        public bool GiveBack { get; set; }

        public bool Had { get; private set; }

        public bool HasAfter { get; private set; } = true;

        public bool GetAfter { get; private set; } = true;

        public int WalkedAfter { get; private set; } = -1;

        public int DestroyedDuring { get; private set; } = -1;

        public override void OnSceneCreate(Scene scene) => m_scene = scene;

        public override void OnUpdate(ScenePhase phase, float deltaTime)
        {
            if ((phase != ScenePhase.Update) || !Target.IsAssigned || (m_scene == null)
                || (Health == null))
            {
                return;
            }

            Had = m_scene.RemoveComponent(Health, Target);
            HasAfter = Health.Has(Target);
            GetAfter = !Unsafe.IsNullRef(ref Health.Get(Target));
            int walked = 0;
            Health.ForEach((ref Health component, EntityHandle owner) => walked++);
            WalkedAfter = walked;
            DestroyedDuring = Health.Destroyed;
            if (GiveBack)
            {
                // Given back before it left.
                _ = Health.Add(Target);
            }

            Target = EntityHandle.Invalid;
        }
    }

    /// Records what each fixed step says it is.
    private sealed class StepRecorder : SceneSystem
    {
        public List<FixedStepFrame> Seen { get; } = [];

        public override unsafe void OnFixedUpdate(float fixedDeltaTime)
        {
            FixedStepFrame* step = FixedStepFrames.Current;
            Seen.Add((step != null) ? *step : new FixedStepFrame(99, 99));
        }
    }
}
