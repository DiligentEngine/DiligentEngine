using System;

namespace Diligent.Shell.Web;

/// The keyboard, as a fold over the frame's DOM key events.
///
/// Each key is a ButtonLatch: pressed and released are the edges the frame's events brought, so a
/// key pressed and released within one frame reads as both, as the SDL3 shell's do.
internal sealed class WebKeyboard : IKeyboard
{
    private const int Count = (int)KeyCode.Count;

    private readonly ButtonLatch[] m_keys = new ButtonLatch[Count];

    private KeyModifiers m_modifiers;

    public KeyModifiers Modifiers => m_modifiers;

    public bool IsKeyDown(KeyCode key) => m_keys[Index(key)].Down;

    public bool IsKeyPressed(KeyCode key) => m_keys[Index(key)].Pressed;

    public bool IsKeyReleased(KeyCode key) => m_keys[Index(key)].Released;

    public void SetKey(KeyCode key, bool down) => m_keys[Index(key)].Set(down);

    public void SetModifiers(KeyModifiers modifiers) => m_modifiers = modifiers;

    public void BeginFrame()
    {
        Span<ButtonLatch> keys = m_keys;
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i].BeginFrame();
        }
    }

    /// Every key released, for a focus loss: the browser stops delivering keyup once the page
    /// loses focus, so a key held across an alt-tab would otherwise stay down forever.
    public void ReleaseAll()
    {
        Span<ButtonLatch> keys = m_keys;
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i].Set(false);
        }

        m_modifiers = KeyModifiers.None;
    }

    private static int Index(KeyCode key)
    {
        int raw = (int)key;
        return ((raw >= 0) && (raw < Count)) ? raw : 0;
    }
}
