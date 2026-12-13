using System;
using System.Collections.Generic;
using Diligent.RHI;

namespace Terrain;

/// Owns and caches the per heightfield GPU hole MASK textures.
///
/// One R8 texel per sample, nought solid and one cut, which the HOLES pixel shaders sample
/// BILINEARLY: the drawn rim is that mask's half iso line, one smooth curve through the cut
/// samples instead of a staircase of whole triangles, and it reads the same at every level.
///
/// The height texture cache's twin in every other respect: keyed by the heightfield's UID
/// rather than its address, rebuilt in place on a version change, the old one destroyed through
/// the device. Only a grid that HAS holes gets one, the extract asking first, so a solid
/// terrain pays nothing.
public sealed class TerrainHoleTextureCache
{
    private readonly List<Entry> m_entries = [];

    public int Size => m_entries.Count;

    /// The hole mask for this heightfield at this version.
    ///
    /// Creates, uploads and caches on a miss, and rebuilds in place when the version moved on,
    /// which is the hole brush's path. Answers null for an empty grid or a device failure.
    public TextureViewHandle GetOrCreate(IDevice device, Diligent.Heightfield.Heightfield
        heightfield, ulong version)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(heightfield);

        if (heightfield.IsEmpty)
        {
            return TextureViewHandle.Invalid;
        }

        foreach (Entry entry in m_entries)
        {
            if (entry.Key != heightfield.Uid)
            {
                continue;
            }

            if ((entry.Version == version) && entry.View.IsValid)
            {
                return entry.View;
            }

            Destroy(device, entry);
            if (!Build(device, heightfield, entry))
            {
                return TextureViewHandle.Invalid;
            }

            entry.Version = version;
            return entry.View;
        }

        Entry fresh = new Entry
        {
            Key = heightfield.Uid,
            Version = version,
        };

        if (!Build(device, heightfield, fresh))
        {
            return TextureViewHandle.Invalid;
        }

        m_entries.Add(fresh);
        return fresh.View;
    }

    /// Drops every entry, on a scene destroy as much as at shutdown.
    public void Clear(IDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        foreach (Entry entry in m_entries)
        {
            Destroy(device, entry);
        }

        m_entries.Clear();
    }

    private static bool Build(IDevice device, Diligent.Heightfield.Heightfield heightfield,
        Entry outEntry)
    {
        uint size = (uint)heightfield.Size;

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.R8Unorm,
            Width = size,
            Height = size,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "terrain.holes",
        };

        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return false;
        }

        outEntry.Texture = texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.R8Unorm,
            Dimension = TextureViewDimension.Texture2D,
        };

        if (!device.CreateTextureView(texture, viewDesc).TryGetValue(out TextureViewHandle view))
        {
            TextureHandle owned = outEntry.Texture;
            device.DestroyTexture(ref owned);
            outEntry.Texture = TextureHandle.Invalid;
            return false;
        }

        outEntry.View = view;

        IQueue? queue = device.GetQueue(QueueType.Graphics, 0);
        if (queue == null)
        {
            return true;
        }

        if (queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            ReadOnlySpan<byte> holes = heightfield.Holes;

            TextureDataLayout layout = new TextureDataLayout
            {
                BytesPerRow = size,
                RowsPerImage = size,
            };

            batch.WriteTexture(outEntry.Texture, holes, layout, new Extent3D(size, size, 1));
            _ = batch.Submit();
            ITransferBatch? doomedBatch = batch;
            queue.DestroyTransferBatch(ref doomedBatch);
        }

        return true;
    }

    private static void Destroy(IDevice device, Entry entry)
    {
        if (entry.View.IsValid)
        {
            TextureViewHandle view = entry.View;
            device.DestroyTextureView(ref view);
            entry.View = view;
        }

        if (entry.Texture.IsValid)
        {
            TextureHandle texture = entry.Texture;
            device.DestroyTexture(ref texture);
            entry.Texture = texture;
        }
    }

    private sealed class Entry
    {
        /// The heightfield's UID, never its address.
        public ulong Key;
        public ulong Version;
        public TextureHandle Texture = TextureHandle.Invalid;
        public TextureViewHandle View = TextureViewHandle.Invalid;
    }
}
