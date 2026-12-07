using System;
using Diligent.Core.IO;
using Diligent.Resource;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Audio.Resource.Tests;

/// Building cooked audio records into the runtime products a game binds.
public sealed class AudioFactoryTests
{
    private static bool Near(float a, float b, float epsilon = 0.001f) => Abs(a - b) <= epsilon;

    /// An in memory clip carries its CONTAINER bytes, not decoded samples: that is what keeps a
    /// bank of sounds to a sensible size, and the engine decodes once at registration.
    [Fact]
    public void AnInMemoryClipCarriesItsContainerBytes()
    {
        using AudioResourceFixture fixture = new AudioResourceFixture("scratch_audio_clip");
        Guid id = fixture.CookClip("footstep");

        Proxy<AudioClip> clip = fixture.Manager.Bind<AudioClip>(id);
        Assert.NotNull(clip.Get);
        Assert.Equal(ResourceState.Ready, clip.State);

        Assert.Equal(1u, clip.Get.Channels);
        Assert.Equal(8000u, clip.Get.SampleRate);
        Assert.Equal(800ul, clip.Get.FrameCount);
        Assert.True(Near(clip.Get.Gain, 0.8f));
        Assert.True(clip.Get.Loop);
        Assert.Equal(16ul, clip.Get.LoopStartFrame);
        Assert.Equal(64ul, clip.Get.LoopEndFrame);
        Assert.False(clip.Get.Stream);
        Assert.Null(clip.Get.StreamSource);

        // The payload is the container it was imported as, and it still probes as one.
        Assert.NotEmpty(clip.Get.EncodedData);
        Assert.True(AudioCodec.Probe(clip.Get.EncodedBytes, out AudioClipMetadata metadata));
        Assert.Equal(clip.Get.FrameCount, metadata.FrameCount);
    }

    /// A streamed clip holds NO bytes at all: it takes a re-openable source over the instance's
    /// own data stream, so the mount pages it as it plays.
    [Fact]
    public void AStreamedClipTakesASourceRatherThanBytes()
    {
        using AudioResourceFixture fixture = new AudioResourceFixture("scratch_audio_stream");
        Guid id = fixture.CookClip("music", true);

        Proxy<AudioClip> clip = fixture.Manager.Bind<AudioClip>(id);
        Assert.NotNull(clip.Get);
        Assert.True(clip.Get.Stream);
        Assert.Empty(clip.Get.EncodedData);
        Assert.NotNull(clip.Get.StreamSource);

        // Each open is INDEPENDENT: two voices of one clip must not share a cursor.
        IStream first = clip.Get.StreamSource.OpenStream();
        IStream second = clip.Get.StreamSource.OpenStream();
        Assert.NotNull(first);
        Assert.NotNull(second);
        try
        {
            Assert.True(first.Size() > 0);
            Assert.Equal(32, first.Seek(32, System.IO.SeekOrigin.Begin));
            Assert.Equal(0, second.Tell());
        }
        finally
        {
            (first as IDisposable)?.Dispose();
            (second as IDisposable)?.Dispose();
        }
    }

    /// A streamed clip actually PLAYS through the bridge, which is the whole point of the seam:
    /// the engine asks the mount for bytes and gets them.
    [Fact]
    public void AStreamedClipPlaysThroughTheEngine()
    {
        using AudioResourceFixture fixture =
            new AudioResourceFixture("scratch_audio_stream_play");
        Guid id = fixture.CookClip("music", true);
        Proxy<AudioClip> clip = fixture.Manager.Bind<AudioClip>(id);
        Assert.NotNull(clip.Get);

        AudioEngineSettings settings = new AudioEngineSettings
        {
            Headless = true,
            VoiceCount = 4,
            StreamVoiceCount = 2,
        };
        using AudioEngine engine = new AudioEngine(settings);

        AudioPlayParams parameters = new AudioPlayParams
        {
            Bus = AudioBus.Music,
            Loop = true,
        };
        VoiceHandle voice = engine.Play(clip.Get, parameters);
        Assert.True(voice.IsValid);
        engine.Update(0.1f);
        Assert.True(engine.IsPlaying(voice));

        engine.Stop(voice);
        engine.Update(0.2f);
        Assert.False(engine.IsValidHandle(voice));
    }

    /// A record with no payload beside it is REFUSED rather than answered as a silent clip, which
    /// would put a voice in the pool for every play of it.
    [Fact]
    public void AClipWithNoPayloadIsRefused()
    {
        using AudioResourceFixture fixture = new AudioResourceFixture("scratch_audio_empty");
        Diligent.Content.Instance instance = fixture.Database.RootGroup.CreateInstance("hollow",
            AudioResourceFixture.ClipTypeName)!;
        AudioClipSource record = new AudioClipSource { Channels = 1, SampleRate = 8000 };
        _ = instance.WriteObject(record);

        Proxy<AudioClip> clip = fixture.Manager.Bind<AudioClip>(instance.Id);
        Assert.Null(clip.Get);
    }

    [Fact]
    public void ACookedLayoutBuildsIntoTheProductAnEngineApplies()
    {
        using AudioResourceFixture fixture = new AudioResourceFixture("scratch_audio_layout");

        AudioBusLayout layout = new AudioBusLayout();
        layout.Buses[(int)AudioBus.Music].Volume = 0.4f;
        layout.Buses[(int)AudioBus.Effects].Effects.Add(new AudioBusEffectDesc
        {
            Kind = AudioBusEffectKind.Lowpass,
            FrequencyHz = 900.0f,
        });
        layout.CustomBuses.Add(new AudioNamedBus { Name = "drums", Parent = "Effects" });

        Guid id = fixture.CookLayout("mixer", layout);
        Proxy<AudioBusLayoutResource> resource =
            fixture.Manager.Bind<AudioBusLayoutResource>(id);
        Assert.NotNull(resource.Get);
        Assert.True(Near(resource.Get.Layout.Buses[(int)AudioBus.Music].Volume, 0.4f));
        Assert.Single(resource.Get.Layout.Buses[(int)AudioBus.Effects].Effects);
        Assert.Single(resource.Get.Layout.CustomBuses);
        Assert.Equal("drums", resource.Get.Layout.CustomBuses[0].Name);

        // It applies to a live engine, which is what the product exists for.
        using AudioEngine engine = new AudioEngine(new AudioEngineSettings { Headless = true });
        engine.ApplyBusLayout(resource.Get.Layout);
        Assert.True(Near(engine.BusVolume(AudioBus.Music), 0.4f));
        Assert.Equal(1u, engine.BusEffectCount(AudioBus.Effects));
        Assert.True(engine.HasNamedBus("drums"));
    }

    /// A cue points at its clips by ID, and the BIND is what records the cue to clip edge: this is
    /// how a reimported clip reaches every cue playing it.
    [Fact]
    public void ACueBindsItsVariantClips()
    {
        using AudioResourceFixture fixture = new AudioResourceFixture("scratch_audio_cue");
        Guid first = fixture.CookClip("step_a");
        Guid second = fixture.CookClip("step_b");

        Guid[] ids = [first, second, Guid.Empty];
        float[] weights = [2.0f, 1.0f, 1.0f];
        Guid id = fixture.CookCue("steps", ids, weights);

        Proxy<SoundCue> cue = fixture.Manager.Bind<SoundCue>(id);
        Assert.NotNull(cue.Get);
        Assert.Equal(SoundCueMode.Sequential, cue.Get.Mode);
        Assert.True(Near(cue.Get.PitchMin, 0.9f));
        Assert.True(Near(cue.Get.VolumeMax, 1.0f));

        Assert.Equal(3, cue.Get.Variants.Count);
        Assert.NotNull(cue.Get.Variants[0].Clip);
        Assert.NotNull(cue.Get.Variants[1].Clip);
        Assert.NotSame(cue.Get.Variants[0].Clip, cue.Get.Variants[1].Clip);
        Assert.True(Near(cue.Get.Variants[0].Weight, 2.0f));

        // A nil id is an authored GAP rather than an error, and resolving skips it.
        Assert.Null(cue.Get.Variants[2].Clip);

        Diligent.Core.Random rng = new Diligent.Core.Random(1234);
        uint cursor = 0;
        SoundCuePick pick = SoundCue.Resolve(cue.Get, ref rng, -1, ref cursor);
        Assert.True(pick.IsValid);
        Assert.NotNull(cue.Get.Variants[pick.VariantIndex].Clip);
    }

    /// The variants stop at the SHORTEST of the parallel arrays, which is the only length both of
    /// them can be read at.
    [Fact]
    public void ACueWithDisagreeingArraysStopsAtTheShortest()
    {
        using AudioResourceFixture fixture = new AudioResourceFixture("scratch_audio_cue_short");
        Guid first = fixture.CookClip("step_a");
        Guid second = fixture.CookClip("step_b");

        Guid[] ids = [first, second];
        float[] weights = [1.0f];
        Guid id = fixture.CookCue("steps", ids, weights);

        Proxy<SoundCue> cue = fixture.Manager.Bind<SoundCue>(id);
        Assert.NotNull(cue.Get);
        Assert.Single(cue.Get.Variants);
    }
}
