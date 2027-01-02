namespace Diligent.Image.Resource;

using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;

/// A cooked CPU image: its shape, and the pixels themselves.
///
/// The RECORD AND THE PRODUCT are one type here, unlike a texture, where the record describes
/// something that lives on the device and the product is that device object. A CPU image is
/// genuinely just its header and its bytes, and splitting them would mean two types that always
/// travel together.
///
/// The header is what serializes; the pixels ride the instance's own "pixels" stream. They are
/// private for that reason: a database browsing a thousand images wants a thousand headers, not a
/// thousand images.
[Serialized]
public sealed partial class ImageResource
{
    public uint Width;
    public uint Height;
    public PixelFormat Format = PixelFormat.RGBA8;
    public ImageColorSpace ColorSpace = ImageColorSpace.Srgb;

    /// NOT on the wire, which is the whole point of the split: the pixels ride the
    /// instance's own "pixels" stream, so browsing a thousand images reads a thousand
    /// headers.
    [NotSerialized]
    private byte[] m_pixels = [];

    public ReadOnlySpan<byte> Pixels => m_pixels;

    /// TAKES the bytes, replacing whatever was there.
    public void SetPixels(ReadOnlySpan<byte> pixels) => m_pixels = pixels.ToArray();

    /// A NON OWNING view for anything that consumes image data. It borrows these pixels, so the
    /// resource has to outlive it.
    ///
    /// The Beef handed the view a raw pointer and a count. Memory over the pixel ARRAY carries
    /// both and keeps the array reachable, so the view cannot outlive its storage the way a
    /// pointer could. The pixels are an array rather than a list for exactly that: SetPixels
    /// replaces them wholesale, so there is nothing a list would add.
    public ImageDataRef View() =>
        new ImageDataRef(Width, Height, Format, m_pixels, ColorSpace);
}

/// Loads a cooked image: the header from the envelope, the pixels from the stream beside it.
///
/// PURELY CPU, so the whole build runs on a worker: nothing here touches a device. Whatever
/// consumes the image uploads it itself.
public sealed class ImageFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<ImageResource>();

    public Type CookedType => typeof(ImageResource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => Build(instance);

    public object? DecodeStage(Instance instance) => Build(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    private static ImageResource? Build(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        // Something else stored under this type name is not an image rather than an image that
        // failed to read.
        if (instance.ReadObject() is not ImageResource image)
        {
            return null;
        }

        // A missing or unreadable stream leaves the image with its header and NO pixels: the
        // dimensions still describe something, and a consumer sees an empty view rather than a
        // resource that failed to bind.
        Core.IO.IStream? stream = instance.ReadData("pixels");
        if (stream == null)
        {
            return image;
        }

        long size = stream.Size();
        if (size <= 0)
        {
            return image;
        }

        byte[] pixels = new byte[size];
        if (stream.Read(pixels) == (int)size)
        {
            image.SetPixels(pixels);
        }

        return image;
    }
}

/// Registration for the image resource types.
///
/// WHEN the serializable table is populated, and which factories a host wants, stay the
/// application's business, as everywhere else. Without the registration an instance writes its
/// primary fine and reads it back as null, which looks like a missing asset rather than a missing
/// call.
[SerializableRegistry]
public static partial class ImageResources
{
    /// Its types moved from a namespace of another name: what was saved under the former names
    /// is read as these types. Runs before the generated registration does.
    static ImageResources()
    {
        SerializableRenames.Register(
            "Diligent.Imaging.Resource.ImageResource",
            "Diligent.Image.Resource.ImageResource");
    }

    private static ResourceModule? s_module;

    /// This library's resource module: its type registration and the factory descriptions the
    /// engine composition creates from, built on first use so no static initialisation order
    /// matters.
    public static ResourceModule Module => s_module ??= new ResourceModule("image",
        () => RegisterAll(),
        [ResourceFactoryDesc.ByDefault<ImageResource, ImageResource, ImageFactory>()]);

    /// The manager does not take ownership, so the caller keeps the factory alive for as long as
    /// it keeps the manager.
    public static void AddFactories(ResourceManager manager, ImageFactory images)
    {
        ArgumentNullException.ThrowIfNull(manager);

        manager.AddFactory(images);
    }
}
