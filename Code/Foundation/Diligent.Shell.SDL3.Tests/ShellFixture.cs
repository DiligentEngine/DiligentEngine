namespace Diligent.Shell.SDL3.Tests;

using System;
using global::SDL3;
using Xunit;

/// A headless shell, and the SDL handles a test needs to push synthetic events at it.
///
/// The shell DEGRADES when there is no display rather than failing, so every case has to
/// tolerate a null main window: that is the same path a machine with no display takes, and
/// asserting against it would make the suite depend on the host having a screen.
///
/// One per case, as the Beef had, because each shell runs SDL_Init and SDL_Quit: the cases
/// are therefore serialized in a collection of their own rather than left to run in
/// parallel, which two SDL_Inits in flight would not survive.
internal sealed unsafe class ShellFixture : IDisposable
{
    public ShellFixture()
        : this(WindowSettings.Create())
    {
    }

    public ShellFixture(WindowSettings settings)
    {
        HeadlessDriver.Apply();
        Shell = new SDL3Shell(settings);
    }

    public SDL3Shell Shell { get; }

    /// True when there is a window to test against. A case that gets false has nothing to
    /// assert and returns.
    public bool Usable => Shell.MainWindow != null;

    public SDL_Window Handle => ((SDL3Window)Shell.MainWindow!).Handle;

    public uint WindowId => SDL.SDL_GetWindowID(Handle);

    /// Pushes a key event as though SDL had reported it.
    public void PushKey(SDL_Scancode scancode, bool down, ushort modifiers = 0)
    {
        SDL_Event e = default;
        e.type = (uint)(down
            ? SDL_EventType.SDL_EVENT_KEY_DOWN
            : SDL_EventType.SDL_EVENT_KEY_UP);
        e.key.windowID = WindowId;
        e.key.scancode = scancode;
        e.key.down = down;
        e.key.mod = modifiers;
        SDL.SDL_PushEvent(&e);
    }

    public void PushMouseMotion(float x, float y, float relativeX, float relativeY)
    {
        SDL_Event e = default;
        e.type = (uint)SDL_EventType.SDL_EVENT_MOUSE_MOTION;
        e.motion.windowID = WindowId;
        e.motion.x = x;
        e.motion.y = y;
        e.motion.xrel = relativeX;
        e.motion.yrel = relativeY;
        SDL.SDL_PushEvent(&e);
    }

    /// SDL numbers its buttons from one.
    public void PushMouseButton(byte sdlButton, bool down, float x = 0.0f, float y = 0.0f)
    {
        SDL_Event e = default;
        e.type = (uint)(down
            ? SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN
            : SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP);
        e.button.windowID = WindowId;
        e.button.button = sdlButton;
        e.button.down = down;
        e.button.x = x;
        e.button.y = y;
        SDL.SDL_PushEvent(&e);
    }

    public void PushWheel(float x, float y)
    {
        SDL_Event e = default;
        e.type = (uint)SDL_EventType.SDL_EVENT_MOUSE_WHEEL;
        e.wheel.windowID = WindowId;
        e.wheel.x = x;
        e.wheel.y = y;
        SDL.SDL_PushEvent(&e);
    }

    public void PushWindowClose()
    {
        SDL_Event e = default;
        e.type = (uint)SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED;
        e.window.windowID = WindowId;
        SDL.SDL_PushEvent(&e);
    }

    public void PushWindowEvent(SDL_EventType type, int data1 = 0, int data2 = 0)
    {
        SDL_Event e = default;
        e.type = (uint)type;
        e.window.windowID = WindowId;
        e.window.data1 = data1;
        e.window.data2 = data2;
        SDL.SDL_PushEvent(&e);
    }

    public void Dispose() => Shell.Dispose();
}

/// The collection every shell suite joins.
///
/// One at a time: each case builds a shell, which runs SDL_Init, and tears it down, which
/// runs SDL_Quit. Two of those overlapping is not a thing SDL supports.
[CollectionDefinition("Shell", DisableParallelization = true)]
public sealed class ShellCollection
{
}
