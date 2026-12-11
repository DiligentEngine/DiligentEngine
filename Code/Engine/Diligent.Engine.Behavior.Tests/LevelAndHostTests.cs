using System;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Run;
using Diligent.Runtime;
using Xunit;

namespace Diligent.Engine.Behavior.Tests;

/// The scene's own behaviour, and the host every behaviour of a run shares.
public sealed class LevelAndHostTests
{
    /// The Level starts, updates and stops with its scene, and a playtest can read its state.
    [Fact]
    public void TheLevelStartsUpdatesAndStopsWithItsSceneAndItsStateIsReadable()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        play.SetLevel(play.Class<TestLevel>("Game.Level", BehaviorKind.Scene,
            ("title", BehaviorValue.FromText("The Yard"))));
        play.Start();
        play.Step(2, 0.25f);

        TestLevel level = (TestLevel)play.Behaviors.Level!;
        Assert.Equal(1, level.Starts);
        Assert.Equal(2, level.Updates);
        Assert.Equal(0.5f, level.Elapsed, 4);
        Assert.Equal("The Yard", level.Title);
        Assert.Equal(1, play.Behaviors.InstanceCount);

        // What a playtest probes: the live Level's own property, by name.
        Assert.True(play.Behaviors.TryGetLevelProperty("title", out BehaviorValue title));
        Assert.Equal("The Yard", title.AsText());
        Assert.False(play.Behaviors.TryGetLevelProperty("nowhere", out _));

        play.Stop();
        Assert.Equal(1, level.Stops);
        Assert.Null(play.Behaviors.Level);
        Assert.Equal(0, play.Behaviors.InstanceCount);
    }

    /// A settings block turned off stops the Level and makes none; turned on again it starts.
    [Fact]
    public void ADisabledSettingsBlockStopsTheLevelAndStartsItAgainWhenEnabled()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        BehaviorClass levelClass = play.Class<TestLevel>("Game.Level", BehaviorKind.Scene);
        play.SetLevel(levelClass, enabled: false);
        play.Start();
        play.Step();
        Assert.Null(play.Behaviors.Level);

        play.Settings.Enabled = true;
        play.Step();
        TestLevel level = (TestLevel)play.Behaviors.Level!;
        Assert.Equal(1, level.Starts);

        play.Settings.Enabled = false;
        play.Step();
        Assert.Null(play.Behaviors.Level);
        Assert.Equal(1, level.Stops);
        play.Stop();
    }

    /// A scene with no Level asset runs with none, and a Level of the wrong kind is refused.
    [Fact]
    public void ASceneWithNoLevelRunsWithNoneAndAWrongKindIsRefused()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        play.Start();
        play.Step();
        Assert.Null(play.Behaviors.Level);

        // An entity's class in the Level slot: refused, and the slot stays empty rather than
        // holding something of the wrong shape.
        play.SetLevel(play.Class<TestOrb>("Game.Orb", BehaviorKind.Scene));
        play.Step();
        Assert.Null(play.Behaviors.Level);
        play.Stop();
    }

    /// The host finds its own service first, then its run's, then the application's.
    [Fact]
    public void AHostFindsItsOwnServiceThenItsRunsThenTheApplications()
    {
        using RunRegistry runs = new RunRegistry();
        using RunBase run = new RunBase("game");
        using SubsystemManager context = new SubsystemManager();
        context.SetRunManager(runs);
        runs.Add(run);

        TestClock application = new TestClock { Now = 1.0 };
        TestClock ofRun = new TestClock { Now = 2.0 };
        TestClock ofHost = new TestClock { Now = 3.0 };
        context.RegisterService(application);

        BehaviorRunHost host = new BehaviorRunHost
        {
            OwningRun = run,
            Subsystems = context,
        };

        // The application's, with nothing nearer.
        Assert.Same(application, host.FindService(typeof(TestClock)));

        // The run's, over the application's.
        _ = run.Register<TestClock>(ofRun);
        Assert.Same(ofRun, host.FindService(typeof(TestClock)));

        // The host's own, over both.
        host.SetService(ofHost);
        Assert.Same(ofHost, host.FindService(typeof(TestClock)));

        // A type nobody offers.
        Assert.Null(host.FindService(typeof(LevelAndHostTests)));
    }

    /// A teardown reseeds the host's numbers, so a second play does not continue the first one's
    /// sequence: the Beef's reason for making a fresh runtime per play.
    [Fact]
    public void ATeardownReseedsTheHostsNumbers()
    {
        BehaviorRunHost host = new BehaviorRunHost();
        float first = host.Random.NextFloat();
        float second = host.Random.NextFloat();
        Assert.NotEqual(first, second);

        host.Teardown();
        Assert.Equal(first, host.Random.NextFloat());

        // And a seed of its own repeats on demand, which a replay wants.
        host.SeedRandom(7);
        float seeded = host.Random.NextFloat();
        host.SeedRandom(7);
        Assert.Equal(seeded, host.Random.NextFloat());
    }

    /// A behaviour's class comes from the host's registry, so a test and the editor can each hand
    /// over their own without touching the process-wide one.
    [Fact]
    public void AHostMakesItsClassesFromTheRegistryItWasGiven()
    {
        BehaviorRegistry mine = new BehaviorRegistry();
        mine.Register<TestOrb>("Game.Orb");
        BehaviorRunHost host = new BehaviorRunHost();
        host.SetClasses(mine);

        BehaviorClass asset = new BehaviorClass
        {
            ClassName = "Game.Orb",
            Kind = BehaviorKind.Entity,
            SourceName = "Orb.cs",
        };
        Assert.IsType<TestOrb>(host.Instantiate(asset, BehaviorKind.Entity));

        // The shared registry knows nothing of it, which is what keeps one suite out of another's
        // way.
        Assert.False(BehaviorRegistry.Shared.Knows("Game.Orb"));

        // A name the registry does not know says so, and says it once.
        BehaviorClass missing = BehaviorPlayScene.MissingClass("Game.Nowhere");
        Assert.Null(host.Instantiate(missing, BehaviorKind.Entity));
        Assert.Contains("is registered", host.TakeLastError(), StringComparison.Ordinal);
        Assert.Empty(host.TakeLastError());
    }

    /// A module asset instantiates nothing through the host either, and says why.
    [Fact]
    public void AModuleAssetInstantiatesNothing()
    {
        BehaviorRunHost host = new BehaviorRunHost();
        BehaviorClass module = new BehaviorClass { SourceName = "Shared.cs" };
        Assert.Null(host.Instantiate(module, BehaviorKind.Entity));
        Assert.Contains("names no behavior class", host.TakeLastError(),
            StringComparison.Ordinal);
    }
}
