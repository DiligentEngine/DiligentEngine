using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Models;

namespace Diligent.ModelImporter;

/// Reading one vertex's components out of a loader's interleaved bytes.
///
/// BY SEMANTIC rather than by a fixed layout, so whatever a loader chose to emit works. An absent
/// element yields the default, which is what lets a mesh with only positions and normals convert
/// without special cases.
///
/// The Beef returned a pointer INTO the layout and read through it; here an element is a nullable
/// copy of the struct, since a span's element cannot be referenced beyond the call.
internal static class ModelVertexRead
{
    public static VertexElement? FindElement(ReadOnlySpan<VertexElement> elements,
        VertexSemantic semantic)
    {
        for (int i = 0; i < elements.Length; i++)
        {
            if (elements[i].Semantic == semantic)
            {
                return elements[i];
            }
        }

        return null;
    }

    public static Float3 ReadVec3(ReadOnlySpan<byte> vertex, VertexElement? element,
        Float3 fallback) => Read(vertex, element, fallback);

    public static Float2 ReadVec2(ReadOnlySpan<byte> vertex, VertexElement? element,
        Float2 fallback) => Read(vertex, element, fallback);

    public static Float4 ReadVec4(ReadOnlySpan<byte> vertex, VertexElement? element,
        Float4 fallback) => Read(vertex, element, fallback);

    public static uint ReadU32(ReadOnlySpan<byte> vertex, VertexElement? element, uint fallback)
        => Read(vertex, element, fallback);

    /// The four joint indices as the skinning stream holds them: the Beef's MemCpy of a
    /// `uint16[4]`, which is one read of the inline array here.
    public static Buffer4<ushort> ReadJoints(ReadOnlySpan<byte> vertex, VertexElement? element)
        => Read<Buffer4<ushort>>(vertex, element, default);

    /// The Beef had one of these per type, each a MemCpy of that type's size; one generic method
    /// says the same thing once.
    private static T Read<T>(ReadOnlySpan<byte> vertex, VertexElement? element, T fallback)
        where T : unmanaged
    {
        if (element == null)
        {
            return fallback;
        }

        int offset = element.Value.Offset;
        if ((offset < 0) || ((offset + Unsafe.SizeOf<T>()) > vertex.Length))
        {
            return fallback;
        }

        return MemoryMarshal.Read<T>(vertex[offset..]);
    }
}
