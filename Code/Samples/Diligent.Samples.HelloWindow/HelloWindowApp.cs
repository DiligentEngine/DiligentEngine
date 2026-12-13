using System;
using Diligent.Graphics;
using Diligent.Runtime.Client;

namespace Diligent.Samples.HelloWindow;

/// The smallest application there is: a window, a frame loop, and a cleared backbuffer.
///
/// What it demonstrates is the PATH rather than any feature: the core, the runtime's context and
/// subsystems, the shell, and the host driving an application through them. Everything else in
/// the samples is this plus content.
public sealed class HelloWindowApp : IApplication
{
    private float m_elapsed;
    private ulong m_frames;

    public void OnStartup(IApplicationHost host) =>
        Console.WriteLine("HelloWindow: started - close the window to exit.");

    public void OnUpdate(IApplicationHost host, float deltaTime)
    {
        m_elapsed += deltaTime;
        m_frames++;
    }

    public void OnRenderWindow(IApplicationHost host, ref FrameContext frame) =>

        // A calm dark grey.
        frame.Clear(0.10f, 0.10f, 0.12f, 1.0f);

    public void OnShutdown(IApplicationHost host) =>
        Console.WriteLine("HelloWindow: shutting down.");
}
