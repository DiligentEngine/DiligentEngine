using System;
using System.Runtime.InteropServices;

namespace Diligent.Shell.SDL3;

/// One NUL terminated UTF-8 string, owned for as long as SDL needs it.
///
/// Beef handed SDL a `String`'s `CStr()` and every string literal was already a `char8*`. A
/// C# string is UTF-16 and managed, so anything SDL reads has to be converted and held at a
/// fixed address. Every use here is startup or a rare path (a title, a property name, a URL),
/// never per frame.
internal sealed unsafe class Utf8String : IDisposable
{
    private IntPtr m_text;

    public Utf8String(string? text) =>
        m_text = (text == null) ? IntPtr.Zero : Marshal.StringToCoTaskMemUTF8(text);

    public byte* Pointer => (byte*)m_text;

    public void Dispose()
    {
        if (m_text != IntPtr.Zero)
        {
            Marshal.FreeCoTaskMem(m_text);
            m_text = IntPtr.Zero;
        }
    }
}
