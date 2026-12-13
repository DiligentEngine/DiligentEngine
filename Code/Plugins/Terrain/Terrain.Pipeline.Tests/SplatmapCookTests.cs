using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using CorePath = Diligent.Core.IO.Path;

namespace Terrain.Tests;

/// The splatmap cook: a painted raster through the builder and back.
///
/// The product is written into the SAME instance the source sidecars live on, so a cooked
/// splatmap's identity is its source's. Everything the terrain resolves rests on that: it
/// names the splatmap by one id and expects the cooked raster to answer to it.
public class SplatmapCookTests
{
    private const string ProductType = "Terrain.SplatWeightsSource";

    /// Both rasters survive: the weights AND the slot indices, which together are what a top of
    /// the stack model means. Restoring one without the other would place every weight on the
    /// wrong layer.
    [Fact]
    public void BothRastersCookAndRestoreIdentically()
    {
        using Roots roots = new Roots("scratch_terrain_splat");

        SplatWeights authored = new SplatWeights(16, 16);
        _ = SplatBrush.Paint(authored, 0.5f, 0.5f, 0.3f, 0.3f, 5, 1.0f);
        Assert.True(authored.WeightOfLayer(8, 8, 5) > 0);

        Guid splatId;
        {
            ContentDatabase database = roots.NewDatabase();
            Instance? instance = database.RootGroup.CreateInstance("splat", ProductType);
            Assert.NotNull(instance);
            splatId = instance.Id;

            Assert.True(instance.WriteData(SplatWeightsSource.WeightStream,
                SplatWeightsSource.WeightBlob(authored)).IsOk);
            Assert.True(instance.WriteData(SplatWeightsSource.IndexStream,
                SplatWeightsSource.IndexBlob(authored)).IsOk);

            SplatmapAsset asset = new SplatmapAsset { Width = 16, Height = 16 };

            AssetBuildContext context = new AssetBuildContext
            {
                Sources = roots.SourceMount,
                Source = instance,

                // Cooked in place: the product's id IS the source's.
                Output = instance,
            };

            Assert.True(new SplatmapAssetBuilder().Build(asset, context).IsOk);
        }

        using ResourceManager manager = roots.NewManager();

        // By the SOURCE id.
        SplatWeights? loaded = manager.Bind<SplatWeights>(splatId).Get;
        Assert.NotNull(loaded);
        Assert.Equal(16, loaded.Width);
        Assert.Equal(16, loaded.Height);
        Assert.Equal(authored.WeightOfLayer(8, 8, 5), loaded.WeightOfLayer(8, 8, 5));
        Assert.Equal(authored.SlotIndex(8, 8, 0), loaded.SlotIndex(8, 8, 0));
        Assert.Equal(255, loaded.BaseWeight(0, 0));
    }

    /// NO sidecars cook an all zero raster, which reads as pure base everywhere.
    ///
    /// Zero rather than seeded: seeding layer nought would paint a terrain the author never
    /// painted, and a blank splatmap has to mean blank.
    [Fact]
    public void NoSidecarsCookPureBase()
    {
        using Roots roots = new Roots("scratch_terrain_splat_bare");

        Guid splatId;
        {
            ContentDatabase database = roots.NewDatabase();
            Instance? instance = database.RootGroup.CreateInstance("splat", ProductType);
            Assert.NotNull(instance);
            splatId = instance.Id;

            SplatmapAsset asset = new SplatmapAsset { Width = 8, Height = 8 };

            AssetBuildContext context = new AssetBuildContext
            {
                Sources = roots.SourceMount,
                Source = instance,
                Output = instance,
            };

            Assert.True(new SplatmapAssetBuilder().Build(asset, context).IsOk);
        }

        using ResourceManager manager = roots.NewManager();
        SplatWeights? loaded = manager.Bind<SplatWeights>(splatId).Get;
        Assert.NotNull(loaded);
        Assert.Equal(8, loaded.Width);
        Assert.Equal(255, loaded.BaseWeight(4, 4));
        Assert.Equal(0, loaded.SlotWeight(4, 4, 0));
    }

    /// A source carrying only the WEIGHTS is broken, and the cook refuses it rather than
    /// guessing a layout: a guess would place real weights on arbitrary layers.
    [Fact]
    public void AWeightsOnlySidecarFailsTheCook()
    {
        using Roots roots = new Roots("scratch_terrain_splat_half");

        ContentDatabase database = roots.NewDatabase();
        Instance? instance = database.RootGroup.CreateInstance("splat", ProductType);
        Assert.NotNull(instance);

        byte[] weights = new byte[8 * 8 * 4];
        weights.AsSpan().Fill(100);
        Assert.True(instance.WriteData(SplatWeightsSource.WeightStream, weights).IsOk);

        SplatmapAsset asset = new SplatmapAsset { Width = 8, Height = 8 };

        AssetBuildContext context = new AssetBuildContext
        {
            Sources = roots.SourceMount,
            Source = instance,
            Output = instance,
        };

        Assert.True(new SplatmapAssetBuilder().Build(asset, context).IsError);
    }

    /// An imported image is a FIXED layer raster: red is the base's share and the other three
    /// channels are palette nought to two, converted into the top of the stack form.
    [Fact]
    public void AnImportedImageDecodesAsAFixedLayerRaster()
    {
        using Roots roots = new Roots("scratch_terrain_splat_image");

        Image authored = new Image(4, 2, PixelFormat.RGBA8);
        Span<byte> pixels = authored.PixelData;
        for (int t = 0; t < 8; t++)
        {
            // Half base, half palette nought.
            pixels[(t * 4) + 0] = 128;
            pixels[(t * 4) + 1] = 127;
            pixels[(t * 4) + 2] = 0;
            pixels[(t * 4) + 3] = 0;
        }

        Assert.True(ImageIO.SaveImage(authored, CorePath.Join(roots.SourceRoot, "splat.png"),
            ImageFileFormat.PNG).IsOk);

        Guid splatId;
        {
            ContentDatabase database = roots.NewDatabase();
            Instance? instance = database.RootGroup.CreateInstance("s", ProductType);
            Assert.NotNull(instance);
            splatId = instance.Id;

            SplatmapAsset asset = new SplatmapAsset();
            asset.FileName.Set("splat.png");

            AssetBuildContext context = new AssetBuildContext
            {
                Sources = roots.SourceMount,
                Output = instance,
            };

            Assert.True(new SplatmapAssetBuilder().Build(asset, context).IsOk);
        }

        using ResourceManager manager = roots.NewManager();
        SplatWeights? loaded = manager.Bind<SplatWeights>(splatId).Get;
        Assert.NotNull(loaded);

        // The image's NATIVE size, with no resampling.
        Assert.Equal(4, loaded.Width);
        Assert.Equal(2, loaded.Height);
        Assert.True(loaded.WeightOfLayer(1, 1, 0) >= 126);
        Assert.True(loaded.WeightOfLayer(1, 1, 0) <= 128);
        Assert.True(loaded.BaseWeight(1, 1) >= 126);
        Assert.True(loaded.BaseWeight(1, 1) <= 129);
    }

    /// The cook STAMPS the product with the builder's product type, so it has to be the stored
    /// record rather than the runtime object: naming the runtime one makes the read build a
    /// type the factory cannot use, and the resource never binds.
    [Fact]
    public void TheProductTypesAreTheStoredRecords()
    {
        Assert.Equal(typeof(TerrainSource), new TerrainAssetBuilder().ProductType);
        Assert.Equal(typeof(SplatWeightsSource), new SplatmapAssetBuilder().ProductType);
    }

    /// A scratch product root and a source root, and the database and manager over them. Each
    /// case takes its own pair, since xunit runs cases in parallel.
    private sealed class Roots : IDisposable
    {
        private readonly string m_root;

        internal Roots(string name)
        {
            m_root = name;
            SourceRoot = name + "_src";
            foreach (string root in new[] { m_root, SourceRoot })
            {
                _ = RemoveDirectoryRecursive(root);
                _ = CreateDirectory(root);
            }

            TerrainPipeline.RegisterAll();
            TerrainResources.RegisterAll();

            Mount = new NativeFileSystem(m_root);
            SourceMount = new NativeFileSystem(SourceRoot);
            Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        }

        internal string SourceRoot { get; }

        internal NativeFileSystem Mount { get; }

        internal NativeFileSystem SourceMount { get; }

        internal SerializerFactory Serializers { get; }

        internal ContentDatabase NewDatabase() =>
            new ContentDatabase(Mount, Serializers, "rasset");

        internal ResourceManager NewManager()
        {
            ResourceManager manager = new ResourceManager(NewDatabase());
            manager.AddFactory(new SplatWeightsFactory());
            return manager;
        }

        public void Dispose()
        {
            RemoveDirectoryRecursive(m_root);
            RemoveDirectoryRecursive(SourceRoot);
        }
    }
}
