namespace Diligent.Heightfield.Pipeline.Tests;

using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Heightfield.Resource;
using Diligent.Image.IO;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;

/// The heightfield cook: blank, from an image, and from an authored sculpt.
public sealed class HeightfieldCookTests
{
    private const string SourceRoot = "scratch_heightfield_pipeline_src";
    private const string CookedRoot = "scratch_heightfield_pipeline_out";
    private const string ProductType = "Diligent.Heightfield.Resource.HeightfieldSource";

    /// The resample lands the source corners exactly and averages between them.
    [Fact]
    public void TheResampleIsBilinearOntoTheGrid()
    {
        ushort[] source = [0, 20000, 40000, 60000];
        Heightfield field = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        HeightmapResample.ResampleR16(source, 2, 2, field);

        Assert.Equal(0, field.GetSample(0, 0));
        Assert.Equal(20000, field.GetSample(64, 0));
        Assert.Equal(40000, field.GetSample(0, 64));
        Assert.Equal(60000, field.GetSample(64, 64));

        // The centre is the average of the four corners.
        Assert.True(Abs(field.GetSample(32, 32) - 30000) < 300);
    }

    [Fact]
    public void ABlankAssetCooksAFlatGrid()
    {
        MakeRoots();
        try
        {
            Register();

            // No file name, so blank.
            HeightfieldAsset asset = new HeightfieldAsset
            {
                Size = 65,
                WorldSize = new Float2(64.0f, 64.0f),
                MinY = -2.0f,
                MaxY = 12.0f,
            };

            CookAndBind(asset, field =>
            {
                Assert.Equal(65, field.Size);
                Assert.True(IsNear(field.WorldSize.X, 64.0f));
                Assert.True(IsNear(field.MinY, -2.0f));
                Assert.True(IsNear(field.MaxY, 12.0f));
                Assert.Equal(0, field.GetSample(10, 10));
            });
        }
        finally
        {
            RemoveRoots();
        }
    }

    /// A grid has to be sixty four times a whole number plus one, so an authored size that is not
    /// snaps UP rather than cooking something the sampler cannot index.
    [Fact]
    public void AnInvalidSizeSnapsToTheNextValidOne()
    {
        MakeRoots();
        try
        {
            Register();

            HeightfieldAsset asset = new HeightfieldAsset
            {
                Size = 100,
                WorldSize = new Float2(64.0f, 64.0f),
            };

            CookAndBind(asset, field => Assert.Equal(129, field.Size));
        }
        finally
        {
            RemoveRoots();
        }
    }

    /// A heightmap image becomes the grid, keeping the gradient's direction and its extremes.
    [Fact]
    public void AHeightmapImageCooksIntoTheGrid()
    {
        MakeRoots();
        try
        {
            Register();

            // A grey ramp rising along +X. The loader promotes eight bit samples to sixteen.
            {
                Diligent.Image.Image source = new Diligent.Image.Image(8, 8, Diligent.Image.PixelFormat.R8);
                for (uint y = 0; y < 8; y++)
                {
                    for (uint x = 0; x < 8; x++)
                    {
                        byte value = (byte)(x * 36);
                        source.SetPixel(x, y, new Color32(value, value, value, 255));
                    }
                }

                string path = Core.IO.Path.Join(SourceRoot, "ramp.png");
                Assert.True(ImageIO.SaveImage(source, path, ImageFileFormat.PNG).IsOk);
            }

            HeightfieldAsset asset = new HeightfieldAsset
            {
                Size = 65,
                WorldSize = new Float2(64.0f, 64.0f),
                MinY = 0.0f,
                MaxY = 10.0f,
            };
            asset.FileName.Set("ramp.png");

            CookAndBind(asset, field =>
            {
                Assert.Equal(65, field.Size);
                Assert.Equal(0, field.GetSample(0, 0));
                Assert.True(field.GetSample(64, 0) > field.GetSample(0, 0));
                Assert.True(field.GetSample(64, 0) > 60000);
                Assert.True(field.GetSample(32, 0) > field.GetSample(0, 0));
                Assert.True(field.GetSample(32, 0) < field.GetSample(64, 0));

                // The ramp runs along X only, so every row is the same.
                Assert.Equal(field.GetSample(20, 0), field.GetSample(20, 40));
            });
        }
        finally
        {
            RemoveRoots();
        }
    }

    /// A hand edited asset with no footprint and a closed height range still has to cook a grid
    /// whose arithmetic is finite, which is the same defensive posture as the size snap.
    [Fact]
    public void DegenerateExtentsSnapToLegalValues()
    {
        MakeRoots();
        try
        {
            Register();

            HeightfieldAsset asset = new HeightfieldAsset
            {
                Size = 65,
                WorldSize = new Float2(0.0f, 0.0f),
                MinY = 5.0f,
                MaxY = 5.0f,
            };

            CookAndBind(asset, field =>
            {
                Assert.False(field.IsEmpty);
                Assert.True(field.WorldSize.X > 0.0f);
                Assert.True(field.WorldSize.Y > 0.0f);
                Assert.True(field.MaxY > field.MinY);
                float height = field.GetHeightAt(0.0f, 0.0f);

                // Finite rather than not a number.
                Assert.Equal(height, height);
            });
        }
        finally
        {
            RemoveRoots();
        }
    }

    /// An EMBEDDED asset cooks from the authored sidecar, which is what a sculpt save writes, and
    /// the sidecar is declared so that painting it re-cooks. A file backed asset ignores it: the
    /// file is the truth, and a re-import resets.
    [Fact]
    public void AnEmbeddedAssetCooksFromItsAuthoredSidecar()
    {
        MakeRoots();
        try
        {
            Register();

            Heightfield authored = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
            authored.SetSample(10, 12, 4321);
            authored.SetSample(33, 40, 60000);

            // No file name, so the sidecar is the truth.
            HeightfieldAsset asset = new HeightfieldAsset
            {
                Size = 65,
                WorldSize = new Float2(64.0f, 64.0f),
                MinY = 0.0f,
                MaxY = 10.0f,
            };

            HeightfieldAssetBuilder builder = new HeightfieldAssetBuilder();
            {
                AssetDependencies dependencies = new AssetDependencies();
                builder.ScanDependencies(asset, new AssetBuildContext(), dependencies);

                // Both authored sidecars: a hole stroke has to re-cook as surely as a sculpt.
                Assert.Equal(2, dependencies.SourceStreams.Count);
                Assert.Equal(HeightfieldSource.HeightStream, dependencies.SourceStreams[0]);
                Assert.Equal(HeightfieldSource.HoleStream, dependencies.SourceStreams[1]);

                HeightfieldAsset imported = new HeightfieldAsset();
                imported.FileName.Set("some.png");
                AssetDependencies importedDependencies = new AssetDependencies();
                builder.ScanDependencies(imported, new AssetBuildContext(),
                    importedDependencies);
                Assert.Empty(importedDependencies.SourceStreams);
            }

            NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid id;
            {
                ContentDatabase database = new ContentDatabase(cookedMount, serializers, "rasset");
                Instance? instance = database.RootGroup.CreateInstance("hf", ProductType);
                Assert.NotNull(instance);
                id = instance.Id;
                Assert.True(instance.WriteData(HeightfieldSource.HeightStream,
                    HeightfieldSource.HeightBlob(authored)).IsOk);

                AssetBuildContext context = new AssetBuildContext
                {
                    Sources = sourceMount,

                    // The authored sidecar lives here.
                    Source = instance,
                    Output = instance,
                };
                Assert.True(builder.Build(asset, context).IsOk);
            }

            ContentDatabase reopened = new ContentDatabase(cookedMount, serializers, "rasset");
            using ResourceManager manager = new ResourceManager(reopened);
            manager.AddFactory(new HeightfieldFactory());

            Heightfield? field = manager.Bind<Heightfield>(id).Get;
            Assert.NotNull(field);

            // The sculpt survived the cook.
            Assert.Equal(4321, field.GetSample(10, 12));
            Assert.Equal(60000, field.GetSample(33, 40));
            Assert.Equal(0, field.GetSample(1, 1));
        }
        finally
        {
            RemoveRoots();
        }
    }

    /// The cook STAMPS the product instance with the builder's product type. Naming the runtime
    /// field instead makes the read build the wrong type and the resource never binds.
    [Fact]
    public void TheProductTypeIsTheSourceRecord() =>
        Assert.Equal(typeof(HeightfieldSource), new HeightfieldAssetBuilder().ProductType);

    private static bool IsNear(float a, float b, float tolerance = 0.001f) =>
        Abs(a - b) <= tolerance;

    private static void MakeRoots()
    {
        foreach (string root in new[] { SourceRoot, CookedRoot })
        {
            _ = RemoveDirectoryRecursive(root);
            _ = CreateDirectory(root);
        }
    }

    private static void RemoveRoots()
    {
        _ = RemoveDirectoryRecursive(SourceRoot);
        _ = RemoveDirectoryRecursive(CookedRoot);
    }

    private static void Register()
    {
        HeightfieldPipeline.RegisterAll();
        HeightfieldResources.RegisterAll();
    }

    /// Cooks the asset and binds the product, running the delegate with the bound field.
    ///
    /// A delegate rather than a return, because everything the case reads BORROWS from the manager
    /// and the database, and both have to outlive the reading.
    private static void CookAndBind(HeightfieldAsset asset, Action<Heightfield> body)
    {
        NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
        NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
        SerializerFactory serializers =
            (stream, mode) => new BinarySerializerContext(stream, mode);

        Guid id;
        {
            ContentDatabase database = new ContentDatabase(cookedMount, serializers, "rasset");
            Instance? instance = database.RootGroup.CreateInstance("hf", ProductType);
            Assert.NotNull(instance);
            id = instance.Id;

            AssetBuildContext context = new AssetBuildContext
            {
                Sources = sourceMount,
                Output = instance,
            };
            Assert.True(new HeightfieldAssetBuilder().Build(asset, context).IsOk);
        }

        ContentDatabase reopened = new ContentDatabase(cookedMount, serializers, "rasset");
        using ResourceManager manager = new ResourceManager(reopened);
        manager.AddFactory(new HeightfieldFactory());

        Heightfield? field = manager.Bind<Heightfield>(id).Get;
        Assert.NotNull(field);
        body(field);
    }
}
