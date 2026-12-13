using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Graphics;
using Diligent.Graphics.Gpu;
using Diligent.Runtime.Web;
using Diligent.Samples.WebScene;
using Diligent.Shell.Web;

namespace Diligent.Samples.WebScene.Web;

/// The BROWSER entry for WebScene, over the same Diligent.Samples.WebScene.App the desktop entry
/// uses.
///
/// Three things differ from the desktop, and each for a reason: the shell, because a canvas has
/// no OS window; the backend, because a browser has WebGPU and nothing else; and the runner,
/// because a browser cannot be blocked and the loop belongs to requestAnimationFrame.
internal static class Program
{
    public static int Main()
    {
        // A CONSOLE SINK, first thing. GlobalLogger drops every record when no logger is
        // installed, so without this the engine's own diagnostics are invisible and a failure in
        // the browser looks like a blank canvas with a silent console.
        GlobalLogger.Init(new ConsoleLogger(LogLevel.Information, "WebScene"));

        // NOTHING here is disposed, where the desktop entry disposes everything. The browser
        // calls the frame after this returns, so anything released on this stack would already be
        // gone by the time the first frame ran.
        WebShell shell = new WebShell();
        if (shell.MainWindow == null)
        {
            Console.Error.WriteLine("WebScene: the page has no canvas");
            return 1;
        }

        GraphicsDeviceDesc deviceDesc = new GraphicsDeviceDesc
        {
            // The only backend a browser has.
            Backend = BackendType.WebGPU,

            // Off here: wgpu validates unconditionally in a browser, so the wrapper would only
            // duplicate what the console already reports.
            EnableValidation = false,
        };

        if (!GpuGraphics.CreateDevice(deviceDesc).TryGetValue(out GraphicsDevice? graphics))
        {
            Console.Error.WriteLine(
                "WebScene: no WebGPU device. A recent Chrome or Edge is needed.");
            return 1;
        }

        // NO SetDataRoot. The data is preloaded into the package at Data, and the engine's one
        // discovery walk finds Data/.dataroot there exactly as it does on disk; a baked path here
        // would be the second mechanism the data root rule exists to prevent.
        WebSceneApp app = new WebSceneApp();
        return WebRunner.RunApplication(app, shell, graphics);
    }
}
