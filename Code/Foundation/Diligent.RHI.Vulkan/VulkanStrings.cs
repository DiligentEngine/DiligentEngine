using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.RHI.Vulkan;

/// Marshalling for the two string shapes Vulkan uses, both of which Beef had for free.
///
/// Beef took a StringView over a structure's fixed char array in place, with no allocation and
/// no copy, and its list of string literals was already an array of pointers Vulkan could read.
/// Neither holds in C#: a `string` is UTF-16 and managed, so a name Vulkan is handed has to be
/// converted and pinned, and a fixed byte array has to be read to its terminator.
///
/// Both uses here are startup only (the instance's extension and layer lists, an adapter's name
/// and extension names), so a per name allocation is of no consequence. Nothing in the recording
/// path marshals a string.
internal static unsafe class VulkanStrings
{
    /// A fixed, NUL terminated byte array in a Vulkan structure as a string.
    ///
    /// Vulkan guarantees the terminator within the array, so the whole array is never read as the
    /// name: `deviceName` is 256 bytes holding perhaps twenty.
    public static string FromFixed(byte* text) =>
        (text == null) ? string.Empty : (Marshal.PtrToStringUTF8((IntPtr)text) ?? string.Empty);

    /// Holds a list of names as NUL terminated UTF-8, and the array of pointers Vulkan reads.
    ///
    /// Unmanaged, not pinned managed memory: the pointers go into a create info that the driver
    /// reads during the call, and unmanaged blocks cannot be moved out from under it by a
    /// collection that happens mid call.
    public sealed class Utf8List : IDisposable
    {
        private readonly List<IntPtr> m_strings = [];
        private IntPtr m_array;

        public int Count => m_strings.Count;

        public void Add(string text) => m_strings.Add(Marshal.StringToCoTaskMemUTF8(text));

        /// The `const char* const*` Vulkan wants, or null when nothing was added. Valid until
        /// Dispose, and invalidated by a later Add.
        public byte** Pointers()
        {
            if (m_strings.Count == 0)
            {
                return null;
            }

            if (m_array != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(m_array);
            }

            m_array = Marshal.AllocCoTaskMem(m_strings.Count * sizeof(IntPtr));
            IntPtr* slots = (IntPtr*)m_array;
            for (int i = 0; i < m_strings.Count; i++)
            {
                slots[i] = m_strings[i];
            }

            return (byte**)m_array;
        }

        public void Dispose()
        {
            foreach (IntPtr text in m_strings)
            {
                Marshal.FreeCoTaskMem(text);
            }

            m_strings.Clear();

            if (m_array != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(m_array);
                m_array = IntPtr.Zero;
            }
        }
    }

    /// One name as NUL terminated UTF-8, for the single string fields of a create info.
    public sealed class Utf8 : IDisposable
    {
        private IntPtr m_text;

        public Utf8(string text) => m_text = Marshal.StringToCoTaskMemUTF8(text);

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
}
