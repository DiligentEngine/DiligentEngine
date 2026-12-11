using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core.Logging;
using Diligent.Pipeline.Importer;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.IO.Path;

namespace Diligent.ModelImporter;

/// Copying the files a .gltf points at into the project beside it.
///
/// The text form keeps its buffers and images in SIBLING files, so importing only the .gltf leaves
/// a source set that cannot be read again. Every relative reference is copied, preserving the
/// relative path, which is what the references inside the copied file still spell.
internal static class GltfSidecars
{
    /// The files a .gltf's text names beside it (its buffers' and images' relative "uri"s), each
    /// once and in order, appended to `outUris`. Data URIs and paths that leave its folder
    /// (Path.StaysInside) are not among them.
    public static void Uris(ReadOnlySpan<char> text, List<string> outUris)
    {
        ArgumentNullException.ThrowIfNull(outUris);

        // A plain text scan rather than a parse: the references live in string values under a known
        // key, and the import has no reason to hold a whole JSON document in memory alongside the
        // model it already loaded.
        const string Key = "\"uri\"";
        for (int i = 0; (i + Key.Length) < text.Length; ++i)
        {
            if (!text.Slice(i, Key.Length).SequenceEqual(Key))
            {
                continue;
            }

            int j = i + Key.Length;
            while ((j < text.Length)
                && ((text[j] == ':') || (text[j] == ' ') || (text[j] == '\t')))
            {
                j++;
            }

            if ((j >= text.Length) || (text[j] != '"'))
            {
                continue;
            }

            int begin = ++j;
            while ((j < text.Length) && (text[j] != '"'))
            {
                j++;
            }

            if (j >= text.Length)
            {
                break;
            }

            ReadOnlySpan<char> uri = text[begin..j];
            i = j;

            if (uri.IsEmpty)
            {
                continue;
            }

            // An inline payload is already inside the file that was copied.
            if ((uri.Length >= 5) && uri[..5].SequenceEqual("data:"))
            {
                continue;
            }

            // Only a path that stays under the model's folder: an absolute one, a drive, a scheme
            // or a ".." would read, and then write, outside the package and the sources.
            if (!StaysInside(uri))
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Import: the glTF sidecar '{uri}' leaves the model's folder, so it is skipped");
                continue;
            }

            string text2 = uri.ToString();
            bool seen = false;
            foreach (string known in outUris)
            {
                if (string.Equals(known, text2, StringComparison.Ordinal))
                {
                    seen = true;
                    break;
                }
            }

            if (!seen)
            {
                outUris.Add(text2);
            }
        }
    }

    /// Copies every relative reference from beside the original file into the sources tree, in the
    /// import's folder (the model's own).
    ///
    /// A failure only warns: the import itself already succeeded from the original, and losing one
    /// sidecar is not a reason to lose the model.
    public static void Copy(string originalPath, ImportContext context,
        List<DeferredImportWrite>? deferredWrites)
    {
        ArgumentNullException.ThrowIfNull(originalPath);
        ArgumentNullException.ThrowIfNull(context);

        List<byte> bytes = [];
        if (!ReadFile(originalPath, bytes).IsOk)
        {
            return;
        }

        string text = Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(bytes));

        int dirEnd = 0;
        for (int i = originalPath.Length; i > 0; --i)
        {
            char c = originalPath[i - 1];
            if ((c == '/') || (c == '\\'))
            {
                dirEnd = i;
                break;
            }
        }

        string dir = originalPath[..dirEnd];

        List<string> uris = [];
        Uris(text, uris);
        foreach (string uri in uris)
        {
            string from = dir + uri;

            // A uri the package does not SHIP, and an exporter naming a PNG twin for every DDS it
            // never included, is a warning rather than a failed write: the editor's deferred flush
            // must not fail a whole import over one, which is what the inline copy below has
            // always done by simply skipping it.
            if (!FileExists(from))
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Import: the glTF sidecar '{uri}' is missing, so it is skipped");
                continue;
            }

            if (deferredWrites != null)
            {
                DeferredImportWrite copy = new DeferredImportWrite
                {
                    CopyFrom = from,
                    CopyTo = context.FileOf(context.InFolder(uri)),
                };
                deferredWrites.Add(copy);
                continue;
            }

            List<byte> payload = [];
            if (!ReadFile(from, payload).IsOk)
            {
                // Unreadable rather than absent, and the model worked without it.
                continue;
            }

            string target = context.FileOf(context.InFolder(uri));

            // A NESTED reference, which "textures/x.jpg" is, needs its parents made first.
            int slash = target.LastIndexOf('/');
            if (slash > 0)
            {
                _ = CreateDirectory(target[..slash]);
            }

            _ = WriteFile(target, CollectionsMarshal.AsSpan(payload));
        }
    }
}
