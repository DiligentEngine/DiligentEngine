namespace Diligent.Shell.SDL3;

/// Key state, with the edges latched so a frame can ask what CHANGED rather than only what
/// is held.
///
/// Pressed and Released are the edges, and a control that fires on a press rather than on a
/// hold is the reason they exist. They are the edges the frame's events brought, cleared at
/// the START of the pump, so a key tapped down and up within one frame reads as both.
public sealed class SDL3Keyboard : IKeyboard
{
    private readonly ButtonLatch[] m_keys = new ButtonLatch[(int)KeyCode.Count];
    private KeyModifiers m_modifiers = KeyModifiers.None;

    public bool IsKeyDown(KeyCode key) => m_keys[Index(key)].Down;

    public bool IsKeyPressed(KeyCode key) => m_keys[Index(key)].Pressed;

    public bool IsKeyReleased(KeyCode key) => m_keys[Index(key)].Released;

    public KeyModifiers Modifiers => m_modifiers;

    public void SetKey(KeyCode key, bool down) => m_keys[Index(key)].Set(down);

    public void SetModifiers(KeyModifiers modifiers) => m_modifiers = modifiers;

    public void BeginFrame()
    {
        for (int i = 0; i < m_keys.Length; i++)
        {
            m_keys[i].BeginFrame();
        }
    }

    /// Anything out of range folds onto Unknown, which is slot zero and always up, rather
    /// than indexing past the array.
    private static int Index(KeyCode key)
    {
        int index = (int)key;
        return ((index >= 0) && (index < (int)KeyCode.Count)) ? index : 0;
    }
}
