using System;
using System.Text;
using Diligent.Core.Serialization;
using Path = Diligent.Core.IO.Path;

namespace Diligent.VFS;

/// A typed mount-relative logical path: the currency for source-file references in stored asset
/// data.
///
/// One guarantee, whatever string it was built from: the stored form is forward-slash, relative,
/// and free of dot segments. A Windows-authored "Fonts\Roboto.ttf" heals into "Fonts/Roboto.ttf"
/// rather than breaking every lookup on every other platform.
///
/// NOT a general OS path. No volumes, no macros, no absolute form. A string that violates the
/// contract, meaning absolute, escaping with "..", or carrying a ':' scheme or volume, normalizes
/// to EMPTY: a missing reference, never a wrong one.
///
/// Comparison is case SENSITIVE on every platform. One rule everywhere means a Windows-authored
/// case mismatch is caught by a test rather than by a user on Linux.
public sealed class SourcePath : IEquatable<SourcePath>
{
    /// The top-level name a source path reserves for a project's code: Code/Weapon.cs is a file
    /// in the project's Code/ folder, any other path one under its Sources/ folder.
    public const string CodeFolder = "Code";

    private string m_value = string.Empty;

    public SourcePath()
    {
    }

    public SourcePath(string raw) => m_value = Normalize(raw);

    /// The rest of <paramref name="path"/> after its first folder (​"Weapon.cs" for
    /// "Code/Weapon.cs"; empty for "Code" itself), or false when it does not start with that
    /// folder (a longer name, "Codex/", is not it). An empty folder matches nothing.
    public static bool AfterFolder(ReadOnlySpan<char> path, ReadOnlySpan<char> folder,
        out ReadOnlySpan<char> rest)
    {
        rest = default;

        if (folder.IsEmpty || !path.StartsWith(folder, StringComparison.Ordinal))
        {
            return false;
        }

        if (path.Length == folder.Length)
        {
            rest = path[path.Length..];
            return true;
        }

        if (path[folder.Length] != '/')
        {
            return false;
        }

        rest = path[(folder.Length + 1)..];
        return true;
    }

    /// The file on disk a source path names: under <paramref name="codeRoot"/> when it starts
    /// with Code/ (and a code folder is given), else under <paramref name="sourcesRoot"/>.
    public static string FileOnDisk(string sourcesRoot, string codeRoot, string path)
    {
        if (!string.IsNullOrEmpty(codeRoot)
            && AfterFolder(path, CodeFolder, out ReadOnlySpan<char> rest))
        {
            return rest.IsEmpty ? codeRoot : Path.Join(codeRoot, rest);
        }

        return Path.Join(sourcesRoot, path);
    }

    /// Replaces the path in place, normalising as a constructor does. An importer writing a fresh
    /// asset sets this rather than building a second object to assign over.
    public void Set(string raw) => m_value = Normalize(raw);

    public string Value => m_value;

    public bool IsEmpty => m_value.Length == 0;

    /// "Fonts/Roboto.ttf" gives "Roboto.ttf".
    public ReadOnlySpan<char> FileName
    {
        get
        {
            int slash = m_value.LastIndexOf('/');
            return slash < 0 ? m_value : m_value.AsSpan(slash + 1);
        }
    }

    /// "Fonts/Roboto.ttf" gives "Roboto".
    public ReadOnlySpan<char> Stem
    {
        get
        {
            ReadOnlySpan<char> file = FileName;
            int dot = file.LastIndexOf('.');
            return dot < 0 ? file : file[..dot];
        }
    }

    /// "Fonts/Roboto.ttf" gives "Fonts"; a bare filename gives empty.
    ///
    /// Empty is a zero length span into the value rather than a null one, so comparing it does
    /// not depend on which equality the caller happened to select.
    public ReadOnlySpan<char> Directory
    {
        get
        {
            int slash = m_value.LastIndexOf('/');
            return slash < 0 ? m_value.AsSpan(0, 0) : m_value.AsSpan(0, slash);
        }
    }

    /// "Fonts/Roboto.TTF" gives "ttf": lowercased, and without the dot.
    ///
    /// Lowercased because the extension selects an importer, and a type should not depend on how
    /// the file happened to be named.
    public string GetExtension()
    {
        ReadOnlySpan<char> file = FileName;
        int dot = file.LastIndexOf('.');
        if (dot < 0 || dot + 1 == file.Length)
        {
            return string.Empty;
        }

        // Invariant, not the current culture: the extension selects an importer, so a Turkish
        // locale must not fold an I into a dotless one and miss it.
        return file[(dot + 1)..].ToString().ToLowerInvariant();
    }

    public bool Equals(SourcePath? other) => other is not null && m_value == other.m_value;

    public override bool Equals(object? obj) => Equals(obj as SourcePath);

    public bool Equals(string? other) => m_value == other;

    public override int GetHashCode() => m_value.GetHashCode(StringComparison.Ordinal);

    public static bool operator ==(SourcePath? a, SourcePath? b) =>
        a is null ? b is null : a.Equals(b);

    public static bool operator !=(SourcePath? a, SourcePath? b) => !(a == b);

    public override string ToString() => m_value;

    /// The normalization contract, usable on its own by an importer producing paths. An input
    /// that violates it gives EMPTY.
    public static string Normalize(ReadOnlySpan<char> raw)
    {
        // A ':' means a scheme or a volume, neither of which is a mount-relative path.
        if (raw.IndexOf(':') >= 0)
        {
            return string.Empty;
        }

        StringBuilder cleaned = new StringBuilder(raw.Length);
        foreach (char c in raw)
        {
            _ = cleaned.Append(c == '\\' ? '/' : c);
        }

        if (cleaned.Length != 0 && cleaned[0] == '/')
        {
            return string.Empty; // absolute
        }

        string source = cleaned.ToString();
        StringBuilder value = new StringBuilder(source.Length);

        // Rebuilt segment by segment: empty segments and "." are dropped, ".." rejects.
        int start = 0;
        while (start <= source.Length)
        {
            int end = start;
            while (end < source.Length && source[end] != '/')
            {
                end++;
            }

            ReadOnlySpan<char> segment = source.AsSpan(start, end - start);
            if (segment.SequenceEqual(".."))
            {
                return string.Empty; // escapes the mount
            }

            if (!segment.IsEmpty && !segment.SequenceEqual("."))
            {
                if (value.Length != 0)
                {
                    _ = value.Append('/');
                }

                _ = value.Append(segment);
            }

            if (end == source.Length)
            {
                break;
            }

            start = end + 1;
        }

        return value.ToString();
    }

    /// Wire compatible with a plain string field, so data written before this type existed loads
    /// unchanged. Reads re-normalize, which is what heals Windows-authored data without a version
    /// bump.
    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.Text(ref m_value);
        if (ar.Mode == SerializeMode.Read)
        {
            m_value = Normalize(m_value);
        }
    }
}
