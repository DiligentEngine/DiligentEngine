using Diligent.Core;

namespace Diligent.Shell.Null;

/// A window with no operating system behind it.
///
/// Every property is recorded rather than applied, which is exactly what makes multi window logic
/// testable: create, move, resize and close all behave, and nothing needs a display.
public sealed class NullWindow : IWindow
{
    private readonly uint m_id;
    private uint m_width;
    private uint m_height;

    /// Pixels a window unit (SetPixelDensity).
    private float m_pixelDensity = 1.0f;

    private int m_x;
    private int m_y;
    private bool m_open = true;
    private bool m_minimized;
    private bool m_maximized;
    private bool m_surfaceGone;
    private bool m_hasSafeArea;
    private Rectangle m_safeArea;
    private bool m_textInput;
    private TextInputKind m_textInputKind = TextInputKind.Text;
    private TextInputArea m_textInputArea;
    private uint m_raised;
    private string m_title = string.Empty;

    public NullWindow(uint id, WindowSettings settings)
    {
        m_id = id;
        m_width = settings.Width;
        m_height = settings.Height;
        m_x = settings.Positioned ? settings.X : 0;
        m_y = settings.Positioned ? settings.Y : 0;
        m_title = settings.Title ?? string.Empty;
    }

    public uint Id => m_id;

    public uint Width => m_width;

    public uint Height => m_height;

    // As many pixels as window units, unless a test gives it a pixel density (a scaled display).
    public uint PixelWidth => (uint)((m_width * m_pixelDensity) + 0.5f);

    public uint PixelHeight => (uint)((m_height * m_pixelDensity) + 0.5f);

    public int X => m_x;

    public int Y => m_y;

    public float ContentScale => 1.0f;

    /// No window system. The handle stands for the window's surface, which a test takes away as a
    /// phone's platform does in the background (SetSurfaceGone).
    ///
    /// The Beef put a pointer to this object in it. The value is never dereferenced, only compared
    /// against null, so the id stands in: distinct per window and never zero, which is what the
    /// pointer was being used for.
    public NativeWindow Native => new NativeWindow
    {
        System = WindowSystem.Unknown,
        Display = 0,
        Window = m_surfaceGone ? 0 : (nint)m_id,
    };

    public Rectangle SafeArea =>
        m_hasSafeArea ? m_safeArea : new Rectangle(0.0f, 0.0f, PixelWidth, PixelHeight);

    public bool IsOpen => m_open;

    public bool IsMaximized => m_maximized;

    /// Recorded: there is no screen to fill.
    public void Maximize() => m_maximized = true;

    public bool IsMinimized => m_minimized;

    public bool IsTextInputActive => m_textInput;

    public TextInputKind ActiveTextInputKind => m_textInputKind;

    // ---- what a test drives, since there is no OS to drive it ----

    /// What SetTextInputArea was last told.
    public TextInputArea LastTextInputArea => m_textInputArea;

    /// What SetTitle was last told (the settings' title until then).
    public string Title => m_title;

    /// How many times Raise was called.
    public uint RaiseCount => m_raised;

    public void SetPixelDensity(float density) =>
        m_pixelDensity = (density > 0.0f) ? density : 1.0f;

    public void SetPosition(int x, int y)
    {
        m_x = x;
        m_y = y;
    }

    public void SetSize(uint width, uint height)
    {
        m_width = width;
        m_height = height;
    }

    /// A test takes the window's surface away, and gives it back.
    public void SetSurfaceGone(bool gone) => m_surfaceGone = gone;

    /// What a test says the system covers, as a phone's bars do: the safe area left, in pixels.
    public void SetSafeArea(Rectangle area)
    {
        m_safeArea = area;
        m_hasSafeArea = true;
    }

    public void Close() => m_open = false;

    /// Headless: just counted.
    public void Raise() => m_raised++;

    /// Headless: just recorded.
    public void SetTitle(string title) => m_title = title ?? string.Empty;

    public void StartTextInput(TextInputKind kind = TextInputKind.Text)
    {
        m_textInput = true;
        m_textInputKind = kind;
    }

    public void StopTextInput() => m_textInput = false;

    /// Headless: just recorded.
    public void SetTextInputArea(int x, int y, int width, int height, int caretX) =>
        m_textInputArea = new TextInputArea(x, y, width, height, caretX);

    public void Resize(uint width, uint height)
    {
        m_width = width;
        m_height = height;
    }

    public void SetMinimized(bool minimized) => m_minimized = minimized;

    /// The user restoring the window from maximized, or maximizing it.
    public void SetMaximized(bool maximized) => m_maximized = maximized;
}

/// Where text is being typed, as SetTextInputArea was told it.
///
/// The Beef held an unnamed tuple, `(int32 x, int32 y, int32 width, int32 height, int32 caretX)`.
/// A C# tuple would work the same way, but a named record spells the five out at every use.
public readonly record struct TextInputArea(int X, int Y, int Width, int Height, int CaretX);
