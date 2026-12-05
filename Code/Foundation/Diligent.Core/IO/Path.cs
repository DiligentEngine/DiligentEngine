using System;

namespace Diligent.Core.IO;

/// Path manipulation, on the forward slash.
///
/// The Beef declared these at namespace scope with a `Path` prefix on every name, which is what
/// Beef gives instead of a static class. Here they are the class, so the prefix is gone:
/// `PathJoin` is <see cref="Join(ReadOnlySpan{char}, ReadOnlySpan{char})"/>.
///
/// A query that answers with part of its input RETURNS that part, as a span into the path it was
/// given. The Beef filled a string the caller owned, because a Beef view has to represent "empty"
/// somehow and a null view compares equal to "" only where the comparison null-checks before it
/// compares pointers. A C# span has no such hazard: a default span and an empty span are the same
/// thing to every operation that looks at one, `IsEmpty` included, so nothing can be manufactured
/// here that compares strangely. The queries that BUILD a path still need somewhere to put it:
/// <see cref="TryJoin"/> and <see cref="TryNormalizeLexically"/> fill a caller's span and the
/// overloads beside them return a string.
///
/// None of this delegates to <see cref="System.IO.Path"/>. That one splits on a volume separator,
/// which is ':' on Windows and '/' everywhere else, so its GetFileName("ns:local") answers
/// "local" on Windows and "ns:local" on Linux, and its separator pair is '\' and '/' on Windows
/// but '/' twice elsewhere, so a backslash is not a separator to it on Linux. These paths are
/// logical, not host paths, and they have to mean one thing everywhere.
[NoAlloc]
public static class Path
{
    public const char Separator = '/';

    /// How long a path has to be before a scratch buffer is taken from the heap rather than the
    /// stack. 260 is MAX_PATH, and a path longer than that is the rare one.
    private const int StackChars = 260;

    /// Both slashes count on both platforms, which is what the Beef's corlib said and what
    /// Raptor spells out the same way. Written out rather than asked of
    /// <see cref="System.IO.Path"/>, whose own answer is internal and in any case platform
    /// split: on Linux it would deny that a backslash is a separator, and a path authored on
    /// Windows would stop parsing.
    public static bool IsSeparator(char c) => c == '/' || c == '\\';

    /// Absolute means rooted on THIS host's filesystem. On Windows that also covers a drive
    /// qualified root and a UNC share. A leading separator alone is drive relative there, but
    /// treating it as absolute keeps the POSIX contract and matches how the engine builds paths.
    /// <see cref="Join(ReadOnlySpan{char}, ReadOnlySpan{char})"/> leans on this: an absolute
    /// second part must win rather than be appended to the first.
    ///
    /// Not the framework's IsPathRooted, which calls "C:x" rooted without a separator after the
    /// colon. That is a drive-relative path, and joining onto it would put the result somewhere
    /// that depends on a per-drive working directory.
    public static bool IsAbsolute(ReadOnlySpan<char> path)
    {
        if (path.IsEmpty)
        {
            return false;
        }

        if (IsSeparator(path[0]))
        {
            return true; // a POSIX root, and a UNC path on Windows
        }

        // A drive qualified root, "X:\..." or "X:/...". Checked on every platform rather than
        // under a conditional, so a path authored on Windows reads the same here.
        if (path.Length >= 3 && path[1] == ':' && IsSeparator(path[2]))
        {
            char drive = path[0];
            return (drive >= 'A' && drive <= 'Z') || (drive >= 'a' && drive <= 'z');
        }

        return false;
    }

    /// The final component, after the last separator.
    public static ReadOnlySpan<char> Filename(ReadOnlySpan<char> path)
    {
        int start = 0;
        for (int i = 0; i < path.Length; i++)
        {
            if (IsSeparator(path[i]))
            {
                start = i + 1;
            }
        }

        return path[start..];
    }

    /// The extension including its dot, or empty.
    ///
    /// A leading-dot name such as .gitignore is all name and no extension. The framework's
    /// GetExtension answers ".gitignore" for that, so it is not used here.
    public static ReadOnlySpan<char> Extension(ReadOnlySpan<char> path)
    {
        ReadOnlySpan<char> name = Filename(path);

        int dot = name.Length;
        for (int i = 0; i < name.Length; i++)
        {
            if (name[i] == '.')
            {
                dot = i;
            }
        }

        if (dot == name.Length || dot == 0)
        {
            return default;
        }

        return name[dot..];
    }

    /// The filename without its extension.
    public static ReadOnlySpan<char> Stem(ReadOnlySpan<char> path)
    {
        ReadOnlySpan<char> name = Filename(path);
        return name[..(name.Length - Extension(path).Length)];
    }

    /// Everything before the last separator, or empty if there is none; a root keeps its
    /// separator.
    public static ReadOnlySpan<char> Parent(ReadOnlySpan<char> path)
    {
        int lastSeparator = path.Length;
        for (int i = 0; i < path.Length; i++)
        {
            if (IsSeparator(path[i]))
            {
                lastSeparator = i;
            }
        }

        if (lastSeparator == path.Length)
        {
            return default;
        }

        // A root keeps its separator: the parent of "/file" is "/" and of "C:\file" is "C:\" (cut
        // before it, they read as a relative nothing and a drive's current folder).
        bool driveRoot = lastSeparator == 2 && path[1] == ':';
        if ((lastSeparator == 0 || driveRoot) && path.Length > lastSeparator + 1)
        {
            return path[..(lastSeparator + 1)];
        }

        return path[..lastSeparator];
    }

    /// Whether <paramref name="name"/> is one plain path component: not empty, not "." or "..",
    /// with no separator and no colon (a drive, a scheme). What a name read from a file must be
    /// before it is joined onto a folder, so the join stays a child of that folder.
    public static bool IsPlainComponent(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty || name.SequenceEqual(".") || name.SequenceEqual(".."))
        {
            return false;
        }

        foreach (char c in name)
        {
            if (IsSeparator(c) || c == ':' || c == '\0')
            {
                return false;
            }
        }

        return true;
    }

    /// Whether <paramref name="path"/> is relative and stays under the folder it is joined to:
    /// not absolute, no colon (a drive, a scheme), and no ".." or empty component. What a path
    /// read from a file (a model's texture uri) must be before it is joined onto a folder.
    public static bool StaysInside(ReadOnlySpan<char> path)
    {
        if (path.IsEmpty || IsAbsolute(path))
        {
            return false;
        }

        int start = 0;
        for (int i = 0; i <= path.Length; i++)
        {
            if (i == path.Length || IsSeparator(path[i]))
            {
                ReadOnlySpan<char> part = path[start..i];
                if (!part.SequenceEqual(".") && !IsPlainComponent(part))
                {
                    return false;
                }

                start = i + 1;
            }
        }

        return true;
    }

    /// Joins two paths with exactly one separator, into <paramref name="destination"/>. An
    /// absolute second part wins outright. False, with nothing to read, when the destination is
    /// too small.
    ///
    /// Not the framework's Combine or Join, which join with the platform separator. These paths
    /// are stored and compared, so they use the forward slash on every platform.
    public static bool TryJoin(
        ReadOnlySpan<char> a, ReadOnlySpan<char> b, Span<char> destination, out int written)
    {
        written = 0;
        if (a.IsEmpty || IsAbsolute(b))
        {
            return Append(destination, ref written, b);
        }

        bool separate = !IsSeparator(a[^1]);
        if (destination.Length < a.Length + (separate ? 1 : 0) + b.Length)
        {
            return false;
        }

        _ = Append(destination, ref written, a);
        if (separate)
        {
            _ = Append(destination, ref written, Separator);
        }

        return Append(destination, ref written, b);
    }

    /// <see cref="TryJoin"/> with the result as a string, for the callers that keep it.
    ///
    /// The analyzer does not report this one, because the allocation happens inside
    /// string.Concat rather than in this body, and it reads only the body. The mark is here
    /// anyway: it says what the method does, which is the point of writing it down.
    [MayAlloc("A string is what the caller asked for; TryJoin is the form that writes into one.")]
    public static string Join(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        if (a.IsEmpty || IsAbsolute(b))
        {
            return b.ToString();
        }

        return IsSeparator(a[^1])
            ? string.Concat(a, b)
            : string.Concat(a, "/", b);
    }

    /// <paramref name="path"/> with its separators made '/', and empty, "." and ".." components
    /// resolved by the text alone (a ".." above the root is dropped; a relative path keeps its
    /// leading ".."), into <paramref name="destination"/>. Links are not followed: a link inside a
    /// folder can still lead out of it. False, with nothing to read, when the destination is too
    /// small; the answer is never longer than the path, except that an empty answer is ".".
    public static bool TryNormalizeLexically(
        ReadOnlySpan<char> path, Span<char> destination, out int written)
    {
        written = 0;
        int i = 0;

        // A drive prefix is carried over as it stands. The Beef did this under a Windows
        // conditional, while IsAbsolute next door reads a drive root on every platform with the
        // reason that a path authored on Windows has to mean the same thing here. That reason
        // holds for normalising too, and one behaviour everywhere is one behaviour to test, so
        // there is no conditional: "C:/../x" is "C:/x" on a POSIX host rather than "x".
        if (path.Length >= 2 && path[1] == ':')
        {
            if (!Append(destination, ref written, path[0]) ||
                !Append(destination, ref written, ':'))
            {
                return false;
            }

            i = 2;
        }

        bool absolute = i < path.Length && IsSeparator(path[i]);
        if (absolute)
        {
            if (!Append(destination, ref written, Separator))
            {
                return false;
            }

            i++;

            // A UNC root, "\\server\share", keeps both of its leading separators.
            if (written == 1 && i < path.Length && IsSeparator(path[i]))
            {
                if (!Append(destination, ref written, Separator))
                {
                    return false;
                }

                i++;
            }
        }

        // What ".." can never climb above.
        int rootLength = written;

        int start = i;
        for (; i <= path.Length; i++)
        {
            if (i < path.Length && !IsSeparator(path[i]))
            {
                continue;
            }

            ReadOnlySpan<char> part = path[start..i];
            start = i + 1;

            if (part.IsEmpty || part.SequenceEqual("."))
            {
                continue;
            }

            if (part.SequenceEqual(".."))
            {
                // The Beef kept the components in a list and popped the last one. Cutting the
                // output back is the same operation without the list: everything after the root
                // is a component, and components are separated by one '/' each.
                int lastStart = LastComponentStart(destination[..written], rootLength);
                bool haveOne = written > rootLength;
                if (haveOne && !destination[lastStart..written].SequenceEqual(".."))
                {
                    written = lastStart > rootLength ? lastStart - 1 : rootLength;
                }
                else if (!absolute && !AppendComponent(destination, ref written, part, rootLength))
                {
                    return false;
                }

                continue;
            }

            if (!AppendComponent(destination, ref written, part, rootLength))
            {
                return false;
            }
        }

        if (written == 0 && !Append(destination, ref written, '.'))
        {
            return false;
        }

        return true;
    }

    /// <see cref="TryNormalizeLexically"/> with the result as a string.
    [MayAlloc("A string is what the caller asked for, and a long path needs a buffer to build "
        + "it in.")]
    public static string NormalizeLexically(ReadOnlySpan<char> path)
    {
        // Normalising only drops components and joins what is left with one separator each, so
        // the answer never outgrows the path; the one exception is the empty answer, which is ".".
        int most = path.Length + 1;
        Span<char> buffer = most <= StackChars ? stackalloc char[StackChars] : new char[most];
        _ = TryNormalizeLexically(path, buffer, out int written);
        return new string(buffer[..written]);
    }

    /// Whether <paramref name="path"/> is <paramref name="folder"/> or inside it, both taken as
    /// <see cref="TryNormalizeLexically"/> gives them (on Windows ignoring case, as its file
    /// system does).
    public static bool IsInside(ReadOnlySpan<char> path, ReadOnlySpan<char> folder)
    {
        int most = path.Length + folder.Length + 2;

        // A path and a folder that together outrun the stack buffer take the heap rather than
        // overflow it. This is the only allocation in the method, it needs roughly 500 characters
        // of path to happen at all, and the alternative is a stack frame sized for the worst
        // path the file system allows.
#pragma warning disable DLG1001
        Span<char> buffer = most <= StackChars ? stackalloc char[StackChars] : new char[most];
#pragma warning restore DLG1001

        _ = TryNormalizeLexically(path, buffer, out int pathLength);
        Span<char> rest = buffer[pathLength..];
        _ = TryNormalizeLexically(folder, rest, out int folderLength);

        ReadOnlySpan<char> p = buffer[..pathLength];
        ReadOnlySpan<char> f = rest[..folderLength];
        if (p.Length < f.Length)
        {
            return false;
        }

        // The Beef lowered A to Z by hand. OrdinalIgnoreCase is the same answer for those and
        // folds the rest of Unicode too, which is nearer to what the file system does and no
        // looser about where a path leads.
        bool prefix = OperatingSystem.IsWindows()
            ? p[..f.Length].Equals(f, StringComparison.OrdinalIgnoreCase)
            : p[..f.Length].SequenceEqual(f);
        if (!prefix)
        {
            return false;
        }

        return p.Length == f.Length || f[^1] == Separator || p[f.Length] == Separator;
    }

    /// Where the last component of what has been written begins. The root itself is not a
    /// component, so this never answers below <paramref name="rootLength"/>.
    private static int LastComponentStart(ReadOnlySpan<char> written, int rootLength)
    {
        for (int i = written.Length - 1; i >= rootLength; i--)
        {
            if (written[i] == Separator)
            {
                return i + 1;
            }
        }

        return rootLength;
    }

    private static bool AppendComponent(
        Span<char> destination, ref int written, ReadOnlySpan<char> part, int rootLength)
    {
        if (written > rootLength && !Append(destination, ref written, Separator))
        {
            return false;
        }

        return Append(destination, ref written, part);
    }

    private static bool Append(Span<char> destination, ref int written, char c)
    {
        if (written >= destination.Length)
        {
            return false;
        }

        destination[written++] = c;
        return true;
    }

    private static bool Append(Span<char> destination, ref int written, ReadOnlySpan<char> text)
    {
        if (written + text.Length > destination.Length)
        {
            return false;
        }

        text.CopyTo(destination[written..]);
        written += text.Length;
        return true;
    }
}
