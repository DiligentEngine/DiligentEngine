using Diligent.Graphics;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Shell;
using Xunit;

namespace Diligent.Engine.DefaultApp.Tests;

/// A headless host: no shell, no graphics, no windows, which is exactly the shape a command line or
/// test process presents. A null graphics device also exercises the texture factory's gating.
public sealed class StubHost : IApplicationHost, System.IDisposable
{
    /// Whether, and with what code, the application asked to exit.
    public bool ExitRequested;

    public int ExitCode;

    public SubsystemManager Subsystems { get; } = new SubsystemManager();

    public IShell? Shell => null;

    public GraphicsDevice? Graphics => null;

    public RenderWindow? MainRenderWindow => null;

    public RenderWindow? OpenWindow(WindowSettings windowSettings, RenderWindowDesc renderDesc) =>
        null;

    public void CloseWindow(RenderWindow? window)
    {
    }

    public void RequestExit(int code = 0)
    {
        ExitRequested = true;
        ExitCode = code;
    }

    public void Dispose() => Subsystems.Dispose();
}

/// Every case here, in one collection so they do not run beside each other.
///
/// The application installs PROCESS WIDE state: the global profiler, the global serializable
/// registry's product types, the engine composition's plugin domains and the GUI's element
/// registries. The Beef's suite ran serially.
[CollectionDefinition("DefaultApp", DisableParallelization = true)]
public sealed class DefaultAppCollection;
