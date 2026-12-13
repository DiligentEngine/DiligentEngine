using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.RHI;

namespace Terrain;

/// Owns and caches the per heightfield GPU height textures.
///
/// The renderer's vertex shader fetches a height per vertex, so each grid is uploaded as one
/// texel per sample and read exactly rather than filtered.
///
/// CACHED by the heightfield's own identity and a version. Two terrains referencing one
/// heightfield share ONE texture, and a version bump, which a sculpt produces, rebuilds it.
/// The key is the heightfield's UID rather than its address: a freed grid's address can be
/// handed straight back to a fresh one at an equal version, and an address keyed cache would
/// then serve the dead grid's texture.
///
/// The grid itself stays on the CPU, where navigation and physics read it; only the texture
/// lives here.
public sealed class TerrainHeightTextureCache
{
    private readonly List<Entry> m_entries = [];

    public int Size => m_entries.Count;

    /// The height texture for this heightfield at this version.
    ///
    /// Creates, uploads and caches on a miss, and rebuilds in place when the version moved on,
    /// which is the sculpt path. Answers null for an empty grid or a device failure.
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

    private static bool Build(IDevice device, Diligent.Heightfield.Heightfield heightfield,
        Entry outEntry)
    {
        uint size = (uint)heightfield.Size;

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.R16Uint,
            Width = size,
            Height = size,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "terrain.height",
        };

        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return false;
        }

        outEntry.Texture = texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.R16Uint,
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
            ReadOnlySpan<ushort> samples = heightfield.Samples;

            TextureDataLayout layout = new TextureDataLayout
            {
                BytesPerRow = size * sizeof(ushort),
                RowsPerImage = size,
            };

            batch.WriteTexture(outEntry.Texture, MemoryMarshal.AsBytes(samples), layout,
                new Extent3D(size, size, 1));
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
