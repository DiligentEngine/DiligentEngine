using System;
using System.Buffers;
using System.Text;
using FileMode = Diligent.Core.IO.FileMode;
using FileStream = Diligent.Core.IO.FileStream;

namespace Diligent.Core.Logging;

/// Appends lines to a file.
///
/// On Core's own IO, which the Beef said was the one thing here that would change when it landed:
/// its corlib FileStream opened OpenOrCreate for writing and seeked to the end, which is what
/// <see cref="FileMode.Append"/> is.
///
/// DISPOSE IT. The Beef closed the file from its destructor.
public sealed class FileLogger : BaseLogger, IDisposable
{
    /// How long a line can be before its scratch buffers are rented rather than taken from the
    /// stack.
    private const int StackChars = 512;

    private readonly FileStream m_file;

    public FileLogger(
        string path,
        LogLevel minimumLogLevel,
        string name,
        ILogFormatter? formatter = null)
        : base(minimumLogLevel, name, formatter)
    {
        m_file = new FileStream(path, FileMode.Append);
    }

    /// False when the path could not be opened. The logger then discards quietly rather than
    /// failing the caller, since a log that cannot write is not the caller's error to handle
    /// mid-frame.
    public bool IsOpen => m_file.IsValid;

    public void Dispose() => m_file.Dispose();

    protected override void WriteFormatted(LogLevel logLevel, StringBuilder line)
    {
        if (!m_file.IsValid)
        {
            return;
        }

        // A file holds bytes and a C# line holds chars, so this one encodes on the way out where
        // the Beef's string was already UTF-8 and went out as it stood.
        char[]? rentedChars = line.Length > StackChars ? ArrayPool<char>.Shared.Rent(line.Length) : null;
        try
        {
            Span<char> chars = rentedChars is null ? stackalloc char[StackChars] : rentedChars;
            line.CopyTo(0, chars, line.Length);
            ReadOnlySpan<char> text = chars[..line.Length];

            int most = Encoding.UTF8.GetMaxByteCount(text.Length) + 1;
            byte[]? rentedBytes = most > StackChars ? ArrayPool<byte>.Shared.Rent(most) : null;
            try
            {
                Span<byte> bytes = rentedBytes is null ? stackalloc byte[StackChars] : rentedBytes;
                int written = Encoding.UTF8.GetBytes(text, bytes);
                bytes[written++] = (byte)'\n';
                _ = m_file.Write(bytes[..written]);
            }
            finally
            {
                if (rentedBytes is not null)
                {
                    ArrayPool<byte>.Shared.Return(rentedBytes);
                }
            }
        }
        finally
        {
            if (rentedChars is not null)
            {
                ArrayPool<char>.Shared.Return(rentedChars);
            }
        }
    }
}
