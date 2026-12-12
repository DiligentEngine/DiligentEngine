using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Diligent.Editor.Fonts;

/// The raster ramp's size list as the page shows and parses it: comma separated pixel sizes, each
/// above zero and at most 512, one decimal shown when it is not whole.
public static class FontSizes
{
    /// False, `outSizes` untouched, on junk, an empty list or an out of range size.
    public static bool Parse(string text, List<float> outSizes)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(outSizes);

        List<float> parsed = [];
        double value = 0.0;
        double fraction = 0.0;
        bool inNumber = false;
        bool inFraction = false;
        for (int i = 0; i <= text.Length; i++)
        {
            char c = (i < text.Length) ? text[i] : ',';
            if ((c >= '0') && (c <= '9'))
            {
                if (inFraction)
                {
                    fraction *= 0.1;
                    value += (c - '0') * fraction;
                }
                else
                {
                    value = (value * 10.0) + (c - '0');
                }

                inNumber = true;
            }
            else if ((c == '.') && inNumber && !inFraction)
            {
                inFraction = true;
                fraction = 1.0;
            }
            else if ((c == ',') || (c == ' ') || (c == '\t') || (c == ';'))
            {
                if (inNumber)
                {
                    if ((value <= 0.0) || (value > 512.0))
                    {
                        return false;
                    }

                    parsed.Add((float)value);
                    value = 0.0;
                    inNumber = false;
                    inFraction = false;
                }
            }
            else
            {
                // A junk character.
                return false;
            }
        }

        if (parsed.Count == 0)
        {
            return false;
        }

        outSizes.Clear();
        outSizes.AddRange(parsed);
        return true;
    }

    public static string Format(List<float> sizes)
    {
        ArgumentNullException.ThrowIfNull(sizes);

        StringBuilder text = new StringBuilder();
        for (int i = 0; i < sizes.Count; i++)
        {
            if (i != 0)
            {
                _ = text.Append(", ");
            }

            float s = sizes[i];
            int whole = (int)s;
            int tenth = (int)(((s - whole) * 10.0f) + 0.5f);
            _ = (tenth != 0)
                ? text.Append(CultureInfo.InvariantCulture, $"{whole}.{tenth}")
                : text.Append(CultureInfo.InvariantCulture, $"{whole}");
        }

        return text.ToString();
    }
}
