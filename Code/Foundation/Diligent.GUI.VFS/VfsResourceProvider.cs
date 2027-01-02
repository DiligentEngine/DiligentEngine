namespace Diligent.GUI.VFS;

using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core.IO;
using Diligent.Image;
using Diligent.Image.IO;
using Diligent.VFS;
using Diligent.VG.SVG;

// A ResourceProvider backed by a VFS filesystem.
//
// The concrete image loader for the GUI's CSS resource seam: `background-image: url(path)`
// resolves through this. Kept in a SEPARATE library, as the Beef had it, so the core GUI stays
// free of a VFS dependency: the application links this and hands the provider to a StyleManager.
//
// The provider owns the decoded images, one per path, matching the ResourceProvider contract that
// LoadImage returns a borrowed, provider-owned image: a sheet restyled every frame asks again and
// gets the same image, not a new copy.
//
// A LOOKUP THAT FAILED IS NOT REMEMBERED, for an image or an SVG alike, which is the Beef's
// behaviour and deliberate: a file may arrive after the sheet first asked for it (a cook writing
// it, a hot reload), so asking again tries again. Only a success is kept.

/// A ResourceProvider that loads (and decodes) images from a VFS filesystem. The caller owns the
/// filesystem.
public sealed class VfsResourceProvider : ResourceProvider
{
    /// Decoded images owned by this provider, one per path.
    ///
    /// A dictionary where the Beef walked a list comparing paths: the same lookup by the same
    /// exact match, and a sheet naming many assets does not make it slower.
    private readonly Dictionary<string, OwnedImageData> m_images =
        new Dictionary<string, OwnedImageData>(StringComparer.Ordinal);

    /// Parsed SVGs, one per path.
    private readonly Dictionary<string, SVGDocument> m_svgs =
        new Dictionary<string, SVGDocument>(StringComparer.Ordinal);

    /// Borrowed: the caller owns it.
    private readonly IFileSystem? m_fs;

    public VfsResourceProvider(IFileSystem? fs) => m_fs = fs;

    /// Loads and decodes the image at `path` the first time it is asked for. A borrowed image
    /// owned by this provider (the same one for the same path), or null when the file is missing
    /// or fails to decode (asked again, it tries again: it may have arrived).
    public override ImageData? LoadImage(ReadOnlySpan<char> path)
    {
        if (m_fs == null)
        {
            return null;
        }

        string key = path.ToString();
        if (m_images.TryGetValue(key, out OwnedImageData? known))
        {
            return known;
        }

        List<byte> bytes = [];
        if (!ReadWhole(key, bytes) || (bytes.Count == 0))
        {
            return null;
        }

        Diligent.Image.Image decoded = new Diligent.Image.Image();
        if (!ImageIO.LoadImageFromMemory(
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bytes), decoded).IsOk)
        {
            return null;
        }

        OwnedImageData image = new OwnedImageData(decoded.Width, decoded.Height, decoded.Format,
            decoded.PixelData);

        m_images[key] = image;
        return image;
    }

    /// A text file read whole (a sheet's `@import`), appended to `outText`.
    public override bool LoadText(ReadOnlySpan<char> path, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        if (m_fs == null)
        {
            return false;
        }

        List<byte> bytes = [];
        if (!ReadWhole(path.ToString(), bytes))
        {
            return false;
        }

        if (bytes.Count != 0)
        {
            // UTF-8 BYTES READ AS UTF-8, where the Beef appended them straight into a String,
            // whose contents are UTF-8 already. A C# string is UTF-16, so a sheet with any
            // non-ASCII character in it (a content: "..." string, a font family) would be mangled
            // byte by byte without this.
            _ = outText.Append(Encoding.UTF8.GetString(
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bytes)));
        }

        return true;
    }

    /// An SVG parsed the first time it is asked for, kept (asked again after a failure, it tries
    /// again: it may have arrived).
    public override SVGDocument? LoadSvg(ReadOnlySpan<char> path)
    {
        string key = path.ToString();
        if (m_svgs.TryGetValue(key, out SVGDocument? known))
        {
            return known;
        }

        StringBuilder text = new StringBuilder();
        if (!LoadText(key, text))
        {
            return null;
        }

        if (!SVGLoader.Load(text.ToString()).TryGetValue(out SVGDocument? parsed)
            || (parsed == null))
        {
            return null;
        }

        m_svgs[key] = parsed;
        return parsed;
    }

    /// The whole file at `path`, appended to `outBytes`; false when it cannot be opened or its
    /// size is unknown. An empty file succeeds, appending nothing.
    private bool ReadWhole(string path, List<byte> outBytes)
    {
        IStream? stream = m_fs!.Open(path, FileMode.Read);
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
            for (int i = 0; i < read; i++)
            {
                outBytes.Add(buffer[i]);
            }

            return true;
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }
}
