using System;
using System.Text;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.VFS;
using Diligent.Xml.Serialization;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;

namespace Diligent.PropertyAnimation.Pipeline.Tests;

/// A clip asset saved before a track's target had a source (version 0: its targets under
/// `trackComponent`, each a component's name) reads with each target as a component's, and is
/// written back at version 1.
public sealed class LegacyClipTests
{
    private const string Root = "scratch_propanim_v0_db";

    /// The fixture's own instance id, replaced by the test instance's.
    private const string FixtureId = "5cf73e79-76d8-a949-b7e1-3232f491a875";

    /// What the Beef's fixture stores for the asset's type, which the port's own name and hash
    /// replace: the file is the Beef's bytes, kept as they were, and the case adapts the two fields
    /// that name the type rather than editing the fixture.
    private const string BeefTypeName =
        "Sedulous.PropertyAnimation.Pipeline.PropertyAnimationClipAsset";

    private const string BeefTypeId = "<u64 name=\"type\">30049274428650299</u64>";

    [Fact]
    public void AClipSavedBeforeSourcesReadsItsTargetsAsComponentsAndWritesBackAtOne()
    {
        PropertyAnimationPipeline.RegisterAll();
        string text = Fixture("ArrowBobV0.xasset");
        Assert.Contains("trackComponent", text, StringComparison.Ordinal);
        Assert.DoesNotContain("trackSource", text, StringComparison.Ordinal);

        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new XmlSerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(mount, serializers, "xasset");
            Instance? instance = database.RootGroup.CreateInstance("ArrowBob",
                typeof(PropertyAnimationClipAsset).FullName!);
            Assert.NotNull(instance);
            text = text.Replace(FixtureId, instance.Id.ToString(), StringComparison.Ordinal);
            text = text.Replace(BeefTypeName, typeof(PropertyAnimationClipAsset).FullName!,
                StringComparison.Ordinal);
            text = text.Replace(BeefTypeId,
                $"<u64 name=\"type\">{PropertyAnimationClipAsset.TypeId}</u64>",
                StringComparison.Ordinal);

            Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
            _ = stream.Write(Encoding.UTF8.GetBytes(text));
            _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
            StringBuilder reason = new StringBuilder();
            ISerializable? read = instance.ReadObjectFrom(stream, reason);
            PropertyAnimationClipAsset? asset = read as PropertyAnimationClipAsset;
            Assert.NotNull(asset);

            PropertyAnimationClip clip = new PropertyAnimationClip();
            asset.Source.FillClip(clip);
            Assert.Single(clip.Tracks);
            PropertyTrack track = clip.Tracks[0];
            Assert.Equal(PropertyTargetSources.Component, track.Source);
            Assert.Equal("Transform", track.Target);
            Assert.Equal("Position", track.PropertyPath);
            Assert.Equal(TrackValueKind.Float3, track.Kind);
            Assert.True(Abs(track.Channels[1].Evaluate(0.6f) - 7.1f) < 0.001f,
                "the keys read in step");

            // Written now: its own envelope at version 1, and each target with its source.
            Core.IO.MemoryStream written = new Core.IO.MemoryStream();
            {
                XmlSerializerContext context =
                    new XmlSerializerContext(written, SerializeMode.Write);
                asset.Serialize(context.Serializer);
                context.Flush(written);
            }

            string now = Encoding.UTF8.GetString(written.Bytes);
            Assert.Contains("dataVersions", now, StringComparison.Ordinal);
            Assert.Contains("trackSource", now, StringComparison.Ordinal);
            Assert.Contains("trackTarget", now, StringComparison.Ordinal);
            Assert.DoesNotContain("trackComponent", now, StringComparison.Ordinal);
            _ = written.Seek(0, System.IO.SeekOrigin.Begin);
            XmlSerializerContext reading =
                new XmlSerializerContext(written, SerializeMode.Read);
            PropertyAnimationClipAsset back = new PropertyAnimationClipAsset();
            back.Serialize(reading.Serializer);
            Assert.True(reading.Serializer.IsPayloadOk);
            Assert.Single(back.Source.TrackSource);
            Assert.Equal(PropertyTargetSources.Component, back.Source.TrackSource[0]);
            Assert.Equal("Transform", back.Source.TrackTarget[0]);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    /// The fixture beside the suite's assembly, which the build copies there.
    ///
    /// The Beef walked up from the working directory looking for its project folder, because its
    /// runner ran from the workspace root; a C# suite runs from its own output directory, so the
    /// file is simply there.
    private static string Fixture(string name)
    {
        string path = Path.Join(AppContext.BaseDirectory, name);
        Assert.True(FileExists(path), path);
        return System.IO.File.ReadAllText(path);
    }
}
