using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.RHI;

namespace Terrain.Tests;

/// The splat rasters and palette blobs the material probes paint with.
internal static class TerrainSplatFixtures
{
    /// The raster side the probes paint at. Large enough that a stripe lands on several
    /// texels and small enough to stay cheap.
    public const int RasterSide = 32;

    /// Vertical stripes, one hot: stripe i is PALETTE LAYER i at full weight, so the base
    /// contributes nothing anywhere.
    ///
    /// With more than four bands this is a raster the retired fixed four layer model could
    /// not represent at all, which is the whole point of the six layer case.
    public static SplatWeights MakeStripeWeights(uint bands)
    {
        SplatWeights weights = new SplatWeights(RasterSide, RasterSide);
        Span<byte> indices = weights.Indices;
        Span<byte> amounts = weights.Weights;

        for (int y = 0; y < RasterSide; y++)
        {
            for (int x = 0; x < RasterSide; x++)
            {
                int at = weights.TexelOffset(x, y);
                uint layer = System.Math.Min((uint)x * bands / RasterSide, bands - 1);
                indices[at] = (byte)layer;
                amounts[at] = 255;
            }
        }

        weights.BumpVersion();
        return weights;
    }

    /// Two active slots everywhere: palette layer 0 at w0 and layer 1 at w1, the base owning
    /// whatever is left. Equal weights are the tie a height map has to break.
    public static SplatWeights MakeTwoLayerWeights(byte w0, byte w1)
    {
        SplatWeights weights = new SplatWeights(RasterSide, RasterSide);
        Span<byte> indices = weights.Indices;
        Span<byte> amounts = weights.Weights;

        for (int y = 0; y < RasterSide; y++)
        {
            for (int x = 0; x < RasterSide; x++)
            {
                int at = weights.TexelOffset(x, y);
                indices[at + 0] = 0;
                indices[at + 1] = 1;
                amounts[at + 0] = w0;
                amounts[at + 1] = w1;
            }
        }

        weights.BumpVersion();
        return weights;
    }

    /// A cook shaped palette: one solid colour slice per entry, four by four with no mip
    /// chain, which is all a solid colour needs.
    public static TerrainPaletteData MakePaletteData(ReadOnlySpan<Float3> colors)
    {
        TerrainPaletteData data = new TerrainPaletteData
        {
            SliceSize = 4,
            MipCount = 1,
            SliceCount = (uint)colors.Length,
        };

        FillSlices(data.Texels, colors, data);
        return data;
    }

    /// Fills one of a palette's optional arrays with a solid value per slice, matching the
    /// albedo's geometry. Empty means absent, so a caller only fills what its case is about.
    public static void FillSliceArray(List<byte> texels, ReadOnlySpan<Float3> values,
        TerrainPaletteData geometry) => FillSlices(texels, values, geometry);

    /// A solid one by one RGBA texture, for a base map a case wants a known colour from.
    public static TextureViewHandle MakeSolid(ProbeTextures owner, IDevice device, byte r, byte g,
        byte b)
    {
        ArgumentNullException.ThrowIfNull(owner);

        byte[] pixel = [r, g, b, 255];
        return owner.MakeRGBA(device, 1, 1, pixel);
    }

    private static void FillSlices(List<byte> texels, ReadOnlySpan<Float3> values,
        TerrainPaletteData geometry)
    {
        int sliceBytes = TerrainPaletteData.SliceBytes(geometry.SliceSize, geometry.MipCount);
        texels.Clear();
        for (int i = 0; i < sliceBytes * values.Length; i++)
        {
            texels.Add(0);
        }

        for (int s = 0; s < values.Length; s++)
        {
            for (int t = 0; t < (sliceBytes / 4); t++)
            {
                int at = (s * sliceBytes) + (t * 4);
                texels[at + 0] = (byte)(System.Math.Clamp(values[s].X, 0.0f, 1.0f) * 255.0f);
                texels[at + 1] = (byte)(System.Math.Clamp(values[s].Y, 0.0f, 1.0f) * 255.0f);
                texels[at + 2] = (byte)(System.Math.Clamp(values[s].Z, 0.0f, 1.0f) * 255.0f);
                texels[at + 3] = 255;
            }
        }
    }
}

/// The textures a case creates by hand, freed together when it ends.
///
/// The production caches own what they build; these are the odd base maps a case paints
/// itself, and nothing else would free them.
///
/// DISPOSABLE where the Beef had a destructor: a case holds it in a `using`, so the textures
/// go back to the device at a point the case chose rather than on a finalizer thread.
internal sealed class ProbeTextures : IDisposable
{
    private readonly List<TextureHandle> m_textures = [];
    private readonly List<TextureViewHandle> m_views = [];
    private IDevice? m_device;

    /// An RGBA8 texture uploaded from `pixels`, which must be width times height times four
    /// bytes. Invalid when the device refuses any part of it.
    public TextureViewHandle MakeRGBA(IDevice device, uint width, uint height,
        ReadOnlySpan<byte> pixels)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = width,
            Height = height,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "terrain.probe.map",
        };

        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return TextureViewHandle.Invalid;
        }

        m_textures.Add(texture);

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Dimension = TextureViewDimension.Texture2D,
        };

        if (!device.CreateTextureView(texture, viewDesc).TryGetValue(out TextureViewHandle view))
        {
            return TextureViewHandle.Invalid;
        }

        m_views.Add(view);

        IQueue? queue = device.GetQueue(QueueType.Graphics);
        if (queue != null && queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            TextureDataLayout layout = new TextureDataLayout
            {
                BytesPerRow = width * 4,
                RowsPerImage = height,
            };

            batch.WriteTexture(texture, pixels, layout, new Extent3D(width, height, 1));
            _ = batch.Submit();
            queue.DestroyTransferBatch(ref batch);
        }

        return view;
    }

    public void Dispose()
    {
        if (m_device != null)
        {
            for (int i = 0; i < m_views.Count; i++)
            {
                TextureViewHandle view = m_views[i];
                m_device.DestroyTextureView(ref view);
            }

            for (int i = 0; i < m_textures.Count; i++)
            {
                TextureHandle texture = m_textures[i];
                m_device.DestroyTexture(ref texture);
            }

            m_device = null;
        }

        m_views.Clear();
        m_textures.Clear();
    }
}
