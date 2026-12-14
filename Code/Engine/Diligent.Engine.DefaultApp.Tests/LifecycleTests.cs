using Diligent.Core.IO;
using Diligent.Engine.Run;
using Diligent.Profiling;
using Diligent.Run;

using RunId = System.UInt64;
using Diligent.VFS;
using Xunit;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.DefaultApp.Tests;

/// The engine data's mount: found by the data root's discovery walk, or handed over by a host whose
/// data is not a folder (an Android app's, in its APK), in which case no root is resolved; either
/// way laid under a layered mount the plugin packages' Data/ goes over.
[Collection("DefaultApp")]
public sealed class DataMountTests
{
    [Fact]
    public void AMountTheHostGivesIsTheDataMountAndNoRootIsResolved()
    {
        string root = DataRoot.FindDataRoot();
        Assert.False(string.IsNullOrEmpty(root));
        NativeFileSystem mount = new NativeFileSystem(root);

        using StubHost host = new StubHost();
        using DefaultApplication app = new DefaultApplication();

        // A data root asked for too is never resolved: the mount wins.
        app.SetDataRoot(root);

        // The app owns it from here.
        app.SetDataFileSystem(mount);
        app.Configure(host);
        // Wrapped so plugin packages can lay their Data/ over it.
        LayeredFileSystem? layered = app.DataFileSystem as LayeredFileSystem;
        Assert.True((layered != null) && ReferenceEquals(layered.Base, mount));
        Assert.True(string.IsNullOrEmpty(app.DataRootPath));

        host.Subsystems.Startup();
        app.OnStartup(host);
        host.Subsystems.Shutdown();
        app.OnShutdown(host);
    }

    [Fact]
    public void WithoutOneTheRootIsFoundAndMounted()
    {
        using StubHost host = new StubHost();
        using DefaultApplication app = new DefaultApplication();
        app.Configure(host);
        LayeredFileSystem? layered = app.DataFileSystem as LayeredFileSystem;
        Assert.True((layered != null) && (layered.Base is NativeFileSystem));
        Assert.False(string.IsNullOrEmpty(app.DataRootPath));
        Assert.True(app.DataFileSystem!.Exists(".dataroot"));

        host.Subsystems.Startup();
        app.OnStartup(host);
        host.Subsystems.Shutdown();
        app.OnShutdown(host);
    }
}

/// An application installs the global profiler when there is none and takes it down with itself;
/// one it found installed (an editor's, which its Play-in-editor game shares, and which the
/// editor's profiler capture holds) outlives it.
[Collection("DefaultApp")]
public sealed class ProfilerOwnershipTests
{
    [Fact]
    public void AnApplicationTakesDownOnlyTheProfilerItInstalled()
    {
        GlobalProfiler.Shutdown();
        {
            using StubHost host = new StubHost();
            using DefaultApplication app = new DefaultApplication();
            app.OnStartup(host);
            Assert.True(GlobalProfiler.Has, "none was installed: the application installs one");
            app.OnShutdown(host);
            Assert.True(!GlobalProfiler.Has, "and takes it down");
        }

        Profiler editors = new Profiler();
        GlobalProfiler.Init(editors);
        try
        {
            using StubHost host = new StubHost();
            using DefaultApplication app = new DefaultApplication();
            app.OnStartup(host);
            Assert.True(ReferenceEquals(GlobalProfiler.Current, editors),
                "the one installed is kept");
            app.OnShutdown(host);
            Assert.True(ReferenceEquals(GlobalProfiler.Current, editors),
                "and outlives the application");
        }
        finally
        {
            GlobalProfiler.Shutdown();
        }
    }
}

/// A phone may end an app in the background without asking, so what each run's game saved is
/// written on the way there rather than only as the run ends.
[Collection("DefaultApp")]
public sealed class BackgroundSaveTests
{
    [Fact]
    public void GoingToTheBackgroundWritesWhatEachRunsGameSaved()
    {
        const string Scratch = "scratch_defaultapp_background";
        _ = RemoveDirectoryRecursive(Scratch);
        try
        {
            string path = Path.Join(Scratch, "game.saves");

            using StubHost host = new StubHost();
            using DefaultApplication app = new DefaultApplication();
            app.Configure(host);
            host.Subsystems.Startup();
            app.OnStartup(host);

            app.Instance.SetSavesFolder(path);
            SaveFile save = app.Instance.Saves.Global;
            string file = Path.Join(path, "global.save.xml");
            save.Values.SetInt("stars", 3);
            save.MarkChanged();
            Assert.True(!FileExists(file), "the run is still going: nothing written yet");

            app.OnEnterBackground(host);
            Assert.True(FileExists(file));
            Assert.False(save.HasChanges);
            SaveFile reread = new SaveFile();
            _ = reread.Open(Path.Join(path, "global.save.xml"));
            Assert.Equal(3, reread.Values.GetInt("stars", 0));

            host.Subsystems.Shutdown();
            app.OnShutdown(host);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Scratch);
        }
    }
}

/// The runs: the app's instances are its runs, listed by its run manager, which every subsystem
/// finds on the subsystem manager; an instance released is announced gone and leaves; the focused
/// one, when it goes, takes the focus with it.
[Collection("DefaultApp")]
public sealed class RunRegistryWiringTests
{
    [Fact]
    public void ItsInstancesAreTheRunsOnTheSubsystemManagerForEverySubsystem()
    {
        using StubHost host = new StubHost();
        using DefaultApplication app = new DefaultApplication();

        // The host's order: configured, the subsystem manager started, then the application.
        app.Configure(host);
        host.Subsystems.Startup();
        app.OnStartup(host);
        IRunManager? runs = host.Subsystems.RunManager;
        Assert.NotNull(runs);
        Assert.Same(app.Runs, runs);
        Assert.True(ReferenceEquals(runs.Find(app.Instance.Id), app.Instance),
            "the primary instance is a run");

        Heard heard = new Heard();
        runs.Subscribe(heard);
        ApplicationRun? extra = app.CreateInstance(true);
        Assert.NotNull(extra);
        Assert.Equal(1, heard.Created);
        Assert.Equal("Game 2", extra.Name);
        RunId id = extra.Id;
        Assert.Same(extra, runs.Find(id));
        runs.SetFocused(extra);

        app.ReleaseInstance(extra);
        Assert.Equal(1, heard.Destroyed);
        Assert.Equal(1, heard.FocusCleared);
        Assert.Null(runs.Find(id));
        Assert.Null(runs.Focused);
        ApplicationRun? next = app.CreateInstance(true);
        Assert.NotNull(next);
        Assert.True(next.Id != id, "ids are not reused");
        runs.Unsubscribe(heard);
        app.ReleaseInstance(next);

        // The host's order again; after the application's shutdown no run manager is left on it.
        host.Subsystems.Shutdown();
        app.OnShutdown(host);
        Assert.Null(host.Subsystems.RunManager);
    }

    /// What a listener heard.
    private sealed class Heard : IRunListener
    {
        public int Created;

        public int Destroyed;

        public int FocusCleared;

        public void OnRunCreated(IRun run) => Created++;

        public void OnRunDestroyed(IRun run) => Destroyed++;

        public void OnFocusChanged(IRun? focused) => FocusCleared += (focused == null) ? 1 : 0;
    }
}

/// An application run released or shut down tells the aware subsystems its scenes are gone, so a
/// subsystem keeps no scene system it would reach freed at shutdown (the behaviour subsystem did:
/// the scenes were cleared after their manager was unregistered, which takes away the uninstaller).
[Collection("DefaultApp")]
public sealed class InstanceTeardownTests
{
    [Fact]
    public void AReleasedInstancesScenesAreGoneBeforeShutdown()
    {
        using StubHost host = new StubHost();
        using DefaultApplication app = new DefaultApplication();

        // The host's order: configured, the context started, then the application.
        app.Configure(host);
        host.Subsystems.Startup();
        app.OnStartup(host);
        ApplicationRun? instance = app.CreateInstance(true);
        Assert.NotNull(instance);
        Assert.NotNull(instance.Scenes.CreateScene("released"));
        app.ReleaseInstance(instance);

        // The host's order again: the context down, the application, then the context disposed
        // while the subsystems the application registered are still alive.
        host.Subsystems.Shutdown();
        app.OnShutdown(host);
    }

    [Fact]
    public void ShutdownTellsOfEveryInstancesScenes()
    {
        using StubHost host = new StubHost();
        using DefaultApplication app = new DefaultApplication();
        app.Configure(host);
        host.Subsystems.Startup();
        app.OnStartup(host);
        ApplicationRun? instance = app.CreateInstance(true);
        Assert.NotNull(instance);
        Assert.NotNull(instance.Scenes.CreateScene("extra"));
        Assert.NotNull(app.Instance.Scenes.CreateScene("primary"));
        host.Subsystems.Shutdown();
        app.OnShutdown(host);
    }

    /// The player's host shuts the subsystems down before it calls OnShutdown, where the scenes
    /// went: their teardown reached physics, audio and the rest after those had shut down.
    [Fact]
    public void LeavingPlayTakesTheRunsScenesWhileTheSubsystemsAreAlive()
    {
        using StubHost host = new StubHost();
        using DefaultApplication app = new DefaultApplication();
        app.Configure(host);
        host.Subsystems.Startup();
        app.OnStartup(host);
        ApplicationRun? instance = app.CreateInstance(true);
        Assert.NotNull(instance);
        Assert.NotNull(instance.Scenes.CreateScene("extra"));
        Assert.NotNull(app.Instance.Scenes.CreateScene("level"));

        // The host calls this before it shuts the subsystems down.
        app.OnExit(host);
        Assert.True(app.Instance.Scenes.SceneCount == 0, "the primary's scenes are gone");
        Assert.True(instance.Scenes.SceneCount == 0, "and every other run's");
        host.Subsystems.Shutdown();
        app.OnShutdown(host);
    }
}
