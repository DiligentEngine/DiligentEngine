using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Xunit;

namespace Diligent.Shell.Null.Tests;

/// The headless shell. It is not only a test double: it is the reference for what a real backend
/// must provide, so the behaviour worth pinning is the behaviour every backend owes.
public class NullShellTests
{
    [Fact]
    public void AShellStartsWithOneMainWindow()
    {
        NullShell shell = new NullShell();

        Assert.NotNull(shell.WindowManager);
        Assert.NotNull(shell.MainWindow);

        // The same window either way.
        Assert.Same(shell.WindowManager.MainWindow, shell.MainWindow);
        Assert.Equal(1, shell.WindowManager.Windows.Length);
        Assert.True(shell.IsRunning);

        // Every service is present, so a headless caller needs no null checks.
        Assert.NotNull(shell.Input);
        Assert.NotNull(shell.Input.Keyboard);
        Assert.NotNull(shell.Input.Mouse);
        Assert.NotNull(shell.Input.Touch);
        Assert.NotNull(shell.Dialogs);
    }

    [Fact]
    public void WindowSettingsAreHonoured()
    {
        WindowSettings settings = WindowSettings.Create();
        settings.Width = 800;
        settings.Height = 600;
        settings.Positioned = true;
        settings.X = 40;
        settings.Y = 50;

        NullShell shell = new NullShell(settings);
        IWindow window = shell.MainWindow!;

        Assert.Equal(800u, window.Width);
        Assert.Equal(600u, window.Height);
        Assert.Equal(40, window.X);
        Assert.Equal(50, window.Y);

        // Zero is reserved for no window.
        Assert.NotEqual(0u, window.Id);
        Assert.True(window.IsOpen);
        Assert.False(window.IsMinimized);
    }

    /// An unpositioned window is placed by the backend, which headless means the origin.
    [Fact]
    public void AnUnpositionedWindowSitsAtTheOrigin()
    {
        WindowSettings settings = WindowSettings.Create();
        settings.X = 500;
        settings.Y = 500;
        settings.Positioned = false;

        NullShell shell = new NullShell(settings);

        // The position is ignored when not positioned.
        Assert.Equal(0, shell.MainWindow!.X);
        Assert.Equal(0, shell.MainWindow.Y);
    }

    [Fact]
    public void WindowsCanBeCreatedAndAreGivenDistinctIds()
    {
        NullShell shell = new NullShell();
        IWindowManager manager = shell.WindowManager;

        IWindow second = manager.CreateWindow(WindowSettings.Create()).Value;
        IWindow third = manager.CreateWindow(WindowSettings.Create()).Value;

        Assert.Equal(3, manager.Windows.Length);
        Assert.NotEqual(second.Id, third.Id);
        Assert.NotEqual(shell.MainWindow!.Id, second.Id);
        Assert.Same(second, manager.GetWindow(second.Id));
        Assert.Null(manager.GetWindow(9999));
    }

    /// Destruction is DEFERRED: marking closes the window, and only the flush frees it. A window
    /// torn down mid frame is a window the GPU may still be drawing.
    [Fact]
    public void DestructionIsDeferredUntilTheFlush()
    {
        NullShell shell = new NullShell();
        IWindowManager manager = shell.WindowManager;
        IWindow extra = manager.CreateWindow(WindowSettings.Create()).Value;
        uint id = extra.Id;

        manager.DestroyWindow(extra);

        // Marked closed at once, but still listed until the flush.
        Assert.False(extra.IsOpen);
        Assert.Equal(2, manager.Windows.Length);
        Assert.NotNull(manager.GetWindow(id));

        manager.FlushDestroyed();

        // And gone after it.
        Assert.Equal(1, manager.Windows.Length);
        Assert.Null(manager.GetWindow(id));

        // Flushing again is harmless.
        manager.FlushDestroyed();
        Assert.Equal(1, manager.Windows.Length);
    }

    /// Destroying is by IDENTITY, not id: a window from another manager can share an id, and
    /// acting on it would corrupt both managers' bookkeeping.
    [Fact]
    public void DestroyingAForeignWindowDoesNothing()
    {
        NullShell first = new NullShell();
        NullShell second = new NullShell();

        // Both managers issue ids from one, so these two share an id.
        Assert.Equal(second.MainWindow!.Id, first.MainWindow!.Id);

        first.WindowManager.DestroyWindow(second.MainWindow);
        first.WindowManager.FlushDestroyed();

        // Its own window is untouched, and the other shell's was not closed.
        Assert.Equal(1, first.WindowManager.Windows.Length);
        Assert.True(second.MainWindow.IsOpen);

        // Null is harmless too.
        first.WindowManager.DestroyWindow(null!);
        Assert.Equal(1, first.WindowManager.Windows.Length);
    }

    /// The main window is tracked by id, so destroying it never promotes another window into its
    /// place: closing the main window is not masked by others still being open.
    [Fact]
    public void TheMainWindowIsNeverReassigned()
    {
        NullShell shell = new NullShell();
        IWindowManager manager = shell.WindowManager;
        IWindow main = manager.MainWindow!;
        _ = manager.CreateWindow(WindowSettings.Create());

        Assert.Same(main, manager.MainWindow);

        manager.DestroyWindow(main);
        manager.FlushDestroyed();

        // Gone, not replaced by the other window, though that window is still open.
        Assert.Null(manager.MainWindow);
        Assert.Equal(1, manager.Windows.Length);
    }

    /// The run ends when the main window closes, even with no OS to say so, because that is what a
    /// real backend does.
    [Fact]
    public void ClosingTheMainWindowEndsTheRun()
    {
        NullShell shell = new NullShell();
        Assert.True(shell.IsRunning);

        shell.ProcessEvents();

        // Pumping nothing changes nothing.
        Assert.True(shell.IsRunning);

        shell.MainWindow!.Close();
        Assert.False(shell.IsRunning);
    }

    [Fact]
    public void RequestingExitEndsTheRun()
    {
        NullShell shell = new NullShell();
        Assert.True(shell.IsRunning);

        shell.RequestExit();
        Assert.False(shell.IsRunning);

        // The window is still open; the shell just stopped.
        Assert.True(shell.MainWindow!.IsOpen);
    }

    /// A close handler can VETO the main window closing, which is how an application runs its own
    /// confirm flow for unsaved work.
    [Fact]
    public void ACloseHandlerCanVetoTheClose()
    {
        NullShell shell = new NullShell();

        // No handler means the close proceeds.
        Assert.True(shell.RequestMainWindowClose());

        int asked = 0;
        shell.SetMainWindowCloseHandler(() =>
        {
            asked++;
            return false;
        });

        // The handler said no.
        Assert.False(shell.RequestMainWindowClose());
        Assert.Equal(1, asked);

        shell.SetMainWindowCloseHandler(() => true);

        // And the replacement said yes.
        Assert.True(shell.RequestMainWindowClose());
    }

    [Fact]
    public void AWindowRecordsWhatItIsToldWithoutAnOs()
    {
        NullShell shell = new NullShell();
        NullWindow window = (NullWindow)shell.MainWindow!;

        window.SetPosition(11, 22);
        Assert.Equal(11, window.X);
        Assert.Equal(22, window.Y);

        window.SetSize(320, 240);
        Assert.Equal(320u, window.Width);
        Assert.Equal(240u, window.Height);

        Assert.Equal(1.0f, window.ContentScale);

        // No window system.
        Assert.Equal(WindowSystem.Unknown, window.Native.System);

        // Its handle stands for its surface, which a test takes away as a phone's platform does.
        Assert.NotEqual(0, window.Native.Window);
        window.SetSurfaceGone(true);
        Assert.Equal(0, window.Native.Window);
        window.SetSurfaceGone(false);

        // Its safe area is all of it, until a test says what the system covers.
        Assert.Equal(320.0f, window.SafeArea.Width);
        window.SetSafeArea(new Rectangle(0.0f, 40.0f, 320.0f, 200.0f));
        Assert.Equal(40.0f, window.SafeArea.Y);
        Assert.Equal(200.0f, window.SafeArea.Height);

        // Off by default.
        Assert.False(window.IsTextInputActive);
        window.StartTextInput();
        Assert.True(window.IsTextInputActive);
        Assert.Equal(TextInputKind.Text, window.ActiveTextInputKind);

        // A password's: the kind is kept.
        window.StartTextInput(TextInputKind.Secret);
        Assert.True(window.IsTextInputActive);
        Assert.Equal(TextInputKind.Secret, window.ActiveTextInputKind);
        window.StopTextInput();
        Assert.False(window.IsTextInputActive);

        // Where text is typed is recorded, as its place is.
        window.SetTextInputArea(10, 20, 100, 16, 30);
        Assert.Equal(new TextInputArea(10, 20, 100, 16, 30), window.LastTextInputArea);
    }

    /// The clipboard round trips in memory, so a headless test of cut, copy and paste works. One
    /// that silently dropped everything would make those tests pass while testing nothing.
    [Fact]
    public void TheClipboardRoundTripsInMemory()
    {
        NullShell shell = new NullShell();
        Assert.False(shell.HasClipboardText);
        Assert.Empty(shell.GetClipboardText());

        shell.SetClipboardText("copied text");
        Assert.True(shell.HasClipboardText);
        Assert.Equal("copied text", shell.GetClipboardText());

        // Cleared.
        shell.SetClipboardText("");
        Assert.False(shell.HasClipboardText);
    }

    /// Devices report nothing, but they REPORT: every accessor answers rather than trapping, which
    /// is what lets a consumer poll uniformly.
    [Fact]
    public void TheDevicesAnswerWithoutAnOs()
    {
        NullShell shell = new NullShell();
        IInputManager input = shell.Input;

        Assert.False(input.Keyboard.IsKeyDown(KeyCode.A));
        Assert.False(input.Keyboard.IsKeyPressed(KeyCode.Escape));
        Assert.Equal(KeyModifiers.None, input.Keyboard.Modifiers);

        Assert.Equal(0.0f, input.Mouse.X);
        Assert.False(input.Mouse.IsButtonDown(MouseButton.Left));
        Assert.True(input.Mouse.CursorVisible);

        // Setters do nothing but must not trap.
        input.Mouse.SetCursor(CursorType.Wait);
        input.Mouse.SetRelativeMode(true);
        input.Mouse.SetGlobalCapture(true);

        // Nothing was actually changed.
        Assert.False(input.Mouse.RelativeMode);

        Assert.Equal(0, input.Touch.TouchCount);
        Assert.False(input.Touch.HasTouch);
        Assert.False(input.Touch.GetTouchPoint(0, out _));

        Assert.Equal(0, input.GamepadCount);
        Assert.Null(input.GetGamepad(0));
        Assert.Equal(0, input.Events.Length);
        Assert.Equal(0u, input.HoverWindow);
        input.Update();
    }

    /// A dialog still CALLS BACK, with nothing. Not calling back at all would leave a caller
    /// waiting for a result that never comes, which is a worse headless failure than a cancel.
    [Fact]
    public void DialogsCancelImmediatelyRatherThanNeverAnswering()
    {
        NullShell shell = new NullShell();
        int calls = 0;
        int results = -1;

        void Take(string[] paths)
        {
            calls++;
            results = paths.Length;
        }

        shell.Dialogs.ShowOpenFile(Take, default, "", false, 0);

        // It answered, with nothing, which reads as a cancel.
        Assert.Equal(1, calls);
        Assert.Equal(0, results);

        shell.Dialogs.ShowSaveFile(Take, default, "", 0);
        Assert.Equal(2, calls);

        shell.Dialogs.ShowOpenFolder(Take, "", false, 0);
        Assert.Equal(3, calls);

        // And a null callback is not an error.
        shell.Dialogs.ShowOpenFile(null!, default, "", false, 0);
        shell.Dialogs.OpenPath("/tmp");
    }

    /// The event queue exists and is empty, rather than being absent, so a consumer drains it
    /// unconditionally each frame.
    [Fact]
    public void TheEventQueueIsEmptyButPresent()
    {
        NullShell shell = new NullShell();
        Assert.Equal(0, shell.WindowManager.Events.Length);

        shell.ProcessEvents();
        Assert.Equal(0, shell.WindowManager.Events.Length);

        List<DroppedFile> dropped = [];
        shell.DrainDroppedFiles(dropped);
        Assert.Empty(dropped);
    }

    /// Headless, there are no screens unless a test gives some, a raise is counted, and a title is
    /// kept.
    [Fact]
    public void NoScreensUnlessATestGivesSomeARaiseIsCountedAndATitleIsKept()
    {
        NullShell shell = new NullShell();
        NullWindowManager windows = (NullWindowManager)shell.WindowManager;
        Assert.Equal(0, windows.Screens.Length);

        Screen left = default;
        left.Id = 1;
        left.Name = "left";
        left.Width = 1920;
        left.Height = 1080;
        left.Primary = true;
        Screen right = left;
        right.Id = 2;
        right.Name = "right";
        right.X = 1920;
        right.Scale = 2.0f;
        right.Primary = false;

        // The Beef mutated the name String it had handed over, to show that SetScreens copied it.
        // A C# string cannot be mutated, so the struct copy already holds a name nothing can
        // change behind it, and there is no mutation to make.
        windows.SetScreens([left, right]);
        Assert.Equal(2, windows.Screens.Length);
        Assert.Equal(1920, windows.Screens[1].X);
        Assert.Equal(2.0f, windows.Screens[1].Scale);
        Assert.Equal("right", windows.Screens[1].Name);

        NullWindow main = (NullWindow)shell.MainWindow!;
        Assert.Equal(0u, main.RaiseCount);
        main.Raise();
        Assert.Equal(1u, main.RaiseCount);

        // The settings' until told otherwise.
        Assert.Equal("Shell", main.Title);
        main.SetTitle("Profiler + 2");
        Assert.Equal("Profiler + 2", main.Title);
    }

    /// Headless windows are as many as are made and keep their places, unless a test says
    /// otherwise.
    [Fact]
    public void ItsWindowsAreAsManyAsAreMadeAndKeepTheirPlacesUnlessATestSaysOtherwise()
    {
        NullShell shell = new NullShell();
        NullWindowManager windows = (NullWindowManager)shell.WindowManager;
        Assert.True(windows.Capabilities.MultipleWindows);
        Assert.True(windows.Capabilities.PlacesWindows);

        // As Wayland is.
        windows.SetCapabilities(new WindowCapabilities(true, false));
        Assert.True(windows.Capabilities.MultipleWindows);
        Assert.False(windows.Capabilities.PlacesWindows);
    }

    /// A host's handling of window events is tested here, with no OS to send any: a test posts
    /// them, and they are kept through pumps until it clears them.
    [Fact]
    public void ATestsPostedWindowEventsAreKeptUntilCleared()
    {
        NullShell shell = new NullShell();
        NullWindowManager windows = (NullWindowManager)shell.WindowManager;
        WindowEvent moved = default;
        moved.Type = WindowEventType.Moved;
        moved.WindowId = shell.MainWindow!.Id;
        moved.X = 30;
        moved.Y = 40;
        windows.PostEvent(moved);

        shell.ProcessEvents();
        Assert.Equal(1, windows.Events.Length);
        Assert.Equal(WindowEventType.Moved, windows.Events[0].Type);
        Assert.Equal(30, windows.Events[0].X);
        Assert.Equal(40, windows.Events[0].Y);

        windows.ClearEvents();
        Assert.Equal(0, windows.Events.Length);
    }

    /// An input event's text keeps whole characters when it is cut to fit.
    [Fact]
    public void AnEventsTextIsCutBetweenWholeCharacters()
    {
        InputEvent e = default;

        // 22 three byte characters (66 bytes): 21 fit (63 bytes and the terminator), and the last
        // is left out whole rather than cut in two.
        byte[] source = new byte[(3 * 22) + 1];
        for (int i = 0; i < 22; i++)
        {
            source[i * 3] = 0xE6;
            source[(i * 3) + 1] = 0x97;
            source[(i * 3) + 2] = 0xA5;
        }

        InputEvent.CopyEventText(ref e.Text, source);
        Assert.Equal(63, TextLength(e.Text));

        // One byte ahead puts the cut inside the 21st character, which is left out whole: 'a' and
        // 20 characters, 61 bytes.
        byte[] shifted = new byte[1 + (3 * 22) + 1];
        shifted[0] = (byte)'a';
        for (int i = 0; i < 3 * 22; i++)
        {
            shifted[1 + i] = source[i];
        }

        InputEvent.CopyEventText(ref e.Text, shifted);
        Assert.True(TextLength(e.Text) == 61, string.Create(CultureInfo.InvariantCulture,
            $"{TextLength(e.Text)} bytes"));

        InputEvent.CopyEventText(ref e.Text, Encoding.UTF8.GetBytes("short"));
        Assert.Equal("short", TextOf(e.Text));
        InputEvent.CopyEventText(ref e.Text, default);
        Assert.Equal(0, TextLength(e.Text));
    }

    /// The bytes before the terminator, which is what the Beef read with a StringView over the
    /// buffer.
    private static int TextLength(EventText text)
    {
        ReadOnlySpan<byte> bytes = text;
        int n = 0;
        while (n < bytes.Length && bytes[n] != 0)
        {
            n++;
        }

        return n;
    }

    private static string TextOf(EventText text)
    {
        ReadOnlySpan<byte> bytes = text;
        return Encoding.UTF8.GetString(bytes[..TextLength(text)]);
    }
}
