using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;

namespace Diligent.Render;

/// A GPU buffer of instance records, brought up to date from a CPU copy once a frame: only the
/// changed records are copied, through a staging ring, as runs of neighbouring slots (or one span
/// over them all when they scatter too far), between a transition from shader reads to the copy and
/// back. Outgrown, it is made again twice as large (Generation moves, so a bind group over it is
/// made again) and filled whole. The instance table and each retained mesh scene keep one.
public sealed class GpuInstanceBuffer : IDisposable
{
    public const uint InitialSlots = 1024;

    /// Above this many runs of changed slots, one copy covers them all, from the first to the last.
    public const uint MaxCopyRuns = 64;

    /// Staging records copied per job when a frame stages enough to split.
    private const uint StagePieceRecords = 4096;

    private readonly IDevice m_device;

    /// The changed records, a region per frame in flight.
    private readonly DynamicUniformRing m_staging;
    private readonly string m_label;

    /// Scratch: this frame's changed slots, sorted when they scatter.
    private readonly List<uint> m_changed = [];

    private BufferHandle m_buffer = BufferHandle.Invalid;
    private uint m_capacity;
    private uint m_generation;

    /// `label` names the buffer; its staging ring is `label` with ".staging" after it.
    public GpuInstanceBuffer(IDevice device, uint framesInFlight, string label)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_label = label;
        m_staging = new DynamicUniformRing(device, framesInFlight,
            (ulong)Unsafe.SizeOf<MeshInstanceData>(), BufferUsage.CopySrc, label + ".staging");
    }

    public BufferHandle Buffer => m_buffer;

    /// Moves each time the buffer is made again, so a bind group over it is made again too.
    public uint Generation => m_generation;

    public uint Capacity => m_capacity;

    /// Copies the `changed` slots of `records` (every slot in use, by slot) to the GPU, or all of
    /// them when the buffer is made again. A frame with nothing changed records nothing.
    public unsafe void Upload(ICommandEncoder encoder, uint frameIndex,
        ReadOnlySpan<MeshInstanceData> records, ReadOnlySpan<uint> changed,
        ref InstanceTableFrameStats stats)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        // Whatever was staged is flushed and unmapped however the upload ends. The Beef used
        // `defer`; a try/finally is the same guarantee.
        try
        {
            uint used = (uint)records.Length;
            bool grow = !m_buffer.IsValid || (used > m_capacity);
            if (grow)
            {
                if (!Grow(used))
                {
                    return;
                }

                stats.Grew = true;
            }

            if (!grow && changed.IsEmpty)
            {
                return;
            }

            // The runs to copy: the whole range in use after a growth, else the changed slots in
            // the order they were marked (in slot order they make few runs), neighbours merged, or
            // one span over them all when they scatter too far.
            List<Run> runs = [];
            if (grow)
            {
                if (used > 0)
                {
                    runs.Add(new Run(0, used));
                }
            }
            else
            {
                m_changed.Clear();
                foreach (uint slot in changed)
                {
                    if (slot < used)
                    {
                        m_changed.Add(slot);
                    }
                }

                AppendRuns(runs);
                if (runs.Count > MaxCopyRuns)
                {
                    m_changed.Sort();
                    runs.Clear();
                    AppendRuns(runs);
                }

                if (runs.Count > MaxCopyRuns)
                {
                    uint first = runs[0].First;
                    uint end = runs[^1].First + runs[^1].Count;
                    runs.Clear();
                    runs.Add(new Run(first, end - first));
                }
            }

            if (runs.Count == 0)
            {
                return;
            }

            uint total = 0;
            Span<Run> spans = CollectionsMarshal.AsSpan(runs);
            for (int i = 0; i < spans.Length; i++)
            {
                spans[i].Staged = total;
                total += spans[i].Count;
            }

            if (!m_staging.Reserve(System.Math.Max(total, InitialSlots)))
            {
                return;
            }

            m_staging.BeginFrame(frameIndex);
            DynamicUniformRange staged = m_staging.AllocateRange(total);
            if (!staged.Ok)
            {
                return;
            }

            StageRecords(records, runs, (MeshInstanceData*)staged.Ptr, total);
            ulong stride = (ulong)Unsafe.SizeOf<MeshInstanceData>();
            encoder.TransitionBuffer(m_buffer,
                grow ? ResourceState.Undefined : ResourceState.ShaderRead, ResourceState.CopyDst);
            stats.Transitions++;
            foreach (Run run in runs)
            {
                ulong bytes = run.Count * stride;
                encoder.CopyBufferToBuffer(m_staging.Buffer,
                    staged.ByteOffset + (run.Staged * stride), m_buffer, run.First * stride, bytes);
                stats.Copies++;
                stats.Bytes += bytes;
            }

            encoder.TransitionBuffer(m_buffer, ResourceState.CopyDst, ResourceState.ShaderRead);
            stats.Transitions++;
        }
        finally
        {
            m_staging.EndFrame();
        }
    }

    /// DISPOSABLE where the Beef had a destructor: this owns a device buffer and a staging ring.
    public void Dispose()
    {
        if (m_buffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_buffer);
        }

        m_staging.Dispose();
    }

    private static unsafe void StageRange(ReadOnlySpan<MeshInstanceData> records,
        MeshInstanceData* staged, Run run) =>
        records.Slice((int)run.First, (int)run.Count)
            .CopyTo(new Span<MeshInstanceData>(staged + run.Staged, (int)run.Count));

    private void AppendRuns(List<Run> runs)
    {
        foreach (uint slot in m_changed)
        {
            if ((runs.Count != 0) && ((runs[^1].First + runs[^1].Count) == slot))
            {
                Run last = runs[^1];
                last.Count++;
                runs[^1] = last;
            }
            else
            {
                runs.Add(new Run(slot, 1));
            }
        }
    }

    /// The runs' records into staging, in pieces the job system copies at once when there are
    /// enough of them: a frame where every mesh moved stages megabytes.
    private static unsafe void StageRecords(ReadOnlySpan<MeshInstanceData> records, List<Run> runs,
        MeshInstanceData* staged, uint total)
    {
        if ((total < 2 * StagePieceRecords) || !GlobalJobSystem.Has)
        {
            foreach (Run run in runs)
            {
                StageRange(records, staged, run);
            }

            return;
        }

        List<Run> pieces = [];
        foreach (Run run in runs)
        {
            for (uint done = 0; done < run.Count; done += StagePieceRecords)
            {
                uint count = System.Math.Min(run.Count - done, StagePieceRecords);
                pieces.Add(new Run(run.First + done, count, run.Staged + done));
            }
        }

        // The records span cannot be captured by a lambda, so the pointer and length travel
        // instead: a span is a ref struct, and C# forbids one in a closure.
        MeshInstanceData* source = (MeshInstanceData*)Unsafe.AsPointer(
            ref MemoryMarshal.GetReference(records));
        int length = records.Length;
        GlobalJobSystem.Current!.ParallelFor(pieces.Count,
            i => StageRange(new ReadOnlySpan<MeshInstanceData>(source, length), staged, pieces[i]),
            1);
    }

    private bool Grow(uint used)
    {
        uint capacity = System.Math.Max(m_capacity, InitialSlots);
        while (capacity < used)
        {
            capacity *= 2;
        }

        if (m_buffer.IsValid)
        {
            // The device keeps it while frames in flight read it.
            m_device.DestroyBuffer(ref m_buffer);
        }

        BufferDesc desc = new BufferDesc
        {
            Size = capacity * (ulong)Unsafe.SizeOf<MeshInstanceData>(),
            Usage = BufferUsage.StorageRead | BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuOnly,
            Label = m_label,
        };

        if (!m_device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer))
        {
            m_buffer = BufferHandle.Invalid;
            m_capacity = 0;
            return false;
        }

        m_buffer = buffer;
        m_capacity = capacity;
        m_generation++;
        return true;
    }

    private struct Run
    {
        /// Its first slot.
        public uint First;
        public uint Count;

        /// Its first record's place in this frame's staging.
        public uint Staged;

        public Run(uint first, uint count, uint staged = 0)
        {
            First = first;
            Count = count;
            Staged = staged;
        }
    }
}
