using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Audio.Resource.Tests;

/// The cooked mixer's wire: flatten, serialize, read back, rebuild.
public sealed class AudioBusLayoutSourceTests
{
    private static bool Near(float a, float b, float epsilon = 0.001f) => Abs(a - b) <= epsilon;

    /// A layout worth flattening: a tuned fixed bus, a two link chain on another, and two named
    /// buses, one of them nested under the other.
    private static void MakeLayout(AudioBusLayout outLayout)
    {
        outLayout.Buses[(int)AudioBus.Music].Volume = 0.5f;
        outLayout.Buses[(int)AudioBus.UI].Muted = true;

        outLayout.Buses[(int)AudioBus.Effects].Effects.Add(new AudioBusEffectDesc
        {
            Kind = AudioBusEffectKind.Lowpass,
            FrequencyHz = 2000.0f,
        });
        outLayout.Buses[(int)AudioBus.Effects].Effects.Add(new AudioBusEffectDesc
        {
            Kind = AudioBusEffectKind.Delay,
            DelaySeconds = 0.1f,
            DelayDecay = 0.4f,
        });

        AudioNamedBus drums = new AudioNamedBus { Name = "drums", Parent = "Effects" };
        drums.Settings.Volume = 0.25f;
        drums.Settings.Effects.Add(new AudioBusEffectDesc
        {
            Kind = AudioBusEffectKind.Reverb,
            RoomSize = 0.7f,
            Damping = 0.3f,
            WetLevel = 0.5f,
        });
        outLayout.CustomBuses.Add(drums);

        AudioNamedBus quiet = new AudioNamedBus { Name = "quiet", Parent = "drums" };
        quiet.Settings.Muted = true;
        outLayout.CustomBuses.Add(quiet);
    }

    /// The flattening's SHAPE: four fixed buses, two named ones, and ONE pool of three effects
    /// that both kinds of bus index runs of.
    [Fact]
    public void FlatteningLaysTheLayoutOutFlat()
    {
        AudioBusLayout layout = new AudioBusLayout();
        MakeLayout(layout);

        AudioBusLayoutSource source = new AudioBusLayoutSource();
        AudioBusLayoutSource.FromLayout(layout, source);

        Assert.Equal(AudioBusCount.Count, source.BusVolume.Count);
        Assert.Equal(AudioBusCount.Count, source.BusEffectStart.Count);
        Assert.Equal(2, source.CustomName.Count);
        Assert.Equal(3, source.EffectKind.Count);

        // The Effects bus's run is the first two of the pool, the named bus's the third.
        Assert.Equal(2u, source.BusEffectCount[(int)AudioBus.Effects]);
        Assert.Equal(2u, source.CustomEffectStart[0]);
        Assert.Equal(1u, source.CustomEffectCount[0]);
        Assert.Equal(0u, source.CustomEffectCount[1]);
    }

    [Fact]
    public void TheWireRoundTripsThroughTheSerializer()
    {
        AudioBusLayout original = new AudioBusLayout();
        MakeLayout(original);

        AudioBusLayoutSource source = new AudioBusLayoutSource();
        AudioBusLayoutSource.FromLayout(original, source);

        MemoryStream stream = new MemoryStream();
        {
            ISerializable writable = source;
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            writable.Serialize(writer);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);

        AudioBusLayoutSource restored = new AudioBusLayoutSource();
        {
            ISerializable readable = restored;
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            readable.Serialize(reader);
            Assert.True(reader.IsOk);
        }

        AudioBusLayout rebuilt = new AudioBusLayout();
        restored.FillLayout(rebuilt);

        Assert.True(Near(rebuilt.Buses[(int)AudioBus.Music].Volume, 0.5f));
        Assert.True(rebuilt.Buses[(int)AudioBus.UI].Muted);
        Assert.Equal(2, rebuilt.Buses[(int)AudioBus.Effects].Effects.Count);
        Assert.Equal(AudioBusEffectKind.Lowpass,
            rebuilt.Buses[(int)AudioBus.Effects].Effects[0].Kind);
        Assert.True(Near(rebuilt.Buses[(int)AudioBus.Effects].Effects[0].FrequencyHz, 2000.0f));
        Assert.Equal(AudioBusEffectKind.Delay,
            rebuilt.Buses[(int)AudioBus.Effects].Effects[1].Kind);
        Assert.True(Near(rebuilt.Buses[(int)AudioBus.Effects].Effects[1].DelayDecay, 0.4f));

        Assert.Equal(2, rebuilt.CustomBuses.Count);
        Assert.Equal("drums", rebuilt.CustomBuses[0].Name);
        Assert.Equal("Effects", rebuilt.CustomBuses[0].Parent);
        Assert.True(Near(rebuilt.CustomBuses[0].Settings.Volume, 0.25f));
        Assert.Single(rebuilt.CustomBuses[0].Settings.Effects);
        Assert.Equal(AudioBusEffectKind.Reverb,
            rebuilt.CustomBuses[0].Settings.Effects[0].Kind);
        Assert.True(Near(rebuilt.CustomBuses[0].Settings.Effects[0].RoomSize, 0.7f));
        Assert.Equal("quiet", rebuilt.CustomBuses[1].Name);
        Assert.Equal("drums", rebuilt.CustomBuses[1].Parent);
        Assert.True(rebuilt.CustomBuses[1].Settings.Muted);
        Assert.Empty(rebuilt.CustomBuses[1].Settings.Effects);
    }

    /// A rebuild REPLACES what was there rather than accumulating, since a layout resource is
    /// filled once per load and a reload must not double its buses.
    [Fact]
    public void ARebuildReplacesRatherThanAccumulates()
    {
        AudioBusLayout layout = new AudioBusLayout();
        MakeLayout(layout);

        AudioBusLayoutSource source = new AudioBusLayoutSource();
        AudioBusLayoutSource.FromLayout(layout, source);

        AudioBusLayout rebuilt = new AudioBusLayout();
        source.FillLayout(rebuilt);
        source.FillLayout(rebuilt);

        Assert.Equal(2, rebuilt.CustomBuses.Count);
        Assert.Equal(2, rebuilt.Buses[(int)AudioBus.Effects].Effects.Count);
    }

    /// A run pointing past the pool yields a SHORTER chain rather than a read past the end of the
    /// array: cooked bytes reach the runtime by paths a cook never saw.
    [Fact]
    public void ARunPastThePoolIsClampedRatherThanRead()
    {
        AudioBusLayoutSource source = new AudioBusLayoutSource();
        for (int bus = 0; bus < AudioBusCount.Count; bus++)
        {
            source.BusVolume.Add(1.0f);
            source.BusMuted.Add(false);
            source.BusEffectStart.Add(0);

            // Four effects claimed, with none in the pool at all.
            source.BusEffectCount.Add(4);
        }

        AudioBusLayout rebuilt = new AudioBusLayout();
        source.FillLayout(rebuilt);
        for (int bus = 0; bus < AudioBusCount.Count; bus++)
        {
            Assert.Empty(rebuilt.Buses[bus].Effects);
        }
    }

    /// A record whose parallel arrays disagree in length stops at the SHORTEST of them, which is
    /// the only length every one of them can be read at.
    [Fact]
    public void DisagreeingArraysStopAtTheShortest()
    {
        AudioBusLayoutSource source = new AudioBusLayoutSource();
        source.CustomName.Add("drums");
        source.CustomName.Add("quiet");
        source.CustomParent.Add(string.Empty);
        source.CustomVolume.Add(1.0f);
        source.CustomVolume.Add(1.0f);
        source.CustomMuted.Add(false);
        source.CustomMuted.Add(false);
        source.CustomEffectStart.Add(0);
        source.CustomEffectStart.Add(0);
        source.CustomEffectCount.Add(0);
        source.CustomEffectCount.Add(0);

        AudioBusLayout rebuilt = new AudioBusLayout();
        source.FillLayout(rebuilt);
        Assert.Single(rebuilt.CustomBuses);
        Assert.Equal("drums", rebuilt.CustomBuses[0].Name);
    }
}
