using System;
using Xunit;

using static Diligent.Audio.Tests.AudioEngineFixture;

namespace Diligent.Audio.Tests;

/// Run groups: everything one running game plays, one level above its scenes. A run's stop, pause,
/// mute, music and bus gains are its own, reaching its scenes' voices and its custom bus voices
/// through the graph and leaving the editor's sounds and other runs alone.
public sealed class AudioEngineRunTests
{
    private static float Cursor(AudioEngine engine, VoiceHandle voice)
    {
        Assert.True(engine.GetVoiceStatus(voice, out VoiceStatus status));
        return status.CursorSeconds;
    }

    [Fact]
    public void ARunsStopEndsItsMusicOneShotsAndScenesVoicesAndNothingElse()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings(8, 2));
        using AudioClip? music = MakeToneClip(2.0f);
        using AudioClip? shot = MakeToneClip(2.0f, 4000, 1);
        using AudioClip? source = MakeToneClip(2.0f, 16000, 1);
        using AudioClip? editorClip = MakeToneClip(2.0f, 12000, 1);
        Assert.NotNull(music);
        Assert.NotNull(shot);
        Assert.NotNull(source);
        Assert.NotNull(editorClip);

        ulong run = engine.CreateRunGroup();
        ulong other = engine.CreateRunGroup();
        Assert.True((run != 0) && (other != run));
        ulong scene = engine.CreateSceneGroup(run);

        VoiceHandle runMusic = engine.PlayMusic(music, 0.0f, 1.0f, run);
        AudioPlayParams shotParams = new AudioPlayParams { Loop = true, RunGroup = run };
        VoiceHandle runShot = engine.Play(shot, shotParams);

        // A scene of the run: the run is the scene's.
        AudioPlayParams sceneParams = new AudioPlayParams { Loop = true, SceneGroup = scene };
        VoiceHandle sceneVoice = engine.Play(source, sceneParams);
        VoiceHandle otherMusic = engine.PlayMusic(music, 0.0f, 1.0f, other);
        AudioPlayParams globalParams = new AudioPlayParams { Loop = true };
        VoiceHandle editorVoice = engine.Play(editorClip, globalParams);
        Assert.True(runMusic.IsValid && runShot.IsValid && sceneVoice.IsValid
            && otherMusic.IsValid && editorVoice.IsValid);

        // Two runs' music slots are their own: the second run's music left the first's playing.
        Assert.True(engine.IsPlaying(runMusic));
        Assert.Equal(runMusic, engine.MusicVoice(run));
        Assert.Equal(otherMusic, engine.MusicVoice(other));

        engine.StopRunGroup(run, 0.05f);
        engine.Update(0.2f);
        Assert.False(engine.IsValidHandle(runMusic));
        Assert.False(engine.IsValidHandle(runShot));
        Assert.False(engine.IsValidHandle(sceneVoice));
        Assert.False(engine.MusicVoice(run).IsValid);
        Assert.True(engine.IsPlaying(otherMusic), "another run plays on");
        Assert.True(engine.IsPlaying(editorVoice), "and the editor's own sounds");

        // Destroying frees at once (no fade), its scenes' voices included.
        VoiceHandle again = engine.Play(source, sceneParams);
        Assert.True(again.IsValid);
        engine.DestroyRunGroup(run);
        Assert.False(engine.IsValidHandle(again));
        Assert.True(engine.IsPlaying(otherMusic));
    }

    [Fact]
    public void APausedRunFreezesItsVoicesAndAMutedRunKeepsThemAdvancing()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        using AudioClip? clip = MakeToneClip(4.0f);
        Assert.NotNull(clip);

        ulong run = engine.CreateRunGroup();
        AudioPlayParams parameters = new AudioPlayParams { Loop = true, RunGroup = run };
        VoiceHandle voice = engine.Play(clip, parameters);
        Assert.True(voice.IsValid);
        engine.Update(0.2f);

        engine.SetRunGroupPaused(run, true);
        engine.Update(0.05f); // the declick fade lands
        float pausedAt = Cursor(engine, voice);
        for (int i = 0; i < 5; i++)
        {
            engine.Update(0.1f);
        }

        Assert.True(engine.IsRunGroupPaused(run));
        Assert.True(System.Math.Abs(Cursor(engine, voice) - pausedAt) <= pausedAt * 0.01f,
            "frozen in place");
        engine.SetRunGroupPaused(run, false);

        engine.SetRunGroupMuted(run, true);
        Assert.True(engine.IsRunGroupMuted(run));
        float mutedAt = Cursor(engine, voice);
        for (int i = 0; i < 5; i++)
        {
            engine.Update(0.1f);
        }

        Assert.True(Cursor(engine, voice) > mutedAt + 0.4f,
            "silent, but its timeline stays true");
        Assert.True(engine.IsValidHandle(voice));
    }

    [Fact]
    public void ARunsBusGainsAreItsOwn()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        ulong run = engine.CreateRunGroup();
        ulong other = engine.CreateRunGroup();
        engine.SetRunBusVolume(run, AudioBus.Music, 0.25f);
        engine.SetRunBusMuted(run, AudioBus.Effects, true);
        Assert.Equal(0.25f, engine.RunBusVolume(run, AudioBus.Music));
        Assert.True(engine.RunBusMuted(run, AudioBus.Effects));

        // Neither the engine's buses (the editor's) nor another run's moved.
        Assert.Equal(1.0f, engine.BusVolume(AudioBus.Music));
        Assert.False(engine.BusMuted(AudioBus.Effects));
        Assert.Equal(1.0f, engine.RunBusVolume(other, AudioBus.Music));
        Assert.False(engine.RunBusMuted(other, AudioBus.Effects));

        // A run that does not exist reads the neutral gain.
        Assert.Equal(1.0f, engine.RunBusVolume(9999, AudioBus.Music));
    }

    [Fact]
    public void ARunReachesItsCustomBusVoicesThroughTheGraphWithGainsOfItsOwn()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        AudioBusLayout layout = new AudioBusLayout();
        layout.CustomBuses.Add(new AudioNamedBus { Name = "drums", Parent = "Music" });
        engine.ApplyBusLayout(layout);

        ulong run = engine.CreateRunGroup();
        ulong other = engine.CreateRunGroup();
        ulong scene = engine.CreateSceneGroup(run);
        using AudioClip? clip = MakeToneClip(4.0f);
        using AudioClip? otherClip = MakeToneClip(4.0f, 4000, 1);
        Assert.NotNull(clip);
        Assert.NotNull(otherClip);

        AudioPlayParams parameters = new AudioPlayParams
        {
            Loop = true,
            BusName = "drums".AsMemory(),

            // Scene child, run child, drums, Music.
            SceneGroup = scene,
        };
        VoiceHandle voice = engine.Play(clip, parameters);
        AudioPlayParams otherParams = parameters;
        otherParams.SceneGroup = 0;
        otherParams.RunGroup = other;
        VoiceHandle otherVoice = engine.Play(otherClip, otherParams);
        Assert.True(voice.IsValid && otherVoice.IsValid);
        engine.Update(0.2f);

        // The run's own gain for the named bus: neither the bus nor another run moves.
        engine.SetRunNamedBusVolume(run, "drums", 0.3f);
        engine.SetRunNamedBusMuted(other, "drums", true);
        Assert.Equal(0.3f, engine.RunNamedBusVolume(run, "drums"));
        Assert.Equal(1.0f, engine.NamedBusVolume("drums"));
        Assert.Equal(1.0f, engine.RunNamedBusVolume(other, "drums"));
        Assert.True(engine.RunNamedBusMuted(other, "drums"));
        Assert.False(engine.RunNamedBusMuted(run, "drums"));

        // The run's pause halts its child under the custom bus: the voice's cursor freezes.
        engine.SetRunGroupPaused(run, true);
        engine.Update(0.05f);
        float pausedAt = Cursor(engine, voice);
        float otherAt = Cursor(engine, otherVoice);
        for (int i = 0; i < 4; i++)
        {
            engine.Update(0.1f);
        }

        Assert.True(System.Math.Abs(Cursor(engine, voice) - pausedAt) <= pausedAt * 0.01f);
        Assert.True(Cursor(engine, otherVoice) > otherAt + 0.3f, "another run plays on");
        engine.SetRunGroupPaused(run, false);

        // A rebuild that keeps the bus keeps the voice on it; one that drops it hands the voice
        // back to its fixed bus, alive, and frees the run's and the scene's children under it.
        engine.ApplyBusLayout(layout);
        Assert.True(engine.GetVoiceStatus(voice, out VoiceStatus status));
        Assert.Equal("drums", new string(status.BusName.Span));
        engine.ApplyBusLayout(new AudioBusLayout());
        Assert.True(engine.GetVoiceStatus(voice, out status));
        Assert.True(status.BusName.IsEmpty);
        Assert.True(engine.IsValidHandle(voice) && engine.IsValidHandle(otherVoice));

        // The run's stop still reaches it, now on its fixed bus; the other run is untouched.
        engine.StopRunGroup(run, 0.05f);
        engine.Update(0.2f);
        Assert.False(engine.IsValidHandle(voice));
        Assert.True(engine.IsPlaying(otherVoice));

        // And a run destroyed while it has children under a live custom bus frees them cleanly.
        engine.ApplyBusLayout(layout);
        VoiceHandle again = engine.Play(clip, otherParams);
        Assert.True(again.IsValid);
        engine.DestroyRunGroup(other);
        Assert.False(engine.IsValidHandle(again));
        Assert.False(engine.IsValidHandle(otherVoice));
    }
}
