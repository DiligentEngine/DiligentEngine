using System;
using System.Runtime.InteropServices;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// Marshalling for the one string shape WebGPU uses, which Beef had for free.
///
/// Beef's `StringView` was already UTF-8 bytes, so `ToWgpuStringView(desc.Label)` handed the
/// string's own storage straight to WebGPU with no allocation and no copy. A C# `string` is
/// UTF-16 and managed, so a label has to be converted and held still for the length of the
/// call.
///
/// WebGPU reads a label during the call and does not keep it, so the holder only has to
/// outlive the one call it is passed to. Every use is a creation, never a recording step, so a
/// per label allocation is of no consequence; the counterpart of Vulkan's VulkanStrings.
public static unsafe class WebGpuStrings
{
    /// A label as WebGPU wants it, for the lifetime of the holder.
    ///
    /// A null or empty label becomes the EMPTY view rather than a pointer to nothing: WebGPU
    /// reads `length` first, so a null data pointer with a zero length is what "no label"
    /// means, and that is what Beef's empty StringView gave.
    public sealed class Label : IDisposable
    {
        private IntPtr m_text;
        private readonly int m_length;

        public Label(string? text)
        {
            if (string.IsNullOrEmpty(text))
            {
                m_text = IntPtr.Zero;
                m_length = 0;
                return;
            }

            m_text = Marshal.StringToCoTaskMemUTF8(text);

            // The BYTE length, not the character count: a label with anything above ASCII in
            // it encodes to more bytes than it has characters, and WebGPU reads bytes.
            m_length = System.Text.Encoding.UTF8.GetByteCount(text);
        }

        /// The view to pass. Valid until Dispose.
        public WGPUStringView View =>
            WebGpuConversions.ToWgpuStringView((byte*)m_text, m_length);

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
