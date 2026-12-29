using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.VG.SVG;

namespace Diligent.GUI;

// ResourceProvider: the seam the CSS engine loads an asset through, for a sheet that names one
// (`background-image: url(path)`). It answers with a raw, provider-owned image rather than a
// framework drawable, so the provider stays a plain asset loader over a file system and the
// imaging module with no dependency on the GUI's drawable types; the style applier is what wraps
// an image into a drawable. Resolving a font is a seam of its own. An SVG may also be written
// inline, as a `data:image/svg+xml,...` URL with its markup percent encoded, plain, or base64
// after `;base64`: the provider parses such a one once and keeps it as it keeps a named one, so a
// box borrows either for as long as the provider lives.
//
// A raster source may name a part of its image after a `#`: `atlas.png#xywh=0,32,16,16`, Media
// Fragments' region, which is what an @spritesheet's sprite becomes, or `{atlas}#walk_0`, a frame
// or a clip of a sprite atlas resource, which a provider that has sprite atlases resolves
// (LoadSprite, LoadSpriteClip).
//
// THE NAME. The Beef called this `IResourceProvider` and then had to say in a comment that it is
// an abstract class and not an interface, because it keeps the inline SVGs it has parsed. In C#
// an I prefix means an interface to every reader, so the comment would have to do that work
// again on every encounter; it is `ResourceProvider` here, and the thing it is is in its name.

/// The seam a sheet's assets are loaded through. An abstract class rather than an interface,
/// because it keeps the inline SVGs it has parsed.
public abstract class ResourceProvider
{
    /// An inline SVG's source to its document, or to null when that source did not parse: asked
    /// once and remembered either way.
    ///
    /// The Beef kept a list and walked it comparing each source. A dictionary is the same lookup
    /// by the same exact match, and it does not get slower as a sheet uses more of them.
    private readonly Dictionary<string, SVGDocument?> m_inline =
        new Dictionary<string, SVGDocument?>(StringComparer.Ordinal);

    /// Image data for a path (`background-image: url(path)`): an image owned by the provider and
    /// borrowed by the caller, good until the provider releases it, or null when there is none.
    public abstract ImageData? LoadImage(ReadOnlySpan<char> path);

    /// A text file's contents, for a sheet's `@import`: true, with the contents appended to
    /// `outText`, when it is there.
    public abstract bool LoadText(ReadOnlySpan<char> path, StringBuilder outText);

    /// An SVG picture by its path, for a CSS image whose path ends in .svg: a document the
    /// provider keeps, parsed once and borrowed, drawn as paths at whatever size it fills; null
    /// when there is none. Callers ask Svg, which answers an inline one itself.
    public abstract SVGDocument? LoadSvg(ReadOnlySpan<char> path);

    /// Frame `name` of the sprite atlas `atlas` names. False when the provider has no sprite
    /// atlases (files have none), no such atlas or frame, or the sheet is still loading.
    public virtual bool LoadSprite(ReadOnlySpan<char> atlas, ReadOnlySpan<char> name,
        out SpriteImage sprite)
    {
        sprite = default;
        return false;
    }

    /// Clip `name` of the sprite atlas `atlas` names, as LoadSprite loads a frame.
    public virtual bool LoadSpriteClip(ReadOnlySpan<char> atlas, ReadOnlySpan<char> name,
        out SpriteClipImage? clip)
    {
        clip = null;
        return false;
    }

    /// A raster picture by its source: the whole image, the region a `#xywh=` fragment names, or
    /// a sprite atlas's frame a `#name` fragment names. False when there is none, or none yet.
    public bool Raster(ReadOnlySpan<char> source, out SpriteImage picture)
    {
        picture = default;
        SplitImageFragment(source, out ReadOnlySpan<char> path, out ReadOnlySpan<char> fragment);
        if ((fragment.Length == 0) || ParseRegionFragment(fragment, out picture.Region))
        {
            picture.Sheet = LoadImage(path);
            return picture.Sheet != null;
        }

        return LoadSprite(path, fragment, out picture);
    }

    /// Splits a picture's source at its fragment: `atlas.png#xywh=0,0,8,8` into the path and
    /// `xywh=0,0,8,8`. An inline SVG has none, since its markup may hold a `#`.
    public static void SplitImageFragment(ReadOnlySpan<char> source, out ReadOnlySpan<char> path,
        out ReadOnlySpan<char> fragment)
    {
        path = source;
        fragment = default;
        if (IsSvgDataUrl(source))
        {
            return;
        }

        int at = source.IndexOf('#');
        if (at >= 0)
        {
            path = source[..at];
            fragment = source[(at + 1)..];
        }
    }

    /// Reads a Media Fragments region, `xywh=x,y,w,h` in pixels. False for any other fragment.
    public static bool ParseRegionFragment(ReadOnlySpan<char> fragment, out Rectangle region)
    {
        region = default;
        const string Prefix = "xywh=";
        if ((fragment.Length <= Prefix.Length) || !fragment.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        Span<float> v = stackalloc float[4];
        int n = 0;
        ReadOnlySpan<char> rest = fragment[Prefix.Length..];
        while (n < 4)
        {
            int comma = rest.IndexOf(',');
            ReadOnlySpan<char> part = ParseUtil.Trim((comma < 0) ? rest : rest[..comma]);
            if (!float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out float number))
            {
                return false;
            }

            v[n++] = number;
            if (comma < 0)
            {
                break;
            }

            rest = rest[(comma + 1)..];
        }

        if ((n != 4) || (v[2] <= 0.0f) || (v[3] <= 0.0f))
        {
            return false;
        }

        region = new Rectangle(v[0], v[1], v[2], v[3]);
        return true;
    }

    /// An SVG picture by its source: one written inline, as a data: URL, parsed the first time and
    /// kept here, and any other through LoadSvg. Borrowed; null when there is none, an inline one
    /// that does not parse being remembered as none.
    public SVGDocument? Svg(ReadOnlySpan<char> source)
    {
        if (!IsSvgDataUrl(source))
        {
            return LoadSvg(source);
        }

        string key = new string(source);
        if (m_inline.TryGetValue(key, out SVGDocument? known))
        {
            return known;
        }

        SVGDocument? document = null;
        StringBuilder markup = new StringBuilder();
        if (DecodeSvgDataUrl(source, markup)
            && SVGLoader.Load(markup.ToString()).TryGetValue(out SVGDocument? parsed))
        {
            document = parsed;
        }

        m_inline[key] = document;
        return document;
    }

    /// Whether `source` is an SVG written inline: a `data:image/svg+xml` URL.
    ///
    /// The Beef's three free functions, which it wrote in a `static {}` block. They are statics on
    /// the provider here rather than a static class of their own: Svg is their first caller, and
    /// `ResourceProvider.IsSvgSource(...)` says where they belong without a name having to be
    /// invented for them.
    public static bool IsSvgDataUrl(ReadOnlySpan<char> source)
    {
        const string Prefix = "data:image/svg+xml";

        return source.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
            && (source.Length > Prefix.Length)
            && ((source[Prefix.Length] == ',') || (source[Prefix.Length] == ';'));
    }

    /// The SVG markup a `data:image/svg+xml[;param]*[;base64],payload` URL carries, appended to
    /// `outText`; false when `source` is not one or its payload does not decode, and `outText` is
    /// then left as it was.
    ///
    /// ONE DIVERGENCE, and it is the UTF-16 rule doing its work. A data: URL's payload is BYTES:
    /// the Beef percent decoded and base64 decoded straight into a String, which is a sequence of
    /// UTF-8 bytes there, so the markup came out correct without anything being said about it.
    /// A C# string is UTF-16, so the same code would turn each byte into a character and mangle
    /// every non-ASCII one in the markup. The decoding here therefore produces bytes and the bytes
    /// are read as UTF-8 once at the end, which is what the Beef was doing implicitly.
    public static bool DecodeSvgDataUrl(ReadOnlySpan<char> source, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        if (!IsSvgDataUrl(source))
        {
            return false;
        }

        int comma = source.IndexOf(',');
        if (comma < 0)
        {
            return false;
        }

        ReadOnlySpan<char> header = source[..comma];
        ReadOnlySpan<char> payload = source[(comma + 1)..];
        bool base64 = header.EndsWith(";base64", StringComparison.OrdinalIgnoreCase);

        // Percent escapes first either way: a base64 payload may itself be percent encoded, since
        // its '+', '/' and '=' are all characters a URL escapes.
        List<byte> decoded = new List<byte>();
        ResourceProviderDetail.DecodePercent(payload, decoded);
        if (!base64)
        {
            outText.Append(Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(decoded)));
            return true;
        }

        List<byte> bytes = new List<byte>();
        if (!ResourceProviderDetail.DecodeBase64(CollectionsMarshal.AsSpan(decoded), bytes))
        {
            // Nothing has been appended yet, which is where the Beef had to trim the buffer back
            // to the length it was at on the way in.
            return false;
        }

        outText.Append(Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(bytes)));
        return true;
    }

    /// Whether a picture's source is an SVG: a path ending in .svg, or one written inline. Drawn
    /// as paths rather than loaded as a raster.
    ///
    /// The two cases are the Beef's, and they are the only two: a path ending `.Svg` is not one.
    /// Kept as it was rather than quietly widened, because what a sheet may write is the sheet
    /// language's business and not this function's to decide.
    public static bool IsSvgSource(ReadOnlySpan<char> source)
    {
        if (IsSvgDataUrl(source))
        {
            return true;
        }

        if (source.Length <= 4)
        {
            return false;
        }

        ReadOnlySpan<char> end = source[^4..];
        return end.SequenceEqual(".svg") || end.SequenceEqual(".SVG");
    }
}

/// A picture cut from a sheet: the sheet, the region of it to draw (empty for all of it), and, for
/// a trimmed sprite, the untrimmed frame's size and where the region sits in it.
public struct SpriteImage
{
    /// Borrowed from the provider.
    public ImageData? Sheet;

    public Rectangle Region;

    /// Zero: the region's size.
    public Float2 FrameSize;

    /// The region's top-left in the frame.
    public Float2 FrameOffset;

    /// The picture's natural size: the frame's, else the region's, else the sheet's.
    public readonly Float2 Size
    {
        get
        {
            if ((FrameSize.X > 0.0f) && (FrameSize.Y > 0.0f))
            {
                return FrameSize;
            }

            if ((Region.Width > 0.0f) && (Region.Height > 0.0f))
            {
                return new Float2(Region.Width, Region.Height);
            }

            return (Sheet != null) ? new Float2(Sheet.Width, Sheet.Height) : default;
        }
    }
}

/// A sprite atlas's clip: its frames in the order they play, each held as long.
public sealed class SpriteClipImage
{
    public List<SpriteImage> Frames { get; } = [];

    public float SecondsPerFrame { get; set; } = 0.1f;

    public bool Loop { get; set; } = true;
}

/// The data: URL decoding ResourceProvider keeps out of the public surface.
internal static class ResourceProviderDetail
{
    public static int Base64Value(byte c)
    {
        if ((c >= (byte)'A') && (c <= (byte)'Z'))
        {
            return c - (byte)'A';
        }

        if ((c >= (byte)'a') && (c <= (byte)'z'))
        {
            return (c - (byte)'a') + 26;
        }

        if ((c >= (byte)'0') && (c <= (byte)'9'))
        {
            return (c - (byte)'0') + 52;
        }

        if ((c == (byte)'+') || (c == (byte)'-'))
        {
            return 62;
        }

        if ((c == (byte)'/') || (c == (byte)'_'))
        {
            return 63;
        }

        return -1;
    }

    /// `%XX` escapes decoded to the byte they name; a `%` not followed by two hex digits is kept
    /// as it is. What is kept is appended as its UTF-8 bytes, a run at a time, so that a character
    /// written as a surrogate pair stays one character.
    public static void DecodePercent(ReadOnlySpan<char> input, List<byte> outBytes)
    {
        ArgumentNullException.ThrowIfNull(outBytes);

        int runStart = 0;
        for (int i = 0; i < input.Length; i++)
        {
            int hi = ((input[i] == '%') && ((i + 2) < input.Length))
                ? ParseUtil.HexValue(input[i + 1])
                : -1;
            int lo = (hi >= 0) ? ParseUtil.HexValue(input[i + 2]) : -1;
            if (lo < 0)
            {
                continue;
            }

            AppendUtf8(input[runStart..i], outBytes);
            outBytes.Add((byte)((hi * 16) + lo));
            i += 2;
            runStart = i + 1;
        }

        AppendUtf8(input[runStart..], outBytes);
    }

    /// Base64 in either alphabet, with white space and padding skipped, appended; false on any
    /// other byte.
    public static bool DecodeBase64(ReadOnlySpan<byte> input, List<byte> outBytes)
    {
        ArgumentNullException.ThrowIfNull(outBytes);

        uint bits = 0;
        int count = 0;
        foreach (byte c in input)
        {
            if ((c == (byte)'=') || (c == (byte)' ') || (c == (byte)'\n') || (c == (byte)'\r')
                || (c == (byte)'\t'))
            {
                continue;
            }

            int value = Base64Value(c);
            if (value < 0)
            {
                return false;
            }

            bits = (bits << 6) | (uint)value;
            count += 6;
            if (count >= 8)
            {
                count -= 8;
                outBytes.Add((byte)((bits >> count) & 0xFF));
            }
        }

        return true;
    }

    private static void AppendUtf8(ReadOnlySpan<char> text, List<byte> outBytes)
    {
        if (text.IsEmpty)
        {
            return;
        }

        byte[] buffer = new byte[Encoding.UTF8.GetByteCount(text)];
        Encoding.UTF8.GetBytes(text, buffer);
        foreach (byte value in buffer)
        {
            outBytes.Add(value);
        }
    }
}
