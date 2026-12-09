using System;
using Diligent.Runtime.Client;
using Diligent.Shell.Web;
using Xunit;

namespace Diligent.Runtime.Web.Tests;

/// An application that records whether the host ever reached it.
///
/// The POINT of it is the negative: a runner that refused the platform but had already started
/// the host would still have called Configure and OnStartup, and the only way to see that is to
/// ask the application whether it was called.
internal sealed class RecordingApp : IApplication
{
    public int Configured;
    public int StartedUp;
    public int Launched;
    public int Updates;

    public void Configure(IApplicationHost host) => Configured++;

    public void OnStartup(IApplicationHost host) => StartedUp++;

    public void OnLaunch(IApplicationHost host) => Launched++;

    public void OnUpdate(IApplicationHost host, float deltaTime) => Updates++;
}

/// The browser runner, as far as a desktop test run can see it.
///
/// There is no loop to drive here: the browser owns the cadence, and off browser WebRunner
/// refuses. So these cover the refusal and its timing rather than frames, which the WebTriangle
/// sample exercises instead. The shell is a real WebShell, which constructs off browser because
/// every emscripten call in it is guarded.
public sealed class WebRunnerTests
{
    /// The refusal itself. Off the web, handing the cadence to a browser that is not there is a
    /// WIRING MISTAKE, and the Beef said so too: silently running a desktop loop would hide it
    /// until someone wondered why the page never painted.
    [Fact]
    public void RunningOffBrowserIsRefusedRatherThanFallingBack()
    {
        RecordingApp app = new RecordingApp();
        using WebShell shell = new WebShell();

        PlatformNotSupportedException thrown =
            Assert.Throws<PlatformNotSupportedException>(
                () => WebRunner.RunApplication(app, shell));

        // The message names the sibling to use, because that is the fix.
        Assert.Contains("DesktopRunner", thrown.Message, StringComparison.Ordinal);
    }

    /// REFUSED BEFORE ANYTHING IS STARTED, which is this port's divergence: the Beef checked the
    /// platform after starting the host, so an off browser call there built an application host
    /// and a graphics device and then failed. Checking first leaves nothing half started, and
    /// the application is how that is observed.
    [Fact]
    public void TheRefusalLeavesTheApplicationUntouched()
    {
        RecordingApp app = new RecordingApp();
        using WebShell shell = new WebShell();

        _ = Assert.Throws<PlatformNotSupportedException>(
            () => WebRunner.RunApplication(app, shell));

        Assert.Equal(0, app.Configured);
        Assert.Equal(0, app.StartedUp);
        Assert.Equal(0, app.Launched);
        Assert.Equal(0, app.Updates);
    }

    /// And the shell is left running, since nothing asked it to stop: a refusal is not a shutdown.
    [Fact]
    public void TheRefusalLeavesTheShellAlone()
    {
        RecordingApp app = new RecordingApp();
        using WebShell shell = new WebShell();

        _ = Assert.Throws<PlatformNotSupportedException>(
            () => WebRunner.RunApplication(app, shell));

        Assert.True(shell.IsRunning);
        Assert.NotNull(shell.MainWindow);
    }

    [Fact]
    public void TheArgumentsAreChecked()
    {
        using WebShell shell = new WebShell();
        RecordingApp app = new RecordingApp();

        _ = Assert.Throws<ArgumentNullException>(
            () => WebRunner.RunApplication(null!, shell));
        _ = Assert.Throws<ArgumentNullException>(
            () => WebRunner.RunApplication(app, null!));
    }

    /// A null argument is caught BEFORE the platform is considered, so the error names the real
    /// mistake rather than the platform: a caller passing null on a desktop would otherwise be
    /// told to use DesktopRunner, which would not help.
    [Fact]
    public void ANullArgumentIsReportedAsSuchRatherThanAsTheWrongPlatform()
    {
        using WebShell shell = new WebShell();

        ArgumentNullException thrown = Assert.Throws<ArgumentNullException>(
            () => WebRunner.RunApplication(null!, shell));

        Assert.Equal("app", thrown.ParamName);
    }

    /// Meaningless before a run has finished, and zero is what that reads as. Asserted because
    /// the alternative (an uninitialised or stale code) is what a static would give if the
    /// runner ever forgot to set it.
    [Fact]
    public void TheExitCodeIsZeroBeforeAnyRun() => Assert.Equal(0, WebRunner.ExitCode);
}
