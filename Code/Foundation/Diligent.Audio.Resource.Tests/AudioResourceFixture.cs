using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;

using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;

namespace Diligent.Audio.Resource.Tests;

/// A scratch mount, a database, and the three factories a cooked audio asset reaches through: the
/// clip's, the layout's and the cue's.
///
/// All three, because the point of a factory is partly the EDGES it records mid build, and a
/// fixture missing the clip factory would test a cue in isolation from what it binds.
///
/// DISPOSABLE where the Beef had a destructor: the scratch directory is removed on the way out,
/// and a finalizer is the wrong place for file work.
public sealed class AudioResourceFixture : IDisposable
{
    public const string ClipTypeName = "Diligent.Audio.Resource.AudioClipSource";
    public const string LayoutTypeName = "Diligent.Audio.Resource.AudioBusLayoutSource";
    public const string CueTypeName = "Diligent.Audio.Resource.SoundCueSource";

    private readonly string m_root;

    public AudioResourceFixture(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        Serializables = new SerializableRegistry();
        AudioResources.RegisterAll(Serializables);

        Mount = new NativeFileSystem(m_root);
        Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Serializers, "asset", Serializables);
        Manager = new ResourceManager(Database, null);

        AudioResources.AddFactories(Manager, Clips, Layouts, Cues);
    }

    public NativeFileSystem Mount { get; }

    public SerializerFactory Serializers { get; }

    public SerializableRegistry Serializables { get; }

    public ContentDatabase Database { get; }

    public ResourceManager Manager { get; }

    public AudioClipFactory Clips { get; } = new AudioClipFactory();

    public AudioBusLayoutFactory Layouts { get; } = new AudioBusLayoutFactory();

    public SoundCueFactory Cues { get; } = new SoundCueFactory();

    /// A real wav of a tone, so a clip the factory builds is one the engine can actually decode
    /// and play.
    public static void MakeWav(List<byte> outBytes, float seconds = 0.1f, uint sampleRate = 8000,
        uint channels = 1)
    {
        List<short> samples = [];
        int frameCount = (int)(seconds * sampleRate);
        for (int frame = 0; frame < frameCount; frame++)
        {
            float t = frame / (float)sampleRate;
            short sample = (short)(0.5f * Sin(2.0f * 3.14159265f * 440.0f * t) * 32000.0f);
            for (uint channel = 0; channel < channels; channel++)
            {
                samples.Add(sample);
            }
        }

        _ = AudioCodec.EncodeWav(samples.ToArray(), channels, sampleRate, outBytes);
    }

    /// Cooks a clip: the record in the envelope, the container bytes in "data" beside it, which is
    /// the shape the factory reads back.
    public Guid CookClip(string name, bool stream = false, bool keepCompressed = false)
    {
        List<byte> wav = [];
        MakeWav(wav);
        _ = AudioCodec.Probe(wav.ToArray(), out AudioClipMetadata metadata);

        Instance instance = Database.RootGroup.CreateInstance(name, ClipTypeName)!;
        AudioClipSource record = new AudioClipSource
        {
            Channels = metadata.Channels,
            SampleRate = metadata.SampleRate,
            FrameCount = metadata.FrameCount,
            DurationSeconds = metadata.DurationSeconds,
            Gain = 0.8f,
            Loop = true,
            LoopStartFrame = 16,
            LoopEndFrame = 64,
            Stream = stream,
            KeepCompressed = keepCompressed,
            ContainerExtension = "wav",
        };
        _ = instance.WriteObject(record);
        _ = instance.WriteData("data", wav.ToArray());
        return instance.Id;
    }

    public Guid CookLayout(string name, AudioBusLayout layout)
    {
        Instance instance = Database.RootGroup.CreateInstance(name, LayoutTypeName)!;
        AudioBusLayoutSource record = new AudioBusLayoutSource();
        AudioBusLayoutSource.FromLayout(layout, record);
        _ = instance.WriteObject(record);
        return instance.Id;
    }

    public Guid CookCue(string name, ReadOnlySpan<Guid> clipIds, ReadOnlySpan<float> weights)
    {
        Instance instance = Database.RootGroup.CreateInstance(name, CueTypeName)!;
        SoundCueSource record = new SoundCueSource
        {
            Mode = (byte)SoundCueMode.Sequential,
            PitchMin = 0.9f,
            PitchMax = 1.1f,
            VolumeMin = 0.8f,
            VolumeMax = 1.0f,
        };
        foreach (Guid id in clipIds)
        {
            record.ClipId.Add(id);
        }

        foreach (float weight in weights)
        {
            record.Weight.Add(weight);
        }

        _ = instance.WriteObject(record);
        return instance.Id;
    }

    public void Dispose() => RemoveDirectoryRecursive(m_root);
}
