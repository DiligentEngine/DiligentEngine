using System;
using Diligent.Animation.Resource;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.VFS;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;

namespace Diligent.Animation.Pipeline.Tests;

/// The clip builder's root motion cook: the clip names its root bone, the builder resolves it
/// against the skeleton the clip addresses (read from the SOURCE database, and declared as a read so
/// a changed skeleton re-cooks the clip), bakes the travel and strips it from the cooked pose; the
/// authored clip is untouched.
public sealed class RootMotionBuilderTests
{
    private const string Root = "scratch_anim_root_motion";

    [Fact]
    public void TheBuilderBakesRootMotionFromANamedRootThroughTheClipsSkeleton()
    {
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            AnimationResources.RegisterAll();
            AnimationPipeline.RegisterAll();

            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase db = new ContentDatabase(mount, serializers, "rasset");

            SkeletonAsset skeleton = new SkeletonAsset();
            skeleton.Source.BoneName.Add("root");
            skeleton.Source.BoneName.Add("hips");
            skeleton.Source.ParentIndex.Add(-1);
            skeleton.Source.ParentIndex.Add(0);
            Instance skelInst =
                db.RootGroup.CreateInstance("skel", typeof(SkeletonAsset).FullName!)!;
            Assert.True(skelInst.WriteObject(skeleton).IsOk);

            AnimationClipAsset walk = new AnimationClipAsset
            {
                Skeleton = skelInst.Id,
            };
            walk.Source.Name = "Walk";
            walk.Source.Duration = 1.0f;

            // The hips.
            walk.Source.TrackBone.Add(1);
            walk.Source.TrackKindValue.Add((byte)TrackKind.Position);
            walk.Source.TrackInterp.Add((byte)InterpolationMode.Linear);
            walk.Source.TrackStart.Add(0);
            walk.Source.TrackCount.Add(2);
            walk.Source.KeyTime.Add(0.0f);
            walk.Source.KeyTime.Add(1.0f);
            walk.Source.KeyValue.Add(new Float4(0, 1, 0, 0));
            walk.Source.KeyValue.Add(new Float4(0, 1, 2, 0));
            walk.Source.RootBone = "hips";
            walk.Source.RootHorizontal = true;

            AnimationClipAssetBuilder builder = new AnimationClipAssetBuilder();
            Assert.True(builder.Version >= 2, "every clip re-cooks into the new layout");
            AssetBuildContext context = new AssetBuildContext();
            AssetDependencies deps = new AssetDependencies();
            builder.ScanDependencies(walk, context, deps);
            Assert.Single(deps.Reads);
            Assert.Equal(skelInst.Id, deps.Reads[0]);

            Instance cookedInst =
                db.RootGroup.CreateInstance("cooked", typeof(AnimationClipSource).FullName!)!;
            context.Output = cookedInst;
            context.SourceDatabase = db;
            Assert.True(builder.Build(walk, context).IsOk);
            {
                AnimationClipSource? cooked = cookedInst.ReadObject() as AnimationClipSource;
                Assert.NotNull(cooked);
                Assert.NotEmpty(cooked.RootTimes);
                Assert.True(Abs(cooked.RootPositions[^1].Z - 2.0f) < 1e-4f);
                Assert.True(Abs(cooked.KeyValue[1].Z) < 1e-4f, "the cooked hips walk in place");
            }

            Assert.True(Abs(walk.Source.KeyValue[1].Z - 2.0f) < 1e-4f,
                "the authored clip is untouched");

            // A root the skeleton does not have, or no skeleton at all, fails the cook loudly.
            walk.Source.RootBone = "pelvis";
            Assert.False(builder.Build(walk, context).IsOk);
            walk.Source.RootBone = "hips";
            walk.Skeleton = Guid.Empty;
            Assert.False(builder.Build(walk, context).IsOk);

            // Root motion off: no skeleton needed, the clip cooks as authored.
            walk.Source.RootHorizontal = false;
            Assert.True(builder.Build(walk, context).IsOk);
            AssetDependencies none = new AssetDependencies();
            builder.ScanDependencies(walk, context, none);
            Assert.Empty(none.Reads);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    /// The clip asset's appended fields through text: an asset saved before them reads at their
    /// defaults, and one saved after them reads them back, the rest transform included (a field
    /// written flat would never find its own key, and read as its default silently).
    [Fact]
    public void AClipAssetsAppendedFieldsRoundTripThroughText()
    {
        AnimationPipeline.RegisterAll();
        AnimationClipAsset asset = new AnimationClipAsset
        {
            Skeleton = new Guid("00000011-0000-0000-0000-000000000001"),
            RestPosition = new Float3(1, 2, 3),
            RestRotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.5f),
            RestScale = new Float3(2, 2, 2),
        };
        asset.Source.Name = "Walk";
        asset.Source.RootYaw = true;

        string text;
        {
            XmlSerializer writer = new XmlSerializer();
            ((ISerializable)asset).Serialize(writer);
            text = writer.GetOutput();
        }

        {
            XmlDocument document = new XmlDocument();
            Assert.True(document.Parse(text).IsOk(), text);
            XmlSerializer reader = new XmlSerializer(document);
            AnimationClipAsset back = new AnimationClipAsset();
            ((ISerializable)back).Serialize(reader);
            Assert.True(reader.IsOk);
            Assert.Equal(asset.Skeleton, back.Skeleton);
            Assert.Equal(new Float3(1, 2, 3), back.RestPosition);
            Assert.True(Abs(Dot(back.RestRotation, asset.RestRotation))
                > 1.0f - 1e-5f);
            Assert.Equal(new Float3(2, 2, 2), back.RestScale);
            Assert.True(back.Source.RootYaw);
        }

        // Saved before them: the asset's own appended keys removed.
        int cut = text.IndexOf("name=\"skeleton\"", StringComparison.Ordinal);
        Assert.True(cut > 0, text);

        // The asset is one object in the document's root, its appended keys last: cut them and close
        // both.
        int open = text.LastIndexOf('<', cut);
        string older = string.Concat(text.AsSpan(0, open), "</object></root>");
        XmlDocument olderDocument = new XmlDocument();
        Assert.True(olderDocument.Parse(older).IsOk(), older);
        XmlSerializer olderReader = new XmlSerializer(olderDocument);
        AnimationClipAsset olderBack = new AnimationClipAsset();
        ((ISerializable)olderBack).Serialize(olderReader);
        Assert.True(olderReader.IsOk);
        Assert.Equal(Guid.Empty, olderBack.Skeleton);
        Assert.Equal(new Float3(1, 1, 1), olderBack.RestScale);
        Assert.True(olderBack.Source.RootYaw, "the source before them still reads");
    }
}
