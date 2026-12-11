using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.ModelImporter.Tests;

/// Writing a vertex stream a byte at a time.
///
/// A model mesh's layout is DECLARED by its vertex elements rather than by a struct, and what these
/// cases exercise is a converter reading that declaration, so the fixtures write the bytes the
/// elements describe instead of borrowing a struct that already agrees with them.
internal static class VertexBytes
{
    public static void Append(List<byte> bytes, float value)
    {
        Span<byte> raw = stackalloc byte[sizeof(float)];
        MemoryMarshal.Write(raw, in value);
        bytes.AddRange(raw);
    }

    public static void Append(List<byte> bytes, Float2 value)
    {
        Append(bytes, value.X);
        Append(bytes, value.Y);
    }

    public static void Append(List<byte> bytes, Float3 value)
    {
        Append(bytes, value.X);
        Append(bytes, value.Y);
        Append(bytes, value.Z);
    }

    public static void Append(List<byte> bytes, Float4 value)
    {
        Append(bytes, value.X);
        Append(bytes, value.Y);
        Append(bytes, value.Z);
        Append(bytes, value.W);
    }

    public static void AppendJoints(List<byte> bytes, ushort j0, ushort j1 = 0, ushort j2 = 0,
        ushort j3 = 0)
    {
        ReadOnlySpan<ushort> joints = [j0, j1, j2, j3];
        foreach (ushort joint in joints)
        {
            bytes.Add((byte)(joint & 0xFF));
            bytes.Add((byte)(joint >> 8));
        }
    }
}
