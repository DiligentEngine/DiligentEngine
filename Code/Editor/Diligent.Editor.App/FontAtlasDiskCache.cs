using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Fonts;
using Diligent.Fonts.DistanceField;
using Diligent.Fonts.TrueType;
using Diligent.VFS;

namespace Diligent.Editor.App;

/// The disk-backed IFontAtlasCache for the editor's MSDF UI fonts. The startup bake (msdfgen over
/// two full families) dominates the launch-to-first-frame gap; this caches the baked
/// DistanceFieldFontAtlas keyed by the font's bytes plus the bake options, so every launch after the
/// first loads the atlas in milliseconds. Coverage atlases and non-TTF fonts are declined: cheap, or
/// without a stable byte identity here.
///
/// THE FILE IS WRITTEN AND READ FIELD BY FIELD with `BinaryPrimitives`, little endian, where the
/// Beef copied its packed structs whole. The bytes and their order are the same, and the layout no
/// longer depends on what the compiler does with a struct.
public sealed class FontAtlasDiskCache : IFontAtlasCache
{
    /// Bump on any layout change: old cache files then miss and rebake. 3: regions key by glyph
    /// index, followed by the codepoint to glyph map. 4: a distance field atlas carries the true
    /// distance in alpha (MTSDF). 5: a distance field bake takes the outline's nonzero fill for its
    /// signs, so an atlas cached before it may hold specks. 6: a font's size is its em square, so an
    /// atlas cached before it was baked at the old scale.
    private const uint CacheFormatVersion = 6;

    private const uint CacheMagic = 0x43414644; // 'DFAC'

    /// Magic, version, key, pixel range, white U and V, width, height, region count, glyph map
    /// count, pixel bytes.
    private const int HeaderBytes = (4 * 2) + 8 + (4 * 3) + (4 * 5);

    /// Glyph, x, y, width, height, offset x and y, advance x.
    private const int RegionBytes = 4 + (2 * 4) + (4 * 3);

    private const int MappingBytes = 4 + 4;

    private readonly string m_directory;

    /// The directory is created on the first Store; a missing one just means misses.
    public FontAtlasDiskCache(string directory) => m_directory = directory;

    public IFontAtlas? TryLoad(IFont font, FontLoadOptions options)
    {
        if (!KeyFor(font, options, out ulong key))
        {
            return null;
        }

        NativeFileSystem fs = new NativeFileSystem(m_directory);
        List<byte> bytes = [];
        if (!TryRead(fs, FileNameFor(key), bytes))
        {
            return null;
        }


        ReadOnlySpan<byte> blob = System.Runtime.InteropServices.CollectionsMarshal
            .AsSpan(bytes);
        if (blob.Length < HeaderBytes)
        {
            return null;
        }

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(blob);
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(blob[4..]);
        ulong storedKey = BinaryPrimitives.ReadUInt64LittleEndian(blob[8..]);
        float pixelRange = BinaryPrimitives.ReadSingleLittleEndian(blob[16..]);
        float whiteU = BinaryPrimitives.ReadSingleLittleEndian(blob[20..]);
        float whiteV = BinaryPrimitives.ReadSingleLittleEndian(blob[24..]);
        uint width = BinaryPrimitives.ReadUInt32LittleEndian(blob[28..]);
        uint height = BinaryPrimitives.ReadUInt32LittleEndian(blob[32..]);
        uint regionCount = BinaryPrimitives.ReadUInt32LittleEndian(blob[36..]);
        uint glyphMapCount = BinaryPrimitives.ReadUInt32LittleEndian(blob[40..]);
        uint pixelBytes = BinaryPrimitives.ReadUInt32LittleEndian(blob[44..]);
        if ((magic != CacheMagic) || (version != CacheFormatVersion) || (storedKey != key)
            || (width == 0) || (height == 0) || (pixelBytes != width * height * 4))
        {
            return null;
        }

        long needed = HeaderBytes + ((long)regionCount * RegionBytes)
            + ((long)glyphMapCount * MappingBytes) + pixelBytes;
        if (blob.Length < needed)
        {
            return null;
        }

        DistanceFieldFontAtlas atlas = new DistanceFieldFontAtlas();
        atlas.SetPixelRange(pixelRange);
        atlas.SetWhitePixelUV(whiteU, whiteV);
        int at = HeaderBytes;
        for (uint i = 0; i < regionCount; i++)
        {
            ReadOnlySpan<byte> region = blob[at..];
            atlas.SetRegion(BinaryPrimitives.ReadInt32LittleEndian(region),
                new AtlasRegion(
                    BinaryPrimitives.ReadUInt16LittleEndian(region[4..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(region[6..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(region[8..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(region[10..]),
                    BinaryPrimitives.ReadSingleLittleEndian(region[12..]),
                    BinaryPrimitives.ReadSingleLittleEndian(region[16..]),
                    BinaryPrimitives.ReadSingleLittleEndian(region[20..])));
            at += RegionBytes;
        }

        for (uint i = 0; i < glyphMapCount; i++)
        {
            atlas.SetGlyphFor(BinaryPrimitives.ReadInt32LittleEndian(blob[at..]),
                BinaryPrimitives.ReadInt32LittleEndian(blob[(at + 4)..]));
            at += MappingBytes;
        }

        List<byte> pixels = new List<byte>((int)pixelBytes);
        pixels.AddRange(blob.Slice(at, (int)pixelBytes));
        atlas.SetPixels(width, height, pixels);
        return atlas;
    }

    /// A whole file of the mount's, into `outBytes`; false when it is not there.
    private static bool TryRead(NativeFileSystem fs, string path, List<byte> outBytes)
    {
        IStream? stream = fs.Open(path, FileMode.Read);
        if (stream == null)
        {
            return false;
        }

        int size = (int)stream.Size();
        if (size <= 0)
        {
            return true;
        }

        byte[] bytes = new byte[size];
        if (stream.Read(bytes) != size)
        {
            return false;
        }

        outBytes.AddRange(bytes);
        return true;
    }

    public void Store(IFont font, FontLoadOptions options, IFontAtlas atlas)
    {
        ArgumentNullException.ThrowIfNull(atlas);
        if (!KeyFor(font, options, out ulong key) || (atlas.Mode != AtlasMode.DistanceField)
            || (atlas is not DistanceFieldFontAtlas df))
        {
            return;
        }

        Span<byte> pixels = df.PixelData;
        if (pixels.IsEmpty)
        {
            return;
        }

        // Regions sorted by glyph and the map by codepoint: cache files are byte-stable for
        // identical bakes.
        List<KeyValuePair<int, AtlasRegion>> regions = [.. df.Regions];
        regions.Sort((a, b) => a.Key.CompareTo(b.Key));
        List<KeyValuePair<int, int>> mappings = [.. df.CodepointGlyphs];
        mappings.Sort((a, b) => a.Key.CompareTo(b.Key));

        byte[] blob = new byte[HeaderBytes + (regions.Count * RegionBytes)
            + (mappings.Count * MappingBytes) + pixels.Length];
        Span<byte> into = blob;
        BinaryPrimitives.WriteUInt32LittleEndian(into, CacheMagic);
        BinaryPrimitives.WriteUInt32LittleEndian(into[4..], CacheFormatVersion);
        BinaryPrimitives.WriteUInt64LittleEndian(into[8..], key);
        BinaryPrimitives.WriteSingleLittleEndian(into[16..], df.DistanceFieldRange);
        Float2 white = df.WhitePixelUV;
        BinaryPrimitives.WriteSingleLittleEndian(into[20..], white.X);
        BinaryPrimitives.WriteSingleLittleEndian(into[24..], white.Y);
        BinaryPrimitives.WriteUInt32LittleEndian(into[28..], df.Width);
        BinaryPrimitives.WriteUInt32LittleEndian(into[32..], df.Height);
        BinaryPrimitives.WriteUInt32LittleEndian(into[36..], (uint)regions.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(into[40..], (uint)mappings.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(into[44..], (uint)pixels.Length);
        int at = HeaderBytes;
        foreach (KeyValuePair<int, AtlasRegion> pair in regions)
        {
            Span<byte> region = into[at..];
            BinaryPrimitives.WriteInt32LittleEndian(region, pair.Key);
            BinaryPrimitives.WriteUInt16LittleEndian(region[4..], pair.Value.X);
            BinaryPrimitives.WriteUInt16LittleEndian(region[6..], pair.Value.Y);
            BinaryPrimitives.WriteUInt16LittleEndian(region[8..], pair.Value.Width);
            BinaryPrimitives.WriteUInt16LittleEndian(region[10..], pair.Value.Height);
            BinaryPrimitives.WriteSingleLittleEndian(region[12..], pair.Value.OffsetX);
            BinaryPrimitives.WriteSingleLittleEndian(region[16..], pair.Value.OffsetY);
            BinaryPrimitives.WriteSingleLittleEndian(region[20..], pair.Value.AdvanceX);
            at += RegionBytes;
        }

        foreach (KeyValuePair<int, int> pair in mappings)
        {
            BinaryPrimitives.WriteInt32LittleEndian(into[at..], pair.Key);
            BinaryPrimitives.WriteInt32LittleEndian(into[(at + 4)..], pair.Value);
            at += MappingBytes;
        }

        pixels.CopyTo(into[at..]);
        _ = FileSystem.CreateDirectory(m_directory);
        NativeFileSystem fs = new NativeFileSystem(m_directory);
        _ = fs.Save(FileNameFor(key), blob);
    }

    /// The key: the font bytes, every option that shapes the bake, and the format version. Only TTF
    /// distance-field bakes are cacheable; RawData is the byte identity.
    private static bool KeyFor(IFont font, FontLoadOptions options, out ulong outKey)
    {
        ArgumentNullException.ThrowIfNull(font);
        outKey = 0;
        if ((options.AtlasMode != AtlasMode.DistanceField)
            || (font.BackendTypeId != TrueTypeCommon.BackendTypeId)
            || (font is not TrueTypeFont ttf))
        {
            return false;
        }

        ulong key;
        unsafe
        {
            key = Hashing.HashBytes(new ReadOnlySpan<byte>(ttf.RawData, ttf.RawDataSize));
        }

        key = Mix(key, BitConverter.SingleToUInt32Bits(options.PixelHeight));
        key = Mix(key, (uint)options.FirstCodepoint);
        key = Mix(key, (uint)options.LastCodepoint);
        key = Mix(key, options.AtlasWidth);
        key = Mix(key, options.AtlasHeight);
        key = Mix(key, options.Padding);
        key = Mix(key, BitConverter.SingleToUInt32Bits(options.DistanceFieldRange));

        // The glyphs the shaper's substitutions reach are baked too: a different shaper (or none)
        // bakes a different atlas.
        List<int> reachable = [];
        TextShaperFactory.ReachableGlyphs(font, options, reachable);
        foreach (int glyph in reachable)
        {
            key = Mix(key, (uint)glyph);
        }

        outKey = Mix(key, CacheFormatVersion);
        return true;
    }

    private static ulong Mix(ulong key, ulong value) =>
        Hashing.HashInteger(key ^ Hashing.HashInteger(value));

    private static string FileNameFor(ulong key)
    {
        const string Hex = "0123456789abcdef";
        StringBuilder name = new StringBuilder(24);
        for (int shift = 60; shift >= 0; shift -= 4)
        {
            _ = name.Append(Hex[(int)((key >> shift) & 0xF)]);
        }

        return name.Append(".dfatlas").ToString();
    }
}
