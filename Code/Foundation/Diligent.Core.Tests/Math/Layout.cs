using System;
using System.Runtime.CompilerServices;

namespace Diligent.Core.Tests;

/// Field offsets, for the layout cases the Beef checked with offsetof inside Compiler.Assert.
///
/// Beef evaluated those at BUILD time, so a layout change on a type that reaches a GPU buffer or
/// a file format stopped the build. C# has no comptime assert, so the same facts are checked at
/// run time with the rest of the suite.
///
/// Unsafe.ByteOffset rather than Marshal.OffsetOf: it asks the question of the actual value, with
/// no field name string and nothing for the trimmer to lose, and it works on a type whose layout
/// the runtime chose as well as on a sequential one.
internal static class Layout
{
    public static int OffsetOf<T>(ref T value, ref float field)
        where T : struct =>
        (int)Unsafe.ByteOffset(
            ref Unsafe.As<T, byte>(ref value),
            ref Unsafe.As<float, byte>(ref field));
}
