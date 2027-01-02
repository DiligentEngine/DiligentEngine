namespace Diligent.Shell.SDL3;

using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using global::SDL3;

/// Owns every window for the run.
///
/// Destruction is DEFERRED to FlushDestroyed rather than done on request, because a window
/// closed mid frame may still have a swapchain the GPU is reading. The host flushes at a
/// point it knows is safe.
public sealed unsafe class SDL3WindowManager : IWindowManager
{
    private readonly List<SDL3Window> m_owned = [];
    private readonly List<IWindow> m_live = [];
    private readonly List<uint> m_pendingDestroy = [];
    private readonly List<WindowEvent> m_events = [];
    private readonly List<Screen> m_screens = [];

    /// The first window created. Zero means none.
    private uint m_mainWindowId;

    public Result<IWindow> CreateWindow(WindowSettings settings)
    {
        using Utf8String title = new Utf8String(settings.Title ?? string.Empty);
        SDL_Window handle = SDL.SDL_CreateWindow(title.Pointer, (int)settings.Width,
            (int)settings.Height, WindowFlags(settings));
        if (handle.IsNull)
        {
            return ErrorCode.Internal;
        }

        if (settings.Positioned)
        {
            SDL.SDL_SetWindowPosition(handle, settings.X, settings.Y);
        }

        ApplyFullscreen(handle, settings);

        SDL3Window window = new SDL3Window(handle);
        m_owned.Add(window);
        m_live.Add(window);
        if (m_mainWindowId == 0)
        {
            m_mainWindowId = window.Id;
        }

        return window;
    }

    /// Queued, not freed. By POINTER identity, not id: a window from another manager can
    /// share an id, and acting on that would corrupt this one's bookkeeping.
    public void DestroyWindow(IWindow window)
    {
        if (!Owns(window))
        {
            return;
        }

        uint id = window.Id;
        if (!m_pendingDestroy.Contains(id))
        {
            m_pendingDestroy.Add(id);
        }
    }

    /// The Beef handed back a span over its own list storage. A `List` cannot do that
    /// safely across an Add, so the span is over an array kept in step with the list.
    public ReadOnlySpan<IWindow> Windows => m_live.ToArray();

    public IWindow? MainWindow => (m_mainWindowId != 0) ? GetWindow(m_mainWindowId) : null;

    public IWindow? GetWindow(uint id)
    {
        foreach (IWindow window in m_live)
        {
            if (window.Id == id)
            {
                return window;
            }
        }

        return null;
    }

    public ReadOnlySpan<WindowEvent> Events => m_events.ToArray();

    public ReadOnlySpan<Screen> Screens => m_screens.ToArray();

    /// What windows can do under the running video driver (CapabilitiesFor).
    public WindowCapabilities Capabilities => CapabilitiesFor(SDL3Window.VideoDriver());

    /// What windows can do under SDL's video `driver` (its name,
    /// SDL_GetCurrentVideoDriver; empty for none): any number, placed by the application and
    /// the global pointer read, except on Wayland, where a client places nothing (the
    /// compositor does), and on Android, which gives an app one window, the activity's, that
    /// the system sizes and places.
    public static WindowCapabilities CapabilitiesFor(string driver)
    {
        bool wayland = driver == "wayland";
        bool android = driver == "android";
        return new WindowCapabilities(!android, !wayland && !android);
    }

    /// Reads the screens again: at start, and when the pump sees a display event.
    public void ReadScreens()
    {
        m_screens.Clear();
        int count = 0;
        uint* displays = SDL.SDL_GetDisplays(&count);
        if (displays == null)
        {
            return;
        }

        try
        {
            uint primary = SDL.SDL_GetPrimaryDisplay();
            for (int i = 0; i < count; i++)
            {
                SDL_Rect bounds = default;
                if (!SDL.SDL_GetDisplayBounds(displays[i], &bounds))
                {
                    continue;
                }

                SDL_Rect usable = bounds;
                SDL.SDL_GetDisplayUsableBounds(displays[i], &usable);

                Screen screen = default;
                screen.Id = displays[i];
                screen.Name = DisplayName(displays[i]);
                screen.X = bounds.x;
                screen.Y = bounds.y;
                screen.Width = (uint)bounds.w;
                screen.Height = (uint)bounds.h;
                screen.UsableX = usable.x;
                screen.UsableY = usable.y;
                screen.UsableWidth = (uint)usable.w;
                screen.UsableHeight = (uint)usable.h;
                float scale = SDL.SDL_GetDisplayContentScale(displays[i]);

                // 0 when the system does not say.
                screen.Scale = (scale > 0.0f) ? scale : 1.0f;
                screen.Primary = displays[i] == primary;
                m_screens.Add(screen);
            }
        }
        finally
        {
            SDL.SDL_free(displays);
        }
    }

    /// Frees what was queued. Called by the host at a point it knows no frame is still
    /// referencing the window.
    public void FlushDestroyed()
    {
        foreach (uint id in m_pendingDestroy)
        {
            for (int i = m_live.Count - 1; i >= 0; i--)
            {
                if (m_live[i].Id == id)
                {
                    m_live.RemoveAt(i);
                }
            }

            for (int i = m_owned.Count - 1; i >= 0; i--)
            {
                if (m_owned[i].Id == id)
                {
                    m_owned[i].Destroy();
                    m_owned.RemoveAt(i);
                }
            }

            if (m_mainWindowId == id)
            {
                m_mainWindowId = 0;
            }
        }

        m_pendingDestroy.Clear();
    }

    /// The backing window for an id, for the pump.
    public SDL3Window? Find(uint id)
    {
        foreach (SDL3Window window in m_owned)
        {
            if (window.Id == id)
            {
                return window;
            }
        }

        return null;
    }

    public void ClearEvents() => m_events.Clear();

    public void PushEvent(WindowEvent e) => m_events.Add(e);

    /// Destroys everything NOW, which the shell does before shutting SDL down: a window
    /// destroyed after SDL_Quit calls into a torn down subsystem.
    public void DestroyAllNow()
    {
        m_live.Clear();
        foreach (SDL3Window window in m_owned)
        {
            window.Destroy();
        }

        m_owned.Clear();
        m_pendingDestroy.Clear();
        m_mainWindowId = 0;
    }

    private bool Owns(IWindow window)
    {
        if (window == null)
        {
            return false;
        }

        foreach (SDL3Window owned in m_owned)
        {
            if (ReferenceEquals(owned, window))
            {
                return true;
            }
        }

        return false;
    }

    private static string DisplayName(uint display) =>
        System.Runtime.InteropServices.Marshal.PtrToStringUTF8(
            (IntPtr)SDL.SDL_GetDisplayName(display)) ?? string.Empty;

    /// Exclusive takes the display mode closest to the window's size; desktop fullscreen is
    /// SDL's fullscreen with no mode, the display left as it is. Loud and windowed when the
    /// display refuses.
    private static void ApplyFullscreen(SDL_Window handle, WindowSettings settings)
    {
        if (settings.Fullscreen == WindowFullscreen.None)
        {
            return;
        }

        if (settings.Fullscreen == WindowFullscreen.Exclusive)
        {
            SDL_DisplayMode mode = default;
            if (SDL.SDL_GetClosestFullscreenDisplayMode(SDL.SDL_GetPrimaryDisplay(),
                (int)settings.Width, (int)settings.Height, 0.0f, true, &mode))
            {
                SDL.SDL_SetWindowFullscreenMode(handle, &mode);
            }
            else
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Shell: no fullscreen mode near {settings.Width}x{settings.Height}; "
                    + $"the desktop's is used");
            }
        }
        else
        {
            SDL.SDL_SetWindowFullscreenMode(handle, null);
        }

        if (!SDL.SDL_SetWindowFullscreen(handle, true))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Shell: fullscreen refused; the window stays windowed");
        }
    }

    private static SDL_WindowFlags WindowFlags(WindowSettings settings)
    {
        // The display's own pixels: on a scaled display (Wayland or macOS at 150%) a window
        // without it draws at one pixel per unit and the system stretches it, blurred. Window
        // sizes and the pointer stay in units; PixelWidth and PixelHeight give the pixels.
        SDL_WindowFlags flags = SDL.SDL_WINDOW_HIGH_PIXEL_DENSITY;
        if (settings.Resizable)
        {
            flags |= SDL.SDL_WINDOW_RESIZABLE;
        }

        if (settings.Borderless)
        {
            flags |= SDL.SDL_WINDOW_BORDERLESS;
        }

        if (settings.Hidden)
        {
            flags |= SDL.SDL_WINDOW_HIDDEN;
        }

        if (RunningSystem.IsAndroid)
        {
            // A phone's window is the screen, whatever the settings ask: fullscreen, which
            // SDL's activity makes immersive (the status and navigation bars hidden until
            // swiped back).
            flags |= SDL.SDL_WINDOW_FULLSCREEN;
        }

        if (settings.SoftwareSurface)
        {
            // Drawn through SDL's window surface: no Vulkan surface on it.
            return flags;
        }

        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS())
        {
            // SDL only attaches client side decorations to a window backed by a GPU surface,
            // so a plain window comes up with no title bar at all under GNOME. Flagging every
            // window as Vulkan is what puts the decorations back. Skipped under the headless
            // driver, which has no Vulkan to ask for.
            string driver = SDL3Window.VideoDriver();
            if ((driver.Length > 0) && (driver != "dummy"))
            {
                flags |= SDL.SDL_WINDOW_VULKAN;
            }
        }

        return flags;
    }
}
