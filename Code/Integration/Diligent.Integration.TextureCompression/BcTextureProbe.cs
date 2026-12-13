using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.Render;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Diligent.Shaders;

// ALIASED because the class and this project's namespace are both spelled TextureCompression,
// and the nearer one would shadow it.
using TexComp = Diligent.Textures.Compression.TextureCompression;

namespace Diligent.Integration.TextureCompression;

/// Builds the textures these cases sample, and renders a cube wearing one.
///
/// The cube matters: a compressed texture can only be checked by SAMPLING it, which means a
/// real pipeline, a real draw and a readback. Nothing short of that exercises the block layout
/// the upload had to get right.
internal static class BcTextureProbe
{
    /// The render target.
    public const uint Size = 128;

    /// The source texture, sixteen blocks square.
    public const uint TexSize = 64;

    /// A solid colour encoded to `format` and uploaded through the runtime's block aware
    /// layout. Invalid when the encode or the upload failed. The caller owns both handles.
    public static TextureViewHandle MakeSolidBcTexture(IDevice device, TextureFormat format,
        byte r, byte g, byte b, out TextureHandle outTexture)
    {
        ArgumentNullException.ThrowIfNull(device);

        outTexture = TextureHandle.Invalid;

        int texels = (int)TexSize * (int)TexSize;
        byte[] src = new byte[texels * 4];
        for (int i = 0; i < texels; i++)
        {
            src[(i * 4) + 0] = r;
            src[(i * 4) + 1] = g;
            src[(i * 4) + 2] = b;
            src[(i * 4) + 3] = 255;
        }

        List<byte> blocks = [];
        if (format == TextureFormat.BC6HRGBUfloat)
        {
            // The HDR leg: the same colour as linear radiance, through the BC6H encoder.
            float[] hdr = new float[texels * 4];
            for (int i = 0; i < texels; i++)
            {
                hdr[(i * 4) + 0] = r / 255.0f;
                hdr[(i * 4) + 1] = g / 255.0f;
                hdr[(i * 4) + 2] = b / 255.0f;
                hdr[(i * 4) + 3] = 1.0f;
            }

            TexComp.EncodeBlockCompressedHdr(hdr, TexSize, TexSize, 255, blocks);
        }
        else
        {
            TexComp.EncodeBlockCompressed(src, TexSize, TexSize, format, 255, blocks);
        }

        // The encoder and the RHI have to agree on the size, or the upload below would be
        // reading past the blocks or leaving some behind.
        if ((ulong)blocks.Count
            != TextureFormats.CompressedLevelBytes(format, TexSize, TexSize))
        {
            return TextureViewHandle.Invalid;
        }

        TextureDesc td = new TextureDesc
        {
            Format = format,
            Width = TexSize,
            Height = TexSize,
            MipLevelCount = 1,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "bc.probe.source",
        };

        if (!device.CreateTexture(td).TryGetValue(out TextureHandle texture))
        {
            return TextureViewHandle.Invalid;
        }

        // Uploaded exactly as the texture resource factory does: a BLOCK row pitch, and rows
        // counted in blocks rather than in texels.
        IQueue? queue = device.GetQueue(QueueType.Graphics, 0);
        if ((queue == null)
            || !queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            device.DestroyTexture(ref texture);
            return TextureViewHandle.Invalid;
        }

        TextureDataLayout layout = new TextureDataLayout
        {
            BytesPerRow = TextureFormats.CompressedRowPitch(format, TexSize),
            RowsPerImage = (TexSize + TextureFormats.BlockHeight(format) - 1)
                / TextureFormats.BlockHeight(format),
        };

        batch.WriteTexture(texture, blocks.ToArray(), layout,
            new Extent3D(TexSize, TexSize, 1), 0, 0);
        _ = batch.Submit();
        queue.DestroyTransferBatch(ref batch);

        TextureViewDesc vd = new TextureViewDesc
        {
            Format = format,
            Dimension = TextureViewDimension.Texture2D,
        };

        if (!device.CreateTextureView(texture, vd).TryGetValue(out TextureViewHandle view))
        {
            device.DestroyTexture(ref texture);
            return TextureViewHandle.Invalid;
        }

        outTexture = texture;
        return view;
    }

    /// An 8x8 RGBA8 texture uploaded with a PADDED row pitch: red texels then blue padding on
    /// every row. A backend that ignores the layout's row pitch reads the padding as the next
    /// row's texels and the cube comes out half blue.
    public static TextureViewHandle MakePaddedRgba8Texture(IDevice device,
        out TextureHandle outTexture)
    {
        ArgumentNullException.ThrowIfNull(device);

        outTexture = TextureHandle.Invalid;

        const uint Edge = 8;

        // Thirty two bytes of padding per row.
        const uint BytesPerRow = (Edge * 4) + 32;

        byte[] src = new byte[(int)BytesPerRow * (int)Edge];
        for (uint y = 0; y < Edge; y++)
        {
            int row = (int)y * (int)BytesPerRow;
            for (uint x = 0; x < (BytesPerRow / 4); x++)
            {
                bool padding = x >= Edge;
                src[row + (x * 4) + 0] = padding ? (byte)20 : (byte)230;
                src[row + (x * 4) + 1] = 20;
                src[row + (x * 4) + 2] = padding ? (byte)230 : (byte)20;
                src[row + (x * 4) + 3] = 255;
            }
        }

        TextureDesc td = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Edge,
            Height = Edge,
            MipLevelCount = 1,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "padded.probe.source",
        };

        if (!device.CreateTexture(td).TryGetValue(out TextureHandle texture))
        {
            return TextureViewHandle.Invalid;
        }

        IQueue? queue = device.GetQueue(QueueType.Graphics, 0);
        if ((queue == null)
            || !queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            device.DestroyTexture(ref texture);
            return TextureViewHandle.Invalid;
        }

        TextureDataLayout layout = new TextureDataLayout
        {
            BytesPerRow = BytesPerRow,
            RowsPerImage = Edge,
        };

        batch.WriteTexture(texture, src, layout, new Extent3D(Edge, Edge, 1), 0, 0);
        Result submitted = batch.Submit();
        queue.DestroyTransferBatch(ref batch);

        if (submitted.IsError)
        {
            device.DestroyTexture(ref texture);
            return TextureViewHandle.Invalid;
        }

        TextureViewDesc vd = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
        };

        if (!device.CreateTextureView(texture, vd).TryGetValue(out TextureViewHandle view))
        {
            device.DestroyTexture(ref texture);
            return TextureViewHandle.Invalid;
        }

        outTexture = texture;
        return view;
    }

    /// A screen filling unlit cube wearing `albedo`, read back as LDR.
    ///
    /// UNLIT with a white base colour, so the sampled texel passes straight through and what
    /// comes back is the decoded block rather than the decoded block times some lighting.
    public static CapturedImage RenderTexturedCube(BcProbeFixture fixture,
        TextureViewHandle albedo)
    {
        ArgumentNullException.ThrowIfNull(fixture);

        IDevice device = fixture.Device!;
        ShaderSystem shaders = fixture.Shaders!;

        using PipelineStateCache psoCache = new PipelineStateCache(shaders, device);
        using MaterialSystem materials = new MaterialSystem();
        if (materials.Initialize(device).IsError)
        {
            return new CapturedImage();
        }

        using MeshRenderer meshRenderer = new MeshRenderer(device, shaders, psoCache, materials,
            2);
        if (meshRenderer.Initialize().IsError)
        {
            return new CapturedImage();
        }

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using TonemapPass tonemap = new TonemapPass(device, shaders, 2);
        if (tonemap.Initialize().IsError)
        {
            return new CapturedImage();
        }

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, tonemap);

        StaticMesh cubeMesh = Primitives.Cube(3.2f);
        Material mat = MaterialPresets.CreateUnlit("bc.probe", new Float4(1, 1, 1, 1));
        mat.SetDefaultTexture("AlbedoMap", albedo);

        using ExtractedScene scene = new ExtractedScene();
        MeshRenderData cube = scene.Add<MeshRenderData>();
        cube.World = Float4x4.RotationY(0.3f) * Float4x4.RotationX(0.2f);
        cube.WorldCenter = new Float3(0, 0, 0);
        cube.Mesh = cubeMesh;
        cube.Material = mat;
        cube.Category = RenderCategories.Opaque;

        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 0, 4), new Float3(0, 0, 0),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f),
            Position = new Float3(0, 0, 4),
        };

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "bc.probe.target",
        };

        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target))
        {
            return new CapturedImage();
        }

        TextureViewHandle targetView = TextureViewHandle.Invalid;
        ICommandPool? pool = null;
        IFence? fence = null;
        try
        {
            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            };

            if (!device.CreateTextureView(target, viewDesc).TryGetValue(out targetView)
                || !device.CreateCommandPool(QueueType.Graphics).TryGetValue(out pool)
                || !device.CreateFence(0).TryGetValue(out fence))
            {
                return new CapturedImage();
            }

            IQueue? queue = device.GetQueue(QueueType.Graphics);
            if (queue == null)
            {
                return new CapturedImage();
            }

            ViewSettings settings = new ViewSettings
            {
                Clear = ClearColor.Black,
                TargetTexture = target,
                TargetFinalState = ResourceState.CopySrc,
            };

            settings.Post.BloomEnabled = false;

            for (uint i = 0; i < 2; i++)
            {
                if (!pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
                {
                    return new CapturedImage();
                }

                settings.TargetCurrentState = (i == 0)
                    ? ResourceState.Undefined
                    : ResourceState.CopySrc;
                frame.Begin(encoder, i % 2);
                _ = frame.AddView(scene, camera, settings, targetView,
                    TextureFormat.RGBA8Unorm, Size, Size);
                frame.End();

                ICommandBuffer? commandBuffer = encoder.Finish();
                if (commandBuffer == null)
                {
                    pool.DestroyEncoder(ref encoder);
                    return new CapturedImage();
                }

                ICommandBuffer[] buffers = [commandBuffer];
                queue.Submit(buffers, fence, (ulong)i + 1);
                _ = fence.Wait((ulong)i + 1, ulong.MaxValue);
                pool.DestroyEncoder(ref encoder);
            }

            CapturedImage image = RhiTestSupport.Readback(device, target, Size, Size);
            device.WaitIdle();
            return image;
        }
        finally
        {
            if (fence != null)
            {
                device.DestroyFence(ref fence);
            }

            if (pool != null)
            {
                device.DestroyCommandPool(ref pool);
            }

            if (targetView.IsValid)
            {
                device.DestroyTextureView(ref targetView);
            }

            device.DestroyTexture(ref target);
        }
    }

    /// Lit pixels whose given channel is the clear winner. The black background never counts.
    public static uint CountDominant(CapturedImage img, int channel)
    {
        ArgumentNullException.ThrowIfNull(img);

        uint count = 0;
        for (uint y = 0; y < img.Height; y++)
        {
            for (uint x = 0; x < img.Width; x++)
            {
                Span<byte> p = img.At(x, y);
                uint r = p[0];
                uint g = p[1];
                uint b = p[2];
                if ((r + g + b) < 90)
                {
                    // Background.
                    continue;
                }

                uint v = (channel == 0) ? r : ((channel == 1) ? g : b);
                uint other = (channel == 0)
                    ? System.Math.Max(g, b)
                    : ((channel == 1) ? System.Math.Max(r, b) : System.Math.Max(r, g));
                if (v > (other + 40))
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// The brightest pixel's colour, which is the cube face most head on.
    public static void BrightestRgb(CapturedImage img, out uint outR, out uint outG,
        out uint outB)
    {
        ArgumentNullException.ThrowIfNull(img);

        uint best = 0;
        outR = 0;
        outG = 0;
        outB = 0;

        for (uint y = 0; y < img.Height; y++)
        {
            for (uint x = 0; x < img.Width; x++)
            {
                uint luma = img.Luma(x, y);
                if (luma > best)
                {
                    best = luma;
                    Span<byte> p = img.At(x, y);
                    outR = p[0];
                    outG = p[1];
                    outB = p[2];
                }
            }
        }
    }

    /// Whether the device can actually sample the format. BC is desktop and ASTC is mobile, so
    /// a desktop GPU usually lacks ASTC and that leg skips itself rather than failing.
    public static bool SupportsSampled(IDevice device, TextureFormat format)
    {
        ArgumentNullException.ThrowIfNull(device);

        return device.GetFormatSupport(format).HasFlag(FormatSupport.Texture);
    }
}
