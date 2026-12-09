using System;
using System.Globalization;

namespace Diligent.GUI;

// Reading a loose value: whether it is a number, what it looks like as text, and coercing it to a
// type a reflected property wants. The generated setters are written against this, so a sheet, a
// markup attribute or a binding can set a float property from the text "0.4" or an int one from a
// double.
//
// WHERE IT CAME FROM, AND WHY IT IS HERE. These are three of the Beef's free functions from
// DataModel.bf (NumberOf, FormatVariant and ConvertVariant). DataModel is inside the module's
// cycle, and the generated setters cannot wait for the cycle, so they come out of it and sit
// beside the tables that use them. What stays behind in DataModel is VariantsEqual, which is the
// one of the group that needs Node, comparing two element references.
//
// NOT NAMED AFTER A VARIANT, deliberately. The Beef's helpers took a `System.Variant`, which is
// the Beef's any-value, and this module ALSO has a Variant of its own, the value a model hands a
// view for a cell. They are not the same thing, so carrying the Beef's names over would say the
// wrong one. A loose value is an `object?` here: a boxed value or a reference, with none of the
// Beef's ownership, since the collector frees what nothing holds.

/// Reading and coercing a loose value.
public static class GuiValue
{
    /// Whether `value` is a number, and what it is as a double. A bool counts as 1 or 0, which is
    /// what lets a checkbox bind to an int.
    public static bool TryNumber(object? value, out double number)
    {
        switch (value)
        {
            case double d:
                number = d;
                return true;

            case float f:
                number = f;
                return true;

            case int i:
                number = i;
                return true;

            case long l:
                number = l;
                return true;

            case uint u:
                number = u;
                return true;

            case ulong ul:
                number = ul;
                return true;

            case bool b:
                number = b ? 1.0 : 0.0;
                return true;

            default:
                number = 0.0;
                return false;
        }
    }

    /// `value` as text: a string as it is, a whole number without a fraction, another number in
    /// its shortest form, a boolean as true or false; empty for anything else.
    public static string Format(object? value)
    {
        if (value is string text)
        {
            return text;
        }

        if (value is bool flag)
        {
            return flag ? "true" : "false";
        }

        if (!TryNumber(value, out double number))
        {
            return string.Empty;
        }

        // A float renders in ITS OWN shortest form (0.4) rather than its widening's, which is
        // where the Beef had to say so and where a cast to double would read 0.4f as
        // 0.4000000059604645.
        if ((value is float single) && (single != (long)single))
        {
            return single.ToString(CultureInfo.InvariantCulture);
        }

        if ((System.Math.Abs(number) < 1e15) && (number == (long)number))
        {
            return ((long)number).ToString(CultureInfo.InvariantCulture);
        }

        return number.ToString(CultureInfo.InvariantCulture);
    }

    /// `value` as a value of `target`: a value already of that type as it is, numbers among the
    /// numeric types and from text, anything to text, and a number or "true"/"false" to bool.
    /// False when it cannot be, and `coerced` is null then.
    ///
    /// The Beef returned an empty Variant for both "it does not convert" and "there was nothing to
    /// convert", which its caller told apart with HasValue. A bool and an out say which here, and
    /// the two cases stay as they were: a null value converts to nothing at all, text included.
    ///
    /// An ENUM target converts only from a value already of that enum, which is the Beef's
    /// behaviour and not an omission: markup and sheets name a case in text, and the case is
    /// looked up in the property's GuiValueInfo.Cases, which is what that list is for, rather than
    /// guessed at here from a number.
    public static bool TryCoerce(object? value, Type target, out object? coerced)
    {
        ArgumentNullException.ThrowIfNull(target);

        coerced = null;
        if (value == null)
        {
            return false;
        }

        if (target == typeof(string))
        {
            coerced = Format(value);
            return true;
        }

        if (value.GetType() == target)
        {
            coerced = value;
            return true;
        }

        bool numeric = TryNumber(value, out double number);
        if (!numeric && (value is string text))
        {
            ReadOnlySpan<char> trimmed = text.AsSpan().Trim();
            if (target == typeof(bool))
            {
                if (trimmed.Equals("true", StringComparison.Ordinal))
                {
                    coerced = true;
                    return true;
                }

                if (trimmed.Equals("false", StringComparison.Ordinal))
                {
                    coerced = false;
                    return true;
                }
            }

            if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture,
                out double parsed))
            {
                number = parsed;
                numeric = true;
            }
        }

        if (!numeric)
        {
            return false;
        }

        // To the nearest, as the Beef rounded it.
        long whole = (long)((number < 0.0) ? number - 0.5 : number + 0.5);
        long unsigned = (whole < 0) ? 0 : whole;

        if (target == typeof(float))
        {
            coerced = (float)number;
        }
        else if (target == typeof(double))
        {
            coerced = number;
        }
        else if (target == typeof(int))
        {
            coerced = (int)whole;
        }
        else if (target == typeof(long))
        {
            coerced = whole;
        }
        else if (target == typeof(uint))
        {
            coerced = (uint)unsigned;
        }
        else if (target == typeof(ulong))
        {
            coerced = (ulong)unsigned;
        }
        else if (target == typeof(bool))
        {
            coerced = number != 0.0;
        }
        else
        {
            return false;
        }

        return true;
    }
}
