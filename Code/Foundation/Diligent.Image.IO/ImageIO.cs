using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core;
using Diligent.Image.DDS;
using Diligent.Imaging;
using static StbImage.Stbi;

namespace Diligent.Image.IO;

/// Reading images, through stb_image.
///
/// A direct dependency rather than an abstract loader interface: there is one decoder, the formats
/// it handles are the formats the engine handles, and an interface with a single implementation is
/// a layer that only ever costs.
///
/// A DDS is the ONE exception, and it is sniffed by its magic rather than its extension: the
/// container is GPU ready rather than an encoded image, so it goes to the DDS reader and comes back
/// as its decoded level nought. Every image consumer, a thumbnail or a model loader, therefore
/// reads a DDS without knowing that it did.
public static unsafe class ImageIO
{
    /// Every load asks for four channels, so the caller always gets RGBA and never has to branch
    /// on what the file happened to contain.
    private const int DesiredChannels = 4;

    /// Loads an image from a file: RGBA8 normally, RGBA32F for a high dynamic range source.
    ///
    /// The colour space follows from that: an LDR file is sRGB encoded, an HDR one carries linear
    /// values. Getting it wrong makes everything either washed out or too dark, and the file
    /// itself is what says which.
    public static Result LoadImage(string path, Imaging.Image image)
    {
        // A four byte probe rather than a read: stb still streams a PNG or a JPEG from the path
        // itself, and a file that cannot be opened falls through for stb to report.
        if (Dds.IsDdsFile(path))
        {
            List<byte> bytes = [];
            if (!Core.IO.FileSystem.ReadFile(path, bytes).IsOk)
            {
                return ErrorCode.NotFound;
            }

            return Dds.LoadDdsAsImage(CollectionsMarshal.AsSpan(bytes), image);
        }

        byte[] terminated = Terminated(path);
        fixed (byte* name = terminated)
        {
            bool isHdr = stbi_is_hdr(name) != 0;

            int width = 0;
            int height = 0;
            int channels = 0;
            void* data = isHdr
                ? stbi_loadf(name, &width, &height, &channels, DesiredChannels)
                : stbi_load(name, &width, &height, &channels, DesiredChannels);

            return Adopt(data, width, height, isHdr, image);
        }
    }

    /// The same, from bytes already in memory, which is the path an archive or an embedded texture
    /// takes.
    public static Result LoadImageFromMemory(ReadOnlySpan<byte> buffer, Imaging.Image image)
    {
        if (buffer.IsEmpty)
        {
            return ErrorCode.InvalidArgument;
        }

        if (Dds.IsDds(buffer))
        {
            // Level nought, decoded.
            return Dds.LoadDdsAsImage(buffer, image);
        }

        fixed (byte* bytes = buffer)
        {
            bool isHdr = stbi_is_hdr_from_memory(bytes, buffer.Length) != 0;

            int width = 0;
            int height = 0;
            int channels = 0;
            void* data = isHdr
                ? stbi_loadf_from_memory(bytes, buffer.Length, &width, &height, &channels,
                    DesiredChannels)
                : stbi_load_from_memory(bytes, buffer.Length, &width, &height, &channels,
                    DesiredChannels);

            return Adopt(data, width, height, isHdr, image);
        }
    }

    /// Loads a single channel image at FULL 16 bit precision, which is the heightmap path.
    ///
    /// The ordinary load would take a 16 bit source down to 8 bits, and 256 height steps across a
    /// terrain is visible as terracing. An 8 bit source is promoted rather than refused, and a
    /// multi channel one collapses to luminance.
    public static Result LoadImage16(string path, Imaging.Image image)
    {
        byte[] terminated = Terminated(path);
        fixed (byte* name = terminated)
        {
            int width = 0;
            int height = 0;
            int channels = 0;
            ushort* data = stbi_load_16(name, &width, &height, &channels, 1);
            return Adopt16(data, width, height, image);
        }
    }

    public static Result LoadImage16FromMemory(ReadOnlySpan<byte> buffer, Imaging.Image image)
    {
        if (buffer.IsEmpty)
        {
            return ErrorCode.InvalidArgument;
        }

        fixed (byte* bytes = buffer)
        {
            int width = 0;
            int height = 0;
            int channels = 0;
            ushort* data = stbi_load_16_from_memory(bytes, buffer.Length, &width, &height,
                &channels, 1);
            return Adopt16(data, width, height, image);
        }
    }

    /// Reads path's header into outInfo without decoding the pixels: its size, its channels as
    /// stored and its depth. False when stb does not read it (a DDS among them).
    public static bool ReadImageFileInfo(string path, out ImageFileInfo outInfo)
    {
        outInfo = default;
        byte[] terminated = Terminated(path);
        fixed (byte* name = terminated)
        {
            int width = 0;
            int height = 0;
            int channels = 0;
            if (stbi_info(name, &width, &height, &channels) == 0)
            {
                return false;
            }

            outInfo.Width = (uint)width;
            outInfo.Height = (uint)height;
            outInfo.Channels = (uint)channels;
            outInfo.SixteenBit = stbi_is_16_bit(name) != 0;
            outInfo.Hdr = stbi_is_hdr(name) != 0;
            return true;
        }
    }

    /// Writes an image to a file.
    ///
    /// Eight bit formats only. A float or sixteen bit image has no meaning in a PNG or a JPEG
    /// without a conversion, and choosing that conversion is the caller's decision, not this
    /// function's: tone mapping an HDR image is a look, not a detail.
    ///
    /// A BGR ordered image is converted first, since stb writes the bytes in the order it is
    /// handed them and would otherwise swap red and blue.
    public static Result SaveImage(Imaging.Image image, string path, ImageFileFormat format,
        int jpgQuality = 90)
    {
        ArgumentNullException.ThrowIfNull(image);

        if ((image.Width == 0) || (image.Height == 0))
        {
            return ErrorCode.InvalidArgument;
        }

        switch (image.Format)
        {
            case PixelFormat.R8:
            case PixelFormat.RG8:
            case PixelFormat.RGB8:
            case PixelFormat.RGBA8:
                return Write(image, path, format, jpgQuality);

            case PixelFormat.BGR8:
            case PixelFormat.BGRA8:
            {
                // Converted rather than refused: the caller asked to save an image it has, and
                // the channel order is this function's problem, not theirs.
                Imaging.Image converted = image.ConvertFormat(
                    (image.Format == PixelFormat.BGR8) ? PixelFormat.RGB8 : PixelFormat.RGBA8);
                return Write(converted, path, format, jpgQuality);
            }

            default:
                return ErrorCode.NotSupported;
        }
    }

    /// Why the last load failed, as stb reports it. Worth surfacing: "unknown image type" and
    /// "corrupt JPEG" are the same ErrorCode and very different problems.
    public static string LastFailureReason()
    {
        byte* reason = stbi_failure_reason();
        return (reason == null) ? string.Empty : (Marshal.PtrToStringUTF8((nint)reason) ?? string.Empty);
    }

    /// A path as the null terminated UTF-8 bytes stb takes, which is what a Beef String already
    /// was.
    private static byte[] Terminated(string path)
    {
        int count = Encoding.UTF8.GetByteCount(path);
        byte[] bytes = new byte[count + 1];
        _ = Encoding.UTF8.GetBytes(path, bytes);
        return bytes;
    }

    private static Result Write(Imaging.Image image, string path, ImageFileFormat format,
        int jpgQuality)
    {
        byte[] terminated = Terminated(path);
        int width = (int)image.Width;
        int height = (int)image.Height;
        int channels = image.ChannelCount;

        int ok = 0;
        fixed (byte* name = terminated)
        fixed (byte* pixels = image.PixelData)
        {
            switch (format)
            {
                case ImageFileFormat.PNG:
                    // The stride is given explicitly because an image's rows are tightly packed
                    // here, and stb's zero-means-packed only holds for the same assumption.
                    ok = stbi_write_png(name, width, height, channels, pixels, width * channels);
                    break;
                case ImageFileFormat.JPG:
                    ok = stbi_write_jpg(name, width, height, channels, pixels, jpgQuality);
                    break;
                case ImageFileFormat.BMP:
                    ok = stbi_write_bmp(name, width, height, channels, pixels);
                    break;
                default:
                    break;
            }
        }

        return (ok != 0) ? Result.Ok : ErrorCode.Unknown;
    }

    /// Copies a decoded buffer into the image and frees stb's, or reports the failure.
    private static Result Adopt(void* data, int width, int height, bool isHdr,
        Imaging.Image image)
    {
        ArgumentNullException.ThrowIfNull(image);

        if (data == null)
        {
            return ErrorCode.Unknown;
        }

        try
        {
            if ((width <= 0) || (height <= 0))
            {
                return ErrorCode.InvalidArgument;
            }

            PixelFormat format = isHdr ? PixelFormat.RGBA32F : PixelFormat.RGBA8;
            int size = width * height * (int)PixelFormats.BytesPerPixel(format);

            image.ReplaceData((uint)width, (uint)height, format,
                new ReadOnlySpan<byte>(data, size));
            image.SetColorSpace(isHdr ? ImageColorSpace.Linear : ImageColorSpace.Srgb);
            return Result.Ok;
        }
        finally
        {
            stbi_image_free(data);
        }
    }

    private static Result Adopt16(ushort* data, int width, int height, Imaging.Image image)
    {
        ArgumentNullException.ThrowIfNull(image);

        if (data == null)
        {
            return ErrorCode.Unknown;
        }

        try
        {
            if ((width <= 0) || (height <= 0))
            {
                return ErrorCode.InvalidArgument;
            }

            int size = width * height * 2;
            image.ReplaceData((uint)width, (uint)height, PixelFormat.R16,
                new ReadOnlySpan<byte>(data, size));

            // Heights are DATA, not colour: an sRGB curve applied to them would bend the terrain.
            image.SetColorSpace(ImageColorSpace.Linear);
            return Result.Ok;
        }
        finally
        {
            stbi_image_free(data);
        }
    }
}
