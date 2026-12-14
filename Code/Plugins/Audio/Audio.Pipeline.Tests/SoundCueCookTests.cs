using System;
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
using static Diligent.Core.Math;

namespace Diligent.Audio.Pipeline.Tests;

/// A sound cue: authored slots into weighted variants that resolve their clips.
public sealed class SoundCueCookTests
{
    private const string Root = "scratch_audio_cue";
    private const string ClipType = "Diligent.Audio.Resource.AudioClipSource";
    private const string CueType = "Diligent.Audio.Resource.SoundCueSource";

    /// Sparse slots FOLD DOWN into variants, a slot weighted to nothing is dropped, and a reversed
    /// pitch range is put back in order rather than sampled backwards.
    [Fact]
    public void SlotsCookIntoWeightedVariantsThatResolveTheirClips()
    {
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            AudioPipeline.RegisterAll();
            AudioResources.RegisterAll();

            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(mount, serializers, "rasset");

            // Two cooked clips for the cue to draw from.
            List<byte> wav = [];
            WavFixture.ToneWav(0.1f, wav);
            List<Guid> clipIds = [];
            for (int i = 0; i < 2; i++)
            {
                Instance? instance = database.RootGroup.CreateInstance($"clip{i}", ClipType);
                Assert.NotNull(instance);

                AudioClipSource record = new AudioClipSource
                {
                    Channels = 1,
                    SampleRate = 8000,
                    DurationSeconds = 0.1f,
                    ContainerExtension = "wav",
                };
                Assert.True(instance.WriteObject(record).IsOk);
                Assert.True(instance.WriteData("data", CollectionsMarshal.AsSpan(wav)).IsOk);
                clipIds.Add(instance.Id);
            }

            SoundCueAsset asset = new SoundCueAsset();
            asset.Slots[0].ClipId = clipIds[0];
            asset.Slots[0].Weight = 2.0f;

            // A gap before it, which folds away.
            asset.Slots[3].ClipId = clipIds[1];
            asset.Slots[3].Weight = 1.0f;
            asset.Slots[5].ClipId = clipIds[1];

            // Weighted out, so never picked and never kept.
            asset.Slots[5].Weight = 0.0f;
            asset.PitchMin = 1.2f;

            // Reversed, so the builder puts it back in order.
            asset.PitchMax = 0.8f;

            Instance? cueInstance = database.RootGroup.CreateInstance("cue", CueType);
            Assert.NotNull(cueInstance);

            AssetBuildContext context = new AssetBuildContext
            {
                Output = cueInstance,
                Database = database,
            };
            Assert.True(new SoundCueAssetBuilder().Build(asset, context).IsOk);

            using ResourceManager manager = new ResourceManager(database);
            manager.AddFactory(new AudioClipFactory());
            manager.AddFactory(new SoundCueFactory());

            SoundCue? cue = manager.Bind<SoundCue>(cueInstance.Id).Get;
            Assert.NotNull(cue);
            Assert.Equal(2, cue.Variants.Count);
            Assert.True(IsNear(cue.Variants[0].Weight, 2.0f));
            Assert.NotNull(cue.Variants[0].Clip);
            Assert.Equal(8000u, cue.Variants[0].Clip!.SampleRate);
            Assert.NotNull(cue.Variants[1].Clip);
            Assert.True(IsNear(cue.PitchMin, 0.8f));
            Assert.True(IsNear(cue.PitchMax, 1.2f));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    [Fact]
    public void ACueWithNoClipInAnySlotIsWarnedOfAndOneWithAClipIsNot()
    {
        SoundCueAssetBuilder builder = new SoundCueAssetBuilder();
        List<string> warnings = [];

        SoundCueAsset empty = new SoundCueAsset();
        builder.Warnings(empty, warnings);
        Assert.Single(warnings);
        Assert.Contains("no clip", warnings[0], StringComparison.Ordinal);
        warnings.Clear();

        // A clip in the last slot is enough.
        SoundCueAsset filled = new SoundCueAsset();
        filled.Slots[SoundCueAsset.SlotCount - 1].ClipId = Guid.NewGuid();
        builder.Warnings(filled, warnings);
        Assert.Empty(warnings);
    }

    private static bool IsNear(float a, float b, float tolerance = 0.001f) =>
        Abs(a - b) <= tolerance;
}
