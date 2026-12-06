using Diligent.RHI;

namespace Diligent.RHI.Null;

/// A fence the CPU drives.
///
/// Waiting SUCCEEDS IMMEDIATELY and advances the counter to the value waited for, because there is
/// no GPU to be behind. That keeps a fence guarded loop making progress headlessly rather than
/// deadlocking on work that will never complete.
public sealed class NullFence : IFence
{
    private ulong m_value;

    public ulong CompletedValue() => m_value;

    public bool Wait(ulong value, ulong timeoutNs = ulong.MaxValue)
    {
        if (value > m_value)
        {
            m_value = value;
        }

        return true;
    }

    /// What a queue submission calls to complete the work at once.
    public void Signal(ulong value)
    {
        if (value > m_value)
        {
            m_value = value;
        }
    }
}
