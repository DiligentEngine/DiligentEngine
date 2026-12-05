using System.Runtime.CompilerServices;

namespace Diligent.Core.Logging;

/// One retained log line.
///
/// Fixed-capacity text, so retaining messages costs no allocation per record and a long line is
/// truncated rather than growing the buffer.
///
/// The Beef's capacity was 256 of its `char8`, which are UTF-8 bytes; these are C# chars, so a
/// record holds 256 CHARACTERS and is 520 bytes rather than 264. Truncation can cut a surrogate
/// pair in half where the Beef's cut a multi-byte sequence in half, which is the same class of
/// thing and shows the same way: one replacement character at the end of a line that was already
/// too long to read.
///
/// The Beef deliberately offered no property returning a view of the message, because a record is
/// a value and a view into one would point into whatever copy the caller happened to be holding.
/// <see cref="RingLogger.GetMessage"/> hands one out anyway, because C# can take it from the
/// list's own storage rather than from a copy.
public struct LogRecord
{
    public const int MessageCapacity = 256;

    public LogLevel Level;

    /// Characters used in Message, never more than <see cref="MessageCapacity"/>.
    public int Length;

    public MessageText Message;

    /// The Beef wrote `char8[MessageCapacity]`, which is inline storage; `[InlineArray]` is what
    /// C# has for that, and it converts straight to a span.
    [InlineArray(MessageCapacity)]
    public struct MessageText
    {
        private char m_element0;
    }
}
