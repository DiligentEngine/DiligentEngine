namespace Diligent.Samples.VGSandbox;

/// The composition root: the framework brings the window, the device and the loop.
public static class Program
{
    public static int Main(string[] args)
    {
        using VGSandboxApp app = new VGSandboxApp();
        return app.Run(args);
    }
}
