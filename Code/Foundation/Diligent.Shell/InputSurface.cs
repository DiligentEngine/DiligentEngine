using Diligent.Core;

namespace Diligent.Shell;

/// A rectangular slice of a window that presents the SAME device interfaces as the shell,
/// transformed into its own content space and gated by hover and focus.
///
/// Drop-in by design: anything written against IMouse works unchanged when handed a surface's
/// mouse. That is what lets a camera controller run in a full window game and in an editor
/// viewport without knowing which it is in.
///
/// The gate is not decided here. An InputRouter owns hover, focus and capture across every
/// surface and pushes each one's answer once a frame, because deciding it per surface is how two
/// viewports end up both thinking they are hovered.
public sealed class InputSurface
{
    /// Matches the number of gamepads a shell reports.
    public const int MaxGamepads = 8;

    private readonly IInputManager m_raw;
    private readonly SurfaceMouse m_mouse;
    private readonly SurfaceKeyboard m_keyboard;
    private readonly SurfaceTouch m_touch;
    private readonly SurfaceGamepad[] m_gamepads = new SurfaceGamepad[MaxGamepads];

    private uint m_window;
    private ContentFit m_fit;
    private Float2 m_windowSize;

    private bool m_hovered;
    private bool m_focused;
    private bool m_captured;
    private Float2 m_contentMouse;
    private Float2 m_contentDelta;
    private bool m_wantsLock;

    /// HoldsRelativeMode.
    private bool m_holdsRelative;

    public InputSurface(IInputManager raw, uint window, ContentFit fit)
    {
        m_raw = raw;
        m_window = window;
        m_fit = fit;

        m_mouse = new SurfaceMouse(this);
        m_keyboard = new SurfaceKeyboard(this);
        m_touch = new SurfaceTouch(this);

        for (int i = 0; i < MaxGamepads; i++)
        {
            m_gamepads[i] = new SurfaceGamepad();
            m_gamepads[i].Bind(this, i);
        }
    }

    // ---- configuration ----

    public ContentFit Fit
    {
        get => m_fit;
        set => m_fit = value;
    }

    public void SetFit(ContentFit fit) => m_fit = fit;

    public void SetRegion(Rectangle region) => m_fit.Region = region;

    public void SetContentSize(Float2 size) => m_fit.ContentSize = size;

    public void SetFitMode(FitMode mode) => m_fit.Mode = mode;

    /// The content presented turned (a landscape game on a portrait screen): the pointer and
    /// fingers turn back with it.
    public void SetRotation(ContentRotation rotation) => m_fit.Rotation = rotation;

    public void SetWindowSize(Float2 size) => m_windowSize = size;

    public Float2 WindowSize => m_windowSize;

    /// Re-targets the surface at a different window, for a panel undocked into a floating one.
    /// The router hover tests by window id, so this is what follows it across.
    public void SetWindow(uint window) => m_window = window;

    public uint Window => m_window;

    // ---- gate state, read by anyone, written by the router ----

    public bool Hovered => m_hovered;

    public bool Focused => m_focused;

    public bool Captured => m_captured;

    /// Hovered OR captured. The mouse stays live through a drag that leaves the rect, because the
    /// press pinned it here.
    public bool MouseActive => m_hovered || m_captured;

    // ---- pointer lock, asked by the surface's user and granted by the router ----

    /// Asks for the pointer locked (hidden, held in place, only its movement read) while this
    /// surface holds a press: a camera's look or orbit, which would otherwise stop at the screen's
    /// edge. The router grants it only to the surface its pointer is pinned to, and takes it back
    /// when the press ends, the ask is withdrawn or the surface goes.
    public void SetPointerLock(bool wanted) => m_wantsLock = wanted;

    public bool WantsPointerLock => m_wantsLock;

    /// Whether this surface's own mouse turned relative mode on (a game's mouse look, through
    /// Mouse.SetRelativeMode). While it holds it the router gives this surface the mouse wherever
    /// the hidden pointer drifts, so its movement never stops at the surface's edge.
    public bool HoldsRelativeMode => m_holdsRelative;

    public void SetHoldsRelativeMode(bool holds) => m_holdsRelative = holds;

    public Float2 ContentMouse => m_contentMouse;

    public Float2 ContentDelta => m_contentDelta;

    // ---- the transformed, gated devices ----

    public IMouse Mouse => m_mouse;

    public IKeyboard Keyboard => m_keyboard;

    public ITouch Touch => m_touch;

    public IGamepad? Gamepad(int index) =>
        index >= 0 && index < MaxGamepads ? m_gamepads[index] : null;

    public IInputManager Raw => m_raw;

    /// Called by the router once a frame with this surface's resolved gate.
    public void ApplyGate(bool hovered, bool focused, bool captured, Float2 contentMouse,
        Float2 contentDelta)
    {
        m_hovered = hovered;
        m_focused = focused;
        m_captured = captured;
        m_contentMouse = contentMouse;
        m_contentDelta = contentDelta;
    }
}
