using System;
using System.Collections.Generic;
using Diligent.Editor.Core;
using Diligent.Heightfield;
using Diligent.Resource;

namespace Terrain;

/// One hole stroke as one undo step: the touched region of the hole PLANE before and after,
/// written back with a version bump so the chunk meshes, the collider and the grass follow.
///
/// The grid is held through the terrain's reference, as the sculpt stroke holds it and for the
/// reason that command's own note gives, so a re-cook leaves a no op behind rather than a
/// dangling write. A region the current grid cannot hold, the size having changed under it, is
/// skipped the same way.
public sealed class HoleStrokeCommand : EditorCommand
{
    private readonly Ref<Diligent.Heightfield.Heightfield> m_grid;
    private readonly HeightfieldRegion m_region;
    private readonly List<byte> m_before = [];
    private readonly List<byte> m_after = [];

    public HoleStrokeCommand(Ref<Diligent.Heightfield.Heightfield> grid,
        HeightfieldRegion region, ReadOnlySpan<byte> before, ReadOnlySpan<byte> after)
    {
        m_grid = grid;
        m_region = region;
        m_before.AddRange(before);
        m_after.AddRange(after);
    }

    public override string TypeId => "terrain.hole.stroke";

    /// A no op on the push, the stroke having already cut it, and the replay on a redo.
    public override bool Execute()
    {
        Write(m_after);
        return !m_region.IsEmpty;
    }

    public override void Undo() => Write(m_before);

    /// The region's plane bytes out of the whole grid, row major over the region.
    public static void SliceRegion(ReadOnlySpan<byte> full, int gridSize,
        HeightfieldRegion region, List<byte> outBlock)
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

    private void Write(List<byte> block)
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
                grid.SetHole(m_region.MinX + x, m_region.MinZ + z, block[(z * w) + x] != 0);
            }
        }

        grid.BumpVersion();
    }
}
