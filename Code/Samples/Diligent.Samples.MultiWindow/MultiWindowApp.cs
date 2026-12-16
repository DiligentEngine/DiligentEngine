using System;
using Diligent.Graphics;
using Diligent.RHI;
using Diligent.Runtime.Client;
using Diligent.Shell;

namespace Diligent.Samples.MultiWindow;

/// Two OS windows sharing ONE graphics device.
///
/// Not an RHI sample: what it exercises is the host's per window render loop and the runtime
/// window creation a detachable panel would use. Each window clears to its own colour, which is
/// what shows the presentation really is independent.
public sealed class MultiWindowApp : IApplication
{
    private RenderWindow? m_second;

    public void OnStartup(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        // The MAIN window already has its render window from the host's start. This is the
        // second, opened at run time through the same call a detached panel makes.
        WindowSettings windowSettings = WindowSettings.Create() with
        {
            Title = "MultiWindow - Detached",
            Width = 480,
            Height = 360,
        };

        m_second = host.OpenWindow(windowSettings, RenderWindowDesc.Create());
        Console.WriteLine("MultiWindow: two windows up - close the main window to exit.");
    }

    public void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        ClearColor color = (frame.Window == m_second)
            ? new ClearColor(0.85f, 0.45f, 0.20f, 1.0f)
            : ClearColor.CornflowerBlue;
        _ = frame.BeginBackbufferPass(color);
        frame.EndBackbufferPass();
    }

    public void OnShutdown(IApplicationHost host) =>
        Console.WriteLine("MultiWindow: shutting down.");
}
