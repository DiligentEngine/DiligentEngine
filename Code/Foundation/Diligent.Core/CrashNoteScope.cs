using System;
using System.IO;
using System.Threading;

namespace Diligent.Core;

/// Names what this thread is doing while the scope lives, so a crash report prints it beside the
/// backtrace ("In: Orb.onUpdate on 'orb'"), and restores what was named before as it goes, so
/// scopes nest.
///
/// A `ref struct` used with `using`, which is the Beef's `scope CrashNoteScope(...)`: it cannot be
/// stored or copied, so it can only ever name the scope it was made in. The text goes into one
/// buffer per thread, which costs one allocation for that thread's lifetime and none per scope.
///
/// WHAT IS DIFFERENT, and it matters: the Beef registered a crash WRITER with its runtime, which
/// ran on the crashing thread however it died, a hard fault included. This runtime has no such
/// hook, and a handler of our own cannot run managed code safely on a faulting thread. So the
/// note is printed by an unhandled exception handler, which covers a managed crash; a native
/// fault is caught by <see cref="CrashWatch"/>, whose dump holds this thread's note (the buffer
/// is a thread static) without printing it. <see cref="WriteNote"/> is the writer itself,
/// separately callable.
public ref struct CrashNoteScope
{
    /// The longest note kept; a longer one is cut.
    public const int Capacity = 159;

    /// Room for a few nested notes before the buffer has to grow.
    private const int InitialCapacity = 512;

    [ThreadStatic]
    private static char[]? t_notes;

    /// How much of the buffer the open scopes are using.
    [ThreadStatic]
    private static int t_length;

    /// Where the innermost note starts, which is what <see cref="Current"/> answers with.
    [ThreadStatic]
    private static int t_start;

    private static int s_writerAdded;

    private readonly int m_previousLength;
    private readonly int m_previousStart;

    /// The note is the parts in order, so a caller names a call with no allocation (a prefix it
    /// keeps, and the call's own name).
    public CrashNoteScope(
        ReadOnlySpan<char> first,
        ReadOnlySpan<char> second = default,
        ReadOnlySpan<char> third = default,
        ReadOnlySpan<char> fourth = default)
    {
        AddWriterOnce();

        m_previousLength = t_length;
        m_previousStart = t_start;

        // The Beef kept each scope's text in the scope itself and pointed a thread-static at the
        // innermost. One buffer per thread holds them in a stack instead, which nests the same
        // way: a scope appends, and remembers where to cut back to.
        char[] notes = t_notes ??= new char[InitialCapacity];
        if (t_length + Capacity > notes.Length)
        {
            Array.Resize(ref notes, Math.Max(notes.Length * 2, t_length + Capacity));
            t_notes = notes;
        }

        int length = 0;
        Span<char> room = notes.AsSpan(t_length, Capacity);
        Append(room, ref length, first);
        Append(room, ref length, second);
        Append(room, ref length, third);
        Append(room, ref length, fourth);

        t_start = t_length;
        t_length += length;
    }

    /// What a crash on this thread would print now; empty for nothing.
    public static ReadOnlySpan<char> Current =>
        t_notes is null ? default : t_notes.AsSpan(t_start, t_length - t_start);

    /// Writes this thread's note as a crash report wants it, or nothing when it has none. For
    /// whatever reporter the engine grows, and for the unhandled exception handler below.
    public static bool WriteNote(TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);

        ReadOnlySpan<char> note = Current;
        if (note.IsEmpty)
        {
            return false;
        }

        output.Write("In: ");
        output.Write(note);
        output.Write('\n');
        return true;
    }

    public void Dispose()
    {
        t_length = m_previousLength;
        t_start = m_previousStart;
    }

    /// The handler, once for the process, as the Beef added its crash writer once.
    private static void AddWriterOnce()
    {
        if (Interlocked.CompareExchange(ref s_writerAdded, 1, 0) == 0)
        {
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        }
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e) =>
        _ = WriteNote(Console.Error);

    private static void Append(Span<char> room, ref int length, ReadOnlySpan<char> part)
    {
        foreach (char c in part)
        {
            if (length >= room.Length)
            {
                return;
            }

            room[length++] = c;
        }
    }
}
