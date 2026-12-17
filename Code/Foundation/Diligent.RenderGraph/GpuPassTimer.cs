using System;
using Diligent.Core;
using Diligent.Profiling;
using Diligent.RHI;

namespace Diligent.RenderGraph;

/// Times GPU work recorded outside any render graph as one named pass of the profiler's frame: a
/// window's UI (`gui.window`), a game's screen overlays (`gui.screen`). The same queries and clock
/// a graph's passes use (GraphProfiler), so the pass sits among them in a capture and in the
/// profiler panel.
///
/// ONE Begin and End a frame: a timer's slot holds one frame's queries. Code that records the same
/// kind of work more than once a frame (two windows, two views of one game) keeps a timer for
/// each, and the profiler adds up the passes of one name. Nothing is made or written while the
/// profiler is not armed, and a device without timestamps (a browser) measures nothing. Disposed
/// before its device.
public sealed class GpuPassTimer : IDisposable
{
    private readonly string m_name;

    private GraphProfiler? m_queries;
    private bool m_unavailable;
    private bool m_active;

    public GpuPassTimer(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        m_name = name;
    }

    /// Before the work, outside any render pass. `frameIndex` is the device's ring index and
    /// `slots` its frames in flight: a slot's results are read when it comes round.
    public void Begin(IDevice device, ICommandEncoder encoder, uint frameIndex, uint slots)
    {
        m_active = false;
        Profiler? profiler = GlobalProfiler.Current;
        if (m_queries == null)
        {
            if (m_unavailable || (slots == 0) || (profiler == null) || !profiler.Armed)
            {
                return;
            }

            GraphProfiler queries = new GraphProfiler();
            if (queries.Init(device, slots).IsError)
            {
                queries.Dispose();
                m_unavailable = true;
                return;
            }

            m_queries = queries;
        }

        if (!m_queries.BeginFrame(encoder, frameIndex % slots, profiler))
        {
            return;
        }

        m_queries.BeginPass(encoder, profiler!.InternName(m_name));
        m_active = true;
    }

    /// After the work, outside any render pass.
    public void End(ICommandEncoder encoder)
    {
        if (!m_active)
        {
            return;
        }

        m_queries!.EndPass(encoder);
        m_queries.EndFrame(encoder);
        m_active = false;
    }

    public void Dispose()
    {
        m_queries?.Dispose();
        m_queries = null;
        m_active = false;
    }
}
