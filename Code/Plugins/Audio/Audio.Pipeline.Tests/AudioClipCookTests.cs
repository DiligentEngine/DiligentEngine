using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Audio.Resource;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.IO.Path;
using static Diligent.Core.Math;

namespace Diligent.Audio.Pipeline.Tests;

/// The clip cook: a container file through the builder into something the mixer can play.
public sealed class AudioClipCookTests
{
    private const string SourceRoot = "scratch_audio_pipeline_src";
    private const string CookedRoot = "scratch_audio_pipeline_out";
    private const string ProductType = "Diligent.Audio.Resource.AudioClipSource";

    /// Long OR large sources stream by default.
    ///
    /// Either alone is enough: a long quiet track and a short dense one both cost more to hold
    /// resident than to read as they play.
    [Fact]
    public void TheStreamDefaultCatchesLongOrLargeSources()
    {
        Assert.False(AudioImportHeuristics.ShouldStreamByDefault(1.0f, 100 * 1024));
        Assert.True(AudioImportHeuristics.ShouldStreamByDefault(11.0f, 100 * 1024));
        Assert.True(AudioImportHeuristics.ShouldStreamByDefault(1.0f, 3 * 1024 * 1024));

        // Exactly at the line is NOT over it.
        Assert.False(AudioImportHeuristics.ShouldStreamByDefault(10.0f, 2 * 1024 * 1024));
    }

    /// The sampler chunk's loop points are read when present, and nothing is invented when they are
    /// not.
    [Fact]
    public void TheSamplerChunksLoopPointsParse()
    {
        List<byte> wav = [];
        WavFixture.ToneWav(0.2f, wav);
        Assert.False(AudioImportHeuristics.ParseWavSampleLoop(CollectionsMarshal.AsSpan(wav),
            out _, out _));

        WavFixture.AppendSampleLoop(wav, 100, 1500);
        Assert.True(AudioImportHeuristics.ParseWavSampleLoop(CollectionsMarshal.AsSpan(wav),
            out ulong start, out ulong end));
        Assert.Equal(100ul, start);
        Assert.Equal(1500ul, end);

        List<byte> garbage = [];
        for (int i = 0; i < 128; i++)
        {
            garbage.Add((byte)i);
        }

        Assert.False(AudioImportHeuristics.ParseWavSampleLoop(
            CollectionsMarshal.AsSpan(garbage), out _, out _));
    }

    /// The cook writes the CONTAINER BYTES through untouched.
    ///
    /// No decoded sidecar: the codec is in the runtime anyway, and a decoded copy beside the
    /// container would double what ships to store what can be recomputed.
    [Fact]
    public void TheCookKeepsTheOriginalContainerBytes()
    {
        MakeRoots();
        try
        {
            List<byte> wav = [];
            WavFixture.ToneWav(0.25f, wav, 8000, 2);
            WriteSource("tone.wav", wav);

            NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase cookedDb = new ContentDatabase(cookedMount, serializers, "rasset");

            AudioClipAsset asset = new AudioClipAsset
            {
                Gain = 0.8f,
                Loop = true,
                LoopStartFrame = 10,
                LoopEndFrame = 900,
            };
            asset.FileName.Set("tone.wav");

            Instance? instance = cookedDb.RootGroup.CreateInstance("cooked", ProductType);
            Assert.NotNull(instance);

            AssetBuildContext context = new AssetBuildContext
            {
                Sources = sourceMount,
                Output = instance,
            };
            Assert.True(new AudioClipAssetBuilder().Build(asset, context).IsOk);

            using ResourceManager manager = new ResourceManager(cookedDb);
            manager.AddFactory(new AudioClipFactory());

            AudioClip? clip = manager.Bind<AudioClip>(instance.Id).Get;
            Assert.NotNull(clip);
            Assert.Equal(2u, clip.Channels);
            Assert.Equal(8000u, clip.SampleRate);
            Assert.True(IsNear(clip.DurationSeconds, 0.25f));
            Assert.True(IsNear(clip.Gain, 0.8f));
            Assert.True(clip.Loop);
            Assert.Equal(10ul, clip.LoopStartFrame);
            Assert.Equal(900ul, clip.LoopEndFrame);
            Assert.False(clip.Stream);

            Assert.Equal(wav.Count, clip.EncodedData.Count);
            for (int i = 0; i < wav.Count; i++)
            {
                Assert.Equal(wav[i], clip.EncodedData[i]);
            }
        }
        finally
        {
            RemoveRoots();
        }
    }

    /// A source the codec cannot read FAILS the cook rather than shipping an empty clip that plays
    /// silence with nothing said about why.
    [Fact]
    public void AnUndecodableSourceFailsTheCook()
    {
        MakeRoots();
        try
        {
            List<byte> garbage = [];
            for (int i = 0; i < 256; i++)
            {
                garbage.Add((byte)i);
            }

            WriteSource("tone.wav", garbage);

            NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase cookedDb = new ContentDatabase(cookedMount, serializers, "rasset");

            AudioClipAsset asset = new AudioClipAsset();
            asset.FileName.Set("tone.wav");

            Instance? instance = cookedDb.RootGroup.CreateInstance("cooked", ProductType);
            Assert.NotNull(instance);

            AssetBuildContext context = new AssetBuildContext
            {
                Sources = sourceMount,
                Output = instance,
            };
            Assert.False(new AudioClipAssetBuilder().Build(asset, context).IsOk);
        }
        finally
        {
            RemoveRoots();
        }
    }

    /// The DESTRUCTIVE options: a downmix to one channel, a trimmed silent tail, and a peak lifted
    /// to just under full scale.
    ///
    /// Destructive because they rewrite the container rather than annotate it, which is the point:
    /// the cooked clip is what ships, and a quiet stereo file with a long silent tail costs both
    /// channels and the silence at runtime.
    [Fact]
    public void TheDestructiveOptionsRewriteTheClip()
    {
        MakeRoots();
        try
        {
            // A quiet stereo tone with half a second of silence after it.
            List<short> samples = [];
            WavFixture.Tone(0.25f, 8000, 2, samples, 0.1f);
            ulong toneFrames = (ulong)(samples.Count / 2);
            for (int i = 0; i < 8000 / 2 * 2; i++)
            {
                samples.Add(0);
            }

            List<byte> wav = [];
            Assert.True(AudioCodec.EncodeWav(CollectionsMarshal.AsSpan(samples), 2, 8000, wav));
            WriteSource("tone.wav", wav);

            NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase cookedDb = new ContentDatabase(cookedMount, serializers, "rasset");

            AudioClipAsset asset = new AudioClipAsset
            {
                ForceMono = true,
                TrimTrailingSilence = true,
                Normalize = true,
            };
            asset.FileName.Set("tone.wav");

            Instance? instance = cookedDb.RootGroup.CreateInstance("cooked", ProductType);
            Assert.NotNull(instance);

            AssetBuildContext context = new AssetBuildContext
            {
                Sources = sourceMount,
                Output = instance,
            };
            Assert.True(new AudioClipAssetBuilder().Build(asset, context).IsOk);

            using ResourceManager manager = new ResourceManager(cookedDb);
            manager.AddFactory(new AudioClipFactory());

            AudioClip? clip = manager.Bind<AudioClip>(instance.Id).Get;
            Assert.NotNull(clip);

            // Downmixed.
            Assert.Equal(1u, clip.Channels);

            // The tone itself is kept, the silence is not.
            Assert.True(clip.FrameCount >= toneFrames);
            Assert.True(clip.FrameCount < (toneFrames + 4000));

            List<short> cooked = [];
            Assert.True(AudioCodec.DecodeToPcm16(CollectionsMarshal.AsSpan(clip.EncodedData), 0,
                cooked, out _));
            int peak = 0;
            foreach (short sample in cooked)
            {
                int magnitude = (sample < 0) ? -sample : sample;
                if (magnitude > peak)
                {
                    peak = magnitude;
                }
            }

            // Lifted from about 3200.
            Assert.True(peak > 27000, $"peak was {peak}");
        }
        finally
        {
            RemoveRoots();
        }
    }

    private static bool IsNear(float a, float b, float tolerance = 0.01f) =>
        Abs(a - b) <= tolerance;

    private static void MakeRoots()
    {
        foreach (string root in new[] { SourceRoot, CookedRoot })
        {
            _ = RemoveDirectoryRecursive(root);
            _ = CreateDirectory(root);
        }

        AudioPipeline.RegisterAll();
        AudioResources.RegisterAll();
    }

    private static void RemoveRoots()
    {
        _ = RemoveDirectoryRecursive(SourceRoot);
        _ = RemoveDirectoryRecursive(CookedRoot);
    }

    private static void WriteSource(string name, List<byte> bytes) =>
        Assert.True(WriteFile(Join(SourceRoot, name), CollectionsMarshal.AsSpan(bytes)).IsOk);
}
