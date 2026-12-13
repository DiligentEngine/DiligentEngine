using System;
using System.Collections.Generic;
using Diligent.RHI;

namespace Terrain;

/// Owns and caches the per raster GPU texture PAIRS: the blend weights and the layer indices.
///
/// Keyed by the raster's own identity and a version, for the same reason the height cache is:
/// a freed raster's address can be handed back to a fresh one at an equal version, so keying
/// on an address would serve the dead raster's textures. A paint bumps the version and the
/// pair rebuilds in place.
public sealed class TerrainSplatTextureCache
{
    private readonly List<Entry> m_entries = [];

    public int Size => m_entries.Count;

    public SplatTextureViews GetOrCreate(IDevice device, SplatWeights weights, ulong version)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(weights);

        if (weights.IsEmpty)
        {
            return new SplatTextureViews();
        }

        foreach (Entry entry in m_entries)
        {
            if (entry.Key != weights.Uid)
            {
                continue;
            }

            if ((entry.Version == version) && entry.WeightView.IsValid)
            {
                return new SplatTextureViews(entry.WeightView, entry.IndexView);
            }

            Destroy(device, entry);
            if (!Build(device, weights, entry))
            {
                return new SplatTextureViews();
            }

            entry.Version = version;
            return new SplatTextureViews(entry.WeightView, entry.IndexView);
        }

        Entry fresh = new Entry
        {
            Key = weights.Uid,
            Version = version,
        };

        if (!Build(device, weights, fresh))
        {
            return new SplatTextureViews();
        }

        m_entries.Add(fresh);
        return new SplatTextureViews(fresh.WeightView, fresh.IndexView);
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

    private static bool BuildOne(IDevice device, uint width, uint height, TextureFormat format,
        ReadOnlySpan<byte> pixels, string label, out TextureHandle outTexture,
        out TextureViewHandle outView)
    {
        outTexture = TextureHandle.Invalid;
        outView = TextureViewHandle.Invalid;

        TextureDesc textureDesc = new TextureDesc
        {
            Format = format,
            Width = width,
            Height = height,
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
            Dimension = TextureViewDimension.Texture2D,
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
            TextureDataLayout layout = new TextureDataLayout
            {
                // Four channels, one byte each.
                BytesPerRow = width * 4,
                RowsPerImage = height,
            };

            batch.WriteTexture(outTexture, pixels, layout, new Extent3D(width, height, 1));
            _ = batch.Submit();
            ITransferBatch? doomedBatch = batch;
            queue.DestroyTransferBatch(ref doomedBatch);
        }

        return true;
    }

    private static bool Build(IDevice device, SplatWeights weights, Entry outEntry)
    {
        uint width = (uint)weights.Width;
        uint height = (uint)weights.Height;

        if (!BuildOne(device, width, height, TextureFormat.RGBA8Unorm, weights.Weights,
            "terrain.splat.weights", out TextureHandle weightTexture,
            out TextureViewHandle weightView))
        {
            return false;
        }

        outEntry.WeightTexture = weightTexture;
        outEntry.WeightView = weightView;

        // The INDICES are read as data rather than filtered, so they are an integer format.
        if (!BuildOne(device, width, height, TextureFormat.RGBA8Uint, weights.Indices,
            "terrain.splat.indices", out TextureHandle indexTexture,
            out TextureViewHandle indexView))
        {
            device.DestroyTextureView(ref weightView);
            device.DestroyTexture(ref weightTexture);
            outEntry.WeightView = weightView;
            outEntry.WeightTexture = weightTexture;
            return false;
        }

        outEntry.IndexTexture = indexTexture;
        outEntry.IndexView = indexView;
        return true;
    }

    private static void Destroy(IDevice device, Entry entry)
    {
        if (entry.WeightView.IsValid)
        {
            TextureViewHandle view = entry.WeightView;
            device.DestroyTextureView(ref view);
            entry.WeightView = view;
        }

        if (entry.WeightTexture.IsValid)
        {
            TextureHandle texture = entry.WeightTexture;
            device.DestroyTexture(ref texture);
            entry.WeightTexture = texture;
        }

        if (entry.IndexView.IsValid)
        {
            TextureViewHandle view = entry.IndexView;
            device.DestroyTextureView(ref view);
            entry.IndexView = view;
        }

        if (entry.IndexTexture.IsValid)
        {
            TextureHandle texture = entry.IndexTexture;
            device.DestroyTexture(ref texture);
            entry.IndexTexture = texture;
        }
    }

    private sealed class Entry
    {
        /// The raster's UID, never its address.
        public ulong Key;
        public ulong Version;
        public TextureHandle WeightTexture = TextureHandle.Invalid;
        public TextureViewHandle WeightView = TextureViewHandle.Invalid;
        public TextureHandle IndexTexture = TextureHandle.Invalid;
        public TextureViewHandle IndexView = TextureViewHandle.Invalid;
    }
}
