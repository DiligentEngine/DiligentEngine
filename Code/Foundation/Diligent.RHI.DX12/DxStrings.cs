using System;
using System.Text;
using Windows.Win32.Graphics.Direct3D;

namespace Diligent.RHI.DX12;

/// Reading D3D's own error text.
///
/// The Beef made a `StringView` straight over the blob's bytes, a Beef string being UTF-8
/// already. A C# string is UTF-16, so the bytes have to be decoded, and the length has to be
/// found rather than assumed: the compiler's blob counts its terminator and the serialiser's
/// does not.
internal static unsafe class DxStrings
{
    /// `length` bytes at `utf8`, decoded, stopping at the first terminator.
    ///
    /// The debug layer's message carries its own byte length, which may or may not count the
    /// terminator, so both are handled rather than assumed.
    public static string FromUtf8(byte* utf8, int length)
    {
        if ((utf8 == null) || (length <= 0))
        {
            return string.Empty;
        }

        ReadOnlySpan<byte> span = new ReadOnlySpan<byte>(utf8, length);
        int end = span.IndexOf((byte)0);
        if (end >= 0)
        {
            span = span[..end];
        }

        return Encoding.UTF8.GetString(span);
    }

    /// The blob's text, decoded as UTF-8 and stopping at the first terminator.
    public static string FromBlob(ID3DBlob* blob)
    {
        if (blob == null)
        {
            return string.Empty;
        }

        byte* bytes = (byte*)blob->GetBufferPointer();
        if (bytes == null)
        {
            return string.Empty;
        }

        int length = (int)blob->GetBufferSize();
        ReadOnlySpan<byte> span = new ReadOnlySpan<byte>(bytes, length);

        int end = span.IndexOf((byte)0);
        if (end >= 0)
        {
            span = span[..end];
        }

        return Encoding.UTF8.GetString(span);
    }
}
