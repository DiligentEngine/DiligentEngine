using System;
using Diligent.Engine.GUI;
using Diligent.Graphics;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Shell;
using Diligent.VFS;

namespace Diligent.Editor.GUI.Tests;

/// A headless host whose subsystem manager has the GUI, started, reading its built-in font through
/// the data root: what a page's preview builds in. No shell, graphics or windows, so a page never
/// binds its viewport.
public sealed class GuiPageHost : IApplicationHost, IDisposable
{
    public GuiPageHost()
    {
        string dataRoot = DataRoot.FindDataRoot();
        if (dataRoot.Length > 0)
        {
            DataMount = new NativeFileSystem(dataRoot);
        }

        Gui = Subsystems.RegisterSubsystem(new GuiSubsystem(DataMount));
        Subsystems.Startup();
    }

    public SubsystemManager Subsystems { get; } = new SubsystemManager();

    /// Borrowed by the subsystem that reads it.
    public NativeFileSystem? DataMount { get; }

    public GuiSubsystem Gui { get; }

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
    }

    /// DISPOSED rather than shut down: unregistering has to happen while the subsystem the manager
    /// borrows is still alive.
    public void Dispose() => Subsystems.Dispose();
}
