using System;
using System.Collections.Generic;
using Diligent.RHI;

namespace Diligent.Textures.Resource;

/// Working out what a cooked payload contains, and where each piece goes.
///
/// Separated from the factory because it is ARITHMETIC over a record and a byte count, and
/// arithmetic that decides how far into a buffer to read deserves to be checkable without
/// standing up a device.
public static class TextureUpload
{
    /// The writes a payload of payloadBytes supports, in order.
    ///
    /// A TRUNCATED payload yields the levels it can satisfy and stops. Uploading what exists beats
    /// both alternatives: refusing gives a black texture with no clue why, and reading past the
    /// end is a crash somewhere else entirely.
    public static void EnumerateWrites(TextureResource record, int payloadBytes,
        List<TextureUploadWrite> outWrites)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(outWrites);

        if ((payloadBytes <= 0) || (record.Width == 0) || (record.Height == 0))
        {
            return;
        }

        if (record.Shape == TextureShape.Cubemap)
        {
            EnumerateCubeFaces(record, payloadBytes, outWrites);
            return;
        }

        EnumerateMipChain(record, payloadBytes, outWrites);
    }

    /// Six faces at mip zero, in +X, -X, +Y, -Y, +Z, -Z order: the cook concatenates them in that
    /// order and each is one layer write.
    private static void EnumerateCubeFaces(TextureResource record, int payloadBytes,
        List<TextureUploadWrite> outWrites)
    {
        bool compressed = TextureFormats.IsCompressed(record.Format);
        int faceBytes = compressed
            ? (int)TextureFormats.CompressedLevelBytes(record.Format, record.Width, record.Height)
            : (int)record.Width * (int)record.Height
                * (int)TextureData.GetBytesPerPixel(record.Format);

        if (faceBytes <= 0)
        {
            return;
        }

        for (uint face = 0; face < 6; face++)
        {
            int offset = (int)face * faceBytes;
            if ((offset + faceBytes) > payloadBytes)
            {
                break;
            }

            TextureUploadWrite write = new TextureUploadWrite
            {
                Offset = offset,
                ByteCount = faceBytes,
                Layout = new TextureDataLayout
                {
                    BytesPerRow = compressed
                        ? TextureFormats.CompressedRowPitch(record.Format, record.Width)
                        : record.Width * TextureData.GetBytesPerPixel(record.Format),
                    RowsPerImage = compressed
                        ? RowsOfBlocks(record.Format, record.Height)
                        : record.Height,
                },
                Extent = new Extent3D(record.Width, record.Height, 1),
                MipLevel = 0,
                ArrayLayer = face,
            };

            outWrites.Add(write);
        }
    }

    /// The concatenated chain, largest level first. A payload holding only level zero uploads only
    /// that.
    private static void EnumerateMipChain(TextureResource record, int payloadBytes,
        List<TextureUploadWrite> outWrites)
    {
        bool compressed = TextureFormats.IsCompressed(record.Format);
        uint bytesPerPixel = TextureData.GetBytesPerPixel(record.Format);

        int offset = 0;
        uint levelWidth = record.Width;
        uint levelHeight = record.Height;

        for (uint level = 0; level < record.MipLevels; level++)
        {
            // A compressed level is measured by its BLOCK footprint, never per texel: an 8x8 BC7
            // level is four blocks, and a 1x1 one still costs a whole block.
            int levelBytes = compressed
                ? (int)TextureFormats.CompressedLevelBytes(record.Format, levelWidth, levelHeight)
                : (int)levelWidth * (int)levelHeight * (int)bytesPerPixel;

            if ((levelBytes <= 0) || ((offset + levelBytes) > payloadBytes))
            {
                break;
            }

            TextureUploadWrite write = new TextureUploadWrite
            {
                Offset = offset,
                ByteCount = levelBytes,
                Layout = new TextureDataLayout
                {
                    BytesPerRow = compressed
                        ? TextureFormats.CompressedRowPitch(record.Format, levelWidth)
                        : levelWidth * bytesPerPixel,
                    RowsPerImage = compressed
                        ? RowsOfBlocks(record.Format, levelHeight)
                        : levelHeight,
                },
                Extent = new Extent3D(levelWidth, levelHeight, 1),
                MipLevel = level,
                ArrayLayer = 0,
            };

            outWrites.Add(write);

            offset += levelBytes;
            levelWidth = uint.Max(1u, levelWidth >> 1);
            levelHeight = uint.Max(1u, levelHeight >> 1);
        }
    }

    /// Block rows, which is the RowsPerImage a compressed upload wants: the height rounded up to
    /// whole blocks, because a partial block still occupies one.
    private static uint RowsOfBlocks(TextureFormat format, uint height)
    {
        uint blockHeight = TextureFormats.BlockHeight(format);
        return (height + blockHeight - 1) / blockHeight;
    }
}
