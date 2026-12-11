using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using AstcEnc;
using Diligent.Core;
using Diligent.RHI;
using static AstcEnc.AstcEncNative;
using static Bc7Enc.Bc7EncNative;
using static Diligent.Core.Math;
using static Diligent.RHI.TextureFormats;

namespace Diligent.Textures.Compression;

/// The format POLICY and the encoder dispatch: given what a source is for and what the export target
/// can decode, pick a cooked format, and encode one mip level into it.
///
/// Cook and import time only, and free of any interface, which is the pipeline's rule. The BC formats
/// go through bc7enc block by block, ASTC through astcenc as a whole image, and BC6H through the
/// engine's own encoder, since nothing vendorable writes one.
///
/// The RHI has a TextureUsage of its own, meaning what a texture is BOUND as, so the semantic one is
/// spelled out as `SourceUsage` where both are in scope, which is the Beef's typealias.
public static unsafe class TextureCompression
{
    /// Bytes one mip level of a block compressed format occupies, rounded up to whole 4x4 blocks.
    /// The cook asserts the encoder produced exactly this.
    public static ulong BlockCompressedSize(TextureFormat format, uint width, uint height) =>
        CompressedLevelBytes(format, width, height);

    /// The cooked format for a source, or `uncompressed` when the policy says not to compress: an
    /// authored None, a small or interface texture, or a target with no family this build can
    /// encode.
    ///
    /// `sRGB` picks the Srgb variants. `hasAlpha` splits colour into BC1 when opaque and BC7 when
    /// not. `multiChannel` is the cook's cheap channel sniff: a packed mask carrying three
    /// meaningful channels cannot go to BC4, which would keep red and silently drop the rest.
    public static TextureFormat ResolveCompressedFormat(TextureUsage usage, bool sRGB,
        bool hasAlpha, bool multiChannel, CompressionChoice choice, uint width, uint height,
        TargetProfile profile, TextureFormat uncompressed)
    {
        // The escape hatches: an authored None, and anything small enough that interface art and
        // pixel art would visibly suffer.
        if (choice == CompressionChoice.None)
        {
            return uncompressed;
        }

        if ((width <= 64) && (height <= 64))
        {
            return uncompressed;
        }

        if (usage == TextureUsage.HDR)
        {
            // BC6H unsigned is part of the same BC feature already required on desktop and in
            // desktop browsers. The mobile ASTC HDR variant is the follow up.
            return profile.Bc ? TextureFormat.BC6HRGBUfloat : uncompressed;
        }

        // BC first where a profile has both, desktop and desktop browsers being the case.
        if (profile.Bc)
        {
            switch (usage)
            {
                case TextureUsage.Color:
                    if (hasAlpha || (choice == CompressionChoice.Quality))
                    {
                        return sRGB
                            ? TextureFormat.BC7RGBAUnormSrgb
                            : TextureFormat.BC7RGBAUnorm;
                    }

                    // Opaque, and not forced.
                    return sRGB ? TextureFormat.BC1RGBAUnormSrgb : TextureFormat.BC1RGBAUnorm;
                case TextureUsage.Normal:
                    // BC7 linear, NOT BC5: the shaders decode rgb * 2 - 1, and BC5 carries no blue,
                    // so z decodes to -1 and the surface shades white. Same one byte per texel as
                    // BC5 would cost. BC5 with shader side z reconstruction is the deferred step.
                    return TextureFormat.BC7RGBAUnorm;
                case TextureUsage.Mask:
                    // A packed mask authored as one carries THREE meaningful channels, and BC4 would
                    // keep only red. The sniff routes those to BC7 linear; a true single channel
                    // mask stays on BC4.
                    return multiChannel ? TextureFormat.BC7RGBAUnorm : TextureFormat.BC4RUnorm;
                case TextureUsage.HDR:
                default:
                    // Answered above.
                    return uncompressed;
            }
        }

        if (profile.Astc)
        {
            // ASTC has no per usage split the way BC does: one 4x4 block encodes RGBA, and the
            // semantic reaches the encoder as a flag rather than as a format. sRGB only meaningfully
            // applies to colour, so a normal map or a mask stays linear.
            return (sRGB && (usage == TextureUsage.Color))
                ? TextureFormat.ASTC4x4UnormSrgb
                : TextureFormat.ASTC4x4Unorm;
        }

        // ETC2, and any other family, stay uncompressed.
        return uncompressed;
    }

    /// Whether any texel's green or blue differs from its red by more than `tolerance`.
    ///
    /// The mask guard, and the editor's "cooks to" preview. A packed mask reads true; a grey
    /// roughness, occlusion or height map reads false. The default tolerance absorbs the chroma
    /// noise a JPEG source leaves on a grey image.
    public static bool HasDistinctChannels(ReadOnlySpan<byte> rgba, uint width, uint height,
        byte tolerance = 8)
    {
        if (rgba.IsEmpty)
        {
            return false;
        }

        int texels = (int)width * (int)height;
        int tol = tolerance;
        for (int i = 0; i < texels; i++)
        {
            int r = rgba[(i * 4) + 0];
            int g = rgba[(i * 4) + 1];
            int b = rgba[(i * 4) + 2];
            if ((Abs(g - r) > tol) || (Abs(b - r) > tol))
            {
                return true;
            }
        }

        return false;
    }

    /// Encodes one mip level of tightly packed RGBA8, being width times height times four bytes,
    /// into `format`'s block bytes. The APPENDED bytes are exactly BlockCompressedSize; nothing is
    /// appended when the format is one this build cannot encode, which the caller sees as an empty
    /// result.
    ///
    /// Edge blocks on a level that is not a multiple of four are clamp padded from the border
    /// texels. `quality` runs 0 to 255 and maps onto each encoder's own effort scale. `jobs`, when
    /// given, fans the BLOCK ROWS out over the job system. Each row writes its own slice of the
    /// output and every block encodes on its own, the encoders keeping no state past the one time
    /// init, so the result is byte identical to the serial loop.
    public static void EncodeBlockCompressed(ReadOnlySpan<byte> rgba, uint width, uint height,
        TextureFormat format, byte quality, List<byte> outBytes, JobSystem? jobs = null)
    {
        ArgumentNullException.ThrowIfNull(outBytes);

        if (rgba.IsEmpty || (width == 0) || (height == 0) || !IsCompressed(format))
        {
            return;
        }

        // ASTC is a whole image codec rather than a block one, so it has its own path.
        if ((format == TextureFormat.ASTC4x4Unorm) || (format == TextureFormat.ASTC4x4UnormSrgb))
        {
            EncodeAstc(rgba, width, height, format == TextureFormat.ASTC4x4UnormSrgb, quality,
                outBytes);
            return;
        }

        int blockBytes = BlockBytesFor(format);
        if (blockBytes == 0)
        {
            // BC2, BC6H and anything else this path does not write.
            return;
        }

        // One time global table init for the block encoders, which is idempotent and cheap after the
        // first call, so every entry point simply asks for it.
        bc7encc_init();

        uint blocksX = (width + 3) / 4;
        uint blocksY = (height + 3) / 4;
        int start = outBytes.Count;
        CollectionsMarshal.SetCount(outBytes,
            start + (int)BlockCompressedSize(format, width, height));

        // The BC1 and BC3 encoder takes a level up to its own maximum; the BC7 one takes an uber
        // level of 0 to 4, off the same 0 to 255 quality.
        //
        // The DEFAULT maps to uber 0, which is bc7enc's own default: the mid level cost about four
        // times as much for a fraction of a decibel, which on a 4k texture is most of a minute of
        // CPU. Only an explicit top quality asks for the export grade effort.
        uint rgbcxLevel = (quality * bc7encc_rgbcx_max_level()) / 255;
        uint uberLevel = (quality >= 255) ? 4u : ((quality >= 192) ? 2u : 0u);

        int rowBytes = (int)blocksX * blockBytes;

        // The rows write into disjoint slices of one array, which a worker cannot do through a List:
        // the bytes are encoded into an array and copied in once every row is done.
        byte[] rows = new byte[(int)blocksY * rowBytes];
        byte[] source = rgba.ToArray();

        void EncodeRow(int y)
        {
            Span<byte> block = stackalloc byte[64];
            int offset = y * rowBytes;
            for (uint x = 0; x < blocksX; x++)
            {
                GatherBlock(source, width, height, x, (uint)y, block);
                fixed (byte* destination = &rows[offset])
                fixed (byte* pixels = block)
                {
                    switch (format)
                    {
                        case TextureFormat.BC1RGBAUnorm:
                        case TextureFormat.BC1RGBAUnormSrgb:
                            bc7encc_encode_bc1(rgbcxLevel, destination, pixels, 1, 0);
                            break;
                        case TextureFormat.BC3RGBAUnorm:
                        case TextureFormat.BC3RGBAUnormSrgb:
                            bc7encc_encode_bc3(rgbcxLevel, destination, pixels);
                            break;
                        case TextureFormat.BC4RUnorm:
                        case TextureFormat.BC4RSnorm:
                            bc7encc_encode_bc4(destination, pixels, 4);
                            break;
                        case TextureFormat.BC5RGUnorm:
                        case TextureFormat.BC5RGSnorm:
                            bc7encc_encode_bc5(destination, pixels, 0, 1, 4);
                            break;
                        case TextureFormat.BC7RGBAUnorm:
                        case TextureFormat.BC7RGBAUnormSrgb:
                            bc7encc_encode_bc7(destination, pixels, uberLevel);
                            break;
                        default:
                            // Unreachable: BlockBytesFor already rejected it.
                            return;
                    }
                }

                offset += blockBytes;
            }
        }

        if (jobs != null)
        {
            jobs.ParallelFor((int)blocksY, EncodeRow);
        }
        else
        {
            for (int y = 0; y < (int)blocksY; y++)
            {
                EncodeRow(y);
            }
        }

        rows.CopyTo(CollectionsMarshal.AsSpan(outBytes)[start..]);
    }

    /// Encodes one level of tightly packed RGBA32F into BC6H unsigned, which is the HDR row of the
    /// policy above. Kept beside the block dispatch so a caller finds both formats' entry points in
    /// one place; the encoder itself is the engine's own, in Bc6hEncoder.
    public static void EncodeBlockCompressedHdr(ReadOnlySpan<float> rgba, uint width, uint height,
        byte quality, List<byte> outBytes) =>
        Bc6hEncoder.Encode(rgba, width, height, quality, outBytes);

    /// The bytes one 4x4 block of a format this dispatcher can WRITE occupies, or nought for a
    /// format it cannot. Distinct from the RHI's block size, which answers for every format the
    /// device can sample rather than only those this build encodes.
    private static int BlockBytesFor(TextureFormat format) => format switch
    {
        TextureFormat.BC1RGBAUnorm or TextureFormat.BC1RGBAUnormSrgb or TextureFormat.BC4RUnorm
            or TextureFormat.BC4RSnorm => 8,
        TextureFormat.BC3RGBAUnorm or TextureFormat.BC3RGBAUnormSrgb or TextureFormat.BC5RGUnorm
            or TextureFormat.BC5RGSnorm or TextureFormat.BC7RGBAUnorm
            or TextureFormat.BC7RGBAUnormSrgb => 16,
        _ => 0,
    };

    /// The 4x4 RGBA block at a block coordinate, with source coordinates clamped so an edge block on
    /// a level that is not a multiple of four pads from its border texels.
    private static void GatherBlock(ReadOnlySpan<byte> rgba, uint width, uint height, uint bx,
        uint by, Span<byte> outBlock)
    {
        for (uint py = 0; py < 4; py++)
        {
            uint sy = uint.Min((by * 4) + py, height - 1);
            for (uint px = 0; px < 4; px++)
            {
                uint sx = uint.Min((bx * 4) + px, width - 1);
                int src = (int)((((sy * width) + sx)) * 4);
                int dst = (int)((((py * 4) + px)) * 4);
                outBlock[dst + 0] = rgba[src + 0];
                outBlock[dst + 1] = rgba[src + 1];
                outBlock[dst + 2] = rgba[src + 2];
                outBlock[dst + 3] = rgba[src + 3];
            }
        }
    }

    /// ASTC takes the WHOLE level and writes the packed 4x4 blocks itself. Single threaded, this
    /// being a cook and not a hot path. Nothing is appended on any encoder error.
    private static void EncodeAstc(ReadOnlySpan<byte> rgba, uint width, uint height, bool srgb,
        byte quality, List<byte> outBytes)
    {
        AstcProfile profile = srgb ? AstcProfile.LdrSrgb : AstcProfile.Ldr;
        float effort = ASTCENC_PRE_FASTEST
            + ((quality / 255.0f) * (ASTCENC_PRE_THOROUGH - ASTCENC_PRE_FASTEST));

        AstcConfig config = default;
        if (astcenc_config_init(profile, 4, 4, 1, effort, 0, &config) != AstcError.Success)
        {
            return;
        }

        void* context = null;
        if (astcenc_context_alloc(&config, 1, &context, null) != AstcError.Success)
        {
            return;
        }

        try
        {
            int start = outBytes.Count;
            int size = (int)BlockCompressedSize(TextureFormat.ASTC4x4Unorm, width, height);
            CollectionsMarshal.SetCount(outBytes, start + size);

            // The codec only READS the image when compressing, so handing it the source is safe even
            // though the parameter is not const; the span is copied to a pinned array because a
            // ReadOnlySpan cannot be handed to native code as a slice pointer.
            byte[] source = rgba.ToArray();
            bool ok;
            fixed (byte* pixels = source)
            fixed (byte* destination = &CollectionsMarshal.AsSpan(outBytes)[start])
            {
                void* slice = pixels;
                AstcImage image = new AstcImage
                {
                    DimX = width,
                    DimY = height,
                    DimZ = 1,
                    DataType = AstcType.U8,
                    Data = &slice,
                };
                AstcSwizzle swizzle = AstcSwizzle.Identity;
                ok = astcenc_compress_image(context, &image, &swizzle, destination, (nuint)size, 0)
                    == AstcError.Success;
            }

            if (!ok)
            {
                CollectionsMarshal.SetCount(outBytes, start);
            }
        }
        finally
        {
            astcenc_context_free(context);
        }
    }
}
