namespace Diligent.Editor.Core;

using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core.IO;
using Diligent.GUI;
using Diligent.Image.IO;
using Diligent.Image;
using Diligent.VFS;
using Diligent.VG.SVG;

/// The editor's own files: its sheets, markup and icons under Data/Editor and the fonts they name,
/// given to the GUI as its resource provider, and reloaded as they change on disk, the editor's
/// development loop.
///
/// Text (a sheet, a page's markup) is read when it is asked for, so what reads it again reads the
/// file as it is now. Images and SVGs are kept once loaded, because the GUI borrows them; one whose
/// file changed is set aside (still alive for what draws it) and loaded afresh when next asked for.
///
/// Poll sweeps the files for changes (the caller throttles it: a sweep is a walk of the folder). A
/// change is a change to TrackChanges' observable, so a sheet or a page that read through it in a
/// GUI Effect reloads itself; LastChanged says which files they were.
///
/// Not a VfsResourceProvider: that one keeps what it loaded for good, and a reload has to set an
/// image or an SVG aside by its path.
///
/// THE BEEF'S TWO SET ASIDE LISTS ARE GONE. They existed so an image or an SVG replaced by a reload
/// stayed allocated while the GUI still borrowed it, there being no other owner; here a borrower
/// holding the reference keeps it alive, and dropping it from the map is the whole of the set aside.
public sealed class EditorResources : ResourceProvider
{
    /// What it reads through: a mount over its own folder, or the data mount it was given
    /// (borrowed).
    private readonly IFileSystem m_fs;
    private readonly Dictionary<string, OwnedImageData> m_images =
        new Dictionary<string, OwnedImageData>(StringComparer.Ordinal);
    private readonly Dictionary<string, SVGDocument> m_svgs =
        new Dictionary<string, SVGDocument>(StringComparer.Ordinal);
    private readonly List<string> m_lastChanged = [];
    private readonly Observable m_changed = new Observable();

    /// Over the folder `root` (the theme folder): paths are relative to it. The folder `watched`
    /// under it (empty: the whole of it) is tracked for changes from here on.
    public EditorResources(string root, string watched = "")
    {
        m_fs = new NativeFileSystem(root);
        ChangeSource?.Track(watched);
    }

    /// Over the mount `data` (the data mount, which holds Editor/ with the plugins' Data/ laid over
    /// it), BORROWED: paths are relative to it ("Editor/Icons/save.svg"). The folder `watched`
    /// under it is tracked for changes from here on. A sweep walks every file there, so the editor
    /// watches its own folder: the data root also holds the sample projects, thousands of files.
    public EditorResources(IFileSystem data, string watched = "")
    {
        ArgumentNullException.ThrowIfNull(data);
        m_fs = data;
        ChangeSource?.Track(watched);
    }

    private IChangeSource? ChangeSource => (m_fs as IWatchableFileSystem)?.ChangeSource;

    /// The files the last change was to, relative to the root.
    public IReadOnlyList<string> LastChanged => m_lastChanged;

    // ---- ResourceProvider ----

    /// Loaded and decoded the first time it is asked for, then kept (the same one for the same path)
    /// until its file changes; null when it is missing or does not decode (asked again, it tries
    /// again: it may have arrived).
    public override ImageData? LoadImage(ReadOnlySpan<char> path)
    {
        string key = new string(path);
        if (m_images.TryGetValue(key, out OwnedImageData? loaded))
        {
            return loaded;
        }

        if (!ReadBytes(key, out byte[] bytes) || (bytes.Length == 0))
        {
            return null;
        }

        Diligent.Image.Image decoded = new Diligent.Image.Image();
        if (ImageIO.LoadImageFromMemory(bytes, decoded).IsError)
        {
            return null;
        }

        OwnedImageData pixels = new OwnedImageData(decoded.Width, decoded.Height, decoded.Format,
            decoded.PixelData);
        m_images[key] = pixels;
        return pixels;
    }

    /// The file as it is now, appended to `outText`: never kept, so a sheet read again after an edit
    /// reads the edit.
    public override bool LoadText(ReadOnlySpan<char> path, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);
        if (!ReadBytes(new string(path), out byte[] bytes))
        {
            return false;
        }

        if (bytes.Length > 0)
        {
            _ = outText.Append(Encoding.UTF8.GetString(bytes));
        }

        return true;
    }

    /// Parsed the first time it is asked for, then kept until its file changes; null when it is
    /// missing or does not parse.
    public override SVGDocument? LoadSvg(ReadOnlySpan<char> path)
    {
        string key = new string(path);
        if (m_svgs.TryGetValue(key, out SVGDocument? known))
        {
            return known;
        }

        StringBuilder text = new StringBuilder();
        if (!LoadText(path, text))
        {
            return null;
        }

        if (!SVGLoader.Load(text.ToString()).TryGetValue(out SVGDocument? parsed))
        {
            return null;
        }

        m_svgs[key] = parsed;
        return parsed;
    }

    /// Whether a file is there (an icon a type may or may not have).
    public bool Exists(string path) => m_fs.Exists(path);

    // ---- Reload ----

    /// Sweeps the files for changes since the last sweep: true when any changed, and then the images
    /// and SVGs loaded from them are set aside, LastChanged names them, and what tracks the changes
    /// runs again.
    public bool Poll()
    {
        List<string> changed = [];
        IChangeSource? source = ChangeSource;
        if ((source == null) || !source.Poll(changed) || (changed.Count == 0))
        {
            return false;
        }

        foreach (string path in changed)
        {
            Forget(path);
        }

        m_lastChanged.Clear();
        m_lastChanged.AddRange(changed);
        m_changed.Notify();
        return true;
    }

    /// Records a read of the files for the GUI's reactive evaluation in progress: a change found by
    /// Poll runs it again (a sheet reapplied, a page's markup loaded anew).
    public void TrackChanges() => m_changed.Track();

    /// The whole file, or false when it cannot be opened.
    private bool ReadBytes(string path, out byte[] bytes)
    {
        bytes = [];
        IStream? stream = m_fs.Open(path, FileMode.Read);
        if (stream == null)
        {
            return false;
        }

        try
        {
            long length = stream.Size();
            if (length < 0)
            {
                return false;
            }

            if (length == 0)
            {
                return true;
            }

            byte[] buffer = new byte[length];
            int read = stream.Read(buffer);
            bytes = (read == buffer.Length) ? buffer : buffer[..System.Math.Max(read, 0)];
            return true;
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    /// What was loaded from `path` is set aside: alive for what still draws it, loaded afresh when
    /// next asked for.
    private void Forget(string path)
    {
        _ = m_images.Remove(path);
        _ = m_svgs.Remove(path);
    }
}
