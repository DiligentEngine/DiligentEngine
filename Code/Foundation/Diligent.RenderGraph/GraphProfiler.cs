using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Profiling;
using Diligent.RHI;

namespace Diligent.RenderGraph;

/// The render graph's half of the profiler. Each executed pass is timed by a pair of GPU
/// timestamps and, where the device counts them, a pipeline statistics query, into query sets of
/// the frame's slot; when the slot comes round (the GPU finished that frame), its results are put
/// on the CPU's clock and handed to the profiler as that frame's GPU passes. Nothing is measured,
/// nor any query written, while the profiler is not armed.
///
/// IDisposable where the Beef had a destructor: it owns query sets and readback buffers, which are
/// the device's and have to go back to it.
public sealed unsafe class GraphProfiler : IDisposable
{
    /// Passes timed in one frame of one graph.
    public const uint MaxPasses = 256;

    /// Sync attempts (SyncPoint): enough that a busy machine gives one clean round trip, few
    /// enough to cost nothing noticeable the one time profiling starts.
    public const uint SyncAttempts = 8;

    private readonly List<Slot> m_slots = [];

    private IDevice? m_device;
    private IQueue? m_queue;

    /// The slot being measured this frame, and the profiler measuring it.
    private Slot? m_current;
    private Profiler? m_profiler;
    private bool m_inPass;
    private uint m_statisticsSize;

    /// Nanoseconds per GPU tick.
    private double m_period = 1.0;
    private bool m_calibrated;
    private ulong m_gpuOrigin;
    private long m_cpuOrigin;
    private long m_lastCalibration;

    /// Makes the query sets and readbacks for `slots` frames in flight. Needs a device with
    /// timestamps (DeviceFeatures.TimestampQueries); statistics where it has them.
    public Result Init(IDevice device, uint slots)
    {
        ArgumentNullException.ThrowIfNull(device);

        if (!device.Features.TimestampQueries || (slots == 0))
        {
            return ErrorCode.Unknown;
        }

        m_device = device;
        m_queue = device.GetQueue(QueueType.Graphics);
        if (m_queue == null)
        {
            return ErrorCode.Unknown;
        }

        m_statisticsSize = device.Features.PipelineStatisticsQueries
            ? device.QueryResultSize(QueryType.PipelineStatistics)
            : 0;

        for (uint i = 0; i < slots; i++)
        {
            Slot slot = new Slot();
            m_slots.Add(slot);

            QuerySetDesc desc = new QuerySetDesc();
            desc.Type = QueryType.Timestamp;
            desc.Count = MaxPasses * 2;
            desc.Label = "RG_Profiler_Timestamps";
            if (!device.CreateQuerySet(desc).TryGetValue(out QuerySetHandle timestamps))
            {
                Destroy();
                return ErrorCode.Unknown;
            }

            slot.Timestamps = timestamps;
            slot.TimestampReadback = MakeReadback((ulong)MaxPasses * 2 * sizeof(ulong));
            if (!slot.TimestampReadback.IsValid)
            {
                Destroy();
                return ErrorCode.Unknown;
            }

            if (m_statisticsSize > 0)
            {
                desc.Type = QueryType.PipelineStatistics;
                desc.Count = MaxPasses;
                desc.Label = "RG_Profiler_Statistics";
                if (!device.CreateQuerySet(desc).TryGetValue(out QuerySetHandle statistics))
                {
                    Destroy();
                    return ErrorCode.Unknown;
                }

                slot.Statistics = statistics;
                slot.StatisticsReadback = MakeReadback((ulong)MaxPasses * m_statisticsSize);
                if (!slot.StatisticsReadback.IsValid)
                {
                    Destroy();
                    return ErrorCode.Unknown;
                }
            }
        }

        m_period = m_queue.TimestampPeriod();
        return Result.Ok;
    }

    /// Starts a frame in `slot`: first hands `profiler` what the slot's last frame measured (its
    /// GPU work is done by now), then, when the profiler is armed, starts measuring this one.
    /// False when nothing is measured this frame.
    public bool BeginFrame(ICommandEncoder encoder, uint slot, Profiler? profiler)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        if (m_slots.Count == 0)
        {
            return false;
        }

        m_current = m_slots[(int)(slot % (uint)m_slots.Count)];
        Collect(m_current, profiler);
        if ((profiler == null) || !profiler.Armed || !Calibrate())
        {
            m_current = null;
            return false;
        }

        m_profiler = profiler;
        m_current.FrameNumber = profiler.CurrentFrameNumber;
        m_current.Names.Clear();
        encoder.ResetQuerySet(m_current.Timestamps, 0, MaxPasses * 2);
        if (m_current.Statistics.IsValid)
        {
            encoder.ResetQuerySet(m_current.Statistics, 0, MaxPasses);
        }

        return true;
    }

    /// Around a pass's work, its barriers included, outside any render pass.
    public void BeginPass(ICommandEncoder encoder, uint name)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        if ((m_current == null) || (m_current.Names.Count >= MaxPasses))
        {
            return;
        }

        uint index = (uint)m_current.Names.Count;
        m_current.Names.Add(name);
        encoder.WriteTimestamp(m_current.Timestamps, index * 2);
        if (m_current.Statistics.IsValid)
        {
            encoder.BeginPipelineStatisticsQuery(m_current.Statistics, index);
        }

        m_inPass = true;
    }

    public void EndPass(ICommandEncoder encoder)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        if ((m_current == null) || !m_inPass)
        {
            return;
        }

        uint index = (uint)(m_current.Names.Count - 1);
        if (m_current.Statistics.IsValid)
        {
            encoder.EndPipelineStatisticsQuery(m_current.Statistics, index);
        }

        encoder.WriteTimestamp(m_current.Timestamps, (index * 2) + 1);
        m_inPass = false;
    }

    /// After the frame's last pass: copies the results out, to be read when the slot comes round.
    public void EndFrame(ICommandEncoder encoder)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        if (m_current == null)
        {
            return;
        }

        uint count = (uint)m_current.Names.Count;
        if (count > 0)
        {
            encoder.ResolveQuerySet(m_current.Timestamps, 0, count * 2,
                m_current.TimestampReadback, 0);
            if (m_current.Statistics.IsValid)
            {
                encoder.ResolveQuerySet(m_current.Statistics, 0, count,
                    m_current.StatisticsReadback, 0);
            }

            m_current.Pending = true;
        }

        m_current = null;
    }

    public void Destroy()
    {
        if (m_device != null)
        {
            foreach (Slot slot in m_slots)
            {
                QuerySetHandle timestamps = slot.Timestamps;
                QuerySetHandle statistics = slot.Statistics;
                BufferHandle timestampReadback = slot.TimestampReadback;
                BufferHandle statisticsReadback = slot.StatisticsReadback;

                if (timestamps.IsValid)
                {
                    m_device.DestroyQuerySet(ref timestamps);
                }

                if (statistics.IsValid)
                {
                    m_device.DestroyQuerySet(ref statistics);
                }

                if (timestampReadback.IsValid)
                {
                    m_device.DestroyBuffer(ref timestampReadback);
                }

                if (statisticsReadback.IsValid)
                {
                    m_device.DestroyBuffer(ref statisticsReadback);
                }
            }
        }

        m_slots.Clear();
        m_current = null;
        m_device = null;
    }

    public void Dispose() => Destroy();

    private BufferHandle MakeReadback(ulong size)
    {
        Diligent.RHI.BufferDesc desc = new Diligent.RHI.BufferDesc();
        desc.Size = size;
        desc.Usage = BufferUsage.CopyDst;
        desc.Memory = MemoryLocation.GpuToCpu;
        desc.Label = "RG_Profiler_Readback";
        if (m_device!.CreateBuffer(desc).TryGetValue(out BufferHandle buffer))
        {
            return buffer;
        }

        return BufferHandle.Invalid;
    }

    /// Keeps the GPU to CPU clock mapping fresh: a calibrated pair once a second where the device
    /// reads both clocks together (drift corrected as it goes), else one sync point.
    private bool Calibrate()
    {
        long now = ProfileClock.Now();
        if (m_device!.Features.TimestampCalibration)
        {
            if (m_calibrated && (now - m_lastCalibration < ProfileClock.TicksPerSecond))
            {
                return true;
            }

            if (m_queue!.CalibrateTimestamps(out ulong gpu, out long cpu))
            {
                m_gpuOrigin = gpu;
                m_cpuOrigin = cpu;
                m_lastCalibration = now;
                m_calibrated = true;
            }

            return m_calibrated;
        }

        if (!m_calibrated)
        {
            m_calibrated = SyncPoint();
        }

        return m_calibrated;
    }

    /// Without calibrated timestamps: lets the queue go idle, then writes one timestamp and waits
    /// for it. It ran between the submit and the wait's end, so its CPU time is the middle of the
    /// two, off by half that round trip at most. Once, when profiling first starts.
    ///
    /// That round trip is the whole accuracy of the mapping, and the first one the device gives is
    /// not the best it can give: a software adapter on a busy machine comes back milliseconds
    /// later, and every pass is then placed that far from the frame that drew it (a frame or more
    /// away, uniformly early). So several are taken and the narrowest one wins, which leaves half
    /// the best round trip rather than half an unlucky one.
    private bool SyncPoint()
    {
        QuerySetDesc desc = new QuerySetDesc();
        desc.Type = QueryType.Timestamp;
        desc.Count = 1;
        desc.Label = "RG_Profiler_Sync";

        QuerySetHandle set = QuerySetHandle.Invalid;
        BufferHandle readback = BufferHandle.Invalid;
        ICommandPool? pool = null;
        IFence? fence = null;
        try
        {
            if (!m_device!.CreateQuerySet(desc).TryGetValue(out QuerySetHandle createdSet))
            {
                return false;
            }

            set = createdSet;
            readback = MakeReadback(sizeof(ulong));
            if (!readback.IsValid)
            {
                return false;
            }

            if (!m_device.CreateCommandPool(QueueType.Graphics)
                .TryGetValue(out ICommandPool? createdPool))
            {
                return false;
            }

            pool = createdPool;
            if (!m_device.CreateFence(0).TryGetValue(out IFence? createdFence))
            {
                return false;
            }

            fence = createdFence;

            // The best round trip so far, and the pair it gave.
            long narrowest = long.MaxValue;
            ulong gpuOrigin = 0;
            long cpuOrigin = 0;
            for (uint attempt = 0; attempt < SyncAttempts; attempt++)
            {
                if (!pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
                {
                    return false;
                }

                // The encoder outlives its submit and its wait, as the Beef's per iteration
                // `defer` did: the command buffer it handed back is only valid while it is.
                try
                {
                    encoder.ResetQuerySet(set, 0, 1);
                    encoder.WriteTimestamp(set, 0);
                    encoder.ResolveQuerySet(set, 0, 1, readback, 0);
                    ICommandBuffer? commandBuffer = encoder.Finish();
                    if (commandBuffer == null)
                    {
                        return false;
                    }

                    m_queue!.WaitIdle();
                    long before = ProfileClock.Now();
                    ICommandBuffer[] buffers = [commandBuffer];
                    m_queue.Submit(buffers, fence, attempt + 1);
                    bool waited = fence.Wait(attempt + 1);
                    long after = ProfileClock.Now();
                    if (!waited)
                    {
                        return false;
                    }

                    ulong* mapped = (ulong*)m_device.Map(readback);
                    if (mapped == null)
                    {
                        return false;
                    }

                    ulong stamp = mapped[0];
                    m_device.Unmap(readback);
                    if (stamp == 0)
                    {
                        return false;
                    }

                    if (after - before < narrowest)
                    {
                        narrowest = after - before;
                        gpuOrigin = stamp;
                        cpuOrigin = before + ((after - before) / 2);
                    }
                }
                finally
                {
                    ICommandEncoder? doomed = encoder;
                    pool.DestroyEncoder(ref doomed);
                }
            }

            m_gpuOrigin = gpuOrigin;
            m_cpuOrigin = cpuOrigin;
            return true;
        }
        finally
        {
            if (fence != null)
            {
                m_device!.DestroyFence(ref fence);
            }

            if (pool != null)
            {
                m_device!.DestroyCommandPool(ref pool);
            }

            if (readback.IsValid)
            {
                m_device!.DestroyBuffer(ref readback);
            }

            if (set.IsValid)
            {
                m_device!.DestroyQuerySet(ref set);
            }
        }
    }

    private long ToCpuTicks(ulong gpu)
    {
        double nanoseconds = (long)(gpu - m_gpuOrigin) * m_period;
        return m_cpuOrigin + (long)(nanoseconds * ProfileClock.TicksPerSecond / 1.0e9);
    }

    /// A slot's last frame, done on the GPU: its passes on the CPU's clock, to the profiler.
    private void Collect(Slot slot, Profiler? profiler)
    {
        if (!slot.Pending)
        {
            return;
        }

        slot.Pending = false;
        ulong* stamps = (ulong*)m_device!.Map(slot.TimestampReadback);
        if (stamps == null)
        {
            return;
        }

        byte* statistics = slot.Statistics.IsValid
            ? (byte*)m_device.Map(slot.StatisticsReadback)
            : null;
        List<GpuPassEvent> passes = [];
        for (int i = 0; i < slot.Names.Count; i++)
        {
            ulong begin = stamps[i * 2];
            ulong end = stamps[(i * 2) + 1];
            if ((begin == 0) || (end < begin))
            {
                continue; // not written, or the counter wrapped
            }

            GpuPassEvent pass = new GpuPassEvent(slot.Names[i], 0, 0, ToCpuTicks(begin),
                ToCpuTicks(end));
            if (statistics != null)
            {
                PipelineStatistics counts = m_device.DecodePipelineStatistics(
                    new ReadOnlySpan<byte>(statistics + (i * (int)m_statisticsSize),
                        (int)m_statisticsSize));
                pass.HasCounts = true;
                pass.Counts.InputVertices = counts.InputVertices;
                pass.Counts.InputPrimitives = counts.InputPrimitives;
                pass.Counts.VertexInvocations = counts.VertexInvocations;
                pass.Counts.ClippingPrimitives = counts.ClippingPrimitives;
                pass.Counts.FragmentInvocations = counts.FragmentInvocations;
                pass.Counts.ComputeInvocations = counts.ComputeInvocations;
            }

            passes.Add(pass);
        }

        if (statistics != null)
        {
            m_device.Unmap(slot.StatisticsReadback);
        }

        m_device.Unmap(slot.TimestampReadback);

        // The frame numbers are the profiler's that measured them; another has none of them.
        if ((profiler != null) && (profiler == m_profiler))
        {
            profiler.SubmitGpuPasses(slot.FrameNumber, System.Runtime.InteropServices
                .CollectionsMarshal.AsSpan(passes));
        }
    }

    private sealed class Slot
    {
        public QuerySetHandle Timestamps;
        public QuerySetHandle Statistics;
        public BufferHandle TimestampReadback;
        public BufferHandle StatisticsReadback;

        /// The passes measured, in order.
        public List<uint> Names { get; } = [];

        public ulong FrameNumber;
        public bool Pending;
    }
}
