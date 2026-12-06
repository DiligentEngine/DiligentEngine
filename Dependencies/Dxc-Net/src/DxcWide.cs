using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Dxc;

/// DXC's wide strings, whose width is the PLATFORM's and not always UTF-16.
///
/// dxcapi.h spells every string parameter LPCWSTR. On Windows that is a 16 bit unit, which is
/// what .NET means by UnmanagedType.LPWStr. On Linux DXC's own adapter header makes it
/// wchar_t, which is 32 bits, so a string marshalled as LPWStr would arrive as half a string
/// of interleaved nulls. The Beef binding said the same thing in the one place it converted
/// ("two bytes per unit on Windows and four on Linux, which is why this is not a cast").
///
/// So every LPCWSTR in this binding is an nint and goes through here, rather than carrying a
/// MarshalAs that is right on one platform only. The Windows path is measured by the suite;
/// the Linux width follows DXC's adapter header and the Beef binding, and is confirmed when
/// the Linux lane runs.
public static unsafe class DxcWide
{
    /// How wide one of DXC's characters is here.
    public static int CharSize => OperatingSystem.IsWindows() ? 2 : 4;

    /// Allocates an unmanaged copy of text in DXC's width, null terminated. The caller frees
    /// it with Free.
    public static nint Allocate(string? text)
    {
        if (text == null)
        {
            return 0;
        }

        if (CharSize == 2)
        {
            return Marshal.StringToCoTaskMemUni(text);
        }

        // UTF-32, one unit per rune, with the terminator.
        byte[] utf32 = Encoding.UTF32.GetBytes(text);
        nint block = Marshal.AllocCoTaskMem(utf32.Length + 4);
        Marshal.Copy(utf32, 0, block, utf32.Length);
        for (int i = 0; i < 4; i++)
        {
            Marshal.WriteByte(block, utf32.Length + i, 0);
        }

        return block;
    }

    public static void Free(nint block)
    {
        if (block != 0)
        {
            Marshal.FreeCoTaskMem(block);
        }
    }

    /// Reads one of DXC's wide strings, or null when the pointer is.
    public static string? Read(nint text)
    {
        if (text == 0)
        {
            return null;
        }

        if (CharSize == 2)
        {
            return Marshal.PtrToStringUni(text);
        }

        int units = 0;
        while (Marshal.ReadInt32(text, units * 4) != 0)
        {
            units++;
        }

        return Encoding.UTF32.GetString((byte*)text, units * 4);
    }
}
