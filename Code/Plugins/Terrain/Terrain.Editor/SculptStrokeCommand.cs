using System;
using System.Collections.Generic;
using Diligent.Editor.Core;
using Diligent.Heightfield;
using Diligent.Resource;

namespace Terrain;

/// One sculpt stroke as one undo step: the touched region's samples before and after,
/// written back with a version bump so the GPU height texture re-uploads.
///
/// The grid is held through the terrain's reference, so a re-cook that replaces the handle
/// leaves a no-op behind rather than a dangling write. A region the current grid cannot hold,
/// the size changed under it, is skipped the same way.
///
/// THE BEEF RETAINED the reference and forgot it in its destructor. A command here has no
/// deterministic teardown to forget in, and it needs none: the collector keeps whatever the
/// reference points at reachable while the command sits on the stack, and once the resource
/// has been replaced the reference answers the new one or nothing, where the write is skipped.
public sealed class SculptStrokeCommand : EditorCommand
{
    private readonly Ref<Diligent.Heightfield.Heightfield> m_grid;
    private readonly HeightfieldRegion m_region;
    private readonly List<ushort> m_before = [];
    private readonly List<ushort> m_after = [];

    public SculptStrokeCommand(Ref<Diligent.Heightfield.Heightfield> grid,
        HeightfieldRegion region, ReadOnlySpan<ushort> before, ReadOnlySpan<ushort> after)
    {
        m_grid = grid;
        m_region = region;
        m_before.AddRange(before);
        m_after.AddRange(after);
    }

    public override string TypeId => "terrain.sculpt.stroke";

    public override bool Execute()
    {
        Write(m_after);
        return !m_region.IsEmpty;
    }

    public override void Undo() => Write(m_before);

    /// The region's samples out of the whole grid, row major over the region.
    public static void SliceRegion(ReadOnlySpan<ushort> full, int gridSize,
        HeightfieldRegion region, List<ushort> outBlock)
    {
        ArgumentNullException.ThrowIfNull(outBlock);

        outBlock.Clear();
        if (region.IsEmpty)
        {
            return;
        }

        int w = region.Width;
        int h = region.Height;
        for (int z = 0; z < h; z++)
        {
            for (int x = 0; x < w; x++)
            {
                outBlock.Add(full[((region.MinZ + z) * gridSize) + region.MinX + x]);
            }
        }
    }

    private void Write(List<ushort> block)
    {
        Diligent.Heightfield.Heightfield? grid = m_grid.Get;
        if ((grid == null) || m_region.IsEmpty)
        {
            return;
        }

        if ((m_region.MaxX >= grid.Size) || (m_region.MaxZ >= grid.Size))
        {
            return;
        }

        int w = m_region.Width;
        for (int z = 0; z < m_region.Height; z++)
        {
            for (int x = 0; x < w; x++)
            {
                grid.SetSample(m_region.MinX + x, m_region.MinZ + z, block[(z * w) + x]);
            }
        }

        grid.BumpVersion();
    }
}
