using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Imaging.Resource.Tests;

/// A cooked CPU image: its header out of the envelope, its pixels out of the stream.
public class ImageResourceTests
{
    private const string ImageTypeName = "Diligent.Imaging.Resource.ImageResource";

    [Fact]
    public void AnImageLoadsItsHeaderAndItsPixels()
    {
        using Fixture fixture = new Fixture("scratch_image_resource");
        Guid id = fixture.Cook("icon", 4, 3);

        Proxy<ImageResource> image = fixture.Manager.Bind<ImageResource>(id);
        Assert.NotNull(image.Get);
        Assert.Equal(ResourceState.Ready, image.State);

        Assert.Equal(4u, image.Get.Width);
        Assert.Equal(3u, image.Get.Height);
        Assert.Equal(PixelFormat.RGBA8, image.Get.Format);
        Assert.Equal(ImageColorSpace.Linear, image.Get.ColorSpace);

        Assert.Equal(4 * 3 * 4, image.Get.Pixels.Length);
        Assert.Equal(0, image.Get.Pixels[0]);
        Assert.Equal(5, image.Get.Pixels[5]);
    }

    /// The view BORROWS the resource's pixels, which is what lets a consumer read them
    /// without a copy.
    [Fact]
    public void TheViewPointsAtTheResourcesOwnPixels()
    {
        using Fixture fixture = new Fixture("scratch_image_view");
        Proxy<ImageResource> image =
            fixture.Manager.Bind<ImageResource>(fixture.Cook("icon", 2, 2));
        Assert.NotNull(image.Get);

        ImageDataRef view = image.Get.View();

        Assert.Equal(2u, view.Width);
        Assert.Equal(2u, view.Height);
        Assert.Equal(ImageColorSpace.Linear, view.ColorSpace);
        Assert.Equal(2 * 2 * 4, view.PixelData.Length);

        // The Beef compared the two POINTERS. A span knows whether it covers the same storage,
        // which is the same question asked of memory the collector may move.
        Assert.True(view.PixelData.Overlaps(image.Get.Pixels), "the same bytes, not a copy");
    }

    /// No pixel stream leaves the image with its HEADER and nothing else, rather than failing
    /// to bind: the dimensions still describe something, and a consumer sees an empty view.
    [Fact]
    public void AMissingPixelStreamStillBuildsTheHeader()
    {
        using Fixture fixture = new Fixture("scratch_image_headless");
        Proxy<ImageResource> image =
            fixture.Manager.Bind<ImageResource>(fixture.Cook("icon", 8, 8, false));

        Assert.NotNull(image.Get);
        Assert.Equal(8u, image.Get.Width);
        Assert.True(image.Get.Pixels.IsEmpty);

        ImageDataRef view = image.Get.View();
        Assert.True(view.PixelData.IsEmpty);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string m_root;

        public Fixture(string root)
        {
            m_root = root;
            _ = RemoveDirectoryRecursive(m_root);
            _ = CreateDirectory(m_root);

            ImageResources.RegisterAll(Serializables);

            Mount = new NativeFileSystem(m_root);
            Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
            Database = new ContentDatabase(Mount, Serializers, "asset", Serializables);
            Manager = new ResourceManager(Database);

            ImageResources.AddFactories(Manager, Images);
        }

        public SerializableRegistry Serializables { get; } = new SerializableRegistry();

        public NativeFileSystem Mount { get; }

        public SerializerFactory Serializers { get; }

        public ContentDatabase Database { get; }

        public ResourceManager Manager { get; }

        public ImageFactory Images { get; } = new ImageFactory();

        public void Dispose()
        {
            Manager.Dispose();
            _ = RemoveDirectoryRecursive(m_root);
        }

        /// Cooks a header, and the pixels beside it unless told to leave them out.
        public Guid Cook(string name, uint width, uint height, bool withPixels = true)
        {
            Instance? instance = Database.RootGroup.CreateInstance(name, ImageTypeName);
            Assert.NotNull(instance);

            ImageResource record = new ImageResource
            {
                Width = width,
                Height = height,
                Format = PixelFormat.RGBA8,
                ColorSpace = ImageColorSpace.Linear,
            };
            _ = instance.WriteObject(record);

            if (withPixels)
            {
                byte[] pixels = new byte[width * height * 4];
                for (int i = 0; i < pixels.Length; i++)
                {
                    pixels[i] = (byte)(i & 0xFF);
                }

                _ = instance.WriteData("pixels", pixels);
            }

            return instance.Id;
        }
    }
}
