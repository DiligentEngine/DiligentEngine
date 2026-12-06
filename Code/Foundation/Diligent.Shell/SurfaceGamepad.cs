namespace Diligent.Shell;

/// The surface's view of one gamepad, gated by focus.
///
/// Gated the same way as the keyboard, and for the same reason: a pad drives whichever viewport
/// has focus rather than all of them at once. Rumble is NOT gated, since asking an unfocused pad
/// to stop rumbling has to work.
internal sealed class SurfaceGamepad : IGamepad
{
    private InputSurface? m_surface;
    private int m_index;

    public void Bind(InputSurface surface, int index)
    {
        m_surface = surface;
        m_index = index;
    }

    /// The raw device this stands for, or null when there is none at this index.
    public IGamepad? RawDevice => m_surface?.Raw.GetGamepad(m_index);

    public int Index => m_index;

    public string Name => RawDevice?.Name ?? string.Empty;

    public bool Connected => RawDevice?.Connected ?? false;

    public bool IsButtonDown(GamepadButton button)
    {
        IGamepad? raw = RawDevice;
        return Gated && raw is not null && raw.IsButtonDown(button);
    }

    public bool IsButtonPressed(GamepadButton button)
    {
        IGamepad? raw = RawDevice;
        return Gated && raw is not null && raw.IsButtonPressed(button);
    }

    public bool IsButtonReleased(GamepadButton button)
    {
        IGamepad? raw = RawDevice;
        return Gated && raw is not null && raw.IsButtonReleased(button);
    }

    public float Axis(GamepadAxis axis)
    {
        IGamepad? raw = RawDevice;
        return Gated && raw is not null ? raw.Axis(axis) : 0.0f;
    }

    public void SetRumble(float lowFrequency, float highFrequency, uint durationMs) =>
        RawDevice?.SetRumble(lowFrequency, highFrequency, durationMs);

    private bool Gated => m_surface is not null && m_surface.Focused;
}
