using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Diligent.Shell.Web;

/// The web shell's window IS an HTML canvas.
///
/// Its size comes from the live element rather than from anything this holds, because CSS can
/// resize a canvas at any moment with no event to listen for, so QuerySize re-polls it every
/// frame and the manager turns a change into a Resized event.
///
/// Native hands back the canvas CSS SELECTOR, which is what the WebGPU backend turns into a
/// surface through WGPUEmscriptenSurfaceSourceCanvasHTMLSelector. The Beef stored a `String` and
/// handed out its `CStr()`; a managed string has no stable address here, so the selector is
/// copied ONCE into unmanaged memory and that pointer is what every caller gets. It has to
/// outlive the call: the backend keeps it, and so does the mouse for its pointer lock.
internal sealed unsafe class WebWindow : IWindow, IDisposable
{
    private readonly uint m_id;
    private readonly string m_selector;

    /// The selector as NUL terminated UTF-8, owned by this window.
    private byte* m_selectorUtf8;

    private uint m_width;
    private uint m_height;
    private bool m_open = true;
    private bool m_textInput;
    private TextInputKind m_textInputKind = TextInputKind.Text;

    public WebWindow(uint id, string selector, WindowSettings settings)
    {
        m_id = id;
        m_selector = selector;
        m_selectorUtf8 = AllocateUtf8(selector);
        m_width = settings.Width;
        m_height = settings.Height;

        // Seed from the live canvas where it is already sized.
        _ = QuerySize();
    }

    public uint Id => m_id;

    public uint Width => m_width;

    public uint Height => m_height;

    /// A canvas has no screen position: it sits where the page puts it.
    public int X => 0;

    public int Y => 0;

    /// The browser's device pixel ratio, which is what a canvas has instead of a monitor scale.
    public float ContentScale
    {
        get
        {
            if (!OperatingSystem.IsBrowser())
            {
                return 1.0f;
            }

            double ratio = EmscriptenHtml5.GetDevicePixelRatio();
            return (ratio > 0.0) ? (float)ratio : 1.0f;
        }
    }

    /// The RHI reads Window as the canvas CSS selector. See NativeWindow, which documents Web as
    /// exactly that.
    public NativeWindow Native => new NativeWindow
    {
        System = WindowSystem.Web,
        Display = 0,
        Window = (nint)m_selectorUtf8,
    };

    public bool IsOpen => m_open;

    /// A canvas is never minimised; a hidden page stops painting instead, which the frame
    /// callback sees as simply not being called.
    public bool IsMaximized => false;

    /// The page sizes the canvas.
    public void Maximize()
    {
    }

    public bool IsMinimized => false;

    public bool IsTextInputActive => m_textInput;

    public TextInputKind ActiveTextInputKind => m_textInputKind;

    public string Selector => m_selector;

    /// The pinned selector, for the mouse's pointer lock and anything else that needs the same
    /// pointer the backend got.
    public byte* SelectorUtf8 => m_selectorUtf8;

    public void SetPosition(int x, int y)
    {
    }

    public void SetSize(uint width, uint height)
    {
        m_width = width;
        m_height = height;
        if (OperatingSystem.IsBrowser())
        {
            _ = EmscriptenHtml5.SetCanvasElementSize(m_selectorUtf8, (int)width, (int)height);
        }
    }

    public void Close() => m_open = false;

    /// The page's one canvas: nothing to bring forward.
    public void Raise()
    {
    }

    /// The page's title is the page's, not the canvas's.
    public void SetTitle(string title)
    {
    }

    public void StartTextInput(TextInputKind kind = TextInputKind.Text)
    {
        m_textInput = true;
        m_textInputKind = kind;
    }

    public void StopTextInput() => m_textInput = false;

    /// Re-polls the live canvas. True when the size MOVED, which is what makes the manager emit a
    /// Resized event; the browser has no resize queue to drain.
    public bool QuerySize()
    {
        if (!OperatingSystem.IsBrowser())
        {
            return false;
        }

        int width = 0;
        int height = 0;
        if (EmscriptenHtml5.GetCanvasElementSize(m_selectorUtf8, &width, &height)
            != EmscriptenResult.Success)
        {
            return false;
        }

        if ((width <= 0) || (height <= 0))
        {
            return false;
        }

        uint newWidth = (uint)width;
        uint newHeight = (uint)height;
        if ((newWidth == m_width) && (newHeight == m_height))
        {
            return false;
        }

        m_width = newWidth;
        m_height = newHeight;
        return true;
    }

    public void Dispose()
    {
        if (m_selectorUtf8 != null)
        {
            NativeMemory.Free(m_selectorUtf8);
            m_selectorUtf8 = null;
        }
    }

    private static byte* AllocateUtf8(string text)
    {
        int length = Encoding.UTF8.GetByteCount(text);
        byte* buffer = (byte*)NativeMemory.Alloc((nuint)length + 1);
        Encoding.UTF8.GetBytes(text, new Span<byte>(buffer, length));
        buffer[length] = 0;
        return buffer;
    }
}
