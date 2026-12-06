namespace Diligent.Shell;

/// The surface's keyboard: the raw one gated by focus.
///
/// An unfocused surface reads every key as up and no modifiers, so two viewports cannot both act
/// on the same keystroke.
internal sealed class SurfaceKeyboard : IKeyboard
{
    private readonly InputSurface m_surface;

    public SurfaceKeyboard(InputSurface surface) => m_surface = surface;

    public bool IsKeyDown(KeyCode key) =>
        m_surface.Focused && m_surface.Raw.Keyboard.IsKeyDown(key);

    public bool IsKeyPressed(KeyCode key) =>
        m_surface.Focused && m_surface.Raw.Keyboard.IsKeyPressed(key);

    public bool IsKeyReleased(KeyCode key) =>
        m_surface.Focused && m_surface.Raw.Keyboard.IsKeyReleased(key);

    public KeyModifiers Modifiers =>
        m_surface.Focused ? m_surface.Raw.Keyboard.Modifiers : KeyModifiers.None;
}
