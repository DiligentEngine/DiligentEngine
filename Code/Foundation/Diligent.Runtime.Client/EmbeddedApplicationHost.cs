using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Graphics;
using Diligent.Shell;

namespace Diligent.Runtime.Client;

/// The editor embedding adapter.
///
/// An application programs against IApplicationHost and runs UNCHANGED standalone or
/// inside an editor. This routes Subsystems to an EMBEDDED subsystem manager, owned by the
/// embedder and distinct from the outer host's own, while sharing the outer host's shell
/// and its REAL graphics device.
///
/// The embedded application renders into a viewport texture rather than an OS window, so
/// there is no main render window and opening one is refused. Exit means "stop the play
/// session", and only the embedder knows what that entails, so it supplies the meaning
/// through a handler.
public sealed class EmbeddedApplicationHost : IApplicationHost
{
    private readonly IApplicationHost m_outer;

    private Action<int>? m_onExit;

    /// <paramref name="outer"/> is the real host, whose shell and device are borrowed;
    /// <paramref name="subsystems"/> is the embedded manager the hosted application configures
    /// and runs in. Both borrowed.
    public EmbeddedApplicationHost(IApplicationHost outer, SubsystemManager subsystems)
    {
        ArgumentNullException.ThrowIfNull(outer);
        ArgumentNullException.ThrowIfNull(subsystems);

        m_outer = outer;
        Subsystems = subsystems;
    }

    public SubsystemManager Subsystems { get; }

    /// The outer host's: it pumps it.
    public TaskPool? Tasks => m_outer.Tasks;

    public IShell? Shell => m_outer.Shell;

    public GraphicsDevice? Graphics => m_outer.Graphics;

    /// Null, always. Code that attaches a root UI to the main window has to tolerate that
    /// here exactly as it does for a headless run.
    public RenderWindow? MainRenderWindow => null;

    public RenderWindow? OpenWindow(WindowSettings windowSettings, RenderWindowDesc renderDesc)
    {
        GlobalLogger.Log(LogLevel.Warning,
            $"EmbeddedApplicationHost: the embedded application asked for an OS window, refused");
        return null;
    }

    public void CloseWindow(RenderWindow? window)
    {
    }

    /// Installs what exit MEANS.
    ///
    /// The Beef said the caller owned the delegate and had to keep it alive; a C# delegate keeps
    /// what it captures alive itself, so the rule is gone.
    public void SetExitHandler(Action<int>? handler) => m_onExit = handler;

    public void RequestExit(int code = 0)
    {
        if (m_onExit != null)
        {
            m_onExit(code);
            return;
        }

        GlobalLogger.Log(LogLevel.Warning,
            $"EmbeddedApplicationHost: the embedded application asked to exit({code}), no handler");
    }
}
