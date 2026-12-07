using Diligent.VFS;

namespace Diligent.Runtime.Client;

/// What a windowed application offers the plugins its process enables: the application host it
/// runs on (the graphics device, the shell, the subsystems) and the data mount engine data is
/// read through. A plugin finds it by type (PluginContext.Find&lt;ClientServices&gt;), and finds
/// none in a process with no window (a cook, an export), so it leaves out what needs one.
public sealed class ClientServices
{
    /// The host the application runs on. BORROWED.
    public IApplicationHost? Host { get; set; }

    /// The data mount ("Engine/Shaders/..."). BORROWED.
    public IFileSystem? Data { get; set; }
}
