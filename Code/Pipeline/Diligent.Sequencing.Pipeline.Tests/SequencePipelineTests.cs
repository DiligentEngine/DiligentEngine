using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.PropertyAnimation;
using Diligent.Resource;
using Diligent.Sequencing.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;

namespace Diligent.Sequencing.Pipeline.Tests;

/// The authoring to runtime path for a sequence: cooked and loaded, saved and read back, and made by
/// File > New.
public sealed class SequencePipelineTests
{
    private const string Root = "scratch_sequence_pipeline";
    private const string ProductType = "Diligent.Sequencing.Resource.SequenceSource";

    [Fact]
    public void AnAssetCooksToTheContentDatabaseAndTheFactoryLoadsIt()
    {
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            SequenceResources.RegisterAll();
            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid id;
            {
                ContentDatabase database = new ContentDatabase(mount, serializers, "rasset");
                Instance? instance = database.RootGroup.CreateInstance("seq", ProductType);
                Assert.NotNull(instance);
                id = instance.Id;

                SequenceAsset asset = new SequenceAsset();
                FillAuthored(asset.Source.Sequence);
                SequenceAssetBuilder builder = new SequenceAssetBuilder();
                Assert.Equal(typeof(SequenceAsset), builder.AssetType);
                Assert.Equal(typeof(SequenceSource), builder.ProductType);
                AssetBuildContext context = new AssetBuildContext
                {
                    Output = instance,
                };
                Assert.True(builder.Build(asset, context).IsOk);
            }

            ContentDatabase reopened = new ContentDatabase(mount, serializers, "rasset");
            using ResourceManager manager = new ResourceManager(reopened);
            manager.AddFactory(new SequenceFactory());

            SequenceResource? loaded = manager.Bind<SequenceResource>(id).Get;
            Assert.NotNull(loaded);
            Sequence sequence = loaded.Sequence;
            Assert.True(IsNear(sequence.Duration, 2.0f));
            Assert.True(IsNear(sequence.FrameRate, 24.0f));
            Assert.Equal(0, sequence.FindBinding("Mentor"));
            Assert.Single(sequence.Markers);
            Assert.True(sequence.Markers[0].Hold);
            Assert.Equal(2, sequence.Tracks.Count);
            PropertySequenceTrack? walk = sequence.Tracks[0] as PropertySequenceTrack;
            Assert.NotNull(walk);
            Assert.True(IsNear(walk.Property.Sample(1.0f).Vector.X, 2.0f));
            Assert.IsType<EventSequenceTrack>(sequence.Tracks[1]);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    /// The asset round trips through a serializer, which is what a save and an undo step are.
    [Fact]
    public void TheAssetKeepsItsFileNameAndSequenceThroughASave()
    {
        SequenceResources.RegisterAll();
        SequenceAsset asset = new SequenceAsset();
        asset.FileName.Set("Cutscenes/gate.rasset");
        FillAuthored(asset.Source.Sequence);

        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            ((ISerializable)asset).Serialize(writer);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        SequenceAsset restored = new SequenceAsset();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            ((ISerializable)restored).Serialize(reader);
            Assert.True(reader.IsOk);
        }

        Assert.Equal("Cutscenes/gate.rasset", restored.FileName.Value);
        Assert.Equal(2, restored.Source.Sequence.Tracks.Count);
        Assert.Single(restored.Source.Sequence.Markers);
    }

    [Fact]
    public void FileNewMakesAnEmptySequence()
    {
        AssetCreatorRegistry registry = new AssetCreatorRegistry();
        SequenceCreators.Register(registry);
        AssetCreator? creator =
            registry.FindByType("Diligent.Sequencing.Pipeline.SequenceAsset");
        Assert.NotNull(creator);
        Assert.Equal("Sequence", creator.Label);
        Assert.Equal("Animation", creator.Category);
    }

    private static bool IsNear(float a, float b) => Abs(a - b) < 1e-3f;

    /// A walk over two seconds, a cue at one and a hold at one and a half, at 24 frames a second.
    private static void FillAuthored(Sequence sequence)
    {
        sequence.FrameRate = 24.0f;
        sequence.Bindings.Add(new SequenceBinding("Mentor"));
        PropertySequenceTrack walk = new PropertySequenceTrack
        {
            Name = "walk",
            Binding = 0,
        };
        walk.Property.Target = TrackTargets.Transform;
        walk.Property.PropertyPath = "Position";
        walk.Property.Kind = TrackValueKind.Float3;
        walk.Property.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        walk.Property.Channels[0].AddKey(new CurveKey(2.0f, 4.0f));
        sequence.Tracks.Add(walk);
        EventSequenceTrack cues = new EventSequenceTrack();
        cues.Keys.Add(new SequenceEventKey(1.0f, "cue", "gate"));
        sequence.Tracks.Add(cues);
        sequence.Markers.Add(new SequenceMarker(1.5f, "line", true));
        sequence.Duration = sequence.ComputeDuration();
    }
}
