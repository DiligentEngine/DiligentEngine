using System;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.VFS;
using Diligent.VG.Resource;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.IO.Path;

namespace Diligent.VG.Pipeline.Tests;

/// Vector images, source side: a linked `.svg` cooks when the engine reads it and fails when not,
/// the product binds through VG.Resource's factory, the importer takes `.svg`, and another cook
/// reads the image from its product or from its source.
public sealed class VGPipelineTests
{
    private const string ProductType = "Diligent.VG.Resource.VectorImageResource";
    private const string AssetType = "Diligent.VG.Pipeline.VectorImageAsset";

    private const string HeartSvg =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\">" +
        "<path d=\"M12 21 L3 12 A5 5 0 0 1 12 5 A5 5 0 0 1 21 12 Z\" fill=\"#E53935\"/></svg>";

    [Fact]
    public void AVectorImageCooksWhenItIsAnSvgTheEngineReadsAndFailsWhenNot()
    {
        using Bed bed = new Bed();
        Instance heart = bed.Database.RootGroup.CreateInstance("heart", ProductType)!;
        Assert.True(bed.Cook("heart.svg", heart).IsOk);
        Assert.False(bed.Cook("broken.svg",
            bed.Database.RootGroup.CreateInstance("broken", ProductType)!).IsOk);
        Assert.False(bed.Cook(string.Empty,
            bed.Database.RootGroup.CreateInstance("unlinked", ProductType)!).IsOk);

        using ResourceManager manager = new ResourceManager(bed.Database);
        manager.AddFactory(new VectorImageFactory());
        VectorImage? image = manager.Bind<VectorImage>(heart.Id).Get;
        Assert.NotNull(image);
        Assert.Equal(HeartSvg, image.Svg);
    }

    [Fact]
    public void TheImporterTakesAnSvgAndOnlyThat()
    {
        VectorImageFileImporter importer = new VectorImageFileImporter();
        Assert.True(importer.Accepts("svg"));
        Assert.False(importer.Accepts("sss"));
        Assert.False(importer.Accepts("png"));
    }

    [Fact]
    public void AnotherCookReadsAVectorImageFromItsProductOrFromItsSourceBeforeItIsCooked()
    {
        using Bed bed = new Bed();

        // Cooked: the product's text.
        Instance cooked = bed.Database.RootGroup.CreateInstance("heart", ProductType)!;
        Assert.True(bed.Cook("heart.svg", cooked).IsOk);
        bed.Context.Output = null;
        bed.Context.Database = bed.Database;
        Result<string> svg = VGPipeline.ReadVectorImage(bed.Context, cooked.Id);
        Assert.True(svg.IsOk);
        Assert.Equal(HeartSvg, svg.Value);

        // Not cooked yet: the asset, read through its linked file.
        Instance source = bed.Database.RootGroup.CreateInstance("heart-source", AssetType)!;
        VectorImageAsset asset = new VectorImageAsset();
        asset.FileName.Set("heart.svg");
        Assert.True(source.WriteObject(asset).IsOk);
        svg = VGPipeline.ReadVectorImage(bed.Context, source.Id);
        Assert.True(svg.IsOk);
        Assert.Equal(HeartSvg, svg.Value);

        Guid unknown = Guid.Parse("0b7e2f6a-1c3d-4e5f-8a9b-0c1d2e3f4a5b");
        Result<string> missing = VGPipeline.ReadVectorImage(bed.Context, unknown);
        Assert.False(missing.IsOk);
        Assert.Equal(ErrorCode.NotFound, missing.Error);
    }

    /// A sources tree holding the heart and a file that is no SVG, and an output database.
    private sealed class Bed : IDisposable
    {
        private const string SourcesRoot = "scratch_vgpipe_src";
        private const string DatabaseRoot = "scratch_vgpipe_db";

        public Bed()
        {
            VGResources.RegisterAll();
            VGPipeline.RegisterAll();
            _ = RemoveDirectoryRecursive(SourcesRoot);
            _ = RemoveDirectoryRecursive(DatabaseRoot);
            _ = CreateDirectory(SourcesRoot);
            _ = CreateDirectory(DatabaseRoot);
            Write("heart.svg", HeartSvg);
            Write("broken.svg", "<html>not a vector image</html>");

            Sources = new NativeFileSystem(SourcesRoot);
            Mount = new NativeFileSystem(DatabaseRoot);
            Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
            Database = new ContentDatabase(Mount, Serializers, "rasset");
            Context.Sources = Sources;
        }

        public NativeFileSystem Sources { get; }

        public NativeFileSystem Mount { get; }

        public SerializerFactory Serializers { get; }

        public ContentDatabase Database { get; }

        public AssetBuildContext Context { get; } = new AssetBuildContext();

        public Result Cook(string fileName, Instance output)
        {
            VectorImageAsset asset = new VectorImageAsset();
            if (fileName.Length > 0)
            {
                asset.FileName.Set(fileName);
            }

            Context.Output = output;
            return new VectorImageAssetBuilder().Build(asset, Context);
        }

        public void Dispose()
        {
            _ = RemoveDirectoryRecursive(SourcesRoot);
            _ = RemoveDirectoryRecursive(DatabaseRoot);
        }

        private static void Write(string fileName, string text) =>
            _ = WriteFile(Join(SourcesRoot, fileName), Encoding.UTF8.GetBytes(text));
    }
}
