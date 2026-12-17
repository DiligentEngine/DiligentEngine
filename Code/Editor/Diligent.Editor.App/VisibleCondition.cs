using System;
using System.Globalization;

namespace Diligent.Editor.App;

/// A [VisibleWhen] condition: "prop", or "prop=1,2" of its raw integer. One that does not read so
/// (no name, an empty or non-integer value) hides nothing.
public static class VisibleCondition
{
    /// The property the condition reads; empty for one that hides nothing.
    public static string PropertyOf(string condition)
    {
        ArgumentNullException.ThrowIfNull(condition);

        int eq = condition.IndexOf('=', StringComparison.Ordinal);
        if (eq < 0)
        {
            return condition;
        }

        foreach (string listed in condition[(eq + 1)..].Split(','))
        {
            if (!long.TryParse(listed.Trim(), CultureInfo.InvariantCulture, out _))
            {
                return string.Empty;
            }
        }

        return condition[..eq];
    }

    /// Whether `value` (a bool's nought or one) meets the condition: nonzero, or one of the integers
    /// listed. For a condition that names a property (PropertyOf).
    public static bool Met(string condition, long value)
    {
        ArgumentNullException.ThrowIfNull(condition);

        int eq = condition.IndexOf('=', StringComparison.Ordinal);
        if (eq < 0)
        {
            return value != 0;
        }

        foreach (string listed in condition[(eq + 1)..].Split(','))
        {
            if (long.TryParse(listed.Trim(), CultureInfo.InvariantCulture, out long number)
                && (number == value))
            {
                return true;
            }
        }

        return false;
    }
}
