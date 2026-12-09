using System;
using System.Runtime.CompilerServices;
using System.Text;

namespace Diligent.Shell.Web;

/// The fixed arrays html5.h's event structs embed, and the one thing needed to read a string out
/// of them.
///
/// THE BROWSER WRITES THESE STRUCTS and hands over a pointer, so every size here is html5.h's
/// own: EM_HTML5_SHORT_STRING_LEN_BYTES is 32, MEDIUM 64 and LONG 128, and the point arrays are
/// a literal 32 and 64. A size out of place reads the next field's bytes.
///
/// Declared here rather than taken from Core's Buffer32 of T: Core has no 64 or 128, and these
/// are emscripten's layout rather than a general container, so they belong beside the structs
/// that embed them. The pattern is the one Diligent.Render's passes use for their own inline
/// arrays.
internal static class EmscriptenLayout
{
    /// A NUL terminated UTF-8 string out of one of the fixed buffers above.
    ///
    /// The Beef built a `StringView` straight over the pointer, which costs nothing because a
    /// view is a pointer and a length. C# has to decode, so this is where a DOM `code` becomes a
    /// string; WebKeyMap then compares it. The buffer is not guaranteed to be terminated when
    /// the browser filled it completely, hence the bounded IndexOf rather than a scan.
    public static string ReadUtf8(ReadOnlySpan<byte> buffer)
    {
        int end = buffer.IndexOf((byte)0);
        ReadOnlySpan<byte> text = (end >= 0) ? buffer[..end] : buffer;
        return text.IsEmpty ? string.Empty : Encoding.UTF8.GetString(text);
    }
}

/// EM_HTML5_SHORT_STRING_LEN_BYTES.
[InlineArray(32)]
internal struct Utf8Short
{
    private byte m_element;
}

/// EM_HTML5_MEDIUM_STRING_LEN_BYTES.
[InlineArray(64)]
internal struct Utf8Medium
{
    private byte m_element;
}

/// EM_HTML5_LONG_STRING_LEN_BYTES.
[InlineArray(128)]
internal struct Utf8Long
{
    private byte m_element;
}

/// EmscriptenTouchEvent's `touches[32]`.
[InlineArray(32)]
internal struct TouchPointArray
{
    private EmscriptenTouchPoint m_element;
}

/// EmscriptenGamepadEvent's `axis[64]` and `analogButton[64]`.
[InlineArray(64)]
internal struct GamepadDoubleArray
{
    private double m_element;
}

/// EmscriptenGamepadEvent's `digitalButton[64]`, a C `bool` each, so one byte each.
[InlineArray(64)]
internal struct GamepadBoolArray
{
    private byte m_element;
}
