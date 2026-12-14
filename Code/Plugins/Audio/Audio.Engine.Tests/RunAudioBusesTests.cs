using System;
using System.Collections.Generic;
using Diligent.Audio;
using Diligent.Run;
using Diligent.Runtime;
using Xunit;

namespace Diligent.Engine.Audio.Tests;

/// A run's audio: its bus volumes and mutes are the run's own and its music stop is its run's,
/// while one outside every run works the engine's buses. The audio subsystem offers a RunAudio per
/// run among the run's services.
[Collection("EngineAudio")]
public sealed class RunAudioBusesTests
{
    [Fact]
    public void ARunsAudioSetsItsRunsBusesAndStopsItsRunsMusic()
    {
        AudioEngineSettings settings = new AudioEngineSettings
        {
            Headless = true,
            DedupeWindowSeconds = 0.0f,
        };
        AudioSubsystem audio = new AudioSubsystem(settings);
        SubsystemManager context = new SubsystemManager();
        _ = context.RegisterSubsystem(audio);
        context.Startup();
        try
        {
            AudioEngine engine = audio.Engine!;

            // An ApplicationRun is the real one.
            using TestRun run = new TestRun();
            RunAudio inRun = new RunAudio(audio, () => null, run);
            RunAudio outside = new RunAudio(audio, () => null);

            // In a run the bus volumes and mutes are the run's: the editor's buses do not move.
            inRun.SetBusVolume(AudioBus.Music, 0.5f);
            inRun.SetBusMuted(AudioBus.Effects, true);
            ulong group = audio.FindRunGroup(run);
            Assert.True(group != 0, "the run's group was made on first use");
            Assert.Equal(0.5f, engine.RunBusVolume(group, AudioBus.Music));
            Assert.True(engine.RunBusMuted(group, AudioBus.Effects));
            Assert.Equal(1.0f, engine.BusVolume(AudioBus.Music));
            Assert.False(engine.BusMuted(AudioBus.Effects));
            Assert.Equal(0.5f, inRun.BusVolume(AudioBus.Music));
            Assert.True(inRun.BusMuted(AudioBus.Effects));

            // Outside every run, the engine's.
            outside.SetBusVolume(AudioBus.Music, 0.75f);
            Assert.Equal(0.75f, engine.BusVolume(AudioBus.Music));
            Assert.Equal(0.75f, outside.BusVolume(AudioBus.Music));
            Assert.True(inRun.BusVolume(AudioBus.Music) == 0.5f, "the run keeps its own");

            // The run's music stops through its own, not the music outside the run.
            AudioClip clip = MakeToneClip(2.0f);
            AudioClip other = MakeToneClip(2.0f, 4000);
            VoiceHandle runMusic = audio.PlayMusic(clip, 0.0f, 1.0f, group);
            VoiceHandle editorMusic = audio.PlayMusic(other, 0.0f);
            Assert.True(runMusic.IsValid && editorMusic.IsValid);
            inRun.StopMusic(0.05f);
            for (int i = 0; i < 3; i++)
            {
                audio.Update(0.1f);
            }

            Assert.False(engine.IsValidHandle(runMusic));
            Assert.True(engine.IsPlaying(editorMusic));
            context.Shutdown();
        }
        finally
        {
            // The context drives a registered subsystem but does not own it: it goes first.
            context.Dispose();
            audio.Dispose();
        }
    }

    /// A sine encoded as a real wav, decoded as a cooked clip would be.
    private static AudioClip MakeToneClip(float seconds, uint sampleRate = 8000)
    {
        List<short> samples = [];
        for (int frame = 0; frame < (int)(seconds * sampleRate); frame++)
        {
            samples.Add((short)(0.5f
                * MathF.Sin(2.0f * 3.14159265f * 440.0f * frame / sampleRate) * 32000.0f));
        }

        AudioClip clip = new AudioClip();
        Assert.True(AudioCodec.EncodeWav(samples.ToArray(), 1, sampleRate, clip.EncodedData));
        Assert.True(AudioCodec.Probe(clip.EncodedBytes, out AudioClipMetadata metadata));
        clip.Channels = metadata.Channels;
        clip.SampleRate = metadata.SampleRate;
        clip.FrameCount = metadata.FrameCount;
        clip.DurationSeconds = metadata.DurationSeconds;
        return clip;
    }

    /// A run of its own (an ApplicationRun is the real one).
    private sealed class TestRun : RunBase
    {
        public TestRun()
            : base("test")
        {
        }
    }
}
