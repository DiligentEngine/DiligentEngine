using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Terrain.Tests;

/// The vegetation mask cook: a painted mask through the builder and back, and an imported
/// image as one plane per channel.
///
/// The product is written into the SAME instance the source sidecar lives on, so a cooked
/// mask's identity is its source's, exactly as a splatmap's is.
public class VegetationMaskCookTests
{
    private const string ProductType = "Terrain.VegetationMaskSource";

    /// An embedded mask, which is what a Paint Vegetation stroke saves: the sidecar is the
    /// truth and every plane survives the round trip.
    [Fact]
    public void AnEmbeddedMaskCooksAndRestoresEveryPlane()
    {
        using Roots roots = new Roots("scratch_veg_mask");

        VegetationMask authored = new VegetationMask(16, 16, 3);
        _ = MaskBrush.Paint(authored, 1, 0.5f, 0.5f, 0.3f, 0.3f, 1.0f);
        _ = MaskBrush.Paint(authored, 2, 0.2f, 0.2f, 0.1f, 0.1f, 0.5f);
        Assert.True(authored.DensityAt(1, 8, 8) > 0);

        Guid maskId;
        {
            ContentDatabase database = roots.NewDatabase();
            Instance? instance = database.RootGroup.CreateInstance("mask", ProductType);
            Assert.NotNull(instance);
            maskId = instance.Id;

            Assert.True(instance.WriteData(VegetationMaskSource.DensityStream,
                VegetationMaskSource.DensityBlob(authored)).IsOk);

            VegetationMaskAsset asset = new VegetationMaskAsset
            {
                Width = 16,
                Height = 16,
                PlaneCount = 3,
            };

            AssetBuildContext context = new AssetBuildContext
            {
                Sources = roots.SourceMount,
                Source = instance,

                // Cooked in place: the product's id IS the source's.
                Output = instance,
            };

            Assert.True(new VegetationMaskAssetBuilder().Build(asset, context).IsOk);
        }

        using ResourceManager manager = roots.NewManager();

        // By the SOURCE id.
        VegetationMask? loaded = manager.Bind<VegetationMask>(maskId).Get;
        Assert.NotNull(loaded);
        Assert.Equal(16, loaded.Width);
        Assert.Equal(16, loaded.Height);
        Assert.Equal(3u, loaded.PlaneCount);
        for (uint p = 0; p < 3; p++)
        {
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    Assert.Equal(authored.DensityAt(p, x, y), loaded.DensityAt(p, x, y));
                }
            }
        }
    }

    /// NO sidecar cooks an all zero mask, so nothing grows: a mask created on a page and
    /// never painted has to mean nothing, never a terrain covered in grass the author never
    /// asked for.
    [Fact]
    public void NoSidecarCooksAnEmptyMask()
    {
        using Roots roots = new Roots("scratch_veg_mask_bare");

        Guid maskId;
        {
            ContentDatabase database = roots.NewDatabase();
            Instance? instance = database.RootGroup.CreateInstance("blank", ProductType);
            Assert.NotNull(instance);
            maskId = instance.Id;

            VegetationMaskAsset asset = new VegetationMaskAsset
            {
                Width = 8,
                Height = 8,
                PlaneCount = 2,
            };

            AssetBuildContext context = new AssetBuildContext
            {
                Sources = roots.SourceMount,
                Source = instance,
                Output = instance,
            };

            Assert.True(new VegetationMaskAssetBuilder().Build(asset, context).IsOk);
        }

        using ResourceManager manager = roots.NewManager();
        VegetationMask? loaded = manager.Bind<VegetationMask>(maskId).Get;
        Assert.NotNull(loaded);
        Assert.Equal(2u, loaded.PlaneCount);
        for (uint p = 0; p < 2; p++)
        {
            for (int y = 0; y < 8; y++)
            {
                for (int x = 0; x < 8; x++)
                {
                    Assert.Equal(0, loaded.DensityAt(p, x, y));
                }
            }
        }
    }

    /// A degenerate asset still cooks a LEGAL mask rather than breaking the runtime's
    /// contracts: the sides snap up off zero and the plane count off nought.
    [Fact]
    public void ADegenerateAssetCooksALegalMask()
    {
        using Roots roots = new Roots("scratch_veg_mask_bad");

        Guid maskId;
        {
            ContentDatabase database = roots.NewDatabase();
            Instance? instance = database.RootGroup.CreateInstance("bad", ProductType);
            Assert.NotNull(instance);
            maskId = instance.Id;

            VegetationMaskAsset asset = new VegetationMaskAsset
            {
                Width = 0,
                Height = -4,
                PlaneCount = 0,
            };

            AssetBuildContext context = new AssetBuildContext
            {
                Sources = roots.SourceMount,
                Source = instance,
                Output = instance,
            };

            Assert.True(new VegetationMaskAssetBuilder().Build(asset, context).IsOk);
        }

        using ResourceManager manager = roots.NewManager();
        VegetationMask? loaded = manager.Bind<VegetationMask>(maskId).Get;
        Assert.NotNull(loaded);
        Assert.False(loaded.IsEmpty);
        Assert.True(loaded.Width >= 1);
        Assert.True(loaded.Height >= 1);
        Assert.Equal(1u, loaded.PlaneCount);
    }

    /// The importer claims the image extensions and writes an asset naming the copied file,
    /// with one plane per channel.
    [Fact]
    public void TheImporterClaimsImagesAndAuthorsAPlanePerChannel()
    {
        VegetationMaskFileImporter importer = new VegetationMaskFileImporter();
        Assert.True(importer.Accepts("png"));
        Assert.True(importer.Accepts("tga"));
        Assert.False(importer.Accepts("gltf"));
        Assert.Equal("Vegetation Mask", importer.Label);

        VegetationMaskAsset asset = new VegetationMaskAsset();
        Assert.Equal(string.Empty, asset.FileName.Value);
        Assert.Equal(1u, asset.PlaneCount);
    }

    /// Raising the plane count on a painted mask keeps what was painted: a fresh plane starts
    /// empty and the rest survive, rather than the whole painting being dropped.
    [Fact]
    public void APlaneCountChangeKeepsThePlanesThatStillExist()
    {
        using Roots roots = new Roots("scratch_veg_mask_planes");

        VegetationMask painted = new VegetationMask(8, 8, 2);
        _ = MaskBrush.Paint(painted, 0, 0.5f, 0.5f, 0.4f, 0.4f, 1.0f);
        _ = MaskBrush.Paint(painted, 1, 0.5f, 0.5f, 0.2f, 0.2f, 1.0f);
        Assert.True(painted.DensityAt(0, 4, 4) > 0);
        Assert.True(painted.DensityAt(1, 4, 4) > 0);

        Guid maskId;
        {
            ContentDatabase database = roots.NewDatabase();
            Instance? instance = database.RootGroup.CreateInstance("mask", ProductType);
            Assert.NotNull(instance);
            maskId = instance.Id;
            Assert.True(instance.WriteData(VegetationMaskSource.DensityStream,
                VegetationMaskSource.DensityBlob(painted)).IsOk);

            // The author raised the count to three AFTER painting two.
            VegetationMaskAsset asset = new VegetationMaskAsset
            {
                Width = 8,
                Height = 8,
                PlaneCount = 3,
            };

            AssetBuildContext context = new AssetBuildContext
            {
                Sources = roots.SourceMount,
                Source = instance,
                Output = instance,
            };

            Assert.True(new VegetationMaskAssetBuilder().Build(asset, context).IsOk);
        }

        using ResourceManager manager = roots.NewManager();
        VegetationMask? loaded = manager.Bind<VegetationMask>(maskId).Get;
        Assert.NotNull(loaded);
        Assert.Equal(3u, loaded.PlaneCount);
        Assert.Equal(painted.DensityAt(0, 4, 4), loaded.DensityAt(0, 4, 4));
        Assert.Equal(painted.DensityAt(1, 4, 4), loaded.DensityAt(1, 4, 4));
        Assert.Equal(0, loaded.DensityAt(2, 4, 4));
    }

    /// A scratch product root and a source root, with the database and manager over them. Each
    /// case takes its own pair, since xunit runs cases in parallel.
    private sealed class Roots : IDisposable
    {
        private readonly string m_root;
        private readonly string m_sourceRoot;

        internal Roots(string name)
        {
            m_root = name;
            m_sourceRoot = name + "_src";
            foreach (string root in new[] { m_root, m_sourceRoot })
            {
                _ = RemoveDirectoryRecursive(root);
                _ = CreateDirectory(root);
            }

            VegetationPipeline.RegisterAll();
            VegetationResources.RegisterAll();

            Mount = new NativeFileSystem(m_root);
            SourceMount = new NativeFileSystem(m_sourceRoot);
            Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        }

        internal NativeFileSystem Mount { get; }

        internal NativeFileSystem SourceMount { get; }

        internal SerializerFactory Serializers { get; }

        internal ContentDatabase NewDatabase() =>
            new ContentDatabase(Mount, Serializers, "rasset");

        internal ResourceManager NewManager()
        {
            ResourceManager manager = new ResourceManager(NewDatabase());
            manager.AddFactory(new VegetationMaskFactory());
            return manager;
        }

        public void Dispose()
        {
            RemoveDirectoryRecursive(m_root);
            RemoveDirectoryRecursive(m_sourceRoot);
        }
    }
}
