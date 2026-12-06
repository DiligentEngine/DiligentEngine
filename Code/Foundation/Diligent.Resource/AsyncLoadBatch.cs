using System;

namespace Diligent.Resource;

/// What a loading screen watches.
///
/// Issue a batch of async binds, Snapshot the outstanding count as the total, then report progress
/// as they finalize. Step pumps within a frame budget so the screen keeps animating; WaitComplete
/// blocks to the end, for a non-interactive load or a test.
///
/// Remaining reads the manager's TOTAL pending, so the progress is only accurate while the manager
/// is dedicated to this batch, which is the ordinary scene-load case. Unrelated concurrent loads
/// would skew it.
public struct AsyncLoadBatch
{
    private readonly ResourceManager m_manager;
    private int m_total;

    public AsyncLoadBatch(ResourceManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);
        m_manager = manager;
        m_total = 0;
    }

    public int Total => m_total;

    public int Remaining => m_manager.PendingCount;

    public bool IsComplete => m_manager.PendingCount == 0;

    /// Zero to one.
    ///
    /// A batch with nothing in it is complete rather than divided by zero, and so is one with
    /// nothing left. Remaining above the total would be new work arriving mid batch, which reports
    /// no progress rather than negative progress.
    public float Progress
    {
        get
        {
            int remaining = m_manager.PendingCount;
            if (m_total == 0 || remaining == 0)
            {
                return 1.0f;
            }

            int done = remaining >= m_total ? 0 : m_total - remaining;
            return (float)done / m_total;
        }
    }

    /// Records what is outstanding right now as the denominator.
    public void Snapshot() => m_total = m_manager.PendingCount;

    /// Finalises what it can within the budget. True once the batch is done.
    public bool Step(double budgetSeconds = 0.002)
    {
        m_manager.Pump(budgetSeconds);
        return IsComplete;
    }

    /// Blocks until everything outstanding has finalised.
    public void WaitComplete() => m_manager.WaitAll();
}
