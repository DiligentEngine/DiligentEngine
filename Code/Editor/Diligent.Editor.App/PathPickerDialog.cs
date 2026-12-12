using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.VFS;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App;

// The path picker: the picker over the files under a folder whose extension is one of those asked
// (ignoring case; none asked: every file), so a field that names a file can only name one that is
// there (a font's source, a profiler capture), and a cooked reference never dangles. Each file is a
// row by its name, under its folder (root-relative), sorted by path; its key is its root-relative
// path, with forward slashes. With none there it says so, naming the extensions and the folder.

/// The path picker's request: Picker opens it.
public static class PathPicker
{
    /// The picker's request over the files under `root` with one of `extensions` (".ttf");
    /// `current` the root-relative path the field names now. `skip`, when given, leaves out the
    /// folders it says so of (root-relative: a project's generated ones).
    public static PickerRequest Request(string root, ReadOnlySpan<string> extensions,
        string current = "", Func<string, bool>? skip = null)
    {
        List<string> files = [];
        Files(root, extensions, files, skip);
        files.Sort(StringComparer.Ordinal);
        PickerRequest request = new PickerRequest
        {
            Placeholder = "Search files",
            Current = current,
        };
        foreach (string file in files)
        {
            int slash = file.LastIndexOf('/');
            bool nested = slash >= 0;
            PickerItem item = request.Add(file,
                nested ? file[(slash + 1)..] : file,
                nested ? file[..slash] : string.Empty);
            item.Glyph = "Editor/Icons/file.svg";
        }

        StringBuilder kinds = new StringBuilder();
        foreach (string extension in extensions)
        {
            if (kinds.Length > 0)
            {
                _ = kinds.Append(" or ");
            }

            _ = kinds.Append(extension);
        }

        request.EmptyTitle = (kinds.Length == 0)
            ? "No files here"
            : string.Create(CultureInfo.InvariantCulture, $"No {kinds} files here");
        request.EmptyText = string.Create(CultureInfo.InvariantCulture, $"Nothing under {root}.");
        return request;
    }

    /// Every file under `root` with one of `extensions`, root-relative, in the walk's order, added
    /// to `outFiles`, but in the folders `skip` leaves out.
    public static void Files(string root, ReadOnlySpan<string> extensions, List<string> outFiles,
        Func<string, bool>? skip = null)
    {
        ArgumentNullException.ThrowIfNull(outFiles);
        NativeFileSystem fs = new NativeFileSystem(root);
        List<string> pending = [string.Empty];
        while (pending.Count > 0)
        {
            string folder = pending[^1];
            pending.RemoveAt(pending.Count - 1);
            List<DirEntry> entries = [];
            if (fs.Enumerate(folder, entries).IsError)
            {
                continue;
            }

            foreach (DirEntry entry in entries)
            {
                string path = (folder.Length == 0)
                    ? entry.Name
                    : CorePath.Join(folder, entry.Name);
                if (entry.IsDirectory)
                {
                    if ((skip == null) || !skip(path))
                    {
                        pending.Add(path);
                    }
                }
                else if (Takes(path, extensions))
                {
                    outFiles.Add(path);
                }
            }
        }
    }

    /// Whether `name` ends with one of `extensions`, ignoring case; none: any.
    public static bool Takes(string name, ReadOnlySpan<string> extensions)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (extensions.IsEmpty)
        {
            return true;
        }

        foreach (string extension in extensions)
        {
            if (name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
