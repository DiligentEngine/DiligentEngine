using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.PropertyAnimation.Resource;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;

namespace Diligent.PropertyAnimation.Pipeline.Tests;

/// The authoring to runtime path for a property clip.
public sealed class PropertyAnimationClipAssetTests
{
    private const string Root = "scratch_propanim_pipeline";

    private const string ProductType =
        "Diligent.PropertyAnimation.Resource.PropertyAnimationClipSource";

    /// One position track running from nought to ten over a second: cooked, read back, and SAMPLED,
    /// which is the only thing that proves the keys survived in the right order.
    [Fact]
    public void ACookedClipLoadsBackAndSamples()
    {
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            PropertyAnimationResources.RegisterAll();

            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid id;
            {
                ContentDatabase database = new ContentDatabase(mount, serializers, "rasset");
                Instance? instance = database.RootGroup.CreateInstance("clip", ProductType);
                Assert.NotNull(instance);
                id = instance.Id;

                PropertyAnimationClip clip = new PropertyAnimationClip();
                PropertyTrack track = new PropertyTrack
                {
                    Target = "Transform",
                    PropertyPath = "Position",
                    Kind = TrackValueKind.Float3,
                };
                track.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
                track.Channels[0].AddKey(new CurveKey(1.0f, 10.0f));
                clip.Tracks.Add(track);

                PropertyAnimationClipAsset asset = new PropertyAnimationClipAsset();
                PropertyAnimationClipSource.FromClip(clip, asset.Source);

                PropertyAnimationClipAssetBuilder builder =
                    new PropertyAnimationClipAssetBuilder();
                Assert.Equal(typeof(PropertyAnimationClipAsset), builder.AssetType);
                Assert.Equal(typeof(PropertyAnimationClipSource), builder.ProductType);

                AssetBuildContext context = new AssetBuildContext
                {
                    Output = instance,
                };
                Assert.True(builder.Build(asset, context).IsOk);
            }

            ContentDatabase reopened = new ContentDatabase(mount, serializers, "rasset");
            using ResourceManager manager = new ResourceManager(reopened);
            manager.AddFactory(new PropertyAnimationClipFactory());

            PropertyAnimationClip? clip2 = manager.Bind<PropertyAnimationClip>(id).Get;
            Assert.NotNull(clip2);
            Assert.Single(clip2.Tracks);
            Assert.Equal("Position", clip2.Tracks[0].PropertyPath);
            Assert.True(IsNear(clip2.Tracks[0].Duration, 1.0f));
            Assert.True(IsNear(clip2.Tracks[0].Sample(0.5f).Vector.X, 5.0f));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    /// The asset round trips through a serializer, which is what a save and an undo step are.
    [Fact]
    public void TheAssetRoundTripsThroughASerializer()
    {
        PropertyAnimationClipAsset asset = new PropertyAnimationClipAsset();
        asset.FileName.Set("Clips/pulse.rasset");
        asset.Source.Duration = 2.5f;
        asset.Source.TrackKind.Add((byte)TrackValueKind.Float);
        asset.Source.TrackTarget.Add("Light");
        asset.Source.TrackPath.Add("Intensity");

        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            ((ISerializable)asset).Serialize(writer);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);

        PropertyAnimationClipAsset restored = new PropertyAnimationClipAsset();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            ((ISerializable)restored).Serialize(reader);
        }

        Assert.Equal("Clips/pulse.rasset", restored.FileName.Value);
        Assert.True(IsNear(restored.Source.Duration, 2.5f));
        Assert.Single(restored.Source.TrackPath);
        Assert.Equal("Intensity", restored.Source.TrackPath[0]);
    }

    private static bool IsNear(float a, float b, float tolerance = 0.001f) =>
        Abs(a - b) <= tolerance;
}
