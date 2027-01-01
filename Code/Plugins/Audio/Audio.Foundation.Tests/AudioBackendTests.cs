using System;
using Diligent.Core;
using Xunit;

using static Diligent.Audio.Tests.AudioEngineFixture;
using static Diligent.Core.Math;

namespace Diligent.Audio.Tests;

/// An output that plays nothing: every node is a number, and a voice never ends.
internal sealed unsafe class SilentOutput : IAudioOutput
{
    private uint m_next = 1;
    private uint m_buffers;

    public static uint DspStages { get; set; }

    public static uint Splitters { get; set; }

    public bool HasDevice => false;

    public uint SampleRate => 48000;

    public uint Channels => 2;

    public uint ListenerCount => 1;

    public AudioNodeId Endpoint => new AudioNodeId(1);

    public void Dispose()
    {
    }

    public void SetMasterVolume(float volume)
    {
    }

    public void SuspendDevice()
    {
    }

    public void ResumeDevice()
    {
    }

    public void Pull(ulong frames)
    {
    }

    public AudioBufferId CreateBuffer(ReadOnlySpan<float> frames, uint channels,
        uint sampleRate) => new AudioBufferId(++m_buffers);

    public void DestroyBuffer(AudioBufferId buffer)
    {
    }

    public AudioNodeId CreateGroup() => Next();

    public AudioNodeId CreateFilter(AudioFilterKind kind, float cutoffHz) => Next();

    public void SetFilterCutoff(AudioNodeId filter, float cutoffHz)
    {
    }

    public AudioNodeId CreateDelay(float seconds, float decay) => Next();

    public AudioNodeId CreateDsp(IAudioDsp dsp)
    {
        DspStages++;
        return Next();
    }

    public AudioNodeId CreateSplitter()
    {
        Splitters++;
        return Next();
    }

    public AudioNodeId CreateVoice(AudioVoiceDesc desc) => Next();

    public void DestroyNode(AudioNodeId node)
    {
    }

    public bool Connect(AudioNodeId source, uint output, AudioNodeId target) => true;

    public void SetOutputGain(AudioNodeId node, uint output, float gain)
    {
    }

    public void SetVolume(AudioNodeId node, float volume)
    {
    }

    public void StartNode(AudioNodeId node, ulong fadeInMilliseconds)
    {
    }

    public void StopNode(AudioNodeId node, ulong fadeMilliseconds)
    {
    }

    public void FadeIn(AudioNodeId node, ulong fadeMilliseconds)
    {
    }

    public bool IsPlaying(AudioNodeId node) => true;

    public bool AtEnd(AudioNodeId voice) => false;

    public void SetPitch(AudioNodeId voice, float pitch)
    {
    }

    public void SetPan(AudioNodeId voice, float pan)
    {
    }

    public void SetLooping(AudioNodeId voice, bool looping)
    {
    }

    public void SetLoopPoints(AudioNodeId voice, ulong startFrame, ulong endFrame)
    {
    }

    public void Seek(AudioNodeId voice, float seconds)
    {
    }

    public float CursorSeconds(AudioNodeId voice) => 0.0f;

    public void SetSpatialParams(AudioNodeId voice, AudioSpatialParams parameters)
    {
    }

    public void SetPosition(AudioNodeId voice, Float3 position, Float3 velocity)
    {
    }

    public void SetListener(uint index, Float3 position, Float3 forward, Float3 up,
        Float3 velocity)
    {
    }

    public void SetListenerEnabled(uint index, bool enabled)
    {
    }

    private AudioNodeId Next() => new AudioNodeId(++m_next);
}

/// A backend with no DSP stages and no splitters: no reverb, and no reverb send.
internal sealed class PlainBackend : IAudioBackend
{
    public string Id => "plain";

    public AudioFeatures Features => new AudioFeatures { DspStages = false, Splitters = false };

    public IAudioOutput CreateOutput(AudioOutputSettings settings) => new SilentOutput();
}

/// A backend with DSP stages but no splitters: the reverb, but no reverb send.
internal sealed class NoSplitterBackend : IAudioBackend
{
    public string Id => "nosplit";

    public AudioFeatures Features => new AudioFeatures { Splitters = false };

    public IAudioOutput CreateOutput(AudioOutputSettings settings) => new SilentOutput();
}

/// The engine over a backend: streams decoded ahead, the registry, and a backend that lacks
/// things.
public sealed class AudioBackendTests
{
    /// A clip streamed from memory, as a pak serves one, or one kept compressed instead.
    private static AudioClip MakeStreamClip(float seconds, bool keepCompressedInstead = false)
    {
        AudioClip? clip = MakeToneClip(seconds);
        Assert.NotNull(clip);
        if (keepCompressedInstead)
        {
            clip.KeepCompressed = true;
            return clip;
        }

        clip.Stream = true;
        clip.StreamSource = new MemoryStreamSource(clip.EncodedBytes);
        clip.EncodedData.Clear();
        return clip;
    }

    [Fact]
    public void AStreamedClipDecodesAheadEndsWhenItDoesNotLoopAndSeeks()
    {
        using AudioClip clip = MakeStreamClip(0.3f);
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        AudioPlayParams parameters = new AudioPlayParams
        {
            Bus = AudioBus.Music,
            AllowDedupe = false,
        };
        VoiceHandle voice = engine.Play(clip, parameters);
        Assert.True(voice.IsValid);
        engine.Update(0.1f);
        Assert.True(engine.GetVoiceStatus(voice, out VoiceStatus status));
        Assert.True((status.CursorSeconds > 0.05f) && (status.CursorSeconds < 0.2f),
            $"{status.CursorSeconds}");

        // A seek is told at once and plays on from there.
        engine.SeekVoice(voice, 0.25f);
        Assert.True(engine.GetVoiceStatus(voice, out status));
        Assert.True(Abs(status.CursorSeconds - 0.25f) < 0.005f, $"{status.CursorSeconds}");

        // Past its end it is done, and its voice is free again.
        for (int i = 0; (i < 10) && engine.IsValidHandle(voice); i++)
        {
            engine.Update(0.1f);
        }

        Assert.False(engine.IsValidHandle(voice));
        Assert.True(engine.HasFreeVoice(true));
    }

    /// A seek the decoder cannot take (some containers refuse one to the clip's very end, or past
    /// it) left the voice playing silence for ever: it ends there. The source here refuses to seek
    /// to its own end, as such a container does.
    [Theory]
    [InlineData(0.3f)]
    [InlineData(5.0f)]
    public void AStreamedClipSoughtWhereItsDecoderCannotSeekEndsThere(float seconds)
    {
        using AudioClip clip = MakeStreamClip(0.3f);
        clip.StreamSource = new EndRefusingStreamSource(clip.StreamSource!);
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        AudioPlayParams parameters = new AudioPlayParams
        {
            Bus = AudioBus.Music,
            AllowDedupe = false,
        };
        VoiceHandle voice = engine.Play(clip, parameters);
        Assert.True(voice.IsValid);
        engine.Update(0.1f);
        engine.SeekVoice(voice, seconds);
        for (int i = 0; (i < 10) && engine.IsValidHandle(voice); i++)
        {
            engine.Update(0.1f);
        }

        Assert.False(engine.IsValidHandle(voice));
    }

    [Fact]
    public void ALoopingStreamPlaysOnPastItsEndAndAClipKeptCompressedPlaysAndEnds()
    {
        using AudioClip streamed = MakeStreamClip(0.2f);
        using AudioClip compressedClip = MakeStreamClip(0.2f, true);
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        AudioPlayParams parameters = new AudioPlayParams
        {
            Bus = AudioBus.Music,
            Loop = true,
            AllowDedupe = false,
        };
        VoiceHandle looping = engine.Play(streamed, parameters);
        Assert.True(looping.IsValid);
        for (int i = 0; i < 8; i++)
        {
            engine.Update(0.1f);
        }

        Assert.True(engine.IsPlaying(looping));
        Assert.True(engine.GetVoiceStatus(looping, out VoiceStatus status));
        // Wrapped, not past the end.
        Assert.True(status.CursorSeconds < 0.2f, $"{status.CursorSeconds}");

        // And still going: a stream that ended would hold its cursor where it stopped.
        engine.Update(0.05f);
        Assert.True(engine.GetVoiceStatus(looping, out VoiceStatus later));
        Assert.True(Abs(later.CursorSeconds - status.CursorSeconds) > 0.01f,
            $"{status.CursorSeconds} then {later.CursorSeconds}");

        AudioPlayParams once = new AudioPlayParams { AllowDedupe = false };
        VoiceHandle compressed = engine.Play(compressedClip, once);
        Assert.True(compressed.IsValid);
        Assert.True(engine.IsPlaying(compressed));
        for (int i = 0; (i < 6) && engine.IsValidHandle(compressed); i++)
        {
            engine.Update(0.1f);
        }

        Assert.False(engine.IsValidHandle(compressed));
        engine.Stop(looping);
        engine.Update(0.1f);
    }

    [Fact]
    public void TheFirstRegisteredIsActiveUntilAnotherIsChosenAndLeavingHandsItOn()
    {
        // The suite's backend, out of the way while the registry starts empty.
        Assert.Equal(MiniaudioAudioBackend.Id, AudioBackends.Active?.Id);
        Assert.True(MiniaudioAudioBackend.Unregister());
        try
        {
            Assert.Null(AudioBackends.Active);
            AudioBackends.Register(new PlainBackend());
            Assert.NotNull(AudioBackends.Active);
            Assert.Equal("plain", AudioBackends.Active.Id);
            Assert.NotNull(AudioBackends.Find("plain"));
            Assert.False(AudioBackends.SetActive("nothing"));
            Assert.Equal("plain", AudioBackends.Active.Id);

            // A second registered stays behind the first until chosen.
            AudioBackends.Register(new NoSplitterBackend());
            Assert.Equal("plain", AudioBackends.Active.Id);
            Assert.True(AudioBackends.SetActive("nosplit"));
            Assert.Equal("nosplit", AudioBackends.Active.Id);
            Assert.True(AudioBackends.SetActive("plain"));

            // Leaving while active hands it to the one left.
            Assert.True(AudioBackends.Unregister("plain"));
            Assert.NotNull(AudioBackends.Active);
            Assert.Equal("nosplit", AudioBackends.Active.Id);
            Assert.True(AudioBackends.Unregister("nosplit"));
            Assert.Null(AudioBackends.Active);
            Assert.False(AudioBackends.Unregister("plain"));
        }
        finally
        {
            MiniaudioAudioBackend.Register();
        }
    }

    /// What a backend lacks is left out and said once; everything else plays.
    [Fact]
    public void OnABackendWithNoDspStagesOrSplittersTheReverbAndTheSendAreLeftOutAndTheVoicesPlay()
    {
        AudioBackends.Register(new PlainBackend());
        try
        {
            Assert.True(AudioBackends.SetActive("plain"));
            SilentOutput.DspStages = 0;
            SilentOutput.Splitters = 0;
            using AudioClip? clip = MakeToneClip(0.5f);
            using (AudioEngine engine = new AudioEngine(HeadlessSettings()))
            {
                AudioBusLayout layout = new AudioBusLayout();
                AudioBusEffectDesc reverb = new AudioBusEffectDesc
                {
                    Kind = AudioBusEffectKind.Reverb,
                };
                AudioBusEffectDesc lowpass = new AudioBusEffectDesc
                {
                    Kind = AudioBusEffectKind.Lowpass,
                    FrequencyHz = 2000.0f,
                };
                layout.Buses[(int)AudioBus.Effects].Effects.Add(reverb);
                layout.Buses[(int)AudioBus.Effects].Effects.Add(lowpass);
                engine.ApplyBusLayout(layout);
                // The low-pass, not the reverb.
                Assert.Equal(1u, engine.BusEffectCount(AudioBus.Effects));

                ulong scene = engine.CreateSceneGroup();
                AudioReverbParams room = new AudioReverbParams { Wet = 0.5f };
                engine.SetSceneReverb(scene, room);
                AudioPlayParams parameters = new AudioPlayParams
                {
                    SceneGroup = scene,
                    ReverbSend = 0.5f,
                };
                VoiceHandle voice = engine.Play(clip, parameters);
                Assert.True(voice.IsValid);
                Assert.True(engine.GetVoiceStatus(voice, out VoiceStatus status));
                Assert.Equal(0.0f, status.ReverbSend); // played dry
                engine.Update(0.1f);
                Assert.True(engine.IsPlaying(voice));
                engine.DestroySceneGroup(scene);
            }

            Assert.Equal(0u, SilentOutput.DspStages);
            Assert.Equal(0u, SilentOutput.Splitters);
        }
        finally
        {
            _ = AudioBackends.Unregister("plain");
        }
    }

    /// Registering miniaudio makes it the active backend, though another was registered first.
    [Fact]
    public void RegisteringMiniaudioMakesItActiveOverOneRegisteredBefore()
    {
        AudioBackends.Register(new PlainBackend());
        try
        {
            Assert.True(MiniaudioAudioBackend.Unregister());
            Assert.Equal("plain", AudioBackends.Active?.Id); // handed on
            MiniaudioAudioBackend.Register();
            Assert.Equal(MiniaudioAudioBackend.Id, AudioBackends.Active?.Id);
        }
        finally
        {
            _ = AudioBackends.Unregister("plain");
        }
    }

    /// With no backend registered there is no audio: a play is no voice, and the engine stays safe
    /// to call.
    [Fact]
    public void WithNoBackendRegisteredThereIsNoAudio()
    {
        Assert.True(MiniaudioAudioBackend.Unregister());
        try
        {
            Assert.Null(AudioBackends.Active);
            using AudioClip? clip = MakeToneClip(0.5f);
            using AudioEngine engine = new AudioEngine(HeadlessSettings());
            VoiceHandle voice = engine.Play(clip, new AudioPlayParams());
            Assert.False(voice.IsValid);
            engine.Update(0.1f);
        }
        finally
        {
            MiniaudioAudioBackend.Register();
        }
    }

    /// With workers, a stream is filled by jobs: it plays, seeks and ends as it does filled
    /// inline, and a clip disposed while its voice plays is let go of once its fill is done.
    [Fact]
    public void WithWorkersAStreamIsFilledByJobsAndItsClipGoesSafely()
    {
        GlobalJobSystem.Init(2);
        try
        {
            AudioClip clip = MakeStreamClip(0.3f);
            using AudioEngine engine = new AudioEngine(HeadlessSettings());
            AudioPlayParams parameters = new AudioPlayParams { AllowDedupe = false };
            VoiceHandle voice = engine.Play(clip, parameters);
            Assert.True(voice.IsValid);
            engine.Update(0.1f);
            Assert.True(engine.GetVoiceStatus(voice, out VoiceStatus status));
            Assert.True(status.CursorSeconds > 0.05f, $"{status.CursorSeconds}");
            engine.SeekVoice(voice, 0.2f); // a fill is scheduled for the new place
            engine.Update(0.01f);
            Assert.True(engine.IsValidHandle(voice));

            // Disposed while it plays: its voice goes, and so does any fill still reading it.
            clip.Dispose();
            Assert.False(engine.IsValidHandle(voice));

            using AudioClip second = MakeStreamClip(0.2f);
            VoiceHandle other = engine.Play(second, parameters);
            Assert.True(other.IsValid);
            for (int i = 0; (i < 10) && engine.IsValidHandle(other); i++)
            {
                engine.Update(0.1f);
            }

            Assert.False(engine.IsValidHandle(other));
        }
        finally
        {
            GlobalJobSystem.Shutdown();
        }
    }

    /// With the reverb but no splitters, the scene's reverb is made and a voice's send is left
    /// out.
    [Fact]
    public void OnABackendWithNoSplittersTheSendIsLeftOutButTheReverbIsMade()
    {
        AudioBackends.Register(new NoSplitterBackend());
        try
        {
            Assert.True(AudioBackends.SetActive("nosplit"));
            SilentOutput.DspStages = 0;
            SilentOutput.Splitters = 0;
            using AudioClip? clip = MakeToneClip(0.5f);
            using AudioEngine engine = new AudioEngine(HeadlessSettings());
            ulong scene = engine.CreateSceneGroup();
            AudioReverbParams room = new AudioReverbParams { Wet = 0.5f };
            engine.SetSceneReverb(scene, room);
            Assert.True(SilentOutput.DspStages == 1, "the scene's reverb");
            AudioPlayParams parameters = new AudioPlayParams
            {
                SceneGroup = scene,
                ReverbSend = 0.5f,
            };
            VoiceHandle voice = engine.Play(clip, parameters);
            Assert.True(voice.IsValid);
            Assert.True(engine.GetVoiceStatus(voice, out VoiceStatus status));
            Assert.Equal(0.0f, status.ReverbSend); // played dry
            Assert.Equal(0u, SilentOutput.Splitters);
            engine.DestroySceneGroup(scene);
        }
        finally
        {
            _ = AudioBackends.Unregister("nosplit");
        }
    }
}
