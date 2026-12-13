using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;

namespace Terrain;

/// Owns and caches the palette texture ARRAYS and the tile scale buffer for one terrain.
///
/// Keyed by the palette's own identity and a hash of the tile scales, never by an address.
/// Editing a palette re-cooks the terrain into a NEW palette with a new identity, so the old
/// arrays are destroyed (the device keeps them while a frame in flight samples them).
public sealed unsafe class TerrainPaletteTextureCache
{
    private readonly List<Entry> m_entries = [];

    public int Size => m_entries.Count;

    public PaletteGpu GetOrCreate(IDevice device, TerrainPaletteData data,
        ReadOnlySpan<float> paletteTileScales)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(data);

        if (!data.IsValid)
        {
            return new PaletteGpu();
        }

        ulong scaleHash = HashScales(paletteTileScales);

        foreach (Entry entry in m_entries)
        {
            if (entry.Key != data.Uid)
            {
                continue;
            }

            if ((entry.ScaleHash == scaleHash) && entry.ArrayView.IsValid)
            {
                return MakeGpu(entry);
            }

            Destroy(device, entry);
            if (!Build(device, data, paletteTileScales, entry))
            {
                return new PaletteGpu();
            }

            entry.ScaleHash = scaleHash;
            entry.Generation++;
            return MakeGpu(entry);
        }

        Entry fresh = new Entry
        {
            Key = data.Uid,
            ScaleHash = scaleHash,
            Generation = 1,
        };

        if (!Build(device, data, paletteTileScales, fresh))
        {
            return new PaletteGpu();
        }

        m_entries.Add(fresh);
        return MakeGpu(fresh);
    }

    /// Drops every entry. Runs at SCENE DESTROY as well as at shutdown, stopping play in the
    /// editor destroying the run's scenes mid frame loop, so a live entry may still sit in a
    /// submitted frame's descriptor set: the device keeps the GPU objects until every frame in
    /// flight is done with them.
    public void Clear(IDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        foreach (Entry entry in m_entries)
        {
            Destroy(device, entry);
        }

        m_entries.Clear();
    }

    private static PaletteGpu MakeGpu(Entry entry) => new PaletteGpu
    {
        ArrayView = entry.ArrayView,
        NormalArrayView = entry.NormalArrayView,
        OrmArrayView = entry.OrmArrayView,
        HeightArrayView = entry.HeightArrayView,
        MaskArrayView = entry.MaskArrayView,
        TileScaleBuffer = entry.TileScaleBuffer,
        Generation = entry.Generation,
    };

    /// The scales hashed by their BITS rather than their values, so the comparison is exact
    /// and a rebuild follows any edit at all.
    private static ulong HashScales(ReadOnlySpan<float> scales)
    {
        ulong hash = Hashing.FnvOffsetBasis;
        for (int i = 0; i < scales.Length; i++)
        {
            uint bits = BitConverter.SingleToUInt32Bits(scales[i]);
            unchecked
            {
                hash = (hash ^ bits) * Hashing.FnvPrime;
            }
        }

        return hash;
    }

    /// One array texture, uploaded slice by slice and mip by mip.
    private static bool BuildArray(IDevice device, TextureFormat format, List<byte> texels,
        uint sliceSize, uint mipCount, uint sliceCount, string label,
        out TextureHandle outTexture, out TextureViewHandle outView)
    {
        outTexture = TextureHandle.Invalid;
        outView = TextureViewHandle.Invalid;

        TextureDesc textureDesc = new TextureDesc
        {
            Format = format,
            Width = sliceSize,
            Height = sliceSize,
            ArrayLayerCount = sliceCount,
            MipLevelCount = mipCount,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = label,
        };

        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return false;
        }

        outTexture = texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = format,
            Dimension = TextureViewDimension.Texture2DArray,
            ArrayLayerCount = sliceCount,
            MipLevelCount = mipCount,
        };

        if (!device.CreateTextureView(texture, viewDesc).TryGetValue(out TextureViewHandle view))
        {
            TextureHandle owned = texture;
            device.DestroyTexture(ref owned);
            outTexture = TextureHandle.Invalid;
            return false;
        }

        outView = view;

        IQueue? queue = device.GetQueue(QueueType.Graphics, 0);
        if (queue == null)
        {
            return true;
        }

        if (queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            int sliceBytes = TerrainPaletteData.SliceBytes(sliceSize, mipCount);
            ReadOnlySpan<byte> all = CollectionsMarshal.AsSpan(texels);

            for (uint slice = 0; slice < sliceCount; slice++)
            {
                int sliceBase = sliceBytes * (int)slice;
                int offset = 0;
                uint dimension = sliceSize;

                for (uint mip = 0; mip < mipCount; mip++)
                {
                    int bytes = (int)dimension * (int)dimension * 4;

                    TextureDataLayout layout = new TextureDataLayout
                    {
                        BytesPerRow = dimension * 4,
                        RowsPerImage = dimension,
                    };

                    batch.WriteTexture(outTexture, all.Slice(sliceBase + offset, bytes), layout,
                        new Extent3D(dimension, dimension, 1), mip, slice);

                    offset += bytes;
                    dimension = (dimension > 1) ? (dimension / 2) : 1;
                }
            }

            _ = batch.Submit();
            ITransferBatch? doomedBatch = batch;
            queue.DestroyTransferBatch(ref doomedBatch);
        }

        return true;
    }

    private static bool Build(IDevice device, TerrainPaletteData data,
        ReadOnlySpan<float> paletteTileScales, Entry outEntry)
    {
        // The albedo is sRGB, which is what closes the brightness gap against the base layer.
        // Everything else is LINEAR data and is only built when a layer actually supplied it;
        // otherwise the renderer binds a stand in.
        if (!BuildArray(device, TextureFormat.RGBA8UnormSrgb, data.Texels, data.SliceSize,
            data.MipCount, data.SliceCount, "terrain.palette",
            out TextureHandle arrayTexture, out TextureViewHandle arrayView))
        {
            return false;
        }

        outEntry.ArrayTexture = arrayTexture;
        outEntry.ArrayView = arrayView;

        if (data.HasNormal)
        {
            if (!BuildArray(device, TextureFormat.RGBA8Unorm, data.NormalTexels, data.SliceSize,
                data.MipCount, data.SliceCount, "terrain.palette.normal",
                out TextureHandle normalTexture, out TextureViewHandle normalView))
            {
                Destroy(device, outEntry);
                return false;
            }

            outEntry.NormalTexture = normalTexture;
            outEntry.NormalArrayView = normalView;
        }

        if (data.HasOrm)
        {
            if (!BuildArray(device, TextureFormat.RGBA8Unorm, data.OrmTexels, data.SliceSize,
                data.MipCount, data.SliceCount, "terrain.palette.orm",
                out TextureHandle ormTexture, out TextureViewHandle ormView))
            {
                Destroy(device, outEntry);
                return false;
            }

            outEntry.OrmTexture = ormTexture;
            outEntry.OrmArrayView = ormView;
        }

        if (data.HasHeight)
        {
            if (!BuildArray(device, TextureFormat.RGBA8Unorm, data.HeightTexels, data.SliceSize,
                data.MipCount, data.SliceCount, "terrain.palette.height",
                out TextureHandle heightTexture, out TextureViewHandle heightView))
            {
                Destroy(device, outEntry);
                return false;
            }

            outEntry.HeightTexture = heightTexture;
            outEntry.HeightArrayView = heightView;
        }

        if (data.HasMask)
        {
            if (!BuildArray(device, TextureFormat.RGBA8Unorm, data.MaskTexels, data.SliceSize,
                data.MipCount, data.SliceCount, "terrain.palette.mask",
                out TextureHandle maskTexture, out TextureViewHandle maskView))
            {
                Destroy(device, outEntry);
                return false;
            }

            outEntry.MaskTexture = maskTexture;
            outEntry.MaskArrayView = maskView;
        }

        return BuildTileScales(device, data, paletteTileScales, outEntry);
    }

    /// One scale per palette layer. The BASE tile rides the view's constants, so editing that
    /// never rebuilds this.
    private static bool BuildTileScales(IDevice device, TerrainPaletteData data,
        ReadOnlySpan<float> paletteTileScales, Entry outEntry)
    {
        float[] scales = new float[data.SliceCount];
        for (uint i = 0; i < data.SliceCount; i++)
        {
            scales[(int)i] = ((int)i < paletteTileScales.Length)
                ? paletteTileScales[(int)i]
                : 1.0f;
        }

        BufferDesc desc = new BufferDesc
        {
            Size = (ulong)scales.Length * sizeof(float),

            // READ ONLY storage rather than plain storage: the shader only reads it, and upload
            // heap memory cannot carry a writable storage usage at all.
            Usage = BufferUsage.StorageRead | BufferUsage.CopyDst,
            Memory = MemoryLocation.CpuToGpu,
            Label = "terrain.tileScales",
        };

        if (!device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer))
        {
            Destroy(device, outEntry);
            return false;
        }

        outEntry.TileScaleBuffer = buffer;

        void* mapped = device.Map(buffer);
        if (mapped != null)
        {
            scales.AsSpan().CopyTo(new Span<float>(mapped, scales.Length));
            device.Unmap(buffer);
        }

        return true;
    }

    private static void Destroy(IDevice device, Entry entry)
    {
        DestroyView(device, ref entry.ArrayView);
        DestroyTexture(device, ref entry.ArrayTexture);
        DestroyView(device, ref entry.NormalArrayView);
        DestroyTexture(device, ref entry.NormalTexture);
        DestroyView(device, ref entry.OrmArrayView);
        DestroyTexture(device, ref entry.OrmTexture);
        DestroyView(device, ref entry.HeightArrayView);
        DestroyTexture(device, ref entry.HeightTexture);
        DestroyView(device, ref entry.MaskArrayView);
        DestroyTexture(device, ref entry.MaskTexture);

        if (entry.TileScaleBuffer.IsValid)
        {
            device.DestroyBuffer(ref entry.TileScaleBuffer);
        }
    }

    private static void DestroyView(IDevice device, ref TextureViewHandle view)
    {
        if (view.IsValid)
        {
            device.DestroyTextureView(ref view);
        }
    }

    private static void DestroyTexture(IDevice device, ref TextureHandle texture)
    {
        if (texture.IsValid)
        {
            device.DestroyTexture(ref texture);
        }
    }

    private sealed class Entry
    {
        /// The palette's UID, never its address.
        public ulong Key;
        public ulong ScaleHash;
        public ulong Generation;

        /// The albedo, which is the only array always present.
        public TextureHandle ArrayTexture = TextureHandle.Invalid;
        public TextureViewHandle ArrayView = TextureViewHandle.Invalid;

        public TextureHandle NormalTexture = TextureHandle.Invalid;
        public TextureViewHandle NormalArrayView = TextureViewHandle.Invalid;
        public TextureHandle OrmTexture = TextureHandle.Invalid;
        public TextureViewHandle OrmArrayView = TextureViewHandle.Invalid;
        public TextureHandle HeightTexture = TextureHandle.Invalid;
        public TextureViewHandle HeightArrayView = TextureViewHandle.Invalid;
        public TextureHandle MaskTexture = TextureHandle.Invalid;
        public TextureViewHandle MaskArrayView = TextureViewHandle.Invalid;

        public BufferHandle TileScaleBuffer = BufferHandle.Invalid;
    }
}
