using System;
using Diligent.Core.Logging;
using Xunit;

namespace Diligent.RHI.DX12.Tests;

/// Catches what D3D12's debug layer said while a case ran.
///
/// The device drains its info queue into the global logger on WaitIdle, so swapping that logger
/// for a ring is how a case reads it. This is what makes the barrier cases evidence rather than
/// a crash test: a wrong transition before state is a debug layer message and otherwise
/// undefined behaviour that usually does not fault.
///
/// It is PROCESS WIDE, like the layer itself, so a case using one takes SharedGlobals.
internal sealed class DebugLayerWatch : IDisposable
{
    private readonly RingLogger m_ring = new RingLogger(64, LogLevel.Error, "dx12-debug");

    private readonly ILogger? m_previous;

    private bool m_restored;

    public DebugLayerWatch()
    {
        m_previous = GlobalLogger.Detach();
        GlobalLogger.Init(m_ring);
    }

    /// Fails with what the layer said, naming `because` when it said nothing it should not.
    ///
    /// Only the LAYER's own messages count, which DrainDebugMessages prefixes "DX12 ". The
    /// ring is the global logger for the moment, so anything else the engine logs lands in it
    /// too: this ignores that rather than claiming a barrier was rejected because some other
    /// suite reported a refused window handle.
    public void AssertQuiet(string because)
    {
        for (int i = 0; i < m_ring.Count; i++)
        {
            string message = new string(m_ring.GetMessage(i));
            if (message.Contains("DX12 ", StringComparison.Ordinal))
            {
                Assert.Fail($"{because}, but the debug layer said: {message}");
            }
        }
    }

    public void Dispose()
    {
        if (m_restored)
        {
            return;
        }

        m_restored = true;
        _ = GlobalLogger.Detach();
        if (m_previous != null)
        {
            GlobalLogger.Init(m_previous);
        }
    }
}
