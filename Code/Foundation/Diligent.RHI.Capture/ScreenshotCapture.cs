using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Image.IO;
using Diligent.Imaging;
using static Diligent.Core.Math;

namespace Diligent.RHI.Capture;

/// The backbuffer to PNG capture behind DefaultApplication.CaptureScreenshot, the F11 hotkey and
/// the --screenshot flags.
///
/// The whole path: arm, copy the presented backbuffer inside the frame (RenderTarget to CopySrc and
/// back, so the host's own Present transition still holds), then once the GPU is done map the 256
/// byte aligned rows into a tight RGBA8 image, swizzle a BGRA surface, and write the PNG through
/// the image loader.
///
/// Two halves so each is testable on its own: Record needs a live encoder and a copy capable
/// backbuffer (the Vulkan surface carries TRANSFER_SRC where the driver allows; the WebGPU
/// swapchain asks for CopySrc when the surface offers it); Complete needs only the mapped bytes.
public sealed unsafe class ScreenshotCapture
{
    /// Vulkan and WebGPU buffer copy row pitch.
    public const uint RowAlignment = 256;

    private BufferHandle m_readback = BufferHandle.Invalid;
    private ulong m_readbackSize;
    private uint m_width;
    private uint m_height;
    private uint m_bytesPerRow;
    private TextureFormat m_format = TextureFormat.RGBA8Unorm;

    /// The recorded frame's turn, undone on Complete.
    private ContentRotation m_preRotation = ContentRotation.None;

    public bool Armed { get; private set; }

    /// A copy was recorded and awaits Complete once the GPU has run it.
    public bool Recorded { get; private set; }

    public string Path { get; private set; } = string.Empty;

    /// Whether a surface format can be written as an 8 bit PNG: the 8 bit RGBA and BGRA surfaces
    /// straight through, and RGBA16Float, the viewports' LINEAR target (the tonemap and the UI
    /// both write linear there), encoded to sRGB bytes.
    public static bool CanCapture(TextureFormat format)
    {
        switch (format)
        {
            case TextureFormat.RGBA8Unorm:
            case TextureFormat.RGBA8UnormSrgb:
            case TextureFormat.BGRA8Unorm:
            case TextureFormat.BGRA8UnormSrgb:
            case TextureFormat.RGBA16Float:
                return true;
            default:
                return false;
        }
    }

    public static uint BytesPerPixel(TextureFormat format) =>
        (format == TextureFormat.RGBA16Float) ? 8u : 4u;

    public static bool IsBgra(TextureFormat format) =>
        (format == TextureFormat.BGRA8Unorm) || (format == TextureFormat.BGRA8UnormSrgb);

    /// Copies the aligned rows the GPU wrote into a tight RGBA8 image: BGRA swizzled, a 16 bit
    /// float texel clamped to [0, 1] and sRGB encoded, as the editor encodes it for the screen
    /// (the float target holds linear values; alpha is coverage and stays linear).
    public static void UnpackRows(byte* mapped, uint bytesPerRow, uint width, uint height,
        TextureFormat format, Span<byte> outRgba)
    {
        bool bgra = IsBgra(format);
        bool half = format == TextureFormat.RGBA16Float;
        uint bytesPerPixel = BytesPerPixel(format);
        fixed (byte* destination = outRgba)
        {
            for (uint y = 0; y < height; y++)
            {
                byte* src = mapped + ((int)y * (int)bytesPerRow);
                byte* dst = destination + ((int)y * (int)width * 4);
                for (uint x = 0; x < width; x++)
                {
                    byte* s = src + ((int)x * (int)bytesPerPixel);
                    byte* d = dst + ((int)x * 4);
                    if (half)
                    {
                        ushort* texel = (ushort*)s;
                        for (int c = 0; c < 3; c++)
                        {
                            float linear = Clamp(PixelFormats.HalfToFloat(texel[c]), 0.0f, 1.0f);
                            float encoded = (LinearToSrgb(linear) * 255.0f) + 0.5f;
                            d[c] = (byte)encoded;
                        }

                        d[3] = PixelFormats.HalfToUnorm8(texel[3]);
                        continue;
                    }

                    d[0] = bgra ? s[2] : s[0];
                    d[1] = s[1];
                    d[2] = bgra ? s[0] : s[2];
                    d[3] = s[3];
                }
            }
        }
    }

    /// RGBA8 pixels of a width x height image whose content is a picture turned by turn
    /// (ContentFit.TurnPoint), turned back into outPixels: the picture as it was, its sides
    /// swapped back on a quarter.
    public static void TurnBack(ReadOnlySpan<byte> rgba, uint width, uint height,
        ContentRotation turn, List<byte> outPixels)
    {
        ArgumentNullException.ThrowIfNull(outPixels);

        bool swaps = ContentFit.TurnSwapsSides(turn);
        uint outWidth = swaps ? height : width;
        uint outHeight = swaps ? width : height;
        Resize(outPixels, (int)outWidth * (int)outHeight * 4);
        Float2 picture = new Float2(outWidth, outHeight);
        Span<byte> destination = CollectionsMarshal.AsSpan(outPixels);
        for (uint y = 0; y < outHeight; y++)
        {
            for (uint x = 0; x < outWidth; x++)
            {
                // The picture's pixel centre, where it was drawn in the turned image.
                Float2 at = ContentFit.TurnPoint(new Float2(x + 0.5f, y + 0.5f), turn, picture);
                uint sx = uint.Min((uint)at.X, width - 1);
                uint sy = uint.Min((uint)at.Y, height - 1);
                rgba.Slice((((int)sy * (int)width) + (int)sx) * 4, 4)
                    .CopyTo(destination[((((int)y * (int)outWidth) + (int)x) * 4)..]);
            }
        }
    }

    /// Arms: the next Record copies the frame to path.
    public void Request(string path)
    {
        Path = path;
        Armed = true;
    }

    /// Records the copy into encoder while backbuffer sits in state, and leaves it there:
    /// RenderTarget for a presented backbuffer (the state the host hands the frame over in and
    /// expects back), ShaderRead for an editor viewport's finished colour target. Disarms; false
    /// when nothing was armed, the format cannot be captured, or the readback buffer could not be
    /// made, each logged, so a silent no-op never passes for a screenshot.
    ///
    /// originX / originY capture a sub rectangle of that size from there: a letterboxed game's
    /// image without its bars. The PNG is the captured pixels: a view drawn smaller than its
    /// content's resolution is written at the size it was drawn (scaling it back up only blurred
    /// it into something that looked like a font problem). preRotation is how the backbuffer's
    /// content is turned from the window's picture (a pre-rotated swap chain's): the PNG is turned
    /// back, the window as it shows.
    public bool Record(IDevice device, ICommandEncoder encoder, TextureHandle backbuffer,
        TextureFormat format, uint width, uint height,
        ResourceState state = ResourceState.RenderTarget, uint originX = 0, uint originY = 0,
        ContentRotation preRotation = ContentRotation.None)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(encoder);

        if (!Armed)
        {
            return false;
        }

        Armed = false;

        if (!backbuffer.IsValid || (width == 0) || (height == 0))
        {
            GlobalLogger.Log(LogLevel.Error, $"Screenshot: no backbuffer to capture");
            return false;
        }

        if (!CanCapture(format))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Screenshot: backbuffer format {format} is not an 8 bit RGBA/BGRA or an RGBA16Float surface");
            return false;
        }

        uint bytesPerRow = ((width * BytesPerPixel(format)) + (RowAlignment - 1))
            & ~(RowAlignment - 1);
        ulong needed = (ulong)bytesPerRow * height;
        if (!m_readback.IsValid || (m_readbackSize < needed))
        {
            Release(device);
            BufferDesc desc = new BufferDesc
            {
                Size = needed,
                Usage = BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuToCpu,
                Label = "screenshot.readback",
            };

            if (!device.CreateBuffer(desc).TryGetValue(out BufferHandle readback))
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Screenshot: could not create the {needed} byte readback buffer");
                m_readback = BufferHandle.Invalid;
                return false;
            }

            m_readback = readback;
            m_readbackSize = needed;
        }

        encoder.TransitionTexture(backbuffer, state, ResourceState.CopySrc);
        BufferTextureCopyRegion region = new BufferTextureCopyRegion
        {
            BytesPerRow = bytesPerRow,
            RowsPerImage = height,
            TextureOrigin = new Origin3D(originX, originY, 0),
            TextureExtent = new Extent3D(width, height, 1),
        };

        encoder.CopyTextureToBuffer(backbuffer, m_readback, region);
        encoder.TransitionTexture(backbuffer, ResourceState.CopySrc, state);

        m_width = width;
        m_height = height;
        m_bytesPerRow = bytesPerRow;
        m_format = format;
        m_preRotation = preRotation;
        Recorded = true;
        return true;
    }

    /// After the GPU has finished the recorded copy, which the caller waits for with a fence or
    /// WaitIdle: maps the readback, unpacks it into outImage as RGBA8 and writes the PNG at Path.
    /// Consumes the recording. The image is filled as well so a test can look at it.
    public Result Complete(IDevice device, Imaging.Image outImage)
    {
        Result read = ReadPixels(device, outImage);
        return read.IsOk ? Save(outImage, Path) : read;
    }

    /// The first half of Complete, the part that needs the device: maps the readback once the GPU
    /// has finished the copy, and unpacks it into outImage as RGBA8, turned back to the window as
    /// it shows. Consumes the recording. Save writes the image, and need not run on the thread
    /// that owns the device.
    public Result ReadPixels(IDevice device, Imaging.Image outImage)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(outImage);

        if (!Recorded)
        {
            // Nothing recorded.
            return ErrorCode.Internal;
        }

        Recorded = false;

        byte* mapped = (byte*)device.Map(m_readback);
        if (mapped == null)
        {
            GlobalLogger.Log(LogLevel.Error, $"Screenshot: could not map the readback buffer");
            Release(device);
            return ErrorCode.Unknown;
        }

        List<byte> rgba = [];
        Resize(rgba, (int)m_width * (int)m_height * 4);
        UnpackRows(mapped, m_bytesPerRow, m_width, m_height, m_format,
            CollectionsMarshal.AsSpan(rgba));
        device.Unmap(m_readback);

        uint width = m_width;
        uint height = m_height;
        List<byte> pixels = rgba;
        if (m_preRotation != ContentRotation.None)
        {
            pixels = [];
            TurnBack(CollectionsMarshal.AsSpan(rgba), width, height, m_preRotation, pixels);
            if (ContentFit.TurnSwapsSides(m_preRotation))
            {
                (width, height) = (height, width);
            }
        }

        outImage.ReplaceData(width, height, PixelFormat.RGBA8, CollectionsMarshal.AsSpan(pixels));
        return Result.Ok;
    }

    /// The second half of Complete: writes `image` as the PNG at `path`, and logs the outcome.
    public static Result Save(Imaging.Image image, string path)
    {
        ArgumentNullException.ThrowIfNull(image);

        Result saved = ImageIO.SaveImage(image, path, ImageFileFormat.PNG);
        if (saved.IsOk)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Screenshot: wrote '{path}' ({image.Width}x{image.Height})");
        }
        else
        {
            GlobalLogger.Log(LogLevel.Error, $"Screenshot: could not write '{path}'");
        }

        return saved;
    }

    /// Drops the readback buffer, for device teardown.
    ///
    /// Where the Beef had a destructor that only cleared its recorded flag, because there is no
    /// device in one: the owning application calls this in its shutdown either way, so the
    /// destructor said nothing a reader needed and is gone.
    public void Release(IDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        if (m_readback.IsValid)
        {
            device.DestroyBuffer(ref m_readback);
        }

        m_readback = BufferHandle.Invalid;
        m_readbackSize = 0;
        Recorded = false;
    }

    /// The Beef's List.Resize: grow with zeroes, or shrink.
    private static void Resize(List<byte> list, int count)
    {
        while (list.Count < count)
        {
            list.Add(0);
        }

        if (list.Count > count)
        {
            list.RemoveRange(count, list.Count - count);
        }
    }
}
