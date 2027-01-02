using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Diligent.Sprites;

/// A sheet's frames as an asset stores them. A text format writes every field of an object on a
/// line of its own, some 450 bytes a frame, and a sheet holds hundreds; so in text each frame is
/// one line:
///
///     x y width height flags [offsetX offsetY sourceWidth sourceHeight] name
///
/// `flags` is always there, `-`, `r` (rotated), `t` (trimmed) or `rt`, so no name can read as a
/// flag. The four trim numbers follow only a `t`. The name is everything after the one space that
/// follows the last number, spaces at either end kept. A binary format stores the frames' fields
/// in order, as any list of objects.
public sealed class SpriteFrameList : ISerializable
{
    public List<SpriteFrame> Items = [];

    /// One frame's line.
    public static string Format(SpriteFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);

        StringBuilder line = new StringBuilder();
        _ = line.Append(CultureInfo.InvariantCulture,
            $"{frame.X} {frame.Y} {frame.Width} {frame.Height} ");
        bool trimmed = IsTrimmed(frame);
        _ = line.Append(frame.Rotated ? (trimmed ? "rt" : "r") : (trimmed ? "t" : "-"));
        if (trimmed)
        {
            // The shortest text that reads back as the same float: offsets may be fractional.
            _ = line.Append(CultureInfo.InvariantCulture,
                $" {frame.Offset.X.ToString("R", CultureInfo.InvariantCulture)} {frame.Offset.Y.ToString("R", CultureInfo.InvariantCulture)} {frame.SourceWidth} {frame.SourceHeight}");
        }

        return line.Append(' ').Append(frame.Name).ToString();
    }

    /// Reads one frame's line; false for one that is not in the form.
    public static bool TryParse(string line, out SpriteFrame outFrame)
    {
        ArgumentNullException.ThrowIfNull(line);

        outFrame = new SpriteFrame();
        int at = 0;
        if (!NextInt(line, ref at, out outFrame.X) || !NextInt(line, ref at, out outFrame.Y)
            || !NextInt(line, ref at, out outFrame.Width)
            || !NextInt(line, ref at, out outFrame.Height)
            || !NextWord(line, ref at, out ReadOnlySpan<char> flags))
        {
            return false;
        }

        bool trimmed;
        switch (flags)
        {
            case "-":
                trimmed = false;
                break;
            case "r":
                outFrame.Rotated = true;
                trimmed = false;
                break;
            case "t":
                trimmed = true;
                break;
            case "rt":
                outFrame.Rotated = true;
                trimmed = true;
                break;
            default:
                return false;
        }

        outFrame.SourceWidth = outFrame.Width;
        outFrame.SourceHeight = outFrame.Height;
        if (trimmed)
        {
            if (!NextFloat(line, ref at, out float offsetX)
                || !NextFloat(line, ref at, out float offsetY)
                || !NextInt(line, ref at, out outFrame.SourceWidth)
                || !NextInt(line, ref at, out outFrame.SourceHeight))
            {
                return false;
            }

            outFrame.Offset = new Float2(offsetX, offsetY);
        }

        // The last word ended at a space or at the end; a line with no space there has no name.
        if ((at > line.Length) || (at == 0))
        {
            return false;
        }

        outFrame.Name = line[at..];
        return true;
    }

    /// Whether a frame's trim must be stored: its offset is not nought or its source size is not
    /// its own, so an offset on a frame of full size is kept too.
    public static bool IsTrimmed(SpriteFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return (frame.Offset.X != 0.0f) || (frame.Offset.Y != 0.0f)
            || (frame.SourceWidth != frame.Width) || (frame.SourceHeight != frame.Height);
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        if (!ar.IsText)
        {
            Serializing.SerializeObjectList(ar, Items);
            return;
        }

        bool reading = ar.Mode == SerializeMode.Read;
        uint count = (uint)Items.Count;
        ar.BeginArray(ref count);
        if (reading)
        {
            Items.Clear();
            if (!ar.IsPayloadOk)
            {
                count = 0;
            }
        }

        for (uint i = 0; i < count; i++)
        {
            string line = reading ? string.Empty : Format(Items[(int)i]);
            ar.Text(ref line);
            if (!reading)
            {
                continue;
            }

            if (!ar.IsPayloadOk)
            {
                break;
            }

            if (!TryParse(line, out SpriteFrame frame))
            {
                ar.FailPayload(ErrorCode.InvalidArgument);
                break;
            }

            Items.Add(frame);
        }

        ar.EndArray();
    }

    /// The word from `at` to the next space (or the end), and `at` past that space. A word is never
    /// empty: two spaces in a row are not the form.
    private static bool NextWord(string line, ref int at, out ReadOnlySpan<char> outWord)
    {
        outWord = default;
        if (at >= line.Length)
        {
            return false;
        }

        int space = line.IndexOf(' ', at);
        int end = (space < 0) ? line.Length : space;
        if (end == at)
        {
            return false;
        }

        outWord = line.AsSpan(at, end - at);
        at = (space < 0) ? line.Length + 1 : space + 1;
        return true;
    }

    private static bool NextInt(string line, ref int at, out int outValue)
    {
        outValue = 0;
        return NextWord(line, ref at, out ReadOnlySpan<char> word)
            && int.TryParse(word, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture,
                out outValue);
    }

    private static bool NextFloat(string line, ref int at, out float outValue)
    {
        outValue = 0.0f;
        return NextWord(line, ref at, out ReadOnlySpan<char> word)
            && float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture,
                out outValue);
    }
}
