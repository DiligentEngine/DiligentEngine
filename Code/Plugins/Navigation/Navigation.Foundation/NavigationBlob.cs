using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Navigation;

/// The serialized navmesh blob: a self describing header, the tile grid it was baked on, and
/// one record per non empty tile.
///
/// There is ONE format, the tiled one. The retired single tile version is refused rather than
/// read, because a blob that loads into the wrong shape is worse than one that does not load.
///
/// THE RECORDS ARE PACKED and read by reinterpreting bytes, as the Beef read them: this is a
/// binary format with a magic and a version, not a serialized object, and the engine's own
/// serializer has no business in the middle of it.
public static class NavigationBlob
{
    /// 'DANV' the way a little endian machine reads it.
    public const uint Magic = 0x564E4144;

    public const uint VersionTiled = 2;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Header
    {
        public uint Magic;
        public uint Version;
        public float AgentRadius;
        public float AgentHeight;

        /// Covers the info block and every tile record after it.
        public uint NavDataSize;
    }

    /// Three floats, inline, as the C structure holds them: see the RHI's own inline arrays for
    /// why an array would move every field after it.
    [InlineArray(3)]
    public struct OriginTriple
    {
        private float m_element;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct TiledInfo
    {
        public OriginTriple Origin;
        public float TileWorldSize;
        public int TileCountX;
        public int TileCountY;

        /// The records that follow. An empty tile is simply absent.
        public uint TileCount;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct TileRecord
    {
        public int TileX;
        public int TileY;
        public uint DataSize;
    }

    public static int HeaderSize => Unsafe.SizeOf<Header>();

    public static int TiledInfoSize => Unsafe.SizeOf<TiledInfo>();

    public static int TileRecordSize => Unsafe.SizeOf<TileRecord>();

    /// Reads a value out of a blob at an offset, or false when the blob is too short.
    public static bool Read<T>(ReadOnlySpan<byte> blob, int offset, out T value)
        where T : unmanaged
    {
        value = default;
        if ((offset < 0) || ((offset + Unsafe.SizeOf<T>()) > blob.Length))
        {
            return false;
        }

        value = MemoryMarshal.Read<T>(blob.Slice(offset, Unsafe.SizeOf<T>()));
        return true;
    }

    public static void Append<T>(List<byte> blob, T value)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(blob);

        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in value));
        foreach (byte b in bytes)
        {
            blob.Add(b);
        }
    }

    public static void Append(List<byte> blob, ReadOnlySpan<byte> bytes)
    {
        ArgumentNullException.ThrowIfNull(blob);

        if (bytes.IsEmpty)
        {
            return;
        }

        blob.AddRange(bytes);
    }

    /// The grid a blob was baked on. False for anything that is not a tiled blob.
    public static bool ReadGrid(ReadOnlySpan<byte> blob, out NavigationTileGridDesc outGrid)
    {
        outGrid = new NavigationTileGridDesc();

        if (!Read(blob, 0, out Header header))
        {
            return false;
        }

        if ((header.Magic != Magic) || (header.Version != VersionTiled))
        {
            return false;
        }

        if (!Read(blob, HeaderSize, out TiledInfo info))
        {
            return false;
        }

        outGrid.Origin = new Float3(info.Origin[0], info.Origin[1], info.Origin[2]);
        outGrid.TileWorldSize = info.TileWorldSize;
        outGrid.CountX = info.TileCountX;
        outGrid.CountY = info.TileCountY;
        return (outGrid.TileWorldSize > 0.0f) && (outGrid.CountX > 0) && (outGrid.CountY > 0);
    }

    /// Replaces one tile's record in a blob, inserting it when absent and REMOVING it when the
    /// data is empty.
    ///
    /// Every other tile's bytes are copied verbatim and the target goes into its ROW MAJOR
    /// position, so a patched blob is byte for byte what a full rebake of the same edited
    /// geometry would have produced.
    public static bool Patch(List<byte> blob, int tileX, int tileY, ReadOnlySpan<byte> tileData)
    {
        ArgumentNullException.ThrowIfNull(blob);

        // A span over the list's own storage, which the read below walks and the rewrite at the
        // end replaces wholesale.
        byte[] original = blob.ToArray();
        if (!Read(original, 0, out Header header))
        {
            return false;
        }

        if ((header.Magic != Magic) || (header.Version != VersionTiled))
        {
            return false;
        }

        if (!Read(original, HeaderSize, out TiledInfo info))
        {
            return false;
        }

        List<byte> payload = [];
        long targetOrder = ((long)tileY * info.TileCountX) + tileX;

        int cursor = HeaderSize + TiledInfoSize;
        uint written = 0;
        bool placed = false;

        for (uint i = 0; i < info.TileCount; i++)
        {
            if (!Read(original, cursor, out TileRecord record))
            {
                return false;
            }

            int recordBytes = TileRecordSize + (int)record.DataSize;
            if ((cursor + recordBytes) > original.Length)
            {
                return false;
            }

            long order = ((long)record.TileY * info.TileCountX) + record.TileX;
            if (!placed && (order >= targetOrder))
            {
                if (!tileData.IsEmpty)
                {
                    AppendTarget(payload, tileX, tileY, tileData);
                    written++;
                }

                placed = true;

                if (order == targetOrder)
                {
                    // The original this replaces is skipped rather than copied.
                    cursor += recordBytes;
                    continue;
                }
            }

            Append(payload, original.AsSpan(cursor, recordBytes));
            cursor += recordBytes;
            written++;
        }

        if (!placed && !tileData.IsEmpty)
        {
            AppendTarget(payload, tileX, tileY, tileData);
            written++;
        }

        // A blob with no tiles at all would not load, so it is refused rather than written.
        if (written == 0)
        {
            return false;
        }

        info.TileCount = written;
        header.NavDataSize = (uint)(TiledInfoSize + payload.Count);

        blob.Clear();
        Append(blob, header);
        Append(blob, info);
        Append(blob, CollectionsMarshal.AsSpan(payload));
        return true;
    }

    private static void AppendTarget(List<byte> payload, int tileX, int tileY,
        ReadOnlySpan<byte> tileData)
    {
        TileRecord record = new TileRecord
        {
            TileX = tileX,
            TileY = tileY,
            DataSize = (uint)tileData.Length,
        };

        Append(payload, record);
        Append(payload, tileData);
    }
}
