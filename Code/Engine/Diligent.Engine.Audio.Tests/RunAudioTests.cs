using System;
using Diligent.Audio;
using Diligent.Run;
using Diligent.Runtime;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Audio.Tests;

/// Run audio: the subsystem groups what one running game plays by its run. A run's scenes nest under
/// the run's group and its music plays into it; the run's stop fades all of it out and leaves other
/// runs and the editor alone; only the focused run is heard unless every run is; the host's pause
/// freezes the run. All of it follows the runs' lifecycle, through the run manager on the subsystem
/// manager: no call to the audio.
[Collection("EngineAudio")]
public sealed class RunAudioTests
{
    /// The subsystem offers its own `Audio`: one on the application's services, and each run's among
    /// that run's, carrying the run (the runs made before it was ready too); a run's goes with the
    /// run, and the rest are taken back as the subsystem shuts down.
    [Fact]
    public void TheSharedAudioIsTheApplicationsServiceAndEachRunsItsOwnGoneWithTheRun()
    {
        using RunRegistry runs = new RunRegistry();
        using TestRun first = new TestRun();
        using TestRun second = new TestRun();

        // Before the subsystem is ready.
        runs.Add(first);
        using SubsystemManager context = new SubsystemManager();
        using AudioSubsystem audio = MakeAudio(context, runs);
        Assert.Same(audio.ServiceFacade, context.FindService(typeof(AudioFacade)));
        object? firsts = first.FindService(typeof(AudioFacade));
        Assert.NotNull(firsts);
        Assert.NotSame(audio.ServiceFacade, firsts);
        runs.Add(second);
        object? seconds = second.FindService(typeof(AudioFacade));
        Assert.NotNull(seconds);
        Assert.NotSame(firsts, seconds);
        Assert.Equal(2, audio.RunFacadeCount);

        // The run's end reaches the subsystem.
        second.Dispose();
        Assert.True(audio.RunFacadeCount == 1, "gone with its run");
        Assert.Null(second.FindService(typeof(AudioFacade)));

        context.Shutdown();
        Assert.True(first.FindService(typeof(AudioFacade)) == null,
            "taken back as the subsystem goes");
        Assert.Equal(0, audio.RunFacadeCount);
    }

    [Fact]
    public void ARunsStopFadesOutItsScenesAndItsMusicNotAnotherRuns()
    {
        // The host's runs; two games.
        using RunRegistry runs = new RunRegistry();
        using TestRun runA = new TestRun();
        using TestRun runB = new TestRun();
        runs.Add(runA);
        runs.Add(runB);
        runA.Start();
        runB.Start();
        using SubsystemManager context = new SubsystemManager();
        using AudioSubsystem audio = MakeAudio(context, runs);
        AudioEngine engine = audio.Engine!;
        Assert.True(audio.RunGroupFor(null) == 0, "outside every run");
        ulong groupA = audio.RunGroupFor(runA);
        Assert.NotEqual(0ul, groupA);
        Assert.True(audio.RunGroupFor(runA) == groupA, "one group per run");

        using RunScene sceneA = new RunScene(audio, runA, Tone(8000));
        using RunScene sceneB = new RunScene(audio, runB, Tone(4000));
        VoiceHandle musicA = audio.PlayMusic(Tone(16000), 0.0f, 1.0f, groupA);
        VoiceHandle musicB = audio.PlayMusic(Tone(12000), 0.0f, 1.0f, audio.RunGroupFor(runB));

        // The editor's own.
        VoiceHandle editorShot = audio.PlayOneShot(Tone(6000));
        Assert.True(sceneA.Voice.IsValid && sceneB.Voice.IsValid && musicA.IsValid
            && musicB.IsValid);
        VoiceHandle sourceA = sceneA.Voice;

        // The Game tab's Stop: no call to the audio, the run's lifecycle reaches it.
        runA.Stop();
        for (int i = 0; i < 4; i++)
        {
            audio.Update(0.1f);
        }

        Assert.True(!engine.IsValidHandle(musicA), "the music stopped with its run");
        Assert.True(!engine.IsValidHandle(sourceA), "and the run's scene sources");
        Assert.True(audio.FindRunGroup(runA) == 0, "the run is gone, its group freed");
        Assert.True(engine.IsPlaying(musicB), "another run plays on");
        Assert.True(engine.IsPlaying(sceneB.Voice));
        Assert.True(engine.IsPlaying(editorShot), "and the editor");

        sceneA.Scene.Stop();
        sceneB.Scene.Stop();
        audio.OnDestroying(sceneA.Scene);
        audio.OnDestroying(sceneB.Scene);
        context.Shutdown();
    }

    [Fact]
    public void OnlyTheFocusedRunIsHeardUnlessEveryRunIsAndPauseFreezesARun()
    {
        using RunRegistry runs = new RunRegistry();
        using TestRun runA = new TestRun();
        using TestRun runB = new TestRun();
        using TestRun runC = new TestRun();
        runs.Add(runA);
        runs.Add(runB);
        runs.Add(runC);
        runA.Start();
        using SubsystemManager context = new SubsystemManager();
        using AudioSubsystem audio = MakeAudio(context, runs);
        AudioEngine engine = audio.Engine!;
        ulong a = audio.RunGroupFor(runA);
        ulong b = audio.RunGroupFor(runB);

        // No focus yet: every run is heard (the player's one run never needs one).
        Assert.True(!engine.IsRunGroupMuted(a) && !engine.IsRunGroupMuted(b));

        // Clicking into a Game tab.
        runs.SetFocused(runA);
        Assert.False(engine.IsRunGroupMuted(a));
        Assert.True(engine.IsRunGroupMuted(b), "runs on, muted");
        Assert.True(audio.IsRunAudible(null), "the editor's own sounds are always heard");
        ulong c = audio.RunGroupFor(runC);
        Assert.True(engine.IsRunGroupMuted(c),
            "a new run while another is focused starts muted");

        runs.SetFocused(runB);
        Assert.True(engine.IsRunGroupMuted(a));
        Assert.False(engine.IsRunGroupMuted(b));

        // The editor's preference: every Game tab.
        audio.SetHearAllRuns(true);
        Assert.True(!engine.IsRunGroupMuted(a) && !engine.IsRunGroupMuted(b)
            && !engine.IsRunGroupMuted(c));
        audio.SetHearAllRuns(false);

        // The focused run goes (a tab closed, no stop first): no focus, every remaining run heard.
        runB.Dispose();
        Assert.Null(runs.Focused);
        Assert.False(engine.IsRunGroupMuted(a));
        Assert.True(audio.FindRunGroup(runB) == 0, "its group went with it");

        // The toolbar's pause, a debugger break.
        runA.SetPaused(true);
        Assert.True(engine.IsRunGroupPaused(a));
        runA.SetPaused(false);
        Assert.False(engine.IsRunGroupPaused(a));
        context.Shutdown();
    }

    [Fact]
    public void ASubsystemMadeAfterTheRunsCatchesUpOnTheFocusAndAPausedRun()
    {
        using RunRegistry runs = new RunRegistry();
        using TestRun runA = new TestRun();
        using TestRun runB = new TestRun();
        runs.Add(runA);
        runs.Add(runB);
        runB.Start();
        runB.SetPaused(true);

        // Before any audio exists (a plugin's subsystem arriving late).
        runs.SetFocused(runA);
        using SubsystemManager context = new SubsystemManager();
        using AudioSubsystem audio = MakeAudio(context, runs);
        AudioEngine engine = audio.Engine!;
        ulong b = audio.RunGroupFor(runB);
        Assert.True(engine.IsRunGroupMuted(b), "not the focused run");
        Assert.True(engine.IsRunGroupPaused(b), "its run is paused");
        Assert.False(engine.IsRunGroupMuted(audio.RunGroupFor(runA)));
        context.Shutdown();

        // The audio stopped listening at its shutdown: nothing reaches it.
        runs.SetFocused(null);
    }

    /// The app in the background is silent, and its sound comes back with it.
    [Fact]
    public void TheAppInTheBackgroundIsSilentAndItsSoundComesBackWithIt()
    {
        using RunRegistry runs = new RunRegistry();
        using SubsystemManager context = new SubsystemManager();
        using AudioSubsystem audio = MakeAudio(context, runs);
        AudioEngine engine = audio.Engine!;
        Assert.False(engine.IsSuspended);
        context.EnterBackground();
        Assert.True(engine.IsSuspended);
        context.EnterForeground();
        Assert.False(engine.IsSuspended);
        context.Shutdown();
    }

    /// `runs` are the host's, on the context before it starts.
    private static AudioSubsystem MakeAudio(SubsystemManager context, IRunManager runs)
    {
        AudioEngineSettings settings = new AudioEngineSettings
        {
            Headless = true,
            DedupeWindowSeconds = 0.0f,
        };
        AudioSubsystem audio = new AudioSubsystem(settings);
        _ = context.RegisterSubsystem<AudioSubsystem>(audio);
        context.SetRunManager(runs);
        context.Startup();
        return audio;
    }

    private static AudioClip Tone(uint sampleRate) =>
        AudioPlayScene.MakeToneClip(2.0f, sampleRate);

    /// A run of its own (an application's run is the real one).
    private sealed class TestRun : RunBase
    {
        public TestRun()
            : base("test")
        {
        }
    }

    /// A scene of `run` with one looping autoplay source, wired to the subsystem as the scene
    /// subsystem would wire it.
    private sealed class RunScene : IDisposable
    {
        public RunScene(AudioSubsystem audio, IRun run, AudioClip clip)
        {
            Scene.SetRun(run);
            AudioScene.AddAudioSceneManagers(Scene);
            audio.OnSystemsReady(Scene);
            Source = Scene.CreateEntity("source");
            ref AudioSourceComponent component =
                ref Scene.GetSystem<AudioSourceComponentManager>()!.Add(Source);
            component.Clip.SetDirect(clip);
            component.AutoPlay = true;
            component.Loop = true;
            Scene.Start();
            Scene.SetSimulationEnabled(true);
        }

        public Scene Scene { get; } = new Scene("run-scene");

        public EntityHandle Source { get; }

        public VoiceHandle Voice =>
            Scene.GetSystem<AudioSourceComponentManager>()!.Get(Source).Voice;

        public void Dispose() => Scene.Dispose();
    }
}
