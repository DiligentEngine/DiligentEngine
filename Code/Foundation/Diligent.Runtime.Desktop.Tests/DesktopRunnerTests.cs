using System;
using System.Runtime.InteropServices;
using Diligent.Runtime.Client;
using Diligent.Shell;
using Diligent.Shell.SDL3;
using SDL3;
using Xunit;

namespace Diligent.Runtime.Desktop.Tests;

/// An application that counts frames and asks to stop on a chosen one.
///
/// The exit CODE is carried through deliberately: the runner's contract is that whatever the
/// application asked for is what the process returns, and a runner that loops correctly but
/// answers zero would pass a frame count check alone.
internal sealed class FrameCountApp : IApplication
{
    private readonly int m_exitOn;
    private readonly int m_exitCode;

    public int Frames;

    public FrameCountApp(int exitOnFrame, int exitCode)
    {
        m_exitOn = exitOnFrame;
        m_exitCode = exitCode;
    }

    public void OnUpdate(IApplicationHost host, float deltaTime)
    {
        if (++Frames == m_exitOn)
        {
            host.RequestExit(m_exitCode);
        }
    }
}

/// The desktop runner's loop.
///
/// Its own project rather than a case in the shell's, because this is where the runtime and
/// the shell meet: the loop, the host and a real window are all in it at once, and a unit
/// suite that pulled in a second module to reach that would stop being one.
public class DesktopRunnerTests
{
    [Fact]
    public void RunApplicationDrivesTheAppUntilItAsksToStop()
    {
        HeadlessDriver.Apply();

        WindowSettings settings = WindowSettings.Create();
        settings.Title = "Runner Test";
        settings.Width = 320;
        settings.Height = 240;

        SDL3Shell shell = new SDL3Shell(settings);
        if (shell.MainWindow == null)
        {
            // No display, which is the ordinary case on a build machine. Skipped rather than
            // failed: there is nothing here that a headless box could answer.
            //
            // The Beef wrote a line to the console and returned. Assert.Skip is what xunit
            // gives for the same thing, and a skip shows in the run's tally instead of
            // looking like a pass.
            Assert.Skip("no window, so the runner has nothing to drive");
            return;
        }

        FrameCountApp app = new FrameCountApp(5, 3);
        int code = DesktopRunner.RunApplication(app, shell);

        Assert.Equal(5, app.Frames);
        Assert.Equal(3, code);
    }
}

/// Forces SDL's headless video driver.
///
/// A copy of the shell suite's own, because that one is internal to its project: without it
/// this opens a real window on whatever display is attached, which flashes on a developer's
/// screen and fails outright on a build machine that has none. Set BEFORE any SDL_Init.
internal static unsafe class HeadlessDriver
{
    private static bool s_applied;

    public static void Apply()
    {
        if (s_applied)
        {
            return;
        }

        s_applied = true;

        // The ENVIRONMENT, not a hint: SDL reads the driver from the environment during
        // SDL_Init and a hint set beforehand does not reach that decision. Overwriting,
        // because a developer whose session already names a real driver would otherwise
        // still get a window.
        IntPtr name = Marshal.StringToCoTaskMemUTF8("SDL_VIDEODRIVER");
        IntPtr value = Marshal.StringToCoTaskMemUTF8("dummy");
        try
        {
            // Discarded by name: a failure here means the driver stays whatever the
            // session named, which the null window check above already copes with.
            _ = SDL.SDL_setenv_unsafe((byte*)name, (byte*)value, 1);
        }
        finally
        {
            Marshal.FreeCoTaskMem(name);
            Marshal.FreeCoTaskMem(value);
        }
    }
}
