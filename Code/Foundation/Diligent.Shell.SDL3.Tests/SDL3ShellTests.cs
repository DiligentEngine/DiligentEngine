namespace Diligent.Shell.SDL3.Tests;

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using global::SDL3;
using Xunit;

/// The SDL3 desktop backend, driven headlessly with synthetic events.
[Collection("Shell")]
public unsafe class SDL3ShellTests
{
    [Fact]
    public void AShellCreatesItsWindowAndReportsState()
    {
        WindowSettings settings = WindowSettings.Create();
        settings.Title = "Shell Test";
        settings.Width = 640;
        settings.Height = 480;

        using ShellFixture fixture = new ShellFixture(settings);
        if (!fixture.Usable)
        {
            // No display: the shell degraded, which is the contract rather than a failure.
            Assert.False(fixture.Shell.IsRunning);
            return;
        }

        Assert.Equal(640u, fixture.Shell.MainWindow!.Width);
        Assert.Equal(480u, fixture.Shell.MainWindow.Height);
        Assert.True(fixture.Shell.IsRunning);

        // The native handles must be readable and self consistent. WHICH system it reports
        // is host dependent: under the headless driver Linux has no display to name, while
        // Windows still reports Win32.
        NativeWindow native = fixture.Shell.MainWindow.Native;
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(WindowSystem.Win32, native.System);
        }
        else
        {
            Assert.Equal(WindowSystem.Unknown, native.System);
        }

        // Pumping with nothing queued must not change anything.
        fixture.Shell.ProcessEvents();
        Assert.True(fixture.Shell.IsRunning);
    }

    /// A window made hidden stays out of sight until Show; a software window takes an image
    /// drawn on the CPU (scaled when the sizes differ) and an icon. What the editor's splash
    /// and its hidden main window stand on.
    [Fact]
    public void AHiddenWindowShowsOnShowAndASoftwareWindowTakesPixels()
    {
        WindowSettings settings = WindowSettings.Create();
        settings.Width = 320;
        settings.Height = 200;
        settings.Hidden = true;
        using ShellFixture fixture = new ShellFixture(settings);
        if (!fixture.Usable)
        {
            // No display: the shell degraded, as AShellCreatesItsWindowAndReportsState says.
            return;
        }

        Assert.True((SDL.SDL_GetWindowFlags(fixture.Handle) & SDL.SDL_WINDOW_HIDDEN) != 0);
        fixture.Shell.MainWindow!.Show();
        Assert.True((SDL.SDL_GetWindowFlags(fixture.Handle) & SDL.SDL_WINDOW_HIDDEN) == 0);

        WindowSettings soft = WindowSettings.Create();
        soft.Width = 64;
        soft.Height = 32;
        soft.SoftwareSurface = true;
        Assert.True(fixture.Shell.WindowManager.CreateWindow(soft)
            .TryGetValue(out IWindow? window));
        byte[] pixels = new byte[64 * 32 * 4];
        Assert.True(window!.PresentPixels(pixels, 64, 32));
        Assert.True(window.PresentPixels(pixels, 32, 16),
            "a smaller image scales to the window");
        Assert.False(window.PresentPixels(pixels, 128, 64),
            "too few pixels for the size it names");

        byte[] icon = new byte[16 * 16 * 4];
        WindowIconImage[] images = [new WindowIconImage(icon, 16, 16)];
        window.SetIcon(images);
        fixture.Shell.WindowManager.DestroyWindow(window);
    }

    [Fact]
    public void ClosingTheMainWindowStopsTheShell()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        fixture.PushWindowClose();
        fixture.Shell.ProcessEvents();

        Assert.False(fixture.Shell.IsRunning);
        Assert.False(fixture.Shell.MainWindow!.IsOpen);
    }

    /// A host with unsaved work gets to refuse. A vetoed close does NOTHING: the window
    /// stays open, the shell keeps running, and no event is delivered.
    [Fact]
    public void AVetoedCloseLeavesEverythingAlone()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        bool asked = false;
        fixture.Shell.SetMainWindowCloseHandler(() =>
        {
            asked = true;
            return false;
        });

        fixture.PushWindowClose();
        fixture.Shell.ProcessEvents();

        Assert.True(asked, "the handler was consulted");
        Assert.True(fixture.Shell.IsRunning);
        Assert.True(fixture.Shell.MainWindow!.IsOpen);

        // No CLOSE event: the queue may carry others the driver raised on its own, but a
        // close that was refused must not be reported as having happened.
        foreach (WindowEvent e in fixture.Shell.WindowManager.Events)
        {
            Assert.NotEqual(WindowEventType.CloseRequested, e.Type);
        }
    }

    /// The edges are what a control fires on, so a key held across frames must report
    /// pressed exactly once.
    [Fact]
    public void KeyStateIsDoubleBuffered()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        IKeyboard keyboard = fixture.Shell.Input.Keyboard;
        Assert.NotNull(keyboard);

        fixture.PushKey(SDL_Scancode.SDL_SCANCODE_A, true, (ushort)SDL.SDL_KMOD_LSHIFT);
        fixture.Shell.ProcessEvents();
        Assert.True(keyboard.IsKeyDown(KeyCode.A));
        Assert.True(keyboard.IsKeyPressed(KeyCode.A));
        Assert.True(keyboard.Modifiers.HasFlag(KeyModifiers.LeftShift));

        // Still held, no longer newly pressed.
        fixture.Shell.ProcessEvents();
        Assert.True(keyboard.IsKeyDown(KeyCode.A));
        Assert.False(keyboard.IsKeyPressed(KeyCode.A));

        fixture.PushKey(SDL_Scancode.SDL_SCANCODE_A, false);
        fixture.Shell.ProcessEvents();
        Assert.False(keyboard.IsKeyDown(KeyCode.A));
        Assert.True(keyboard.IsKeyReleased(KeyCode.A));
    }

    [Fact]
    public void MouseMotionAndButtonsAreTracked()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        IMouse mouse = fixture.Shell.Input.Mouse;
        Assert.NotNull(mouse);

        fixture.PushMouseMotion(12.0f, 34.0f, 12.0f, 34.0f);

        // SDL's left button.
        fixture.PushMouseButton(1, true);
        fixture.Shell.ProcessEvents();

        Assert.Equal(12.0f, mouse.X);
        Assert.Equal(34.0f, mouse.Y);
        Assert.Equal(12.0f, mouse.DeltaX);
        Assert.True(mouse.IsButtonDown(MouseButton.Left));
        Assert.True(mouse.IsButtonPressed(MouseButton.Left));

        // A frame with no events: the position stays, the DELTA does not.
        fixture.Shell.ProcessEvents();
        Assert.Equal(12.0f, mouse.X);
        Assert.Equal(0.0f, mouse.DeltaX);
        Assert.True(mouse.IsButtonDown(MouseButton.Left));
        Assert.False(mouse.IsButtonPressed(MouseButton.Left));
    }

    /// A quick click or tap, down and up before the frame reads them (a slow frame, a fast
    /// finger), reads as both pressed and released: comparing the frame's two ends alone
    /// would see neither, and a host polling the edges would lose the click.
    [Fact]
    public void APressAndReleaseInOneFrameReadAsBoth()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        IMouse mouse = fixture.Shell.Input.Mouse;
        IKeyboard keyboard = fixture.Shell.Input.Keyboard;
        Assert.NotNull(mouse);
        Assert.NotNull(keyboard);

        // SDL's left button.
        fixture.PushMouseButton(1, true);
        fixture.PushMouseButton(1, false);
        fixture.PushKey(SDL_Scancode.SDL_SCANCODE_A, true);
        fixture.PushKey(SDL_Scancode.SDL_SCANCODE_A, false);
        fixture.Shell.ProcessEvents();
        Assert.False(mouse.IsButtonDown(MouseButton.Left));
        Assert.True(mouse.IsButtonPressed(MouseButton.Left),
            "the click was lost between the frame's ends");
        Assert.True(mouse.IsButtonReleased(MouseButton.Left));
        Assert.False(keyboard.IsKeyDown(KeyCode.A));
        Assert.True(keyboard.IsKeyPressed(KeyCode.A),
            "the tap was lost between the frame's ends");
        Assert.True(keyboard.IsKeyReleased(KeyCode.A));

        // The next frame, nothing new.
        fixture.Shell.ProcessEvents();
        Assert.False(mouse.IsButtonPressed(MouseButton.Left));
        Assert.False(mouse.IsButtonReleased(MouseButton.Left));
        Assert.False(keyboard.IsKeyPressed(KeyCode.A));
        Assert.False(keyboard.IsKeyReleased(KeyCode.A));
    }

    /// One slow frame's mouse, kept in order and each where it happened: a drag keeps every move,
    /// moves with no button held are kept as the last.
    [Fact]
    public void TheMouseKeepsTheFramesMovesAndButtonChangesInOrderEachWhereItHappened()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        IMouse mouse = fixture.Shell.Input.Mouse;

        // A drag from 20 to 50, then a second click at 60, then the pointer moves on.
        fixture.PushMouseMotion(10.0f, 10.0f, 0.0f, 0.0f);
        fixture.PushMouseButton(1, true, 20.0f, 20.0f);
        fixture.PushMouseMotion(30.0f, 30.0f, 0.0f, 0.0f);
        fixture.PushMouseMotion(40.0f, 40.0f, 0.0f, 0.0f);
        fixture.PushMouseButton(1, false, 50.0f, 50.0f);
        fixture.PushMouseButton(1, true, 60.0f, 60.0f);
        fixture.PushMouseButton(1, false, 60.0f, 60.0f);
        fixture.PushMouseMotion(70.0f, 70.0f, 0.0f, 0.0f);
        fixture.PushMouseMotion(80.0f, 80.0f, 0.0f, 0.0f);
        fixture.Shell.ProcessEvents();

        MouseStepKind[] kinds =
        [
            MouseStepKind.Move, MouseStepKind.Down, MouseStepKind.Move, MouseStepKind.Move,
            MouseStepKind.Up, MouseStepKind.Down, MouseStepKind.Up, MouseStepKind.Move,
        ];
        float[] places = [10.0f, 20.0f, 30.0f, 40.0f, 50.0f, 60.0f, 60.0f, 80.0f];
        ReadOnlySpan<MouseStep> steps = mouse.Steps;
        Assert.True(steps.Length == kinds.Length, $"got {steps.Length} steps");
        for (int i = 0; i < steps.Length; i++)
        {
            Assert.True(steps[i].Kind == kinds[i], $"step {i}");
            Assert.True((steps[i].At.X == places[i]) && (steps[i].At.Y == places[i]), $"step {i}");
            Assert.Equal(fixture.WindowId, steps[i].Window);
            if (steps[i].Kind != MouseStepKind.Move)
            {
                Assert.Equal(MouseButton.Left, steps[i].Button);
            }
        }

        // The polled place is where the frame ended.
        Assert.Equal(80.0f, mouse.X);

        // The next frame starts with none.
        fixture.Shell.ProcessEvents();
        Assert.Equal(0, mouse.Steps.Length);
    }

    /// Several motions between pumps are the frame's total movement, not the last one.
    [Fact]
    public void MotionWithinAFrameAccumulates()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        fixture.PushMouseMotion(10.0f, 10.0f, 5.0f, 5.0f);
        fixture.PushMouseMotion(14.0f, 13.0f, 4.0f, 3.0f);
        fixture.Shell.ProcessEvents();

        IMouse mouse = fixture.Shell.Input.Mouse;
        Assert.Equal(9.0f, mouse.DeltaX);
        Assert.Equal(8.0f, mouse.DeltaY);
        Assert.Equal(14.0f, mouse.X);
    }

    [Fact]
    public void WheelScrollIsPerFrame()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        fixture.PushWheel(1.0f, 2.0f);
        fixture.PushWheel(0.5f, 1.0f);
        fixture.Shell.ProcessEvents();

        IMouse mouse = fixture.Shell.Input.Mouse;
        Assert.Equal(3.0f, mouse.ScrollY);

        fixture.Shell.ProcessEvents();
        Assert.Equal(0.0f, mouse.ScrollY);
    }

    /// The snapshot is a fold over the event stream, so anything the devices report must
    /// also be in the stream a consumer reads.
    [Fact]
    public void EveryInputAlsoReachesTheEventStream()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        fixture.PushKey(SDL_Scancode.SDL_SCANCODE_B, true);
        fixture.PushMouseMotion(5.0f, 6.0f, 5.0f, 6.0f);
        fixture.Shell.ProcessEvents();

        bool sawKey = false;
        bool sawMove = false;
        foreach (InputEvent e in fixture.Shell.Input.Events)
        {
            if ((e.Kind == InputEventKind.KeyDown) && (e.Key == KeyCode.B))
            {
                sawKey = true;
            }

            if (e.Kind == InputEventKind.MouseMove)
            {
                sawMove = true;
            }
        }

        Assert.True(sawKey && sawMove);

        // Emptied at the start of the next frame, so a consumer never sees a stale event.
        fixture.Shell.ProcessEvents();
        Assert.Equal(0, fixture.Shell.Input.Events.Length);
    }

    /// Cursor calls have to be safe whether or not the driver can make one.
    [Fact]
    public void CursorStateIsSettable()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        IMouse mouse = fixture.Shell.Input.Mouse;
        Assert.True(mouse.CursorVisible);
        mouse.SetCursorVisible(false);
        Assert.False(mouse.CursorVisible);
        mouse.SetCursorVisible(true);
        Assert.True(mouse.CursorVisible);

        mouse.SetCursor(CursorType.Pointer);
        mouse.SetCursor(CursorType.Text);
        mouse.SetCursor(CursorType.ResizeNWSE);

        // The cached path, on the second use.
        mouse.SetCursor(CursorType.Pointer);
        mouse.SetCursor(CursorType.Default);
    }

    [Fact]
    public void ThereAreNoGamepadsUnderTheHeadlessDriver()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        IInputManager input = fixture.Shell.Input;
        Assert.Equal(0, input.GamepadCount);
        Assert.Null(input.GetGamepad(0));
        Assert.Null(input.GetGamepad(-1));
    }

    [Fact]
    public void RequestExitStopsTheShell()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        Assert.True(fixture.Shell.IsRunning);
        fixture.Shell.RequestExit();
        Assert.False(fixture.Shell.IsRunning);
    }

    /// A window nothing covers is all safe area, in its pixels.
    [Fact]
    public void AWindowNothingCoversIsAllSafeAreaInItsPixels()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        IWindow window = fixture.Shell.MainWindow!;
        Diligent.Core.Rectangle safe = window.SafeArea;
        Assert.Equal(0.0f, safe.X);
        Assert.Equal(0.0f, safe.Y);
        Assert.Equal(window.PixelWidth, safe.Width);
        Assert.Equal(window.PixelHeight, safe.Height);
    }

    /// A phone takes the app out of view and gives it back: the shell answers as SDL raises
    /// the events (its event watch), before the next pump, and says where the app is between
    /// them.
    [Fact]
    public void GoingToTheBackgroundAndBackIsAnsweredAsSdlRaisesIt()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        int background = 0;
        int foreground = 0;
        fixture.Shell.SetBackgroundHandlers(() => background++, () => foreground++);
        Assert.False(fixture.Shell.InBackground);

        SDL_Event e = default;
        e.type = (uint)SDL_EventType.SDL_EVENT_WILL_ENTER_BACKGROUND;
        SDL.SDL_PushEvent(&e);
        Assert.Equal(1, background);
        Assert.True(fixture.Shell.InBackground);

        e.type = (uint)SDL_EventType.SDL_EVENT_DID_ENTER_BACKGROUND;
        SDL.SDL_PushEvent(&e);
        fixture.Shell.ProcessEvents();
        Assert.Equal(1, background);
        Assert.True(fixture.Shell.InBackground);

        e.type = (uint)SDL_EventType.SDL_EVENT_WILL_ENTER_FOREGROUND;
        SDL.SDL_PushEvent(&e);
        Assert.Equal(0, foreground);

        e.type = (uint)SDL_EventType.SDL_EVENT_DID_ENTER_FOREGROUND;
        SDL.SDL_PushEvent(&e);
        Assert.Equal(1, foreground);
        Assert.False(fixture.Shell.InBackground);
        fixture.Shell.ProcessEvents();
        Assert.True(fixture.Shell.IsRunning);

        // The handlers capture this case's counters: cleared before they go out of scope.
        fixture.Shell.SetBackgroundHandlers(null, null);
    }

    [Fact]
    public void WindowGeometryIsReadableAndSettable()
    {
        WindowSettings settings = WindowSettings.Create();
        settings.Width = 500;
        settings.Height = 400;
        settings.Positioned = true;
        settings.X = 64;
        settings.Y = 48;

        // The borderless creation path.
        settings.Borderless = true;

        using ShellFixture fixture = new ShellFixture(settings);
        if (!fixture.Usable)
        {
            return;
        }

        IWindow window = fixture.Shell.MainWindow!;

        // The headless driver does not honour an exact position, so only that the
        // accessors are safe and that the scale is usable.
        int x = window.X;
        int y = window.Y;
        Assert.Equal(x, window.X);
        Assert.Equal(y, window.Y);
        Assert.True(window.ContentScale > 0.0f,
            "a zero scale collapses every measurement");

        window.SetPosition(100, 120);
        window.SetSize(320, 240);
        Assert.Equal(320u, window.Width);
        Assert.Equal(240u, window.Height);

        IMouse mouse = fixture.Shell.Input.Mouse;
        float globalX = mouse.GlobalX;
        float globalY = mouse.GlobalY;
        Assert.False(float.IsNaN(globalX));
        Assert.False(float.IsNaN(globalY));
    }

    /// A resize event updates the cached size and is reported to whoever drains the queue.
    [Fact]
    public void AResizeUpdatesTheWindowAndIsReported()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        fixture.PushWindowEvent(SDL_EventType.SDL_EVENT_WINDOW_RESIZED, 800, 600);
        fixture.Shell.ProcessEvents();

        Assert.Equal(800u, fixture.Shell.MainWindow!.Width);
        Assert.Equal(600u, fixture.Shell.MainWindow.Height);

        bool reported = false;
        foreach (WindowEvent e in fixture.Shell.WindowManager.Events)
        {
            if ((e.Type == WindowEventType.Resized) && (e.Width == 800)
                && (e.Height == 600))
            {
                reported = true;
            }
        }

        Assert.True(reported);
    }

    /// On Wayland a window's new state takes effect only with the app's next frame; an app
    /// that skips idle frames hears that one is wanted.
    [Fact]
    public void AnExposedWindowAsksForAFrame()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        fixture.PushWindowEvent(SDL_EventType.SDL_EVENT_WINDOW_EXPOSED);
        fixture.Shell.ProcessEvents();

        bool exposed = false;
        foreach (WindowEvent e in fixture.Shell.WindowManager.Events)
        {
            if ((e.Type == WindowEventType.Exposed)
                && (e.WindowId == fixture.Shell.MainWindow!.Id))
            {
                exposed = true;
            }
        }

        Assert.True(exposed);
    }

    /// Floating windows need to know where windows may go, to bring one back in front and to
    /// title one for the panels it holds: the screens are read, one of them primary, a moved
    /// window is reported, a raise is safe, and a title is set.
    [Fact]
    public void TheScreensAreReadAMovedWindowIsReportedAndATitleIsSet()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        ReadOnlySpan<Screen> screens = fixture.Shell.WindowManager.Screens;
        Assert.True(screens.Length > 0, "the dummy driver has a display of its own");
        int primaries = 0;
        foreach (Screen screen in screens)
        {
            Assert.NotEqual(0u, screen.Id);
            Assert.True((screen.Width > 0) && (screen.Height > 0));
            Assert.True(screen.Scale > 0.0f);

            // The usable room lies within the bounds.
            Assert.True((screen.UsableX >= screen.X) && (screen.UsableY >= screen.Y));
            Assert.True((screen.UsableWidth <= screen.Width)
                && (screen.UsableHeight <= screen.Height));
            if (screen.Primary)
            {
                primaries++;
            }
        }

        Assert.Equal(1, primaries);

        fixture.PushWindowEvent(SDL_EventType.SDL_EVENT_WINDOW_MOVED, 210, 140);
        fixture.Shell.ProcessEvents();
        bool moved = false;
        foreach (WindowEvent e in fixture.Shell.WindowManager.Events)
        {
            if ((e.Type == WindowEventType.Moved)
                && (e.WindowId == fixture.Shell.MainWindow!.Id))
            {
                moved = true;
                Assert.Equal(210, e.X);
                Assert.Equal(140, e.Y);
            }
        }

        Assert.True(moved);

        fixture.Shell.MainWindow!.Raise();

        // Any number of windows, placed by the application but on Wayland (the dummy driver
        // here).
        WindowCapabilities can = fixture.Shell.WindowManager.Capabilities;
        Assert.True(can.MultipleWindows);
        string? driver = Marshal.PtrToStringUTF8(
            (IntPtr)SDL.SDL_GetCurrentVideoDriver());
        Assert.Equal(driver != "wayland", can.PlacesWindows);

        SDL3Window main = (SDL3Window)fixture.Shell.MainWindow;
        main.SetTitle("Profiler + 2");
        Assert.Equal("Profiler + 2",
            Marshal.PtrToStringUTF8((IntPtr)SDL.SDL_GetWindowTitle(main.Handle)));
    }

    /// A finger the platform takes back ends without a TouchUp, and a trackpad's pinch is one
    /// gesture: both reach the input events (a trackpad device cannot be made in a test).
    [Fact]
    public void ACancelledFingerAndATrackpadsPinchReachTheInputEvents()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        SDL_Event down = default;
        down.type = (uint)SDL_EventType.SDL_EVENT_FINGER_DOWN;
        down.tfinger.windowID = fixture.WindowId;
        down.tfinger.fingerID = 7;
        down.tfinger.x = 0.5f;
        down.tfinger.y = 0.5f;
        SDL.SDL_PushEvent(&down);
        SDL_Event cancel = down;
        cancel.type = (uint)SDL_EventType.SDL_EVENT_FINGER_CANCELED;
        SDL.SDL_PushEvent(&cancel);

        SDL_EventType[] pinches =
        [
            SDL_EventType.SDL_EVENT_PINCH_BEGIN,
            SDL_EventType.SDL_EVENT_PINCH_UPDATE,
            SDL_EventType.SDL_EVENT_PINCH_END,
        ];
        foreach (SDL_EventType type in pinches)
        {
            SDL_Event pinch = default;
            pinch.type = (uint)type;
            pinch.pinch.windowID = fixture.WindowId;
            pinch.pinch.scale = 1.25f;
            SDL.SDL_PushEvent(&pinch);
        }

        fixture.Shell.ProcessEvents();
        bool cancelled = false;
        int pinchKinds = 0;
        float scale = 0.0f;
        foreach (InputEvent e in fixture.Shell.Input.Events)
        {
            cancelled |= (e.Kind == InputEventKind.TouchCancel) && (e.TouchId == 7);
            if ((e.Kind == InputEventKind.PinchBegin)
                || (e.Kind == InputEventKind.PinchEnd))
            {
                pinchKinds++;
            }

            if (e.Kind == InputEventKind.PinchUpdate)
            {
                pinchKinds++;
                scale = e.Value;
            }
        }

        Assert.True(cancelled);
        Assert.Equal(3, pinchKinds);
        Assert.Equal(1.25f, scale);
        Assert.Equal(0, fixture.Shell.Input.Touch.TouchCount);
    }

    /// SDL's mouse events carry no modifiers: the shell gives each the ones held, so a
    /// Shift+click, a Shift drag and a Ctrl+wheel reach a GUI as such.
    [Fact]
    public void AMouseEventCarriesTheModifiersHeld()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        SDL.SDL_SetModState((ushort)(SDL.SDL_KMOD_LSHIFT | SDL.SDL_KMOD_LCTRL));
        try
        {
            fixture.PushMouseButton(1, true);
            fixture.PushMouseMotion(10, 10, 1, 1);
            fixture.PushWheel(0, 1);
            fixture.Shell.ProcessEvents();

            int carried = 0;
            foreach (InputEvent e in fixture.Shell.Input.Events)
            {
                bool mouse = (e.Kind == InputEventKind.MouseButtonDown)
                    || (e.Kind == InputEventKind.MouseMove)
                    || (e.Kind == InputEventKind.MouseWheel);
                if (mouse && e.Modifiers.HasFlag(KeyModifiers.LeftShift)
                    && e.Modifiers.HasFlag(KeyModifiers.LeftCtrl))
                {
                    carried++;
                }
            }

            Assert.Equal(3, carried);
        }
        finally
        {
            SDL.SDL_SetModState(0);
        }
    }

    /// Focus decides where the keyboard and the pads go, so it has to be tracked and it has
    /// to be given up.
    [Fact]
    public void FocusIsTrackedAndReleased()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        fixture.PushWindowEvent(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED);
        fixture.Shell.ProcessEvents();
        Assert.Equal(fixture.Shell.MainWindow!.Id, fixture.Shell.Input.FocusedWindow);

        fixture.PushWindowEvent(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
        fixture.Shell.ProcessEvents();
        Assert.Equal(0u, fixture.Shell.Input.FocusedWindow);
    }

    [Fact]
    public void HoverIsTrackedAndReleased()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        fixture.PushWindowEvent(SDL_EventType.SDL_EVENT_WINDOW_MOUSE_ENTER);
        fixture.Shell.ProcessEvents();
        Assert.Equal(fixture.Shell.MainWindow!.Id, fixture.Shell.Input.HoverWindow);

        fixture.PushWindowEvent(SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE);
        fixture.Shell.ProcessEvents();
        Assert.Equal(0u, fixture.Shell.Input.HoverWindow);
    }

    /// Every window system has a name for the log, and none of them share one: the whole
    /// point is to compare this line against the graphics backend's.
    [Fact]
    public void EveryWindowSystemHasItsOwnName()
    {
        WindowSystem[] systems =
        [
            WindowSystem.Unknown,
            WindowSystem.Win32,
            WindowSystem.X11,
            WindowSystem.Wayland,
            WindowSystem.Cocoa,
            WindowSystem.Web,
        ];
        List<string> seen = [];
        foreach (WindowSystem system in systems)
        {
            string name = WindowSystems.Name(system);
            Assert.False(string.IsNullOrEmpty(name));
            foreach (string previous in seen)
            {
                Assert.NotEqual(previous, name);
            }

            seen.Add(name);
        }
    }

    /// What windows can do by SDL's video driver: as many as wanted, placed by the
    /// application, on a desktop's X11 or Windows; none placed on Wayland, where the
    /// compositor places them; one, placed by the system, on Android, where an app has the
    /// activity's window alone.
    [Fact]
    public void WindowCapabilitiesByVideoDriver()
    {
        WindowCapabilities x11 = SDL3WindowManager.CapabilitiesFor("x11");
        Assert.True(x11.MultipleWindows && x11.PlacesWindows);
        WindowCapabilities windows = SDL3WindowManager.CapabilitiesFor("windows");
        Assert.True(windows.MultipleWindows && windows.PlacesWindows);
        WindowCapabilities wayland = SDL3WindowManager.CapabilitiesFor("wayland");
        Assert.True(wayland.MultipleWindows && !wayland.PlacesWindows);
        WindowCapabilities android = SDL3WindowManager.CapabilitiesFor("android");
        Assert.True(!android.MultipleWindows && !android.PlacesWindows);
        WindowCapabilities none = SDL3WindowManager.CapabilitiesFor(string.Empty);
        Assert.True(none.MultipleWindows && none.PlacesWindows);
    }

    private static uint AttachVirtualPad()
    {
        SDL_VirtualJoystickDesc desc = default;

        // SDL_INIT_INTERFACE.
        desc.version = (uint)sizeof(SDL_VirtualJoystickDesc);
        desc.type = (ushort)SDL_JoystickType.SDL_JOYSTICK_TYPE_GAMEPAD;
        desc.naxes = (ushort)SDL_GamepadAxis.SDL_GAMEPAD_AXIS_COUNT;
        desc.nbuttons = (ushort)SDL_GamepadButton.SDL_GAMEPAD_BUTTON_COUNT;
        return SDL.SDL_AttachVirtualJoystick(&desc);
    }

    /// Removing a pad shifted the ones after it down a number, so player 2's pad became
    /// player 1's (bindings and pad events name a pad by number).
    [Fact]
    public void UnpluggingAPadLeavesTheOthersTheirNumbers()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        IInputManager input = fixture.Shell.Input;

        // Pads already connected to the machine hold the first numbers; the test's own come
        // after.
        fixture.Shell.ProcessEvents();
        int existing = input.GamepadCount;
        uint first = AttachVirtualPad();
        uint second = AttachVirtualPad();
        if ((first == 0) || (second == 0))
        {
            // No virtual joysticks in this SDL.
            return;
        }

        fixture.Shell.ProcessEvents();
        Assert.Equal(existing + 2, input.GamepadCount);
        IGamepad? secondPad = input.GetGamepad(existing + 1);
        Assert.NotNull(secondPad);

        SDL.SDL_DetachVirtualJoystick(first);
        fixture.Shell.ProcessEvents();
        Assert.Null(input.GetGamepad(existing));
        Assert.Same(secondPad, input.GetGamepad(existing + 1));
        Assert.Equal(existing + 1, secondPad.Index);

        // A pad plugged in takes the free slot.
        uint third = AttachVirtualPad();
        fixture.Shell.ProcessEvents();
        Assert.NotNull(input.GetGamepad(existing));
        Assert.Equal(existing, input.GetGamepad(existing)!.Index);
        Assert.Equal(existing + 2, input.GamepadCount);

        SDL.SDL_DetachVirtualJoystick(second);
        fixture.Shell.ProcessEvents();
        Assert.Equal(existing + 1, input.GamepadCount);
        SDL.SDL_DetachVirtualJoystick(third);
        fixture.Shell.ProcessEvents();
    }
}
