using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Dxc;

/// A command line as DXC wants it: an array of pointers to wide strings, all alive at once.
///
/// The Beef did this inside its Compile wrapper with a scoped conversion per argument. Here
/// it is a disposable of its own, because a pinned managed string array cannot be handed out
/// as char** without staying pinned for the whole call and C# has no scope that spans it.
/// Unmanaged blocks, freed together, each in DXC's own character width.
public sealed unsafe class DxcArguments : IDisposable
{
    private nint[]? m_pointers;

    private nint m_array;

    public DxcArguments(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        m_pointers = new nint[arguments.Count];
        for (int i = 0; i < arguments.Count; i++)
        {
            m_pointers[i] = DxcWide.Allocate(arguments[i]);
        }

        // The array itself is unmanaged too: DXC is handed a char** that has to stay put for
        // the length of the call, and a GC that moved the array under it would be a crash
        // nothing could explain.
        m_array = Marshal.AllocCoTaskMem(sizeof(nint) * Math.Max(arguments.Count, 1));
        for (int i = 0; i < arguments.Count; i++)
        {
            ((nint*)m_array)[i] = m_pointers[i];
        }

        Count = (uint)arguments.Count;
    }

    /// The char** to hand to Compile.
    public nint Pointer => m_array;

    /// How many arguments it holds.
    public uint Count { get; }

    public void Dispose()
    {
        if (m_pointers != null)
        {
            foreach (nint pointer in m_pointers)
            {
                DxcWide.Free(pointer);
            }

            m_pointers = null;
        }

        if (m_array != 0)
        {
            Marshal.FreeCoTaskMem(m_array);
            m_array = 0;
        }
    }
}
