using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Xml;

namespace Diligent.Sprites.Pipeline;

/// A sprite sheet as a property list describes it: the texture file it names, the sheet's size,
/// and its frames ordered by name, in the frame layouts 0 to 3 sprite sheet tools write. A
/// foreign format, read only by the importer; an atlas asset stores the frames as its own.
public sealed class PropertyListSpriteSheet
{
    /// As the list names it, relative to the list's folder. Empty when it names none.
    public string TextureFileName = string.Empty;

    /// Nought when the list does not say.
    public int Width;
    public int Height;

    public List<SpriteFrame> Frames = [];

    /// Whether `text` is a sprite sheet's property list: a dictionary with a frames dictionary,
    /// which a particle system's list does not have.
    public static bool IsSpriteSheet(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return (PropertyList.Read(text, out object? root) == XmlResult.Ok)
            && (root is Dictionary<string, object> dict)
            && PropertyList.TryGet(dict, "frames", out Dictionary<string, object> _);
    }

    /// Reads a sheet's property list, in any of the four frame layouts (format nought to three).
    /// Fails with InvalidArgument for text that is not a sprite sheet, a frame without its
    /// rectangle, or a frame whose name is empty or holds a line break (an asset stores a frame a
    /// line), and NotSupported for a layout it does not know.
    public static Result<PropertyListSpriteSheet> Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if ((PropertyList.Read(text, out object? root) != XmlResult.Ok)
            || (root is not Dictionary<string, object> dict)
            || !PropertyList.TryGet(dict, "frames", out Dictionary<string, object> frames))
        {
            return Result<PropertyListSpriteSheet>.Fail(ErrorCode.InvalidArgument);
        }

        PropertyListSpriteSheet sheet = new PropertyListSpriteSheet();
        int format = 0;
        if (PropertyList.TryGet(dict, "metadata", out Dictionary<string, object> metadata))
        {
            format = (int)PropertyList.Number(metadata, "format");
            if (!PropertyList.TryGet(metadata, "realTextureFileName", out sheet.TextureFileName)
                && !PropertyList.TryGet(metadata, "textureFileName", out sheet.TextureFileName))
            {
                sheet.TextureFileName = string.Empty;
            }

            if (PropertyList.TryGet(metadata, "size", out string size)
                && TryParsePair(size, out float width, out float height))
            {
                sheet.Width = (int)width;
                sheet.Height = (int)height;
            }
        }

        if ((format < 0) || (format > 3))
        {
            return Result<PropertyListSpriteSheet>.Fail(ErrorCode.NotSupported);
        }

        List<string> names = [.. frames.Keys];
        names.Sort(StringComparer.Ordinal);
        foreach (string name in names)
        {
            if ((frames[name] is not Dictionary<string, object> entry)
                || !ReadFrame(entry, format, name, out SpriteFrame frame))
            {
                return Result<PropertyListSpriteSheet>.Fail(ErrorCode.InvalidArgument);
            }

            sheet.Frames.Add(frame);
        }

        return Result<PropertyListSpriteSheet>.Ok(sheet);
    }

    private static bool ReadFrame(Dictionary<string, object> entry, int format, string name,
        out SpriteFrame outFrame)
    {
        outFrame = new SpriteFrame { Name = name };
        if ((name.Length == 0) || name.AsSpan().ContainsAny('\n', '\r'))
        {
            return false;
        }

        if (format == 0)
        {
            outFrame.X = (int)PropertyList.Number(entry, "x");
            outFrame.Y = (int)PropertyList.Number(entry, "y");
            outFrame.Width = (int)PropertyList.Number(entry, "width");
            outFrame.Height = (int)PropertyList.Number(entry, "height");
            outFrame.Offset = new Float2((float)PropertyList.Number(entry, "offsetX"),
                (float)PropertyList.Number(entry, "offsetY"));
            outFrame.SourceWidth = (int)PropertyList.Number(entry, "originalWidth",
                outFrame.Width);
            outFrame.SourceHeight = (int)PropertyList.Number(entry, "originalHeight",
                outFrame.Height);
            return (outFrame.Width > 0) && (outFrame.Height > 0);
        }

        // One and two name the rectangle "frame", three "textureRect"; three's offset, source
        // size and turn have their own names too. Only two and three can turn a frame.
        bool three = format == 3;
        if (!PropertyList.TryGet(entry, three ? "textureRect" : "frame", out string rect)
            || !TryParseRect(rect, out float x, out float y, out float width, out float height))
        {
            return false;
        }

        outFrame.X = (int)x;
        outFrame.Y = (int)y;
        outFrame.Width = (int)width;
        outFrame.Height = (int)height;
        outFrame.SourceWidth = outFrame.Width;
        outFrame.SourceHeight = outFrame.Height;
        if (PropertyList.TryGet(entry, three ? "spriteOffset" : "offset", out string offset)
            && TryParsePair(offset, out float offsetX, out float offsetY))
        {
            outFrame.Offset = new Float2(offsetX, offsetY);
        }

        if (PropertyList.TryGet(entry, three ? "spriteSourceSize" : "sourceSize",
                out string source)
            && TryParsePair(source, out float sourceWidth, out float sourceHeight))
        {
            outFrame.SourceWidth = (int)sourceWidth;
            outFrame.SourceHeight = (int)sourceHeight;
        }

        if ((format >= 2)
            && PropertyList.TryGet(entry, three ? "textureRotated" : "rotated", out bool rotated))
        {
            outFrame.Rotated = rotated;
        }

        return (outFrame.Width > 0) && (outFrame.Height > 0);
    }

    /// "{x,y}".
    private static bool TryParsePair(string text, out float outX, out float outY)
    {
        outX = 0.0f;
        outY = 0.0f;
        string[] parts = text.Replace("{", string.Empty, StringComparison.Ordinal)
            .Replace("}", string.Empty, StringComparison.Ordinal)
            .Split(',', StringSplitOptions.TrimEntries);
        return (parts.Length == 2) && TryNumber(parts[0], out outX)
            && TryNumber(parts[1], out outY);
    }

    /// "{{x,y},{w,h}}".
    private static bool TryParseRect(string text, out float outX, out float outY,
        out float outWidth, out float outHeight)
    {
        outX = 0.0f;
        outY = 0.0f;
        outWidth = 0.0f;
        outHeight = 0.0f;
        string[] parts = text.Replace("{", string.Empty, StringComparison.Ordinal)
            .Replace("}", string.Empty, StringComparison.Ordinal)
            .Split(',', StringSplitOptions.TrimEntries);
        return (parts.Length == 4) && TryNumber(parts[0], out outX)
            && TryNumber(parts[1], out outY) && TryNumber(parts[2], out outWidth)
            && TryNumber(parts[3], out outHeight);
    }

    private static bool TryNumber(string text, out float outValue) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out outValue);
}
