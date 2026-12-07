using Diligent.Core;
using Diligent.Graphics;
using Diligent.Graphics.Null;
using Diligent.Shell;
using Diligent.Shell.Null;
using Xunit;

namespace Diligent.Runtime.Client.Tests;

/// The adapter that lets one application run inside an editor unchanged.
///
/// What it has to get right is the SPLIT: the context is the embedder's own, so the
/// hosted application's subsystems are separate from the editor's, while the shell and
/// the real device are shared, because there is only one of each per process.
public class EmbeddedApplicationHostTests
{
    [Fact]
    public void TheEmbeddedHostSplitsTheContextAndSharesTheDevice()
    {
        NullShell shell = new NullShell();
        Result<GraphicsDevice> created = NullGraphics.CreateDevice(2);
        Assert.True(created.IsOk);
        using GraphicsDevice device = created.Value;

        LifecycleApp outerApp = new LifecycleApp();
        using ApplicationHost outer = new ApplicationHost();
        outer.Start(outerApp, shell, device);

        SubsystemManager embeddedSubsystems = new SubsystemManager();
        EmbeddedApplicationHost embedded =
            new EmbeddedApplicationHost(outer, embeddedSubsystems);

        Assert.Same(embeddedSubsystems, embedded.Subsystems);
        Assert.NotSame(outer.Subsystems, embedded.Subsystems);
        Assert.Same(shell, embedded.Shell);
        Assert.Same(device, embedded.Graphics);

        outer.Stop();
    }

    /// No OS window: the embedded application renders into the embedder's viewport
    /// texture. Attaching to a main window has to tolerate null here exactly as it does
    /// headless, and asking for a window is refused rather than half honoured.
    [Fact]
    public void TheEmbeddedHostHasNoWindowsAndRefusesToOpenOne()
    {
        NullShell shell = new NullShell();
        Result<GraphicsDevice> created = NullGraphics.CreateDevice(2);
        Assert.True(created.IsOk);
        using GraphicsDevice device = created.Value;

        LifecycleApp outerApp = new LifecycleApp();
        using ApplicationHost outer = new ApplicationHost();
        outer.Start(outerApp, shell, device);

        SubsystemManager embeddedSubsystems = new SubsystemManager();
        EmbeddedApplicationHost embedded =
            new EmbeddedApplicationHost(outer, embeddedSubsystems);

        Assert.Null(embedded.MainRenderWindow);
        Assert.Null(embedded.OpenWindow(WindowSettings.Create(), RenderWindowDesc.Create()));

        // The outer host's own windows are untouched by the refusal.
        Assert.Equal(1, outer.Windows.Length);
        embedded.CloseWindow(outer.MainRenderWindow);
        Assert.Equal(1, outer.Windows.Length);

        outer.Stop();
    }

    /// Exit means "stop the play session", and only the embedder knows what that entails,
    /// so it supplies the meaning. Without a handler the request is reported and dropped
    /// rather than tearing anything down.
    [Fact]
    public void ExitGoesToTheEmbeddersHandler()
    {
        using ApplicationHost outer = new ApplicationHost();
        LifecycleApp outerApp = new LifecycleApp();
        outer.Start(outerApp);

        SubsystemManager embeddedSubsystems = new SubsystemManager();
        EmbeddedApplicationHost embedded =
            new EmbeddedApplicationHost(outer, embeddedSubsystems);

        int seenCode = -1;

        // Dropped, not fatal.
        embedded.RequestExit(3);
        Assert.Equal(-1, seenCode);

        embedded.SetExitHandler(code => seenCode = code);
        embedded.RequestExit(7);
        Assert.Equal(7, seenCode);

        // The outer host is NOT stopped by the embedded application exiting: only the play
        // session was meant to end.
        Assert.True(outer.IsRunning);

        outer.Stop();
    }
}
