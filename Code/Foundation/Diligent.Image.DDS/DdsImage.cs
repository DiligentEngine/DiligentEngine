using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Image.DDS;

/// A parsed DDS: the header's facts, plus the payload bytes exactly as the file holds them.
///
/// The payload is LAYER MAJOR, each layer's levels nought through the last concatenated and each
/// level tight, which is the file's own order, so a pass through to a cooked texture is a copy
/// rather than a repack.
public sealed class DdsImage
{
    public uint Width { get; set; }

    public uint Height { get; set; }

    public uint MipLevels { get; set; } = 1;

    /// Six times the array size for a cubemap.
    public uint ArrayLayers { get; set; } = 1;

    public bool Cubemap { get; set; }

    public DdsFormat Format { get; set; } = DdsFormat.Unknown;

    /// A DX10 header NAMES the DXGI format, so whether it is sRGB is a fact of the file; a legacy
    /// FourCC header says nothing about colour space and a reader falls back on usage.
    public bool ColorSpaceKnown { get; set; }

    public List<byte> Data { get; } = [];

    public uint LevelWidth(uint level)
    {
        uint w = Width >> (int)level;
        return (w > 0) ? w : 1;
    }

    public uint LevelHeight(uint level)
    {
        uint h = Height >> (int)level;
        return (h > 0) ? h : 1;
    }

    public int LevelSize(uint level) =>
        DdsFormats.LevelBytes(Format, LevelWidth(level), LevelHeight(level));

    /// The bytes of one whole layer, which is its mip chain.
    public int LayerSize()
    {
        int total = 0;
        for (uint level = 0; level < MipLevels; level++)
        {
            total += LevelSize(level);
        }

        return total;
    }

    public int LevelOffset(uint layer, uint level)
    {
        int offset = LayerSize() * (int)layer;
        for (uint l = 0; l < level; l++)
        {
            offset += LevelSize(l);
        }

        return offset;
    }

    /// One level's bytes, or an empty span when the payload does not reach it.
    public Span<byte> Level(uint layer, uint level)
    {
        int offset = LevelOffset(layer, level);
        int size = LevelSize(level);
        if ((offset + size) > Data.Count)
        {
            return default;
        }

        return CollectionsMarshal.AsSpan(Data).Slice(offset, size);
    }
}
