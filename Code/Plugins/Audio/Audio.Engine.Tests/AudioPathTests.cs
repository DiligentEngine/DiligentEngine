using System;
using System.Collections.Generic;
using Diligent.Audio;
using Diligent.Audio.Resource;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Runtime;
using Diligent.VFS;
using Xunit;

using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;

namespace Diligent.Engine.Audio.Tests;

/// Audio named by its content path: a clip's path plays the clip, a cue's resolves one of its
/// clips, and a path that names nothing, or content that is neither, plays nothing.
[Collection("EngineAudio")]
public sealed class AudioPathTests
{
    [Fact]
    public void APathPlaysTheClipOrCueItNamesAndNothingElse()
    {
        const string Root = "scratch_audio_paths";
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            SerializableRegistry serializables = new SerializableRegistry();
            AudioResources.RegisterAll(serializables);
            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database =
                new ContentDatabase(mount, serializers, "asset", serializables);
            using ResourceManager manager = new ResourceManager(database, null);
            AudioResources.AddFactories(manager, new AudioClipFactory(),
                new AudioBusLayoutFactory(), new SoundCueFactory());
            Guid jump = Clip(database, "jump");
            Cue(database, "chime", jump);
            Instance layout = database.RootGroup.CreateInstance("mixer",
                "Diligent.Audio.Resource.AudioBusLayoutSource")!;
            AudioBusLayoutSource record = new AudioBusLayoutSource();
            AudioBusLayoutSource.FromLayout(new AudioBusLayout(), record);
            Assert.True(layout.WriteObject(record).IsOk);

            using SubsystemManager context = new SubsystemManager();
            AudioSubsystem audio = new AudioSubsystem(new AudioEngineSettings
            {
                Headless = true,
                DedupeWindowSeconds = 0.0f,
            });
            _ = context.RegisterSubsystem<AudioSubsystem>(audio);
            context.Startup();

            Assert.True(audio.Engine!.IsValidHandle(audio.PlayOneShotByPath(manager, "jump")));
            Assert.True(audio.Engine.IsValidHandle(audio.PlayCueByPath(manager, "chime")));
            Assert.True(audio.Engine.IsValidHandle(audio.PlayOneShotByPath(manager, "chime")));
            Assert.False(audio.Engine.IsValidHandle(audio.PlayOneShotByPath(manager, "mixer")));
            Assert.False(audio.Engine.IsValidHandle(audio.PlayOneShotByPath(manager, "missing")));
            context.Shutdown();
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    /// A game's run audio reads a clip's length by its id, moves a playing voice's playhead, and
    /// reads it back; a voice that is gone, and an id that names no clip, read as nought.
    [Fact]
    public void RunAudioReadsAClipsLengthAndSeeksAndReadsAVoicesPlayhead()
    {
        const string Root = "scratch_audio_seek";
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            SerializableRegistry serializables = new SerializableRegistry();
            AudioResources.RegisterAll(serializables);
            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database =
                new ContentDatabase(mount, serializers, "asset", serializables);
            using ResourceManager manager = new ResourceManager(database, null);
            AudioResources.AddFactories(manager, new AudioClipFactory(),
                new AudioBusLayoutFactory(), new SoundCueFactory());
            Guid jump = Clip(database, "jump");

            using SubsystemManager context = new SubsystemManager();
            AudioSubsystem audio = new AudioSubsystem(new AudioEngineSettings
            {
                Headless = true,
                DedupeWindowSeconds = 0.0f,
            });
            _ = context.RegisterSubsystem<AudioSubsystem>(audio);
            context.Startup();
            RunAudio run = new RunAudio(audio, () => manager);

            Assert.True(Abs(run.ClipDuration(jump) - 0.1f) < 0.001f);
            Assert.Equal(0.0f, run.ClipDuration(Guid.NewGuid()));
            Assert.Equal(0.0f, run.ClipDuration(Guid.Empty));

            VoiceHandle voice = run.PlayOneShot(jump);
            Assert.True(audio.Engine!.IsValidHandle(voice));
            run.SetVoicePaused(voice, true);
            run.SeekVoice(voice, 0.05f);
            Assert.True(Abs(run.VoicePosition(voice) - 0.05f) < 0.002f, $"at {run.VoicePosition(voice)}");

            run.StopVoice(voice);
            for (int i = 0; i < 4; i++)
            {
                audio.Update(0.1f);
            }

            Assert.Equal(0.0f, run.VoicePosition(voice));
            context.Shutdown();
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    /// A tenth of a second of a tone, as cooked: the record, and the wav beside it.
    private static Guid Clip(ContentDatabase database, string name)
    {
        List<short> samples = [];
        for (int frame = 0; frame < 800; frame++)
        {
            samples.Add((short)(0.5f * Sin(2.0f * 3.14159265f * 440.0f * frame / 8000.0f)
                * 32000.0f));
        }

        List<byte> wav = [];
        _ = AudioCodec.EncodeWav(samples.ToArray(), 1, 8000, wav);
        _ = AudioCodec.Probe(wav.ToArray(), out AudioClipMetadata metadata);
        Instance instance = database.RootGroup.CreateInstance(name,
            "Diligent.Audio.Resource.AudioClipSource")!;
        AudioClipSource record = new AudioClipSource
        {
            Channels = metadata.Channels,
            SampleRate = metadata.SampleRate,
            FrameCount = metadata.FrameCount,
            DurationSeconds = metadata.DurationSeconds,
            ContainerExtension = "wav",
        };
        Assert.True(instance.WriteObject(record).IsOk);
        Assert.True(instance.WriteData("data", wav.ToArray()).IsOk);
        return instance.Id;
    }

    private static void Cue(ContentDatabase database, string name, Guid clip)
    {
        Instance instance = database.RootGroup.CreateInstance(name,
            "Diligent.Audio.Resource.SoundCueSource")!;
        SoundCueSource record = new SoundCueSource
        {
            Mode = (byte)SoundCueMode.Sequential,
            PitchMin = 1.0f,
            PitchMax = 1.0f,
            VolumeMin = 1.0f,
            VolumeMax = 1.0f,
        };
        record.ClipId.Add(clip);
        record.Weight.Add(1.0f);
        Assert.True(instance.WriteObject(record).IsOk);
    }
}
