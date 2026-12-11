using System;
using System.Runtime.InteropServices;
using Diligent.Materials.Resource;
using Xunit;

namespace Diligent.Materials.Pipeline.Tests;

/// Reads and writes a source's packed uniform by name, for the tests.
///
/// The Beef cast into the list's buffer; here the bytes are a span over it and the value is read and
/// written through MemoryMarshal, which is the same bytes with their length checked.
internal static class MaterialSourceRead
{
    public static int Find(MaterialSource source, string name)
    {
        for (int i = 0; i < source.PropertyNames.Count; i++)
        {
            if (source.PropertyNames[i] == name)
            {
                return i;
            }
        }

        return -1;
    }

    public static T Read<T>(MaterialSource source, string name)
        where T : unmanaged
    {
        int index = Find(source, name);
        Assert.True(index >= 0);
        return At<T>(source, (int)source.PropertyOffsets[index]);
    }

    public static bool Write<T>(MaterialSource source, string name, T value)
        where T : unmanaged
    {
        int index = Find(source, name);
        if (index < 0)
        {
            return false;
        }

        Span<byte> bytes = CollectionsMarshal.AsSpan(source.UniformDefaults);
        MemoryMarshal.Write(bytes[(int)source.PropertyOffsets[index]..], in value);
        return true;
    }

    /// The value packed at `offset`, whatever property it belongs to.
    public static T At<T>(MaterialSource source, int offset)
        where T : unmanaged
    {
        ReadOnlySpan<byte> bytes = CollectionsMarshal.AsSpan(source.UniformDefaults);
        return MemoryMarshal.Read<T>(bytes[offset..]);
    }
}
