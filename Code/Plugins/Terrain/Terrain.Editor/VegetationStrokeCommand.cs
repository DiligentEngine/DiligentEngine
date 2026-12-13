using System;
using System.Collections.Generic;
using Diligent.Editor.Core;
using Diligent.Resource;

namespace Terrain;

/// One paint stroke as one undo step: the touched region of ONE mask plane, before and
/// after, written back with a version bump so the scatter regrows.
///
/// The mask is held through the component's reference, as the sculpt stroke holds its grid and
/// for the reason that command's own note gives, so a re-cook leaves a no op behind; a region
/// the current mask cannot hold is skipped the same way.
///
/// Undo and redo RE-NOTIFY the region, since the chunks that regrew on the way in have to
/// regrow on the way back out.
public sealed class VegetationStrokeCommand : EditorCommand
{
    private readonly Ref<VegetationMask> m_mask;
    private readonly uint m_plane;
    private readonly MaskRegion m_region;
    private readonly List<byte> m_before = [];
    private readonly List<byte> m_after = [];

    /// Re-notifies the region so the affected chunks regrow.
    private readonly Action<MaskRegion>? m_notify;

    public VegetationStrokeCommand(Ref<VegetationMask> mask, uint plane, MaskRegion region,
        ReadOnlySpan<byte> before, ReadOnlySpan<byte> after, Action<MaskRegion>? notify)
    {
        m_mask = mask;
        m_plane = plane;
        m_region = region;
        m_before.AddRange(before);
        m_after.AddRange(after);
        m_notify = notify;
    }

    public override string TypeId => "vegetation.paint.stroke";

    public override bool Execute()
    {
        Write(m_after);
        return !m_region.IsEmpty;
    }

    public override void Undo() => Write(m_before);

    /// The region's texels out of a whole plane, row major over the region.
    public static void SliceRegion(ReadOnlySpan<byte> plane, int rasterWidth, MaskRegion region,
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
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                outBlock.Add(plane[((region.MinY + y) * rasterWidth) + region.MinX + x]);
            }
        }
    }

    private void Write(List<byte> block)
    {
        VegetationMask? mask = m_mask.Get;
        if ((mask == null) || mask.IsEmpty || m_region.IsEmpty)
        {
            return;
        }

        if ((m_region.MaxX >= mask.Width) || (m_region.MaxY >= mask.Height))
        {
            return;
        }

        Span<byte> plane = mask.Plane(m_plane);
        if (plane.IsEmpty)
        {
            return;
        }

        int w = m_region.Width;
        for (int y = 0; y < m_region.Height; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int src = (y * w) + x;
                int dst = ((m_region.MinY + y) * mask.Width) + m_region.MinX + x;
                plane[dst] = block[src];
            }
        }

        mask.BumpVersion();

        m_notify?.Invoke(m_region);
    }
}
