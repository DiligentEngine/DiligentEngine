using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;

namespace Diligent.Render;

/// Every material's constants in one GPU buffer of sixteen byte rows.
///
/// A constant buffer packs its members in such rows, so a material's constants take the rows they
/// took in a buffer of their own, whatever its properties: one table serves every shader, and a draw
/// says which material it reads by that material's first row. Draws that differ only by their
/// constants can then be one draw.
public sealed class MaterialTable : IDisposable
{
    public const uint RowBytes = 16;

    /// No material's rows.
    public const uint NoRow = 0xFFFFFFFF;

    private readonly GpuRecordBuffer<Float4> m_gpu;

    /// Every row in use or given back: the CPU's copy.
    private readonly List<Float4> m_rows = [];

    /// By row: in m_changed already.
    private readonly List<bool> m_isChanged = [];

    /// Rows to upload.
    private readonly List<uint> m_changed = [];

    /// By length: the first rows of the ranges given back.
    private readonly Dictionary<uint, List<uint>> m_free = [];

    private InstanceTableFrameStats m_stats = new InstanceTableFrameStats();

    public MaterialTable(IDevice device, uint framesInFlight) =>
        m_gpu = new GpuRecordBuffer<Float4>(device, framesInFlight, "mesh.materials");

    public BufferHandle Buffer => m_gpu.Buffer;

    /// Moves when the buffer is made again, and with it every bind group over it.
    public uint Generation => m_gpu.Generation;

    public uint RowCount => (uint)m_rows.Count;

    public InstanceTableFrameStats FrameStats => m_stats;

    /// The rows that hold `bytes` of constants.
    public static uint RowsFor(int bytes) => ((uint)bytes + RowBytes - 1) / RowBytes;

    public Float4 Row(uint row) => m_rows[(int)row];

    /// The first of `count` neighbouring rows, zeroed; NoRow for none. A range of the same length
    /// given back is taken again first. Frames in flight are safe from that: the rows change on the
    /// GPU's own timeline, in the copy Upload records, after every earlier frame has read them.
    public uint Allocate(uint count)
    {
        if (count == 0)
        {
            return NoRow;
        }

        uint first;
        if (m_free.TryGetValue(count, out List<uint>? free) && (free.Count != 0))
        {
            first = free[^1];
            free.RemoveAt(free.Count - 1);
            CollectionsMarshal.AsSpan(m_rows).Slice((int)first, (int)count).Clear();
        }
        else
        {
            first = (uint)m_rows.Count;
            int total = m_rows.Count + (int)count;
            CollectionsMarshal.SetCount(m_rows, total);
            CollectionsMarshal.AsSpan(m_rows)[(int)first..].Clear();
            CollectionsMarshal.SetCount(m_isChanged, total);
            CollectionsMarshal.AsSpan(m_isChanged)[(int)first..].Clear();
        }

        for (uint row = first; row < first + count; row++)
        {
            MarkChanged(row);
        }

        return first;
    }

    /// Gives back the rows Allocate(count) answered.
    public void Free(uint first, uint count)
    {
        if ((first == NoRow) || (count == 0))
        {
            return;
        }

        if (!m_free.TryGetValue(count, out List<uint>? free))
        {
            free = [];
            m_free[count] = free;
        }

        free.Add(first);
    }

    /// Writes constants into the rows from `first`, as they lie in a constant buffer. Only the rows
    /// that differ are uploaded.
    public void Write(uint first, ReadOnlySpan<byte> constants)
    {
        uint count = RowsFor(constants.Length);
        Span<byte> bytes = stackalloc byte[(int)RowBytes];
        for (uint i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> source = constants[(int)(i * RowBytes)..];
            bytes.Clear();
            source[..int.Min(source.Length, bytes.Length)].CopyTo(bytes);

            // By their bytes: a value can be an integer whose bits are no number.
            Span<Float4> held = CollectionsMarshal.AsSpan(m_rows).Slice((int)(first + i), 1);
            Span<byte> heldBytes = MemoryMarshal.AsBytes(held);
            if (!bytes.SequenceEqual(heldBytes))
            {
                bytes.CopyTo(heldBytes);
                MarkChanged(first + i);
            }
        }
    }

    /// Records the copy of every row changed since the last one, before the passes that read them.
    public void Upload(ICommandEncoder encoder, uint frameIndex)
    {
        m_stats = new InstanceTableFrameStats { Written = (uint)m_changed.Count };
        if (m_rows.Count == 0)
        {
            return;
        }

        m_gpu.Upload(encoder, frameIndex, CollectionsMarshal.AsSpan(m_rows),
            CollectionsMarshal.AsSpan(m_changed), ref m_stats);
        foreach (uint row in m_changed)
        {
            m_isChanged[(int)row] = false;
        }

        m_changed.Clear();
    }

    public void Dispose() => m_gpu.Dispose();

    private void MarkChanged(uint row)
    {
        if (!m_isChanged[(int)row])
        {
            m_isChanged[(int)row] = true;
            m_changed.Add(row);
        }
    }
}
