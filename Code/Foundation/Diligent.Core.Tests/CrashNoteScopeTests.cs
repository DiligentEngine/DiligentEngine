using System;
using System.IO;
using Xunit;

namespace Diligent.Core.Tests;

/// A crash note names what the thread is doing while its scope lives: nested scopes restore the
/// outer note, a long note is cut to fit, and none is left after the last scope.
public class CrashNoteScopeTests
{
    [Fact]
    public void ACrashNoteNamesWhatTheThreadIsDoingNestedCutToFitAndGoneAfter()
    {
        Assert.True(CrashNoteScope.Current.IsEmpty);
        {
            using CrashNoteScope outer = new CrashNoteScope("Orb", ".", "onUpdate", " on 'orb'");
            Assert.True(CrashNoteScope.Current.SequenceEqual("Orb.onUpdate on 'orb'"));
            {
                using CrashNoteScope inner = new CrashNoteScope("Gate.onOpen");
                Assert.True(CrashNoteScope.Current.SequenceEqual("Gate.onOpen"));
            }

            Assert.True(CrashNoteScope.Current.SequenceEqual("Orb.onUpdate on 'orb'"));
        }

        Assert.True(CrashNoteScope.Current.IsEmpty);

        string longer = string.Concat(System.Linq.Enumerable.Repeat("abcdefgh", 40));
        {
            using CrashNoteScope cut = new CrashNoteScope(longer);
            ReadOnlySpan<char> current = CrashNoteScope.Current;

            // Cut to its buffer. There is no terminator to keep in step with the length, because
            // the note is a span and not a C string.
            Assert.Equal(CrashNoteScope.Capacity, current.Length);
            Assert.True(longer.AsSpan().StartsWith(current, StringComparison.Ordinal));
        }

        Assert.True(CrashNoteScope.Current.IsEmpty);
    }

    /// The note reaches the crash report: the writer names it, and nothing once the scope is gone.
    ///
    /// The Beef ran the runtime's crash writers, which is what it had; this calls the writer
    /// itself, because that is the part the engine owns. The hook it hangs on here is an unhandled
    /// exception, which a test cannot raise without ending the run.
    [Fact]
    public void TheWriterNamesTheNoteAndWritesNothingWithoutOne()
    {
        using StringWriter written = new StringWriter();
        {
            using CrashNoteScope scope = new CrashNoteScope("Orb", ".", "onUpdate");
            Assert.True(CrashNoteScope.WriteNote(written));
            Assert.Equal("In: Orb.onUpdate\n", written.ToString());
        }

        using StringWriter after = new StringWriter();
        Assert.False(CrashNoteScope.WriteNote(after));
        Assert.Equal(string.Empty, after.ToString());
    }

    /// Nesting past what one note's worth of buffer holds keeps every outer note, which is the
    /// one thing a shared per-thread buffer could have got wrong where the Beef's per-scope
    /// storage could not.
    [Fact]
    public void DeepNestingKeepsEveryOuterNote()
    {
        Nest(0);
        Assert.True(CrashNoteScope.Current.IsEmpty);
    }

    private static void Nest(int depth)
    {
        if (depth == 8)
        {
            return;
        }

        string name = $"level{depth}";
        using CrashNoteScope scope = new CrashNoteScope(name);
        Assert.True(CrashNoteScope.Current.SequenceEqual(name));
        Nest(depth + 1);

        // The inner scopes have gone, and this one's note is back.
        Assert.True(CrashNoteScope.Current.SequenceEqual(name));
    }
}
