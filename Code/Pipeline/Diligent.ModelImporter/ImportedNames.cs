using System;
using System.Text;
using Diligent.Models;

namespace Diligent.ModelImporter;

/// Naming what an import creates.
///
/// An instance's name becomes a FILE NAME on disk, envelope and sidecars alike, so an authored name
/// that a filesystem would refuse has to be sanitised rather than passed through.
/// PUBLIC where the port first made it internal: the import window's model preview names a plan's
/// parts by these same rules to find the part the user picked, so the names stay one function
/// rather than two that must agree.
public static class ImportedNames
{
    /// The authored name with anything a path cannot carry replaced, or a fallback with the index
    /// when nothing is left.
    public static string ForAsset(ReadOnlySpan<char> authored, string fallback, int index)
    {
        StringBuilder name = new StringBuilder(authored.Length);
        for (int i = 0; i < authored.Length; i++)
        {
            char c = authored[i];
            switch (c)
            {
                case '/':
                case '\\':
                case ':':
                case '*':
                case '?':
                case '"':
                case '<':
                case '>':
                case '|':
                    c = '_';
                    break;
                default:
                    if (c < (char)0x20)
                    {
                        c = '_';
                    }

                    break;
            }

            _ = name.Append(c);
        }

        if (name.Length == 0)
        {
            return $"{fallback}.{index}";
        }

        return name.ToString();
    }

    /// What an imported texture is called.
    ///
    /// The FILE STEM comes first and the authored image name second. The file is the identity a
    /// person sees on disk and searches for, and an authored name can disagree with it: a well
    /// known texture library names its packed maps after only one of the channels they carry, which
    /// once produced an asset whose name matched neither its file nor its contents. An embedded
    /// image has no file, so its authored name is all there is.
    public static string ForTexture(ModelTexture texture, int index)
    {
        ArgumentNullException.ThrowIfNull(texture);

        ReadOnlySpan<char> stem = default;
        ReadOnlySpan<char> uri = texture.Uri;
        if (!uri.IsEmpty)
        {
            int start = 0;
            for (int i = uri.Length; i > 0; --i)
            {
                char c = uri[i - 1];
                if ((c == '/') || (c == '\\'))
                {
                    start = i;
                    break;
                }
            }

            int end = uri.Length;
            for (int i = uri.Length; i > start; --i)
            {
                if (uri[i - 1] == '.')
                {
                    end = i - 1;
                    break;
                }
            }

            if (end > start)
            {
                stem = uri[start..end];
            }
        }

        if (stem.IsEmpty)
        {
            stem = texture.Name;
        }

        return ForAsset(stem, "tex", index);
    }

    /// What an imported skeleton is called.
    ///
    /// The SAME name the review plan keys on, so a decision made about the skeleton in the dialog
    /// reaches the instance the import claims.
    public static string ForSkeleton(ModelSkin skin)
    {
        ArgumentNullException.ThrowIfNull(skin);

        if (string.IsNullOrEmpty(skin.Name))
        {
            return "skeleton";
        }

        return ForAsset(skin.Name, "skeleton", 0);
    }
}
