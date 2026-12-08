using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.RHI.TestSupport;
using Diligent.RHI.Vulkan;
using Diligent.RHI.WebGPU;
using Xunit;

namespace Diligent.RHI.Capture.Tests;

/// ScreenshotCapture: the flags, the row unpack, and the whole path on a real GPU, a texture
/// cleared to a known colour in RGBA8 and BGRA8, recorded the way FinishFrame records the
/// backbuffer, completed, written as a PNG and read back through the image loader. It pins that
/// the file exists and is right, which a GPU copy alone never did.
///
/// It probes Vulkan AND WebGPU, as the Beef's did: ProbeOn skips a backend this machine
/// cannot create, so each half runs where it can.
public unsafe class ScreenshotTests
{
    private static ScreenshotOptions Parse(params string[] args) =>
        ScreenshotOptions.FromArguments(args);

    [Fact]
    public void FlagsParseDefaultToFrame30AndIgnoreWhatIsNotTheirs()
    {
        ScreenshotOptions none = Parse("--data-root", "x", "--vulkan");
        Assert.False(none.Requested);

        ScreenshotOptions byFrame = Parse("--screenshot", "out.png", "--screenshot-frame", "7");
        Assert.True(byFrame.Requested);
        Assert.Equal("out.png", byFrame.Path);
        Assert.Equal(7u, byFrame.Frame);
        Assert.Equal(0.0f, byFrame.AfterSeconds);
        Assert.False(byFrame.ExitAfter);
        Assert.True(byFrame.Due(7, 0.0f));

        // Frames decide when no time was asked for.
        Assert.False(byFrame.Due(6, 100.0f));

        ScreenshotOptions bySeconds = Parse("--screenshot", "shot.png", "--screenshot-after",
            "15.5", "--screenshot-exit");
        Assert.True(float.Abs(bySeconds.AfterSeconds - 15.5f) < 0.001f);
        Assert.True(bySeconds.ExitAfter);
        Assert.False(bySeconds.Due(30, 15.4f));

        // Time decides, whatever the frame.
        Assert.True(bySeconds.Due(1, 15.5f));

        ScreenshotOptions defaulted = Parse("--screenshot", "a.png");
        Assert.Equal(30u, defaulted.Frame);

        // Never "frame 0".
        ScreenshotOptions zero = Parse("--screenshot", "a.png", "--screenshot-frame", "0");
        Assert.Equal(1u, zero.Frame);

        // A dangling flag asks for nothing.
        ScreenshotOptions dangling = Parse("--screenshot");
        Assert.False(dangling.Requested);
    }

    /// Consecutive frames (frame to frame change in an exported build: TAA's jitter in a player):
    /// one file each, numbered before the extension; one frame keeps the path as given.
    [Fact]
    public void ACountTakesThatManyConsecutiveFramesOneNumberedFileEach()
    {
        ScreenshotOptions one = Parse("--screenshot", "dir/shot.png");
        Assert.Equal(1u, one.Count);
        Assert.Equal("dir/shot.png", one.PathFor(0));

        ScreenshotOptions run = Parse("--screenshot", "dir.v2/shot.png", "--screenshot-count",
            "8");
        Assert.Equal(8u, run.Count);
        Assert.Equal("dir.v2/shot-0.png", run.PathFor(0));
        Assert.Equal("dir.v2/shot-7.png", run.PathFor(7));

        ScreenshotOptions noExtension = Parse("--screenshot", "noext", "--screenshot-count", "2");
        Assert.Equal("noext-1", noExtension.PathFor(1));

        // A dot in a directory name is not the extension.
        ScreenshotOptions dottedDirectory = Parse("--screenshot", "dir.v2/noext",
            "--screenshot-count", "2");
        Assert.Equal("dir.v2/noext-1", dottedDirectory.PathFor(1));

        // Never "no frames".
        ScreenshotOptions zero = Parse("--screenshot", "a.png", "--screenshot-count", "0");
        Assert.Equal(1u, zero.Count);
    }

    [Fact]
    public void RowsUnpackFromTheAlignedPitchAndBgraSwizzlesToRgba()
    {
        // 3x2 pixels in a 256 byte pitch; each row's tail is garbage the unpack must skip.
        const uint w = 3;
        const uint h = 2;
        const uint pitch = 256;
        byte[] mapped = new byte[pitch * h];
        Array.Fill(mapped, (byte)0xEE);

        byte[,,] px =
        {
            { { 1, 2, 3, 4 }, { 5, 6, 7, 8 }, { 9, 10, 11, 12 } },
            { { 13, 14, 15, 16 }, { 17, 18, 19, 20 }, { 21, 22, 23, 24 } },
        };

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                for (int c = 0; c < 4; c++)
                {
                    mapped[(y * pitch) + (x * 4) + c] = px[y, x, c];
                }
            }
        }

        byte[] rgba = new byte[w * h * 4];
        fixed (byte* at = mapped)
        {
            ScreenshotCapture.UnpackRows(at, pitch, w, h, TextureFormat.RGBA8Unorm, rgba);
            Assert.Equal(1, rgba[0]);
            Assert.Equal(4, rgba[3]);

            // Last pixel, straight through.
            Assert.Equal(21, rgba[(((1 * w) + 2) * 4) + 0]);
            Assert.Equal(23, rgba[(((1 * w) + 2) * 4) + 2]);

            ScreenshotCapture.UnpackRows(at, pitch, w, h, TextureFormat.BGRA8Unorm, rgba);

            // B to R, and R to B.
            Assert.Equal(3, rgba[0]);
            Assert.Equal(2, rgba[1]);
            Assert.Equal(1, rgba[2]);
            Assert.Equal(4, rgba[3]);
            Assert.Equal(23, rgba[(((1 * w) + 2) * 4) + 0]);
            Assert.Equal(21, rgba[(((1 * w) + 2) * 4) + 2]);
        }

        Assert.True(ScreenshotCapture.CanCapture(TextureFormat.BGRA8UnormSrgb));
        Assert.True(ScreenshotCapture.CanCapture(TextureFormat.RGBA8Unorm));

        // The viewports' target.
        Assert.True(ScreenshotCapture.CanCapture(TextureFormat.RGBA16Float));
        Assert.False(ScreenshotCapture.CanCapture(TextureFormat.RGBA32Float));

        // A 16 bit float row: linear values, clamped and sRGB encoded to bytes (alpha stays
        // linear); the pitch holds 8 byte texels.
        ushort[] halves = [0x3C00, 0x3800, 0x0000, 0x3C00, 0x4400, 0xBC00, 0x3555, 0x3C00];
        byte[] halfRow = new byte[pitch];
        Array.Fill(halfRow, (byte)0xEE);
        MemoryMarshal.AsBytes<ushort>(halves).CopyTo(halfRow);

        byte[] fromHalf = new byte[8];
        fixed (byte* at = halfRow)
        {
            ScreenshotCapture.UnpackRows(at, pitch, 2, 1, TextureFormat.RGBA16Float, fromHalf);
        }

        Assert.Equal(255, fromHalf[0]);

        // Linear 0.5 is sRGB 0.735.
        Assert.Equal(188, fromHalf[1]);
        Assert.Equal(0, fromHalf[2]);
        Assert.Equal(255, fromHalf[3]);

        // Clamped high, then clamped low.
        Assert.Equal(255, fromHalf[4]);
        Assert.Equal(0, fromHalf[5]);

        // Linear 1/3 is sRGB 0.612.
        Assert.Equal(156, fromHalf[6]);
        Assert.Equal(255, fromHalf[7]);

        Assert.True(ScreenshotCapture.IsBgra(TextureFormat.BGRA8Unorm));
        Assert.False(ScreenshotCapture.IsBgra(TextureFormat.RGBA8UnormSrgb));
    }

    [Fact]
    public void AClearedRgba8AndBgra8TargetRoundTripsToAPngOnVulkanAndWebGpu()
    {
        IBackend? vulkan = VulkanRhi.CreateBackend(false).TryGetValue(out IBackend? created)
            ? created
            : null;
        ProbeOn(vulkan, "vulkan");

        IBackend? webgpu = WebGpuRhi.CreateBackend().TryGetValue(out IBackend? made)
            ? made
            : null;
        ProbeOn(webgpu, "webgpu");
    }

    /// A pre-rotated backbuffer holds the window's picture turned; the screenshot turns it back. A
    /// 3 by 2 picture, each pixel its own value, turned each way into the image and back is itself
    /// again.
    [Fact]
    public void APreRotatedFramesPixelsAreTurnedBackToTheWindowsPicture()
    {
        const uint w = 3;
        const uint h = 2;
        byte[] picture = new byte[w * h * 4];
        for (uint i = 0; i < w * h; i++)
        {
            for (uint c = 0; c < 4; c++)
            {
                picture[(i * 4) + c] = (byte)((i * 10) + c);
            }
        }

        ContentRotation[] turns =
            [ContentRotation.Quarter, ContentRotation.Half, ContentRotation.ThreeQuarter];
        foreach (ContentRotation turn in turns)
        {
            // Draw the picture turned into an image, as a pre-rotated frame is.
            bool swaps = ContentFit.TurnSwapsSides(turn);
            uint iw = swaps ? h : w;
            uint ih = swaps ? w : h;
            byte[] image = new byte[iw * ih * 4];
            for (uint y = 0; y < h; y++)
            {
                for (uint x = 0; x < w; x++)
                {
                    Float2 at = ContentFit.TurnPoint(new Float2(x + 0.5f, y + 0.5f), turn,
                        new Float2(w, h));
                    uint ix = (uint)at.X;
                    uint iy = (uint)at.Y;
                    for (uint c = 0; c < 4; c++)
                    {
                        image[(((iy * iw) + ix) * 4) + c] = picture[(((y * w) + x) * 4) + c];
                    }
                }
            }

            List<byte> back = [];
            ScreenshotCapture.TurnBack(image, iw, ih, turn, back);
            Assert.Equal(picture.Length, back.Count);
            for (int i = 0; i < back.Count; i++)
            {
                Assert.True(back[i] == picture[i], string.Create(CultureInfo.InvariantCulture,
                    $"turn {turn}, byte {i}"));
            }
        }
    }

    /// Clears a format texture to a colour, captures it the way the application captures the
    /// backbuffer (RenderTarget state) or the editor captures a viewport (the target already
    /// handed to the UI in ShaderRead), writes the PNG and loads it back: the pixel at (5, 5) and
    /// the size must match.
    private static void CaptureProbe(IDevice device, TextureFormat format, string name,
        ResourceState state = ResourceState.RenderTarget)
    {
        const uint w = 64;
        const uint h = 48;
        TextureDesc textureDesc = new TextureDesc
        {
            Format = format,
            Width = w,
            Height = h,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc | TextureUsage.Sampled,
            Label = "screenshot.probe",
        };

        Assert.True(device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture),
            $"{name}: the probe texture");
        TextureViewDesc viewDesc = new TextureViewDesc { Format = format };
        Assert.True(device.CreateTextureView(texture, viewDesc)
            .TryGetValue(out TextureViewHandle view), $"{name}: the probe view");
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool), $"{name}: the pool");
        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence), $"{name}: the fence");
        IQueue? queue = device.GetQueue(QueueType.Graphics);
        Assert.NotNull(queue);
        Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder),
            $"{name}: the encoder");

        // The frame: a clear to a colour with distinct channels, so a swizzle slip shows, the
        // texture left in the RenderTarget state as the host leaves the backbuffer.
        encoder!.TransitionTexture(texture, ResourceState.Undefined, ResourceState.RenderTarget);
        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = view,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.2f, 0.6f, 1.0f, 1.0f),
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);
        IRenderPassEncoder? pass = encoder.BeginRenderPass(passDesc);
        Assert.NotNull(pass);
        pass.End();
        if (state != ResourceState.RenderTarget)
        {
            encoder.TransitionTexture(texture, ResourceState.RenderTarget, state);
        }

        string path = $"screenshot_probe_{name}.png";
        _ = Core.IO.FileSystem.DeleteFile(path);

        ScreenshotCapture capture = new ScreenshotCapture();

        // Not armed: nothing.
        Assert.False(capture.Record(device, encoder, texture, format, w, h, state));
        capture.Request(path);
        Assert.True(capture.Armed);
        Assert.True(capture.Record(device, encoder, texture, format, w, h, state),
            $"{name}: recorded");
        Assert.False(capture.Armed);
        Assert.True(capture.Recorded);

        ICommandBuffer? commandBuffer = encoder.Finish();
        Assert.NotNull(commandBuffer);
        ICommandBuffer[] buffers = [commandBuffer];
        queue!.Submit(buffers, fence, 1);
        Assert.True(fence!.Wait(1), $"{name}: the fence signalled");

        Imaging.Image written = new Imaging.Image();
        Assert.True(capture.Complete(device, written).IsOk, $"{name}: completed and written");
        Assert.False(capture.Recorded);
        Assert.Equal(w, written.Width);
        Assert.Equal(h, written.Height);

        // The file, through the loader: the same pixels in RGBA order whatever the surface.
        Imaging.Image loaded = new Imaging.Image();
        Assert.True(ImageIO.LoadImage(path, loaded).IsOk, $"{name}: the PNG loads back");
        Assert.Equal(w, loaded.Width);
        Assert.Equal(h, loaded.Height);
        Assert.Equal(PixelFormat.RGBA8, loaded.Format);

        // 0.2 / 0.6 / 1.0: a UNORM probe stores the plain values; the float target holds linear
        // values, which the capture sRGB encodes (0.2 is 124, 0.6 is 203).
        Span<byte> p = loaded.PixelData[(int)((((5 * w) + 5) * 4))..];
        int wantRed = (format == TextureFormat.RGBA16Float) ? 124 : 51;
        int wantGreen = (format == TextureFormat.RGBA16Float) ? 203 : 153;
        Assert.True(int.Abs(p[0] - wantRed) <= 2, $"{name}: red {p[0]}");
        Assert.True(int.Abs(p[1] - wantGreen) <= 2, $"{name}: green {p[1]}");
        Assert.Equal(255, p[2]);
        Assert.Equal(255, p[3]);

        capture.Release(device);
        device.WaitIdle();
        pool.DestroyEncoder(ref encoder);
        device.DestroyFence(ref fence);
        device.DestroyCommandPool(ref pool);
        device.DestroyTextureView(ref view);
        device.DestroyTexture(ref texture);
        _ = Core.IO.FileSystem.DeleteFile(path);
    }

    private static void ProbeOn(IBackend? backend, string name)
    {
        if (backend == null)
        {
            // Unavailable: the probe is skipped, as the Beef's did.
            return;
        }

        try
        {
            IDevice? device = RhiTestSupport.MakeTestDevice(backend);
            if (device == null)
            {
                return;
            }

            CaptureProbe(device, TextureFormat.RGBA8Unorm, $"{name}-rgba");
            CaptureProbe(device, TextureFormat.BGRA8Unorm, $"{name}-bgra");

            // A viewport's finished target, then the viewports' real format.
            CaptureProbe(device, TextureFormat.RGBA8Unorm, $"{name}-rgba-shaderread",
                ResourceState.ShaderRead);
            CaptureProbe(device, TextureFormat.RGBA16Float, $"{name}-rgba16f",
                ResourceState.ShaderRead);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }
}
