using System;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.VG.SVG;

/// Parses an SVG colour string.
public static class SVGColorParser
{
    /// The named colours SVG defines that anything here is likely to use.
    ///
    /// A subset rather than the full list: the rest fail to parse, which an importer reports
    /// rather than guessing a colour for.
    ///
    /// A static readonly array, where the Beef built it per call: it holds no state, and building
    /// thirty entries to answer one name was the cost of Beef's `scope` having no other place to
    /// put a literal table.
    private static readonly (string Name, Color32 Value)[] Named =
    [
        ("black", new Color32(0, 0, 0)),
        ("white", new Color32(255, 255, 255)),
        ("red", new Color32(255, 0, 0)),

        // NOT full green: the SVG keyword is the dark one, and lime is the bright.
        ("green", new Color32(0, 128, 0)),
        ("blue", new Color32(0, 0, 255)),
        ("yellow", new Color32(255, 255, 0)),
        ("cyan", new Color32(0, 255, 255)),
        ("aqua", new Color32(0, 255, 255)),
        ("magenta", new Color32(255, 0, 255)),
        ("fuchsia", new Color32(255, 0, 255)),
        ("gray", new Color32(128, 128, 128)),
        ("grey", new Color32(128, 128, 128)),
        ("silver", new Color32(192, 192, 192)),
        ("maroon", new Color32(128, 0, 0)),
        ("olive", new Color32(128, 128, 0)),
        ("lime", new Color32(0, 255, 0)),
        ("teal", new Color32(0, 128, 128)),
        ("navy", new Color32(0, 0, 128)),
        ("purple", new Color32(128, 0, 128)),
        ("orange", new Color32(255, 165, 0)),
        ("pink", new Color32(255, 192, 203)),
        ("brown", new Color32(165, 42, 42)),
        ("coral", new Color32(255, 127, 80)),
        ("gold", new Color32(255, 215, 0)),
        ("indigo", new Color32(75, 0, 130)),
        ("ivory", new Color32(255, 255, 240)),
        ("khaki", new Color32(240, 230, 140)),
        ("lavender", new Color32(230, 230, 250)),

        // Both parse to a fully transparent colour, so a caller that wanted "no fill" gets
        // something that draws nothing rather than a failure.
        ("none", new Color32(0, 0, 0, 0)),
        ("transparent", new Color32(0, 0, 0, 0)),
    ];

    /// The colour, as the float form vector graphics works in.
    public static Result<Color> Parse(ReadOnlySpan<char> colorString)
    {
        if (ParseBytes(colorString).TryGetValue(out Color32 bytes))
        {
            return ToColor(bytes);
        }

        return ErrorCode.InvalidArgument;
    }

    /// The packed byte form, which is what every syntax here naturally produces.
    private static Result<Color32> ParseBytes(ReadOnlySpan<char> colorString)
    {
        ReadOnlySpan<char> s = SVGScan.Trim(colorString);
        if (s.IsEmpty)
        {
            return ErrorCode.InvalidArgument;
        }

        if (s[0] == '#')
        {
            return ParseHex(s);
        }

        if ((s.Length >= 5) && SVGScan.StartsWith(s, 0, "rgb("))
        {
            return ParseRgb(s);
        }

        return ParseNamed(s);
    }

    private static Result<Color32> ParseHex(ReadOnlySpan<char> s)
    {
        switch (s.Length)
        {
            case 7: // #rrggbb
            {
                if (!HexByte(s, 1).TryGetValue(out byte r)
                    || !HexByte(s, 3).TryGetValue(out byte g)
                    || !HexByte(s, 5).TryGetValue(out byte b))
                {
                    return ErrorCode.InvalidArgument;
                }

                return new Color32(r, g, b);
            }

            case 4: // #rgb
            {
                // Each nibble is DOUBLED, so f becomes ff rather than f0: that is what makes the
                // short form's white actually white.
                if (!HexNibble(s, 1).TryGetValue(out byte r)
                    || !HexNibble(s, 2).TryGetValue(out byte g)
                    || !HexNibble(s, 3).TryGetValue(out byte b))
                {
                    return ErrorCode.InvalidArgument;
                }

                return new Color32((byte)(r | (r << 4)), (byte)(g | (g << 4)),
                    (byte)(b | (b << 4)));
            }

            case 9: // #rrggbbaa
            {
                if (!HexByte(s, 1).TryGetValue(out byte r)
                    || !HexByte(s, 3).TryGetValue(out byte g)
                    || !HexByte(s, 5).TryGetValue(out byte b)
                    || !HexByte(s, 7).TryGetValue(out byte a))
                {
                    return ErrorCode.InvalidArgument;
                }

                return new Color32(r, g, b, a);
            }

            default:
                return ErrorCode.InvalidArgument;
        }
    }

    private static Result<Color32> ParseRgb(ReadOnlySpan<char> s)
    {
        int pos = 4;
        if (!ParseComponent(s, ref pos).TryGetValue(out byte r))
        {
            return ErrorCode.InvalidArgument;
        }

        SVGScan.SkipComma(s, ref pos);
        if (!ParseComponent(s, ref pos).TryGetValue(out byte g))
        {
            return ErrorCode.InvalidArgument;
        }

        SVGScan.SkipComma(s, ref pos);
        if (!ParseComponent(s, ref pos).TryGetValue(out byte b))
        {
            return ErrorCode.InvalidArgument;
        }

        return new Color32(r, g, b);
    }

    private static Result<byte> ParseComponent(ReadOnlySpan<char> s, ref int pos)
    {
        SVGScan.SkipWhitespace(s, ref pos);
        if (!SVGScan.ScanNumber(s, ref pos, out float value))
        {
            return ErrorCode.InvalidArgument;
        }

        return (byte)(int)value;
    }

    private static Result<Color32> ParseNamed(ReadOnlySpan<char> name)
    {
        foreach ((string Name, Color32 Value) entry in Named)
        {
            if (SVGScan.EqualsIgnoreCase(name, entry.Name))
            {
                return entry.Value;
            }
        }

        return ErrorCode.InvalidArgument;
    }

    private static Result<byte> HexValue(char c)
    {
        if ((c >= '0') && (c <= '9'))
        {
            return (byte)(c - '0');
        }

        if ((c >= 'a') && (c <= 'f'))
        {
            return (byte)(c - 'a' + 10);
        }

        if ((c >= 'A') && (c <= 'F'))
        {
            return (byte)(c - 'A' + 10);
        }

        return ErrorCode.InvalidArgument;
    }

    private static Result<byte> HexByte(ReadOnlySpan<char> s, int offset)
    {
        if ((offset + 1) >= s.Length)
        {
            return ErrorCode.InvalidArgument;
        }

        if (!HexValue(s[offset]).TryGetValue(out byte high)
            || !HexValue(s[offset + 1]).TryGetValue(out byte low))
        {
            return ErrorCode.InvalidArgument;
        }

        return (byte)((high << 4) | low);
    }

    private static Result<byte> HexNibble(ReadOnlySpan<char> s, int offset)
    {
        if (offset >= s.Length)
        {
            return ErrorCode.InvalidArgument;
        }

        return HexValue(s[offset]);
    }
}
