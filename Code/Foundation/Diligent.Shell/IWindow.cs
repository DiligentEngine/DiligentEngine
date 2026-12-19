using System;
using Diligent.Core;

namespace Diligent.Shell;

public interface IWindow
{
    /// Stable within a shell run, and never 0, which is what lets 0 mean "no window".
    uint Id { get; }

    uint Width { get; }

    uint Height { get; }

    /// What the window draws into, in pixels: Width and Height are in the OS's window units,
    /// which on a scaled display (Windows at 175%, a Retina screen) are fewer than its pixels. A
    /// swapchain is made at this size, and a GUI lays out to it; the pointer arrives in window
    /// units and is scaled by the ratio of the two. As many as its units unless the window says
    /// otherwise.
    uint PixelWidth => Width;

    uint PixelHeight => Height;

    /// The part of the window nothing of the system covers (a phone's status and navigation bars,
    /// its camera's cutout), in the window's pixels: the whole window where nothing does, as on a
    /// desktop. A game keeps what must be seen and touched inside it.
    Rectangle SafeArea => new Rectangle(0.0f, 0.0f, PixelWidth, PixelHeight);

    /// Screen space top left, in the same frame the OS uses. Multi window code reads and writes
    /// this to place a floating window relative to another.
    int X { get; }

    int Y { get; }

    void SetPosition(int x, int y);

    void SetSize(uint width, uint height);

    /// Logical to physical scale, 1.0 at 100 percent. A view seeds its own scale from this so an
    /// interface lays out at the right size on a high density display.
    float ContentScale { get; }

    NativeWindow Native { get; }

    bool IsOpen { get; }

    /// Whether the window fills its screen's usable room, as the system's maximize leaves it.
    bool IsMaximized { get; }

    /// Maximizes the window; one created hidden comes up maximized when it shows. A window the
    /// system sizes (the web's canvas, a phone's activity) is left as it is.
    void Maximize();

    /// Renderers skip a minimized window. A resize is noticed by polling the size rather than by
    /// an event, so there is one way to learn it.
    bool IsMinimized { get; }

    void Close();

    /// Text input and composition. A platform only emits text events for a window while this is
    /// on, so an interface turns it on when an editable control takes focus. Off by default.
    /// Started again with another kind while on, it switches to that kind.
    void StartTextInput(TextInputKind kind = TextInputKind.Text);

    void StopTextInput();

    bool IsTextInputActive { get; }

    /// The kind text input was last started with.
    TextInputKind ActiveTextInputKind { get; }

    /// Where the text being typed is, in window coordinates, and the caret's x within it: an IME
    /// places its candidate list beside it. A backend without IMEs ignores it.
    void SetTextInputArea(int x, int y, int width, int height, int caretX)
    {
    }

    /// The window's icon (its title bar, the taskbar, the window switcher): the first image at
    /// the normal scale, any others the same icon for larger display scales. The images are
    /// copied. A backend with no window icon ignores it.
    void SetIcon(ReadOnlySpan<WindowIconImage> images)
    {
    }

    /// Shows a window created hidden (WindowSettings.Hidden). Nothing when shown already.
    void Show()
    {
    }

    /// Its title bar's text from now on (a floating panel's window follows the panels it holds).
    void SetTitle(string title);

    /// Brings the window in front of the others and asks for the keyboard: a floating panel's
    /// window gone behind the main one, come back. A system may only flag it for attention
    /// (Wayland gives the keyboard away only on the user's own action).
    void Raise();

    /// Puts an image on a software window (WindowSettings.SoftwareSurface): tightly packed 8 bit
    /// RGBA rows, width x height, scaled to the window when the sizes differ. False when the
    /// backend has no software windows or the window is not one.
    bool PresentPixels(ReadOnlySpan<byte> rgba, uint width, uint height) => false;
}
