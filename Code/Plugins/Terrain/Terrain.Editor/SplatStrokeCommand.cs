using System;
using System.Collections.Generic;
using Diligent.Editor.Core;
using Diligent.Resource;

namespace Terrain;

/// One splat stroke as one undo step: the touched region of BOTH rasters, weights and
/// slot indices, before and after, written back with a version bump so the GPU splat
/// textures re-upload. Restoring one raster without the other would land every weight on
/// the wrong layer.
///
/// The rasters are held through the terrain's reference, as the sculpt stroke holds its grid
/// and for the reason that command's own note gives, so a re-cook leaves a no-op behind; a
/// region the current rasters cannot hold is skipped the same way.
public sealed class SplatStrokeCommand : EditorCommand
{
    private readonly Ref<SplatWeights> m_weights;
    private readonly SplatRegion m_region;
    private readonly List<byte> m_beforeWeights = [];
    private readonly List<byte> m_afterWeights = [];
    private readonly List<byte> m_beforeIndices = [];
    private readonly List<byte> m_afterIndices = [];

    public SplatStrokeCommand(Ref<SplatWeights> weights, SplatRegion region,
        ReadOnlySpan<byte> beforeWeights, ReadOnlySpan<byte> afterWeights,
        ReadOnlySpan<byte> beforeIndices, ReadOnlySpan<byte> afterIndices)
    {
        m_weights = weights;
        m_region = region;
        m_beforeWeights.AddRange(beforeWeights);
        m_afterWeights.AddRange(afterWeights);
        m_beforeIndices.AddRange(beforeIndices);
        m_afterIndices.AddRange(afterIndices);
    }

    public override string TypeId => "terrain.splat.stroke";

    public override bool Execute()
    {
        Write(m_afterWeights, m_afterIndices);
        return !m_region.IsEmpty;
    }

    public override void Undo() => Write(m_beforeWeights, m_beforeIndices);

    /// The region's texels out of a whole raster, row major over the region, four bytes a
    /// texel.
    public static void SliceRegion(ReadOnlySpan<byte> full, int rasterWidth, SplatRegion region,
        List<byte> outBlock)
    {
        ArgumentNullException.ThrowIfNull(outBlock);

        outBlock.Clear();
        if (region.IsEmpty)
        {
            return;
        }

        int w = region.Width;
        int h = region.Height;
        int slots = (int)SplatWeights.SlotCount;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int src = ((((region.MinY + y) * rasterWidth) + region.MinX + x) * slots);
                for (int k = 0; k < slots; k++)
                {
                    outBlock.Add(full[src + k]);
                }
            }
        }
    }

    private void Write(List<byte> weightBlock, List<byte> indexBlock)
    {
        SplatWeights? weights = m_weights.Get;
        if ((weights == null) || weights.IsEmpty || m_region.IsEmpty)
        {
            return;
        }

        if ((m_region.MaxX >= weights.Width) || (m_region.MaxY >= weights.Height))
        {
            return;
        }

        int w = m_region.Width;
        int slots = (int)SplatWeights.SlotCount;
        Span<byte> dstW = weights.Weights;
        Span<byte> dstI = weights.Indices;
        for (int y = 0; y < m_region.Height; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int src = (((y * w) + x) * slots);
                int dst = weights.TexelOffset(m_region.MinX + x, m_region.MinY + y);
                for (int k = 0; k < slots; k++)
                {
                    dstW[dst + k] = weightBlock[src + k];
                    dstI[dst + k] = indexBlock[src + k];
                }
            }
        }

        weights.BumpVersion();
    }
}
