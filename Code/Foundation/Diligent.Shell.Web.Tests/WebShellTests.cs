using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.Shell.Web.Tests;

/// The shell and its services OFF BROWSER, which is where these tests run.
///
/// Every emscripten call the shell makes is behind an `OperatingSystem.IsBrowser()` guard, so
/// constructing and pumping it on a desktop reaches none of them. That is exactly what makes it
/// testable here: what is left is the window bookkeeping, the refusals, and the clipboard.
public sealed class WebShellTests
{
    [Fact]
    public void AShellOffBrowserConstructsAndPumpsWithoutReachingEmscripten()
    {
        using WebShell shell = new WebShell("#canvas", new WindowSettings
        {
            Width = 640,
            Height = 480,
        });

        Assert.NotNull(shell.MainWindow);
        Assert.NotNull(shell.Input);
        Assert.NotNull(shell.Dialogs);
        Assert.NotNull(shell.WindowManager);

        // The settings seed the size: off browser the canvas poll answers nothing, so what was
        // asked for is what stands.
        Assert.Equal(640u, shell.MainWindow!.Width);
        Assert.Equal(480u, shell.MainWindow.Height);

        shell.ProcessEvents();
        Assert.True(shell.IsRunning);

        // Off browser there is no canvas to resize, so the pump emits nothing.
        Assert.True(shell.WindowManager.Events.IsEmpty);
        Assert.True(shell.Input.Events.IsEmpty);
    }

    [Fact]
    public void RequestExitStopsIt()
    {
        using WebShell shell = new WebShell();
        Assert.True(shell.IsRunning);
        shell.RequestExit();
        Assert.False(shell.IsRunning);
    }

    /// Closing the one window stops the shell, because MainWindow goes null and IsRunning reads
    /// it: a browser tab closing is the same thing from the app's side.
    [Fact]
    public void ClosingTheOnlyWindowStopsIt()
    {
        using WebShell shell = new WebShell();
        shell.WindowManager.DestroyWindow(shell.MainWindow!);

        Assert.Null(shell.WindowManager.MainWindow);
        Assert.False(shell.IsRunning);
    }

    /// A SECOND window is refused rather than handed back as something nothing can draw into: a
    /// page has one WebGPU canvas here.
    [Fact]
    public void ASecondWindowIsRefused()
    {
        using WebShell shell = new WebShell();
        Result<IWindow> second = shell.WindowManager.CreateWindow(new WindowSettings());

        Assert.True(second.IsError);
        Assert.Equal(ErrorCode.NotSupported, second.Error);
    }

    [Fact]
    public void TheManagerKnowsItsOneWindowByIdAndNoOther()
    {
        using WebShell shell = new WebShell();
        uint id = shell.MainWindow!.Id;

        Assert.Same(shell.MainWindow, shell.WindowManager.GetWindow(id));
        Assert.Null(shell.WindowManager.GetWindow(id + 1));
        Assert.Equal(1, shell.WindowManager.Windows.Length);
    }

    /// One canvas places nothing and gets no second window, which is what the capabilities say,
    /// and there are no screens to place one on.
    [Fact]
    public void ThePageOffersNoScreensAndNoPlacement()
    {
        using WebShell shell = new WebShell();

        Assert.True(shell.WindowManager.Screens.IsEmpty);
        Assert.False(shell.WindowManager.Capabilities.MultipleWindows);
        Assert.False(shell.WindowManager.Capabilities.PlacesWindows);
    }

    /// A canvas has no screen position and is never minimised: it sits where the page puts it,
    /// and a hidden page simply stops being painted.
    [Fact]
    public void ACanvasHasNoPositionAndIsNeverMinimised()
    {
        using WebShell shell = new WebShell();
        IWindow window = shell.MainWindow!;

        Assert.Equal(0, window.X);
        Assert.Equal(0, window.Y);
        Assert.False(window.IsMinimized);
        Assert.True(window.IsOpen);

        // Neither does anything, and neither may throw.
        window.SetPosition(10, 10);
        window.SetTitle("ignored");
        window.Raise();
        Assert.Equal(0, window.X);
    }

    /// The RHI reads Native.Window as the canvas CSS SELECTOR, which is the one thing about this
    /// window the backend needs. It has to be a real pointer that outlives the call.
    [Fact]
    public void TheNativeWindowIsTheCanvasSelector()
    {
        using WebShell shell = new WebShell("#game-canvas");
        NativeWindow native = shell.MainWindow!.Native;

        Assert.Equal(WindowSystem.Web, native.System);
        Assert.Equal(0, native.Display);
        Assert.NotEqual(0, native.Window);

        // The same pointer every time: the window owns it rather than making one per call.
        Assert.Equal(native.Window, shell.MainWindow.Native.Window);
    }

    [Fact]
    public void TextInputIsRememberedWithItsKind()
    {
        using WebShell shell = new WebShell();
        IWindow window = shell.MainWindow!;

        Assert.False(window.IsTextInputActive);
        window.StartTextInput(TextInputKind.Secret);
        Assert.True(window.IsTextInputActive);
        Assert.Equal(TextInputKind.Secret, window.ActiveTextInputKind);

        window.StopTextInput();
        Assert.False(window.IsTextInputActive);
    }

    /// An in memory clipboard: the real one is navigator.clipboard, which is asynchronous and
    /// permission gated and so cannot answer a synchronous Get at all. Within the page a cut,
    /// copy and paste still works, which is what this covers.
    [Fact]
    public void TheClipboardRoundTripsWithinThePage()
    {
        using WebShell shell = new WebShell();

        Assert.False(shell.HasClipboardText);
        Assert.Equal(string.Empty, shell.GetClipboardText());

        shell.SetClipboardText("copied");
        Assert.True(shell.HasClipboardText);
        Assert.Equal("copied", shell.GetClipboardText());

        shell.SetClipboardText(string.Empty);
        Assert.False(shell.HasClipboardText);
    }

    /// A browser tab never puts the app in the background: a hidden tab stops its own frames.
    [Fact]
    public void ItIsNeverInTheBackgroundAndTakesHandlersWithoutKeepingThem()
    {
        using WebShell shell = new WebShell();

        Assert.False(shell.InBackground);
        shell.SetBackgroundHandlers(() => { }, () => { });
        Assert.False(shell.InBackground);
    }

    /// Unset, a close proceeds; a handler returning false KEEPS THE SHELL RUNNING, which is the
    /// contract an app's confirm flow depends on.
    [Fact]
    public void TheCloseHandlerDecidesAndReplacingItDropsTheOldOne()
    {
        using WebShell shell = new WebShell();

        Assert.True(shell.RequestMainWindowClose());

        shell.SetMainWindowCloseHandler(() => false);
        Assert.False(shell.RequestMainWindowClose());

        shell.SetMainWindowCloseHandler(() => true);
        Assert.True(shell.RequestMainWindowClose());

        shell.SetMainWindowCloseHandler(null);
        Assert.True(shell.RequestMainWindowClose());
    }

    /// Drag and drop onto a canvas is a DOM listener this shell does not register yet, so the
    /// drain is empty rather than absent: a caller never checks.
    [Fact]
    public void NoFilesAreEverDropped()
    {
        using WebShell shell = new WebShell();
        List<DroppedFile> files = [];
        shell.DrainDroppedFiles(files);
        Assert.Empty(files);
    }

    /// Every dialog CANCELS rather than pretending, and it calls back immediately, which is the
    /// one path every caller already handles.
    [Fact]
    public void EveryDialogCancelsAtOnce()
    {
        using WebShell shell = new WebShell();
        IDialogService dialogs = shell.Dialogs;

        int answered = 0;
        void Answer(string[] paths)
        {
            answered++;
            Assert.Empty(paths);
        }

        dialogs.ShowOpenFile(Answer, default, string.Empty, false, 1);
        dialogs.ShowSaveFile(Answer, default, string.Empty, 1);
        dialogs.ShowOpenFolder(Answer, string.Empty, false, 1);

        Assert.Equal(3, answered);

        // And a path handed to the OS goes nowhere, without throwing.
        dialogs.OpenPath("C:\\somewhere");
    }

    /// One canvas, so whatever is hovered or focused is that window: a GUI routing by window id
    /// gets the right one rather than nought.
    [Fact]
    public void TheOneCanvasIsAlwaysTheHoveredAndFocusedWindow()
    {
        using WebShell shell = new WebShell();
        shell.ProcessEvents();

        uint id = shell.MainWindow!.Id;
        Assert.Equal(id, shell.Input.HoverWindow);
        Assert.Equal(id, shell.Input.FocusedWindow);
    }

    /// Off browser the gamepad poll refuses before it reads anything, which is the gate that
    /// keeps emscripten's getter from throwing where sampling failed.
    [Fact]
    public void NoGamepadsAreReportedOffBrowser()
    {
        using WebShell shell = new WebShell();
        shell.ProcessEvents();

        Assert.Equal(0, shell.Input.GamepadCount);
        Assert.Null(shell.Input.GetGamepad(0));
        Assert.Null(shell.Input.GetGamepad(-1));
    }

    /// Pumping repeatedly is what a runner does every frame, so it must not accumulate anything.
    [Fact]
    public void PumpingManyTimesChangesNothing()
    {
        using WebShell shell = new WebShell();
        for (int i = 0; i < 10; i++)
        {
            shell.ProcessEvents();
        }

        Assert.True(shell.IsRunning);
        Assert.True(shell.Input.Events.IsEmpty);
        Assert.True(shell.WindowManager.Events.IsEmpty);
    }
}
