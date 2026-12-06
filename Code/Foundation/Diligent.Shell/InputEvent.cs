using System;
using System.Runtime.CompilerServices;

namespace Diligent.Shell;

/// One input state change, tagged with the window it came from.
///
/// The event stream is the SOURCE OF TRUTH: the polled device snapshots are a fold over a frame's
/// events. That is what keeps polling and event handling from disagreeing, which they do the
/// moment each is maintained separately.
///
/// One struct for every kind rather than a variant per kind, because a backend queues these by
/// the thousand and the fields are read by whoever knows the kind.
public struct InputEvent
{
    public InputEventKind Kind;

    /// The source window, or 0 for unknown or global.
    public uint Window;

    public KeyCode Key;

    /// A key's, or for a mouse event those held (a Shift+click, a Ctrl+wheel).
    public KeyModifiers Modifiers;

    public MouseButton Button;
    public GamepadButton PadButton;
    public GamepadAxis PadAxis;

    /// The gamepad's device index.
    public int Gamepad;

    /// Window space position for a move or a touch, or the wheel delta.
    public float X;
    public float Y;

    /// Relative movement, for a move.
    public float DX;
    public float DY;

    /// An axis value, or a touch pressure.
    public float Value;

    public ulong TouchId;

    /// UTF-8, null terminated and in whole characters, for TextInput and TextEditing.
    ///
    /// BYTES, as the Beef's `char8[64]` was, and not a string: this arrives from a platform as
    /// UTF-8 and the event is copied by the thousand, where a string would allocate per keystroke.
    /// An inline array is C#'s counterpart of a fixed buffer in a struct.
    public EventText Text;

    /// TextEditing: the caret within the composition, in characters.
    public int EditCursor;

    /// TextEditing: the characters selected from the caret, nought for none.
    public int EditLength;

    /// Copies null terminated UTF-8 into an event's text, as much as fits in whole characters.
    public static void CopyEventText(ref EventText outText, ReadOnlySpan<byte> source)
    {
        Span<byte> destination = outText;
        int n = 0;

        if (!source.IsEmpty)
        {
            while (n + 1 < destination.Length && n < source.Length && source[n] != 0)
            {
                n++;
            }

            // Back off a character the buffer would cut in two.
            if (n < source.Length && source[n] != 0)
            {
                while (n > 0 && (source[n] & 0xC0) == 0x80)
                {
                    n--;
                }
            }

            source[..n].CopyTo(destination);
        }

        destination[n] = 0;
    }
}

/// The 64 UTF-8 bytes an InputEvent carries its text in.
[InlineArray(Length)]
public struct EventText
{
    public const int Length = 64;

    private byte m_element;
}
