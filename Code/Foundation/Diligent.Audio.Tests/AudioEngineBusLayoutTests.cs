using System;
using Xunit;

using static Diligent.Audio.Tests.AudioEngineFixture;

namespace Diligent.Audio.Tests;

/// The bus layout as DATA: the fixed four's tuning and effect chains, and the named buses that sit
/// on top of them.
public sealed class AudioEngineBusLayoutTests
{
    private static AudioNamedBus NamedBus(AudioBusLayout layout, string name, string parent = "")
    {
        AudioNamedBus bus = new AudioNamedBus { Name = name, Parent = parent };
        layout.CustomBuses.Add(bus);
        return bus;
    }

    /// A layout's volumes, mutes and chains all land, voices keep playing through a spliced chain,
    /// and re-applying an empty layout tears the chains down without taking the voices with them.
    [Fact]
    public void ALayoutAppliesVolumesMutesAndEffectChains()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());

        AudioBusLayout layout = new AudioBusLayout();
        layout.Buses[(int)AudioBus.Music].Volume = 0.5f;
        layout.Buses[(int)AudioBus.UI].Muted = true;

        AudioBusEffectDesc lowpass = new AudioBusEffectDesc
        {
            Kind = AudioBusEffectKind.Lowpass,
            FrequencyHz = 2000.0f,
        };
        AudioBusEffectDesc delay = new AudioBusEffectDesc
        {
            Kind = AudioBusEffectKind.Delay,
            DelaySeconds = 0.1f,
            DelayDecay = 0.4f,
        };
        layout.Buses[(int)AudioBus.Effects].Effects.Add(lowpass);
        layout.Buses[(int)AudioBus.Effects].Effects.Add(delay);

        engine.ApplyBusLayout(layout);
        Assert.True(Near(engine.BusVolume(AudioBus.Music), 0.5f));
        Assert.True(engine.BusMuted(AudioBus.UI));
        Assert.Equal(2u, engine.BusEffectCount(AudioBus.Effects));
        Assert.Equal(0u, engine.BusEffectCount(AudioBus.Master));

        using AudioClip? clip = MakeToneClip(0.5f);
        Assert.NotNull(clip);

        AudioPlayParams parameters = new AudioPlayParams { Loop = true };
        VoiceHandle voice = engine.Play(clip, parameters);
        Assert.True(voice.IsValid);
        engine.Update(1.0f / 60.0f);
        Assert.True(engine.IsPlaying(voice));

        engine.ApplyBusLayout(new AudioBusLayout());
        Assert.Equal(0u, engine.BusEffectCount(AudioBus.Effects));
        engine.Update(1.0f / 60.0f);
        Assert.True(engine.IsPlaying(voice));
    }

    /// A named bus behaves exactly like a fixed one: it takes a volume, a mute and a chain, nests
    /// under another custom bus, and a voice addresses it BY NAME. An unknown name falls back to
    /// the fixed bus rather than silencing the play.
    [Fact]
    public void ANamedBusRoutesVoicesAndTunesLikeAFixedOne()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());

        AudioBusLayout layout = new AudioBusLayout();
        AudioNamedBus drums = NamedBus(layout, "drums", "Effects");
        drums.Settings.Volume = 0.5f;
        drums.Settings.Effects.Add(new AudioBusEffectDesc
        {
            Kind = AudioBusEffectKind.Lowpass,
            FrequencyHz = 1500.0f,
        });

        // A custom bus under another custom bus.
        AudioNamedBus quiet = NamedBus(layout, "quiet", "drums");
        quiet.Settings.Muted = true;

        engine.ApplyBusLayout(layout);
        Assert.Equal(2u, engine.NamedBusCount);
        Assert.True(engine.HasNamedBus("drums"));
        Assert.True(engine.HasNamedBus("quiet"));
        Assert.False(engine.HasNamedBus("nope"));
        Assert.True(Near(engine.NamedBusVolume("drums"), 0.5f));
        Assert.True(engine.NamedBusMuted("quiet"));
        Assert.Equal(1u, engine.NamedBusEffectCount("drums"));

        // The fixed buses are untouched by a named one's chain.
        Assert.Equal(0u, engine.BusEffectCount(AudioBus.Effects));

        using AudioClip? clip = MakeToneClip(1.0f);
        Assert.NotNull(clip);

        AudioPlayParams parameters = new AudioPlayParams
        {
            Loop = true,
            BusName = "drums".AsMemory(),
        };
        VoiceHandle onDrums = engine.Play(clip, parameters);
        Assert.True(onDrums.IsValid);
        Assert.True(engine.GetVoiceStatus(onDrums, out VoiceStatus status));
        Assert.Equal("drums", new string(status.BusName.Span));

        AudioPlayParams unknown = new AudioPlayParams
        {
            Loop = true,
            BusName = "missing".AsMemory(),
            AllowDedupe = false,
        };
        VoiceHandle fallback = engine.Play(clip, unknown);
        Assert.True(fallback.IsValid);
        Assert.True(engine.GetVoiceStatus(fallback, out status));
        Assert.True(status.BusName.IsEmpty);
        Assert.Equal(AudioBus.Effects, status.Bus);

        engine.SetNamedBusVolume("drums", 0.25f);
        Assert.True(Near(engine.NamedBusVolume("drums"), 0.25f));
        engine.SetNamedBusMuted("drums", true);
        Assert.True(engine.NamedBusMuted("drums"));
        engine.SetNamedBusMuted("drums", false);

        // The mute REMEMBERED the level it came back to.
        Assert.True(Near(engine.NamedBusVolume("drums"), 0.25f));

        engine.Update(1.0f / 60.0f);
        Assert.True(engine.IsPlaying(onDrums));
    }

    /// A rebuild reconciles BY NAME and keeps every voice ALIVE: a kept bus updates in place and
    /// its voices keep their name, a removed one hands its voices back to their fixed fallback
    /// rather than taking them down with it.
    [Fact]
    public void ARebuildKeepsVoicesAliveAndReHomesTheOrphans()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());

        AudioBusLayout layout = new AudioBusLayout();
        _ = NamedBus(layout, "drums", "Effects");
        _ = NamedBus(layout, "voices");
        engine.ApplyBusLayout(layout);

        using AudioClip? clipA = MakeToneClip(1.0f);
        using AudioClip? clipB = MakeToneClip(1.0f, 4000, 1);
        Assert.NotNull(clipA);
        Assert.NotNull(clipB);

        AudioPlayParams parameters = new AudioPlayParams
        {
            Loop = true,
            BusName = "drums".AsMemory(),
        };
        VoiceHandle onDrums = engine.Play(clipA, parameters);
        parameters.BusName = "voices".AsMemory();
        parameters.AllowDedupe = false;
        VoiceHandle onVoices = engine.Play(clipB, parameters);
        Assert.True(onDrums.IsValid);
        Assert.True(onVoices.IsValid);

        // The rebuild drops "voices" and re-parents "drums" while both are live.
        AudioBusLayout rebuilt = new AudioBusLayout();
        AudioNamedBus drumsKept = NamedBus(rebuilt, "drums", "Music");
        drumsKept.Settings.Volume = 0.8f;
        engine.ApplyBusLayout(rebuilt);

        Assert.Equal(1u, engine.NamedBusCount);
        Assert.True(Near(engine.NamedBusVolume("drums"), 0.8f));
        engine.Update(1.0f / 60.0f);
        Assert.True(engine.IsPlaying(onDrums));
        Assert.True(engine.IsPlaying(onVoices));

        Assert.True(engine.GetVoiceStatus(onDrums, out VoiceStatus status));
        Assert.Equal("drums", new string(status.BusName.Span));
        Assert.True(engine.GetVoiceStatus(onVoices, out status));
        Assert.True(status.BusName.IsEmpty);

        engine.Update(1.0f / 60.0f);
        Assert.True(engine.IsPlaying(onVoices));
    }

    /// The degenerate layouts all defuse rather than fault: a cycle lands on Master, an unknown
    /// parent lands on Master, and a repeat or a fixed bus's name is skipped.
    ///
    /// Authored data reaches the engine by paths a cook never saw, so the runtime cannot assume the
    /// cook rejected any of these.
    [Fact]
    public void TheDegenerateLayoutsDefuseAndStillMix()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());

        AudioBusLayout layout = new AudioBusLayout();
        _ = NamedBus(layout, "a", "b");
        _ = NamedBus(layout, "b", "a");
        _ = NamedBus(layout, "orphan", "ghost");
        _ = NamedBus(layout, "a");
        _ = NamedBus(layout, "Effects");
        engine.ApplyBusLayout(layout);

        Assert.Equal(3u, engine.NamedBusCount);
        Assert.True(engine.HasNamedBus("a"));
        Assert.True(engine.HasNamedBus("b"));
        Assert.True(engine.HasNamedBus("orphan"));
        Assert.False(engine.HasNamedBus("Effects"));

        using AudioClip? clip = MakeToneClip(0.5f);
        Assert.NotNull(clip);

        AudioPlayParams parameters = new AudioPlayParams { Loop = true, AllowDedupe = false };
        foreach (string name in (string[])["a", "b", "orphan"])
        {
            parameters.BusName = name.AsMemory();
            Assert.True(engine.Play(clip, parameters).IsValid);
        }

        engine.Update(0.1f);
        Assert.Equal(3, engine.ActiveVoiceCount);
    }

    /// A reverb on a bus is our own maths inside the backend's graph, so the headless mixer has to
    /// survive both the splice and the teardown mid play.
    [Fact]
    public void AReverbBusEffectSplicesAndTheMixerSurvivesIt()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());

        AudioBusLayout layout = new AudioBusLayout();
        layout.Buses[(int)AudioBus.Effects].Effects.Add(new AudioBusEffectDesc
        {
            Kind = AudioBusEffectKind.Reverb,
            RoomSize = 0.7f,
            Damping = 0.3f,
            WetLevel = 0.5f,
        });
        engine.ApplyBusLayout(layout);
        Assert.Equal(1u, engine.BusEffectCount(AudioBus.Effects));

        using AudioClip? clip = MakeToneClip(0.3f);
        Assert.NotNull(clip);

        AudioPlayParams parameters = new AudioPlayParams { Loop = true };
        VoiceHandle voice = engine.Play(clip, parameters);
        Assert.True(voice.IsValid);

        // Pumped past the clip's own length, so the tail is what is being mixed.
        for (int i = 0; i < 30; i++)
        {
            engine.Update(1.0f / 60.0f);
        }

        Assert.True(engine.IsPlaying(voice));

        engine.ApplyBusLayout(new AudioBusLayout());
        engine.Update(1.0f / 60.0f);
        Assert.True(engine.IsPlaying(voice));
    }
}
