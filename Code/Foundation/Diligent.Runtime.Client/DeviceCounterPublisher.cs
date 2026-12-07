using Diligent.Profiling;
using Diligent.RHI;

namespace Diligent.Runtime.Client;

/// Hands a device's counts to the profiler once a frame: what the frame recorded (the
/// differences of the device's running totals: draws, dispatches, passes, binds, bytes through
/// transfer batches), the GPU memory its resources hold now, and the driver's own budget and use
/// where it gives them, read once a second. The host calls it at each frame's end.
public sealed class DeviceCounterPublisher
{
    /// The profiler the counters below were registered in; another one registers its own.
    private Profiler? m_registeredIn;

    private uint m_draws;
    private uint m_dispatches;
    private uint m_renderPasses;
    private uint m_computePasses;
    private uint m_pipelineBinds;
    private uint m_bindGroupBinds;
    private uint m_transferBytes;
    private uint m_bufferBytes;
    private uint m_textureBytes;
    private uint m_renderTargetBytes;
    private uint m_budgetId;
    private uint m_usedId;

    private DeviceCounters m_last;
    private bool m_haveLast;
    private bool m_haveBudget;
    private long m_budgetTick;
    private ulong m_budget;
    private ulong m_used;

    /// Sets this frame's counters from <paramref name="device"/>, on the frame thread before the
    /// frame ends. Keeps its totals current whether or not the profiler is armed, so an armed
    /// frame's numbers are that frame's.
    public void Publish(IDevice device, Profiler profiler)
    {
        System.ArgumentNullException.ThrowIfNull(device);
        System.ArgumentNullException.ThrowIfNull(profiler);

        if (m_registeredIn != profiler)
        {
            Register(profiler);
        }

        DeviceCounters now = device.Counters();
        if (m_haveLast)
        {
            profiler.SetCounter(m_draws, Delta(now.Draws, m_last.Draws));
            profiler.SetCounter(m_dispatches, Delta(now.Dispatches, m_last.Dispatches));
            profiler.SetCounter(m_renderPasses, Delta(now.RenderPasses, m_last.RenderPasses));
            profiler.SetCounter(m_computePasses,
                Delta(now.ComputePasses, m_last.ComputePasses));
            profiler.SetCounter(m_pipelineBinds,
                Delta(now.PipelineBinds, m_last.PipelineBinds));
            profiler.SetCounter(m_bindGroupBinds,
                Delta(now.BindGroupBinds, m_last.BindGroupBinds));
            profiler.SetCounter(m_transferBytes,
                Delta(now.TransferBytes, m_last.TransferBytes));
        }

        profiler.SetCounter(m_bufferBytes, now.BufferBytes);
        profiler.SetCounter(m_textureBytes, now.TextureBytes);
        profiler.SetCounter(m_renderTargetBytes, now.RenderTargetBytes);
        m_last = now;
        m_haveLast = true;

        long tick = ProfileClock.Now();
        if (device.Features.MemoryBudget
            && (!m_haveBudget || ((tick - m_budgetTick) >= ProfileClock.TicksPerSecond)))
        {
            m_haveBudget = device.MemoryBudget(out m_budget, out m_used);
            m_budgetTick = tick;
        }

        if (m_haveBudget)
        {
            profiler.SetCounter(m_budgetId, m_budget);
            profiler.SetCounter(m_usedId, m_used);
        }
    }

    private static double Delta(ulong now, ulong last) => (now >= last) ? (now - last) : 0;

    private void Register(Profiler profiler)
    {
        m_draws = profiler.RegisterCounter("Draws", CounterUnit.Count);
        m_dispatches = profiler.RegisterCounter("Dispatches", CounterUnit.Count);
        m_renderPasses = profiler.RegisterCounter("Render passes", CounterUnit.Count);
        m_computePasses = profiler.RegisterCounter("Compute passes", CounterUnit.Count);
        m_pipelineBinds = profiler.RegisterCounter("Pipeline binds", CounterUnit.Count);
        m_bindGroupBinds = profiler.RegisterCounter("Bind group binds", CounterUnit.Count);
        m_transferBytes = profiler.RegisterCounter("Transfer", CounterUnit.Bytes);
        m_bufferBytes = profiler.RegisterCounter("Buffer memory", CounterUnit.Bytes);
        m_textureBytes = profiler.RegisterCounter("Texture memory", CounterUnit.Bytes);
        m_renderTargetBytes = profiler.RegisterCounter("Render target memory",
            CounterUnit.Bytes);
        m_budgetId = profiler.RegisterCounter("GPU memory budget", CounterUnit.Bytes);
        m_usedId = profiler.RegisterCounter("GPU memory used", CounterUnit.Bytes);
        m_registeredIn = profiler;
    }
}
