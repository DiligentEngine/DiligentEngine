using System;

namespace Diligent.Content;

/// Which instance a data stream's file belongs to. A sidecar is "&lt;name&gt;.&lt;stream&gt;.data"
/// (text) or "&lt;name&gt;.&lt;stream&gt;.bin" (binary), and a stream name holds no dot. An
/// instance name may hold one (a second "Rock" is named "Rock.2"), so the dot rule is what makes
/// "Rock.2.geometry.bin" the "geometry" stream of "Rock.2", never a "2.geometry" stream of "Rock".
public static class Sidecars
{
    public const string TextSuffix = ".data";
    public const string BinarySuffix = ".bin";

    /// A data stream's name: not empty, with no '.', '/' or '\'.
    public static bool IsStreamName(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty)
        {
            return false;
        }

        foreach (char c in name)
        {
            if (c is '.' or '/' or '\\')
            {
                return false;
            }
        }

        return true;
    }

    /// Whether <paramref name="fileName"/> is a sidecar of the instance named
    /// <paramref name="instanceName"/>, and if so its stream and encoding.
    public static bool MatchSidecar(ReadOnlySpan<char> instanceName, ReadOnlySpan<char> fileName,
        out ReadOnlySpan<char> stream, out StreamEncoding encoding)
    {
        stream = default;

        if (!StripSuffix(fileName, out ReadOnlySpan<char> stem, out encoding)
            || instanceName.IsEmpty)
        {
            return false;
        }

        // "<name>.<stream>": the name, a dot, then a stream name, which has no dot of its own.
        if (stem.Length <= instanceName.Length + 1
            || !stem.StartsWith(instanceName, StringComparison.Ordinal)
            || stem[instanceName.Length] != '.')
        {
            return false;
        }

        ReadOnlySpan<char> candidate = stem[(instanceName.Length + 1)..];
        if (!IsStreamName(candidate))
        {
            return false;
        }

        stream = candidate;
        return true;
    }

    /// The instance path (mount-relative, no extension) that owns <paramref name="file"/>: the
    /// envelope "&lt;path&gt;.&lt;envelopeExtension&gt;" or a sidecar
    /// "&lt;path&gt;.&lt;stream&gt;.data|.bin". Empty when it is neither.
    public static ReadOnlySpan<char> OwnerPathOf(ReadOnlySpan<char> file,
        ReadOnlySpan<char> envelopeExtension)
    {
        // LastIndexOf gives -1 for a file at the root, whose name starts at 0.
        int nameStart = file.LastIndexOf('/') + 1;

        if (!envelopeExtension.IsEmpty)
        {
            int envelopeLength = envelopeExtension.Length + 1;
            if (file.Length - envelopeLength > nameStart
                && file.EndsWith(envelopeExtension, StringComparison.Ordinal)
                && file[file.Length - envelopeLength] == '.')
            {
                return file[..(file.Length - envelopeLength)];
            }
        }

        if (!StripSuffix(file, out ReadOnlySpan<char> stem, out _))
        {
            return default;
        }

        // The stream is what follows the stem's last dot; the owner is everything before it.
        int dot = stem.LastIndexOf('.');
        if (dot <= nameStart || !IsStreamName(stem[(dot + 1)..]))
        {
            return default;
        }

        return stem[..dot];
    }

    /// A sidecar's "&lt;owner&gt;.&lt;stream&gt;" without its suffix, and the suffix's encoding;
    /// false when the name ends in neither suffix.
    private static bool StripSuffix(ReadOnlySpan<char> fileName, out ReadOnlySpan<char> stem,
        out StreamEncoding encoding)
    {
        if (fileName.EndsWith(TextSuffix, StringComparison.Ordinal))
        {
            stem = fileName[..^TextSuffix.Length];
            encoding = StreamEncoding.Text;
            return true;
        }

        encoding = StreamEncoding.Binary;

        if (fileName.EndsWith(BinarySuffix, StringComparison.Ordinal))
        {
            stem = fileName[..^BinarySuffix.Length];
            return true;
        }

        stem = default;
        return false;
    }
}
