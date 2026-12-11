using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Pipeline.Core;
using Diligent.RHI;
using Diligent.Textures.Compression;
using static Diligent.RHI.TextureFormats;
using SourceUsage = Diligent.Textures.Compression.TextureUsage;

namespace Diligent.Textures.Pipeline;

/// Turning a cooked texture's pixels into block bytes when the policy says to.
///
/// Every entry point here DECLINES quietly: an encoder that refuses, or a policy that picks no
/// compressed format, leaves the uncompressed pixels and the uncompressed format exactly as they
/// were. A cook that produced nothing would be worse than one that produced a larger texture.
public static class TextureCompress
{
    /// The compressed family profile for a cook: the target's own capabilities, or the always warm
    /// desktop host when there is no target, which is the editor's development loop.
    public static TargetProfile ProfileFor(AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return new TargetProfile(context.Target.Bc, context.Target.Astc, context.Target.Etc2);
    }

    /// Encodes an RGBA8 mip chain in place when the policy picks a block format, and updates the
    /// format to match. The chain is levels nought to N tightly concatenated, and the compressed one
    /// replaces it one for one.
    ///
    /// `jobs`, when the cook has one, fans each level's block rows out over it.
    public static void MaybeCompress(List<byte> pixels, uint width, uint height, uint mipLevels,
        bool srgb, SourceUsage usage, CompressionChoice choice, TargetProfile profile,
        ref TextureFormat format, JobSystem? jobs = null)
    {
        ArgumentNullException.ThrowIfNull(pixels);

        if (choice == CompressionChoice.None)
        {
            return;
        }

        // Whether there is alpha decides colour between the small opaque format and the large one,
        // so level nought is scanned for a texel that is not fully opaque.
        bool hasAlpha = false;
        int texels = (int)width * (int)height;
        for (int i = 0; i < texels; i++)
        {
            if (pixels[(i * 4) + 3] != 255)
            {
                hasAlpha = true;
                break;
            }
        }

        // The channel sniff for the mask guard: a packed mask must not cook to the single channel
        // format, which would keep red and drop the rest. A grey one still does.
        bool multiChannel = TextureCompression.HasDistinctChannels(
            CollectionsMarshal.AsSpan(pixels), width, height);

        TextureFormat chosen = TextureCompression.ResolveCompressedFormat(usage, srgb, hasAlpha,
            multiChannel, choice, width, height, profile, format);
        if (!IsCompressed(chosen))
        {
            // The policy declined, so the chain and the format stand.
            return;
        }

        byte quality = (choice == CompressionChoice.Quality) ? (byte)255 : (byte)128;

        List<byte> encoded = [];
        int sourceOffset = 0;
        uint levelWidth = width;
        uint levelHeight = height;
        for (uint level = 0; level < mipLevels; level++)
        {
            int levelBytes = (int)levelWidth * (int)levelHeight * 4;
            int before = encoded.Count;
            TextureCompression.EncodeBlockCompressed(
                CollectionsMarshal.AsSpan(pixels).Slice(sourceOffset, levelBytes), levelWidth,
                levelHeight, chosen, quality, encoded, jobs);
            if (encoded.Count == before)
            {
                // The encode failed, so the uncompressed chain stands.
                return;
            }

            sourceOffset += levelBytes;
            levelWidth = (levelWidth > 1) ? levelWidth / 2 : 1;
            levelHeight = (levelHeight > 1) ? levelHeight / 2 : 1;
        }

        pixels.Clear();
        pixels.AddRange(encoded);
        format = chosen;
    }

    /// The high dynamic range counterpart, over ONE level: a sky carries no mip chain.
    public static void MaybeCompressHdr(List<byte> pixels, uint width, uint height,
        SourceUsage usage, CompressionChoice choice, TargetProfile profile,
        ref TextureFormat format)
    {
        ArgumentNullException.ThrowIfNull(pixels);

        if (choice == CompressionChoice.None)
        {
            return;
        }

        TextureFormat chosen = TextureCompression.ResolveCompressedFormat(usage, false, false, true,
            choice, width, height, profile, format);
        if (chosen != TextureFormat.BC6HRGBUfloat)
        {
            // The policy declined, or a mis-tagged usage picked a low range format.
            return;
        }

        byte quality = (choice == CompressionChoice.Quality) ? (byte)255 : (byte)128;
        List<byte> encoded = [];
        TextureCompression.EncodeBlockCompressedHdr(
            MemoryMarshal.Cast<byte, float>(CollectionsMarshal.AsSpan(pixels)), width, height,
            quality, encoded);
        if ((ulong)encoded.Count != CompressedLevelBytes(chosen, width, height))
        {
            // The encoder refused, so the uncompressed level stands.
            return;
        }

        pixels.Clear();
        pixels.AddRange(encoded);
        format = chosen;
    }
}
