namespace Diligent.Shell.SDL3;

using System;
using System.Buffers;
using System.Runtime.InteropServices;
using Diligent.Core;
using global::SDL3;

/// One SDL window.
///
/// Width and height are CACHED rather than asked of SDL on every read: they are read every
/// frame by layout and by the swapchain, and the cache is what the resize event updates. A
/// position is not cached, because nothing reads it per frame and the window manager can
/// move a window without telling anyone.
public sealed unsafe class SDL3Window : IWindow
{
    private SDL_Window m_window;
    private readonly uint m_id;
    private uint m_width;
    private uint m_height;
    private bool m_open = true;
    private bool m_textInputActive;
    private TextInputKind m_textInputKind = TextInputKind.Text;

    public SDL3Window(SDL_Window window)
    {
        m_window = window;
        m_id = SDL.SDL_GetWindowID(window);

        int width = 0;
        int height = 0;
        SDL.SDL_GetWindowSize(window, &width, &height);
        m_width = (uint)width;
        m_height = (uint)height;
    }

    public SDL_Window Handle => m_window;

    public uint Id => m_id;

    public uint Width => m_width;

    public uint Height => m_height;

    public uint PixelWidth
    {
        get
        {
            int w = 0;
            int h = 0;
            if (m_window.IsNull || !SDL.SDL_GetWindowSizeInPixels(m_window, &w, &h)
                || (w <= 0))
            {
                return m_width;
            }

            return (uint)w;
        }
    }

    public uint PixelHeight
    {
        get
        {
            int w = 0;
            int h = 0;
            if (m_window.IsNull || !SDL.SDL_GetWindowSizeInPixels(m_window, &w, &h)
                || (h <= 0))
            {
                return m_height;
            }

            return (uint)h;
        }
    }

    /// SDL's safe area (on Android, from the window's insets) is in window units; the
    /// window's pixels per unit scale it.
    public Rectangle SafeArea
    {
        get
        {
            float pixelsWide = PixelWidth;
            float pixelsHigh = PixelHeight;
            SDL_Rect area = default;
            if (m_window.IsNull || !SDL.SDL_GetWindowSafeArea(m_window, &area)
                || (area.w <= 0) || (area.h <= 0) || (Width == 0) || (Height == 0))
            {
                return new Rectangle(0.0f, 0.0f, pixelsWide, pixelsHigh);
            }

            float sx = pixelsWide / Width;
            float sy = pixelsHigh / Height;
            return new Rectangle(area.x * sx, area.y * sy, area.w * sx, area.h * sy);
        }
    }

    public int X
    {
        get
        {
            int x = 0;
            int y = 0;
            if (!m_window.IsNull)
            {
                SDL.SDL_GetWindowPosition(m_window, &x, &y);
            }

            return x;
        }
    }

    public int Y
    {
        get
        {
            int x = 0;
            int y = 0;
            if (!m_window.IsNull)
            {
                SDL.SDL_GetWindowPosition(m_window, &x, &y);
            }

            return y;
        }
    }

    public void SetPosition(int x, int y)
    {
        if (!m_window.IsNull)
        {
            SDL.SDL_SetWindowPosition(m_window, x, y);
        }
    }

    /// Updates the cached size as well as asking SDL, so a caller that resizes and then
    /// reads back sees what it asked for without waiting for the event to come round.
    public void SetSize(uint width, uint height)
    {
        if (m_window.IsNull)
        {
            return;
        }

        SDL.SDL_SetWindowSize(m_window, (int)width, (int)height);
        m_width = width;
        m_height = height;
    }

    /// Floored at one.
    ///
    /// SDL reports zero before a window has been shown, and a scale of zero collapses every
    /// measurement taken from it to nothing.
    public float ContentScale
    {
        get
        {
            if (m_window.IsNull)
            {
                return 1.0f;
            }

            float scale = SDL.SDL_GetWindowDisplayScale(m_window);
            return (scale > 0.0f) ? scale : 1.0f;
        }
    }

    /// The handles a graphics backend needs, pulled out of SDL's window properties.
    ///
    /// Read from the properties rather than through SDL's own surface helpers, because the
    /// backend creates its surface itself and needs the raw handles to do it.
    ///
    /// The platform is chosen at RUN time where the Beef chose it with `#if`, as the host
    /// platform tag row in PORT_STATUS sets out, and Android is asked before Linux.
    public NativeWindow Native
    {
        get
        {
            NativeWindow native = default;
            if (m_window.IsNull)
            {
                return native;
            }

            uint props = SDL.SDL_GetWindowProperties(m_window);

            if (OperatingSystem.IsWindows())
            {
                native.System = WindowSystem.Win32;
                native.Display = (nint)Property(props, SDL.SDL_PROP_WINDOW_WIN32_INSTANCE_POINTER);
                native.Window = (nint)Property(props, SDL.SDL_PROP_WINDOW_WIN32_HWND_POINTER);
            }
            else if (OperatingSystem.IsMacOS())
            {
                native.System = WindowSystem.Cocoa;
                native.Window = (nint)Property(props, SDL.SDL_PROP_WINDOW_COCOA_WINDOW_POINTER);
            }
            else if (RunningSystem.IsAndroid)
            {
                // Null while the app is in the background: its surface is gone until it
                // returns.
                native.System = WindowSystem.Android;
                native.Window =
                    (nint)Property(props, SDL.SDL_PROP_WINDOW_ANDROID_WINDOW_POINTER);
            }
            else
            {
                // Which of the two it is cannot be decided at compile time: one binary serves
                // both, and the driver is chosen at run time.
                string driver = VideoDriver();
                if (driver == "wayland")
                {
                    native.System = WindowSystem.Wayland;
                    native.Display =
                        (nint)Property(props, SDL.SDL_PROP_WINDOW_WAYLAND_DISPLAY_POINTER);
                    native.Window =
                        (nint)Property(props, SDL.SDL_PROP_WINDOW_WAYLAND_SURFACE_POINTER);
                }
                else if (driver == "x11")
                {
                    native.System = WindowSystem.X11;
                    native.Display =
                        (nint)Property(props, SDL.SDL_PROP_WINDOW_X11_DISPLAY_POINTER);

                    // X11 hands back a numeric XID, not a pointer.
                    native.Window = (nint)NumberProperty(props,
                        SDL.SDL_PROP_WINDOW_X11_WINDOW_NUMBER);
                }
            }

            return native;
        }
    }

    public bool IsOpen => m_open;

    public bool IsMaximized
    {
        get
        {
            if (m_window.IsNull)
            {
                return false;
            }

            return (SDL.SDL_GetWindowFlags(m_window)
                & SDL.SDL_WINDOW_MAXIMIZED) != 0;
        }
    }

    /// SDL keeps the request for a hidden window and applies it when the window shows.
    public void Maximize()
    {
        if (!m_window.IsNull)
        {
            SDL.SDL_MaximizeWindow(m_window);
        }
    }

    public bool IsMinimized
    {
        get
        {
            if (m_window.IsNull)
            {
                return false;
            }

            return (SDL.SDL_GetWindowFlags(m_window)
                & SDL.SDL_WINDOW_MINIMIZED) != 0;
        }
    }

    /// Marks it closed WITHOUT destroying it. The manager destroys it later, because a
    /// swapchain recorded against it may still be in flight.
    public void Close() => m_open = false;

    /// Destroys the SDL window. The manager calls it, before SDL_Quit: the Beef's
    /// destructor did the same and a C# finalizer must not.
    public void Destroy()
    {
        if (!m_window.IsNull)
        {
            SDL.SDL_DestroyWindow(m_window);
            m_window = default;
        }
    }

    /// Guarded on the current state, because SDL counts these and an unbalanced stop leaves
    /// the input method on. Started again with another kind, it stops and starts as that kind.
    public void StartTextInput(TextInputKind kind = TextInputKind.Text)
    {
        if (m_window.IsNull || (m_textInputActive && (kind == m_textInputKind)))
        {
            return;
        }

        if (m_textInputActive)
        {
            // Another kind: started again as that.
            SDL.SDL_StopTextInput(m_window);
        }

        // A secret field tells the platform it is a hidden password: its IME composes nothing
        // there.
        uint properties = SDL.SDL_CreateProperties();
        using Utf8String name =
            new Utf8String(SDL.SDL_PROP_TEXTINPUT_TYPE_NUMBER);
        SDL.SDL_SetNumberProperty(properties, name.Pointer,
            (long)((kind == TextInputKind.Secret)
                ? SDL_TextInputType.SDL_TEXTINPUT_TYPE_TEXT_PASSWORD_HIDDEN
                : SDL_TextInputType.SDL_TEXTINPUT_TYPE_TEXT));
        SDL.SDL_StartTextInputWithProperties(m_window, properties);
        SDL.SDL_DestroyProperties(properties);
        m_textInputActive = true;
        m_textInputKind = kind;
    }

    public TextInputKind ActiveTextInputKind => m_textInputKind;

    public void SetTextInputArea(int x, int y, int width, int height, int caretX)
    {
        if (m_window.IsNull)
        {
            return;
        }

        SDL_Rect area = new SDL_Rect { x = x, y = y, w = width, h = height };
        SDL.SDL_SetTextInputArea(m_window, &area, caretX);
    }

    public void StopTextInput()
    {
        if (!m_window.IsNull && m_textInputActive)
        {
            SDL.SDL_StopTextInput(m_window);
            m_textInputActive = false;
        }
    }

    public bool IsTextInputActive => m_textInputActive;

    public void Show()
    {
        if (!m_window.IsNull)
        {
            SDL.SDL_ShowWindow(m_window);
        }
    }

    public void Raise()
    {
        if (!m_window.IsNull)
        {
            SDL.SDL_RaiseWindow(m_window);
        }
    }

    public void SetTitle(string title)
    {
        if (m_window.IsNull)
        {
            return;
        }

        // SDL takes a terminated string.
        using Utf8String owned = new Utf8String(title);
        SDL.SDL_SetWindowTitle(m_window, owned.Pointer);
    }

    public bool PresentPixels(ReadOnlySpan<byte> rgba, uint width, uint height)
    {
        if (m_window.IsNull || (rgba.Length < (int)width * (int)height * 4))
        {
            return false;
        }

        SDL_Surface* target = SDL.SDL_GetWindowSurface(m_window);
        if (target == null)
        {
            return false;
        }

        fixed (byte* pixels = rgba)
        {
            SDL_Surface* image = SDL.SDL_CreateSurfaceFrom((int)width, (int)height,
                SDL_PixelFormat.SDL_PIXELFORMAT_RGBA32, pixels, (int)width * 4);
            if (image == null)
            {
                return false;
            }

            // The window's surface may be larger than the image on a scaled display: scale to
            // fit.
            bool drawn = ((target->w == (int)width) && (target->h == (int)height))
                ? SDL.SDL_BlitSurface(image, null, target, null)
                : SDL.SDL_BlitSurfaceScaled(image, null, target, null,
                    SDL_ScaleMode.SDL_SCALEMODE_LINEAR);
            SDL.SDL_DestroySurface(image);
            return drawn && SDL.SDL_UpdateWindowSurface(m_window);
        }
    }

    public void SetIcon(ReadOnlySpan<WindowIconImage> images)
    {
        if (m_window.IsNull || images.IsEmpty || images[0].Rgba.IsEmpty)
        {
            return;
        }

        // The surfaces borrow the pixels; SDL copies them when it sets the icon, so each
        // one's memory is pinned only for as long as the surface exists.
        using MemoryHandle firstPin = images[0].Rgba.Pin();
        SDL_Surface* icon = SurfaceOf(images[0], firstPin);
        if (icon == null)
        {
            return;
        }

        for (int i = 1; i < images.Length; i++)
        {
            if (images[i].Rgba.IsEmpty)
            {
                continue;
            }

            using MemoryHandle pin = images[i].Rgba.Pin();
            SDL_Surface* larger = SurfaceOf(images[i], pin);
            if (larger != null)
            {
                // The icon holds its own reference.
                SDL.SDL_AddSurfaceAlternateImage(icon, larger);
                SDL.SDL_DestroySurface(larger);
            }
        }

        SDL.SDL_SetWindowIcon(m_window, icon);
        SDL.SDL_DestroySurface(icon);
    }

    private static SDL_Surface* SurfaceOf(WindowIconImage image, MemoryHandle pin) =>
        SDL.SDL_CreateSurfaceFrom((int)image.Width, (int)image.Height,
            SDL_PixelFormat.SDL_PIXELFORMAT_RGBA32, pin.Pointer, (int)image.Width * 4);

    /// Called by the pump when SDL reports a resize.
    public void OnResized(uint width, uint height)
    {
        m_width = width;
        m_height = height;
    }

    /// SDL's property names are `const string` here and its getters take a `byte*`, so each
    /// read marshals the name. Startup and rare paths only.
    internal static void* Property(uint props, string name)
    {
        using Utf8String owned = new Utf8String(name);
        return SDL.SDL_GetPointerProperty(props, owned.Pointer, null);
    }

    internal static long NumberProperty(uint props, string name)
    {
        using Utf8String owned = new Utf8String(name);
        return SDL.SDL_GetNumberProperty(props, owned.Pointer, 0);
    }

    /// The running video driver's name, or empty when there is none.
    internal static string VideoDriver() =>
        Marshal.PtrToStringUTF8((IntPtr)SDL.SDL_GetCurrentVideoDriver()) ?? string.Empty;
}
