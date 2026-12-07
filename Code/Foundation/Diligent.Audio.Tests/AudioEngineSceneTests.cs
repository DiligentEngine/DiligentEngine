using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;

using static Diligent.Audio.Tests.AudioEngineFixture;

namespace Diligent.Audio.Tests;

/// The per scene machinery: the child groups a scene pauses and tears down, the reverb its zones
/// drive, the sends its voices feed, the distance filter, music, and the streaming seam.
public sealed class AudioEngineSceneTests
{
    /// A scene's pause HOLDS its voices rather than reaping them, its stop fades them, and its
    /// teardown frees them at once. A global voice is untouched throughout.
    [Fact]
    public void ASceneGroupPausesStopsAndTearsDownItsOwnVoicesOnly()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        using AudioClip? clip = MakeToneClip(1.0f);
        using AudioClip? globalClip = MakeToneClip(1.0f, 4000, 1);
        Assert.NotNull(clip);
        Assert.NotNull(globalClip);

        ulong sceneGroup = engine.CreateSceneGroup();
        Assert.NotEqual(0ul, sceneGroup);

        AudioPlayParams parameters = new AudioPlayParams
        {
            Loop = true,
            SceneGroup = sceneGroup,
        };
        VoiceHandle voice = engine.Play(clip, parameters);

        AudioPlayParams globalParams = new AudioPlayParams { Loop = true };
        VoiceHandle globalVoice = engine.Play(globalClip, globalParams);
        Assert.True(voice.IsValid);
        Assert.True(globalVoice.IsValid);

        engine.SetSceneGroupPaused(sceneGroup, true);
        Assert.True(engine.IsSceneGroupPaused(sceneGroup));
        for (int i = 0; i < 5; i++)
        {
            engine.Update(0.1f);
        }

        Assert.True(engine.IsValidHandle(voice));
        Assert.True(engine.IsValidHandle(globalVoice));

        engine.SetSceneGroupPaused(sceneGroup, false);
        Assert.False(engine.IsSceneGroupPaused(sceneGroup));

        engine.StopSceneGroup(sceneGroup);
        engine.Update(0.2f);
        Assert.False(engine.IsValidHandle(voice));
        Assert.True(engine.IsValidHandle(globalVoice));

        VoiceHandle again = engine.Play(clip, parameters);
        Assert.True(again.IsValid);
        engine.DestroySceneGroup(sceneGroup);
        Assert.False(engine.IsValidHandle(again));
        Assert.True(engine.IsValidHandle(globalVoice));
    }

    /// A custom bus voice routes OUTSIDE the scene's child groups, since the named tree is engine
    /// wide, so the scene's pause has to reach it one voice at a time.
    [Fact]
    public void ASceneGroupPauseFreezesItsCustomBusVoicesToo()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());

        AudioBusLayout layout = new AudioBusLayout();
        layout.CustomBuses.Add(new AudioNamedBus { Name = "drums" });
        engine.ApplyBusLayout(layout);

        ulong sceneGroup = engine.CreateSceneGroup();
        Assert.NotEqual(0ul, sceneGroup);

        using AudioClip? clip = MakeToneClip(1.0f);
        Assert.NotNull(clip);

        AudioPlayParams parameters = new AudioPlayParams
        {
            Loop = true,
            SceneGroup = sceneGroup,
            BusName = "drums".AsMemory(),
        };
        VoiceHandle voice = engine.Play(clip, parameters);
        Assert.True(voice.IsValid);

        engine.SetSceneGroupPaused(sceneGroup, true);
        for (int i = 0; i < 5; i++)
        {
            engine.Update(0.1f);
        }

        Assert.True(engine.IsValidHandle(voice));
        Assert.True(engine.GetVoiceStatus(voice, out VoiceStatus status));
        Assert.Equal("drums", new string(status.BusName.Span));

        engine.SetSceneGroupPaused(sceneGroup, false);
        engine.Update(0.1f);
        Assert.True(engine.IsPlaying(voice));

        engine.DestroySceneGroup(sceneGroup);
        Assert.False(engine.IsValidHandle(voice));
    }

    /// The cutoff glides open at the near distance down to the voice's floor at the far one,
    /// monotonically in between. A floor of nothing puts no filter in the chain at all.
    [Fact]
    public void TheDistanceFilterGlidesOpenToItsFloor()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        engine.SetListenerTransform(new Float3(0, 0, 0), new Float3(0, 0, -1),
            new Float3(0, 1, 0), new Float3(0, 0, 0));

        using AudioClip? clip = MakeToneClip(2.0f);
        Assert.NotNull(clip);

        AudioPlayParams parameters = new AudioPlayParams
        {
            Loop = true,
            Spatial = true,
            MinDistance = 2.0f,
            MaxDistance = 20.0f,
            DistanceLowpassHz = 4000.0f,

            // At the near distance, which is fully open.
            Position = new Float3(0.0f, 0.0f, -2.0f),
        };
        VoiceHandle voice = engine.Play(clip, parameters);
        Assert.True(voice.IsValid);
        engine.Update(1.0f / 60.0f);

        Assert.True(engine.GetVoiceStatus(voice, out VoiceStatus status));
        float openCutoff = status.LowpassCutoffHz;
        Assert.True(openCutoff > 15000.0f, $"open at {openCutoff}");

        engine.SetVoicePosition(voice, new Float3(0.0f, 0.0f, -20.0f), new Float3(0, 0, 0));
        engine.Update(1.0f / 60.0f);
        Assert.True(engine.GetVoiceStatus(voice, out status));
        Assert.True(Near(status.LowpassCutoffHz, 4000.0f, 80.0f),
            $"at the floor: {status.LowpassCutoffHz}");

        engine.SetVoicePosition(voice, new Float3(0.0f, 0.0f, -11.0f), new Float3(0, 0, 0));
        engine.Update(1.0f / 60.0f);
        Assert.True(engine.GetVoiceStatus(voice, out status));
        Assert.True(status.LowpassCutoffHz > 4100.0f);
        Assert.True(status.LowpassCutoffHz < (openCutoff - 100.0f));

        AudioPlayParams unfiltered = parameters;
        unfiltered.DistanceLowpassHz = 0.0f;
        VoiceHandle plain = engine.Play(clip, unfiltered);
        Assert.True(plain.IsValid);
        engine.Update(1.0f / 60.0f);
        Assert.True(engine.GetVoiceStatus(plain, out status));
        Assert.Equal(0.0f, status.LowpassCutoffHz);
    }

    /// Music is ONE tracked voice on the Music bus: a new track fades the incumbent out over the
    /// same window the newcomer fades in, and both are alive through the overlap.
    [Fact]
    public void PlayMusicCrossFadesAndStopMusicForgetsTheVoice()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        using AudioClip? trackA = MakeToneClip(3.0f);
        using AudioClip? trackB = MakeToneClip(3.0f);
        Assert.NotNull(trackA);
        Assert.NotNull(trackB);

        VoiceHandle first = engine.PlayMusic(trackA, 0.2f);
        Assert.True(first.IsValid);
        Assert.Equal(first, engine.MusicVoice());
        Assert.True(engine.GetVoiceStatus(first, out VoiceStatus status));
        Assert.Equal(AudioBus.Music, status.Bus);
        Assert.True(status.Playing);

        VoiceHandle second = engine.PlayMusic(trackB, 0.2f);
        Assert.True(second.IsValid);
        Assert.NotEqual(first, second);
        Assert.Equal(second, engine.MusicVoice());
        Assert.True(engine.GetVoiceStatus(first, out status));
        Assert.True(status.Stopping);
        Assert.True(engine.GetVoiceStatus(second, out status));
        Assert.True(status.Playing);
        Assert.Equal(2, engine.ActiveVoiceCount);

        // The fade lands: the incumbent reaps and the newcomer plays on.
        for (int i = 0; i < 40; i++)
        {
            engine.Update(1.0f / 60.0f);
        }

        Assert.False(engine.GetVoiceStatus(first, out status));
        Assert.True(engine.GetVoiceStatus(second, out status));
        Assert.True(status.Playing);

        engine.StopMusic(0.1f);
        Assert.False(engine.MusicVoice().IsValid);
        for (int i = 0; i < 30; i++)
        {
            engine.Update(1.0f / 60.0f);
        }

        Assert.Equal(0, engine.ActiveVoiceCount);
    }

    /// The per voice send splices a splitter at the end of ONE voice's chain: the dry path still
    /// reaches the group and the wet one feeds the scene's send reverb in parallel.
    ///
    /// It coexists with the distance filter, scales live and clamps, is inert on a voice played
    /// without one, and hands over whole when the voice is stolen.
    [Fact]
    public void ThePerVoiceReverbSendSplicesScalesAndHandsOverOnASteal()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings(2, 0));
        ulong sceneGroup = engine.CreateSceneGroup();
        Assert.NotEqual(0ul, sceneGroup);

        using AudioClip? clip = MakeToneClip(1.0f);
        using AudioClip? other = MakeToneClip(1.0f, 4000, 1);
        using AudioClip? third = MakeToneClip(1.0f, 16000, 1);
        Assert.NotNull(clip);
        Assert.NotNull(other);
        Assert.NotNull(third);

        AudioPlayParams wet = new AudioPlayParams
        {
            Loop = true,
            SceneGroup = sceneGroup,
            ReverbSend = 0.5f,
            Spatial = true,

            // The send and the distance filter share one chain.
            DistanceLowpassHz = 4000.0f,
        };
        VoiceHandle sending = engine.Play(clip, wet);
        Assert.True(sending.IsValid);
        Assert.True(engine.GetVoiceStatus(sending, out VoiceStatus status));
        Assert.True(Near(status.ReverbSend, 0.5f));

        AudioPlayParams dry = new AudioPlayParams
        {
            Loop = true,
            SceneGroup = sceneGroup,
            AllowDedupe = false,
        };
        VoiceHandle drier = engine.Play(other, dry);
        Assert.True(drier.IsValid);
        Assert.True(engine.GetVoiceStatus(drier, out status));
        Assert.True(Near(status.ReverbSend, 0.0f));

        for (int i = 0; i < 10; i++)
        {
            engine.Update(1.0f / 60.0f);
        }

        Assert.True(engine.IsPlaying(sending));

        engine.SetVoiceReverbSend(sending, 2.0f);
        Assert.True(engine.GetVoiceStatus(sending, out status));
        Assert.True(Near(status.ReverbSend, 1.0f));

        // A voice with no splitter has nothing to scale.
        engine.SetVoiceReverbSend(drier, 0.7f);
        Assert.True(engine.GetVoiceStatus(drier, out status));
        Assert.True(Near(status.ReverbSend, 0.0f));

        // A zone retunes the room without touching any voice's send level.
        AudioReverbParams zone = new AudioReverbParams
        {
            RoomSize = 0.9f,
            Damping = 0.2f,
            Wet = 0.6f,
        };
        engine.SetSceneReverb(sceneGroup, zone);
        Assert.True(Near(engine.SceneReverbWet(sceneGroup), 0.6f));
        Assert.True(engine.GetVoiceStatus(sending, out status));
        Assert.True(Near(status.ReverbSend, 1.0f));

        // Stealing the sending voice hands its splitter over with its sound.
        AudioPlayParams high = new AudioPlayParams
        {
            Loop = true,
            Priority = 200,
            AllowDedupe = false,
        };
        VoiceHandle stealer = engine.Play(third, high);
        Assert.True(stealer.IsValid);
        Assert.Equal(1, engine.DyingVoiceCount);
        for (int i = 0; i < 10; i++)
        {
            engine.Update(0.05f);
        }

        Assert.Equal(0, engine.DyingVoiceCount);

        engine.DestroySceneGroup(sceneGroup);
        engine.Update(1.0f / 60.0f);

        // A send outside a scene is inert: there is no send reverb for it to feed.
        AudioPlayParams global = new AudioPlayParams
        {
            Loop = true,
            ReverbSend = 0.8f,
            AllowDedupe = false,
        };
        VoiceHandle globalVoice = engine.Play(clip, global);
        Assert.True(globalVoice.IsValid);
        Assert.True(engine.GetVoiceStatus(globalVoice, out status));
        Assert.True(Near(status.ReverbSend, 0.0f));
    }

    /// A streamed clip pages through its own source and lands in the STREAM pool, which is its own
    /// contention domain: it neither steals from the in memory pool nor is stolen by it, and it
    /// refuses a lower priority play when full.
    [Fact]
    public void AStreamedClipPlaysFromItsSourceInTheStreamPool()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings(2, 1));

        List<short> samples = [];
        MakeTone(0.5f, 8000, 1, samples);
        List<byte> wav = [];
        Assert.True(AudioCodec.EncodeWav(samples.ToArray(), 1, 8000, wav));
        Assert.True(AudioCodec.Probe(wav.ToArray(), out AudioClipMetadata metadata));

        using AudioClip clip = new AudioClip
        {
            Channels = metadata.Channels,
            SampleRate = metadata.SampleRate,
            FrameCount = metadata.FrameCount,
            DurationSeconds = metadata.DurationSeconds,
            Stream = true,
            StreamSource = new MemoryStreamSource(wav.ToArray()),
        };

        AudioPlayParams parameters = new AudioPlayParams { Bus = AudioBus.Music, Loop = true };
        VoiceHandle voice = engine.Play(clip, parameters);
        Assert.True(voice.IsValid);

        // The stream pool is its own: both in memory voices still play beside the stream.
        AudioPlayParams tone = new AudioPlayParams { Loop = true };
        using AudioClip? toneA = MakeToneClip(1.0f);
        using AudioClip? toneB = MakeToneClip(1.0f, 4000, 1);
        Assert.NotNull(toneA);
        Assert.NotNull(toneB);
        VoiceHandle mainA = engine.Play(toneA, tone);
        VoiceHandle mainB = engine.Play(toneB, tone);
        Assert.True(mainA.IsValid);
        Assert.True(mainB.IsValid);
        Assert.True(engine.IsPlaying(voice));
        engine.Stop(mainA);
        engine.Stop(mainB);
        Assert.True(engine.IsPlaying(voice));
        engine.Update(0.1f);
        Assert.True(engine.IsPlaying(voice));

        using AudioClip otherClip = new AudioClip
        {
            Channels = metadata.Channels,
            SampleRate = metadata.SampleRate,
            FrameCount = metadata.FrameCount,
            DurationSeconds = metadata.DurationSeconds,
            Stream = true,
            StreamSource = new MemoryStreamSource(wav.ToArray()),
        };

        AudioPlayParams lower = new AudioPlayParams { Bus = AudioBus.Music, Priority = 1 };
        Assert.False(engine.Play(otherClip, lower).IsValid);

        engine.Stop(voice);
        engine.Update(0.2f);
        Assert.False(engine.IsValidHandle(voice));
    }

    /// A streamed clip's name carries its key through hex and back whole, a key with its top bit
    /// set included (when the key was a heap address, Android's tagged top byte made a signed read
    /// overflow, so the clip never opened).
    [Fact]
    public void AStreamNameCarriesAnyKey()
    {
        ulong[] keys = [0x7FFF12345678, 0xB400007566E45E90, ulong.MaxValue, 0];
        foreach (ulong bits in keys)
        {
            string name = AudioEngine.StreamName(bits);
            Assert.True(AudioEngine.TryParseStreamName(name, out ulong key));
            Assert.Equal(bits, key);
        }

        Assert.False(AudioEngine.TryParseStreamName("dclip:12", out _));
        Assert.False(AudioEngine.TryParseStreamName("dstream:", out _));
        Assert.False(AudioEngine.TryParseStreamName("dstream:zz", out _));
    }

    /// A clip disposed while it plays: the engine stops its voices (a compressed clip's decode
    /// reads the clip's own bytes) and lets go of what it registered for it, and another clip's
    /// voice is untouched. A clip made afterwards plays as itself.
    [Fact]
    public void AClipDestroyedWhilePlayingStopsItsVoicesAndLeavesTheOthers()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        AudioClip? doomed = MakeToneClip(1.0f);
        AudioClip? compressed = MakeToneClip(1.0f);
        Assert.NotNull(doomed);
        Assert.NotNull(compressed);
        compressed.KeepCompressed = true;
        using AudioClip? kept = MakeToneClip(1.0f, 4000, 1);
        Assert.NotNull(kept);

        AudioPlayParams looping = new AudioPlayParams { Loop = true, AllowDedupe = false };
        VoiceHandle doomedVoice = engine.Play(doomed, looping);
        VoiceHandle compressedVoice = engine.Play(compressed, looping);
        VoiceHandle keptVoice = engine.Play(kept, looping);
        Assert.True(doomedVoice.IsValid && compressedVoice.IsValid && keptVoice.IsValid);
        engine.Update(0.1f);

        doomed.Dispose();
        compressed.Dispose();
        Assert.False(engine.IsValidHandle(doomedVoice), "its voice stopped with it");
        Assert.False(engine.IsValidHandle(compressedVoice));
        Assert.True(engine.IsValidHandle(keptVoice), "another clip's voice plays on");
        for (int i = 0; i < 5; i++)
        {
            // Nothing reads the disposed clips' frames or bytes.
            engine.Update(0.1f);
        }

        using AudioClip? fresh = MakeToneClip(0.5f);
        Assert.NotNull(fresh);
        VoiceHandle freshVoice = engine.Play(fresh, looping);
        Assert.True(freshVoice.IsValid);
        engine.Update(0.1f);
        Assert.True(engine.IsValidHandle(freshVoice));
    }
}
