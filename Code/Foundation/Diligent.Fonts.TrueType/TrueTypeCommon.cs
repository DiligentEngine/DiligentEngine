using System;

namespace Diligent.Fonts.TrueType;

/// What this backend claims, and how it compares an extension.
public static class TrueTypeCommon
{
    /// The identity a baker checks to recognise a font this parser produced.
    ///
    /// C# has real type tests, so a baker could ask `font is TrueTypeFont` instead. The tag is
    /// kept because `IFont.BackendTypeId` is the seam's own contract: a backend living in another
    /// assembly, loaded as a plugin, is matched by id and not by a type the host was compiled
    /// against.
    public const uint BackendTypeId = 0x54545446; // 'TTF' with a trailing F.

    /// The formats stb_truetype reads: TrueType, a TrueType collection, and OpenType.
    public static ReadOnlySpan<string> Extensions => s_extensions;

    private static readonly string[] s_extensions = [".ttf", ".ttc", ".otf"];

    public static bool IsSupportedExtension(ReadOnlySpan<char> fileExtension)
    {
        foreach (string candidate in s_extensions)
        {
            // Extensions arrive from a path in whatever case the filesystem had. The Beef
            // compared character by character because its StringView had no such overload;
            // this is the framework's own ordinal fold, which is the same comparison.
            if (fileExtension.Equals(candidate, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
