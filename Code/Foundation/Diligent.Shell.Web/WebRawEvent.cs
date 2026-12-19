namespace Diligent.Shell.Web;

/// One browser event, as captured by an HTML5 callback and held until the next Update.
///
/// The queue exists because the browser fires these whenever it likes, INCLUDING between frames.
/// Applying them as they arrive would move the mouse and flip keys part way through a frame that
/// had already read them, so a frame would see two different states. Queuing makes the frame's
/// input a snapshot taken at one instant, which is what pressed and released edges are computed
/// against.
internal struct WebRawEvent
{
    public Kind Type;
    public KeyCode Key;
    public KeyModifiers Modifiers;
    public MouseButton Button;
    public bool Down;
    public float X;
    public float Y;
    public float DX;
    public float DY;
    public float ScrollX;
    public float ScrollY;
    public ulong TouchId;
    public TouchPhase Phase;

    /// Text: the character a key produced, UTF-8 and null terminated.
    public EventText Text;

    public enum Kind : byte
    {
        Key,
        MouseMove,
        MouseButton,
        Wheel,
        Touch,

        /// Focus or visibility lost: every held key, button and finger lets go.
        ReleaseAll,

        /// A key press produced a character while the window takes text.
        Text,
    }

    /// Which end of a touch this is: a start, a move, or an end or cancel.
    public enum TouchPhase : byte
    {
        Start,
        Move,
        End,
    }
}
