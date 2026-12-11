using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Image.IO;
using Diligent.Imaging.Resource;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Imaging.Pipeline.Tests;

/// The CPU image pipeline: a file on disk, cooked into a product, loaded back through the manager.
/// No device anywhere, since a CPU image never touches one.
public sealed class ImageAssetCookTests
{
    private const string SourceRoot = "scratch_image_pipeline_src";
    private const string CookedRoot = "scratch_image_pipeline_out";
    private const string ProductType = "Diligent.Imaging.Resource.ImageResource";

    [Fact]
    public void AnImageFileCooksAndLoadsBackWithItsPixels()
    {
        MakeRoots();
        try
        {
            ImagePipeline.RegisterAll();
            ImageResources.RegisterAll();

            // A KNOWN two by two image, so every byte of the round trip is checkable.
            string path = Core.IO.Path.Join(SourceRoot, "icon.png");
            {
                Image source = new Image(2, 2, PixelFormat.RGBA8);
                Span<byte> pixels = source.PixelData;
                for (int i = 0; i < pixels.Length; i++)
                {
                    pixels[i] = (byte)(i * 7);
                }

                Assert.True(ImageIO.SaveImage(source, path, ImageFileFormat.PNG).IsOk);
            }

            NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid id;
            {
                ContentDatabase database = new ContentDatabase(cookedMount, serializers, "rasset");
                Instance? instance = database.RootGroup.CreateInstance("icon", ProductType);
                Assert.NotNull(instance);
                id = instance.Id;

                ImageAsset asset = new ImageAsset
                {
                    ColorSpace = ImageColorSpace.Srgb,
                };
                asset.FileName.Set("icon.png");

                AssetBuildContext context = new AssetBuildContext
                {
                    Sources = sourceMount,
                    Output = instance,
                };
                Assert.True(new ImageAssetBuilder().Build(asset, context).IsOk);
            }

            ContentDatabase reopened = new ContentDatabase(cookedMount, serializers, "rasset");
            using ResourceManager manager = new ResourceManager(reopened);
            manager.AddFactory(new ImageFactory());

            ImageResource? image = manager.Bind<ImageResource>(id).Get;
            Assert.NotNull(image);
            Assert.Equal(2u, image.Width);
            Assert.Equal(2u, image.Height);
            Assert.Equal(PixelFormat.RGBA8, image.Format);
            Assert.Equal(ImageColorSpace.Srgb, image.ColorSpace);

            Assert.Equal(2 * 2 * 4, image.Pixels.Length);
            for (int i = 0; i < image.Pixels.Length; i++)
            {
                Assert.Equal((byte)(i * 7), image.Pixels[i]);
            }

            // The view borrows the resource's own pixels rather than copying them.
            ImageDataRef view = image.View();
            Assert.Equal(2u, view.Width);
            Assert.True(view.PixelData.Overlaps(image.Pixels), "the same bytes, not a copy");
        }
        finally
        {
            RemoveRoots();
        }
    }

    /// A source file that is not there is an ERROR rather than an empty image.
    [Fact]
    public void AMissingSourceFileFailsTheBuild()
    {
        MakeRoots();
        try
        {
            ImagePipeline.RegisterAll();
            ImageResources.RegisterAll();

            NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(cookedMount, serializers, "rasset");
            Instance? instance = database.RootGroup.CreateInstance("icon", ProductType);
            Assert.NotNull(instance);

            ImageAsset asset = new ImageAsset();
            asset.FileName.Set("does_not_exist.png");

            AssetBuildContext context = new AssetBuildContext
            {
                Sources = sourceMount,
                Output = instance,
            };
            Assert.False(new ImageAssetBuilder().Build(asset, context).IsOk);
        }
        finally
        {
            RemoveRoots();
        }
    }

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
}
