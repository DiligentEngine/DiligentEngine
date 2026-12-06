using System.Globalization;

namespace Diligent.RHI.Validation;

/// Watches a fence's timeline for the two ways it goes wrong.
public sealed class ValidatedFence : IFence
{
    private readonly IFence m_inner;
    private ulong m_lastSignaled;

    public ValidatedFence(IFence inner) => m_inner = inner;

    public IFence Inner => m_inner;

    public ulong LastSignaled => m_lastSignaled;

    public ulong CompletedValue() => m_inner.CompletedValue();

    /// Waiting for a value NOTHING WILL EVER SIGNAL is a deadlock, and the most common way to
    /// write one is an off by one in a frame index. Warned rather than refused: the signal may
    /// still be coming from another thread.
    public bool Wait(ulong value, ulong timeoutNs = ulong.MaxValue)
    {
        if ((value > m_lastSignaled) && (m_lastSignaled > 0))
        {
            ValidationLog.Warn(string.Create(CultureInfo.InvariantCulture,
                $"Fence.Wait: waiting for value {value} but the highest signalled is {m_lastSignaled}"));
        }

        return m_inner.Wait(value, timeoutNs);
    }

    /// A timeline only goes UP. Signalling a value already passed leaves waiters that were
    /// counting on the increase stuck.
    public void RecordSignal(ulong value)
    {
        if ((value <= m_lastSignaled) && (m_lastSignaled > 0))
        {
            ValidationLog.Warn(string.Create(CultureInfo.InvariantCulture,
                $"Fence signal value {value} is not monotonically increasing, the last was {m_lastSignaled}"));
        }

        m_lastSignaled = value;
    }
}
