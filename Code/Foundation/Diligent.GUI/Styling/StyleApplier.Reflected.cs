using System;
using Diligent.Core;

namespace Diligent.GUI;

// The reflected properties a sheet sets by their CSS names, such as a library widget's own.
//
// THIS IS WHAT LETS A WIDGET BE STYLED WITH NO APPLIER CODE OF ITS OWN. A property the style table
// does not name is looked up on the widget's reflected type by its CSS name, and set through its
// setter. Nothing here knows what any particular widget has.
//
// EACH PROPERTY IS IN ONE OF THREE STATES, and the whole of this file is about telling them apart:
// the SHEET's while a sheet sets it, the NODE's OWN once the sheet stops, and CODE's once code has
// changed it. The node's own value is captured the first time a sheet touches the property, so
// there is something to go back to.
//
// CODE IS DETECTED BY COMPARISON, not by a hook. Every write records what the property read as
// afterwards; if it reads as something else next time round, something other than the sheet wrote
// it, so the property becomes code's and the sheet leaves it alone from then on. That is the only
// way to notice a plain setter call, and it is why the recorded text has to be read back AFTER the
// set rather than assumed to equal what was written: a setter that clamps or rounds would
// otherwise look like code on the very next restyle.
//
// A VALUE THE PROPERTY ALREADY HOLDS IS NOT WRITTEN AGAIN. The Beef's comment gives the case:
// a list rebuilding its rows restyles them, and a restyle that ran every setter would run them
// again every frame. The comparison is made AS TEXT, which is what lets a value with no equality
// of its own, such as a colour, still be compared.
//
// GOING BACK IS GUARDED THE SAME WAY. A property the sheet no longer sets is restored to the
// node's own value only when it still reads as what the sheet last wrote; otherwise code owns it
// and the restore would throw away code's value.

internal static partial class StyleApplierDetail
{
    /// `text` as a value of the property's type; null when it does not convert.
    public static object? ParseForProperty(GuiPropertyInfo property, ReadOnlySpan<char> value,
        LengthContext lengths)
    {
        ArgumentNullException.ThrowIfNull(property);

        ReadOnlySpan<char> text = ParseUtil.Trim(value);
        Type type = property.ValueType;

        if (type == typeof(float))
        {
            float? px = CSSValues.ResolveLength(text, lengths);
            return px.HasValue ? px.Value : null;
        }

        if (type == typeof(Color))
        {
            Color? c = CSSValues.ParseColor(text);
            return c.HasValue ? c.Value : null;
        }

        if (type == typeof(bool))
        {
            bool? b = CSSValues.ParseBool(text);
            return b.HasValue ? b.Value : null;
        }

        if (type == typeof(string))
        {
            return text.ToString();
        }

        // Any other type a value converts to, such as a column count or a maximum length.
        return GuiValue.TryCoerce(text.ToString(), type, out object? coerced) ? coerced : null;
    }

    /// `value` as text; empty for a value with none.
    public static string ValueText(object? value) => GuiValue.Format(value);

    /// The property's value on `node` now, as text.
    public static string CurrentText(GuiPropertyInfo property, object node) =>
        ValueText(property.Get(node));

    /// The reflected properties a sheet sets by their CSS names. See the file comment on the
    /// three states.
    public static void ApplyReflected(UINode node, ResolvedStyle style, LengthContext lengths)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(style);

        System.Collections.Generic.List<UINode.StyledProperty> records = node.StyledProperties;
        GuiTypeInfo typeInfo = node.GuiType;

        foreach (ResolvedProperty p in style.Properties)
        {
            if (ResolvedStyle.IsCustomProperty(p.Name)
                || (StyleProperties.FindStyleProperty(p.Name) != null))
            {
                continue;
            }

            GuiPropertyInfo? property = typeInfo.FindCss(p.Name);
            if (property == null)
            {
                continue;
            }

            UINode.StyledProperty? record = null;
            foreach (UINode.StyledProperty r in records)
            {
                if (string.Equals(r.Name, p.Name, StringComparison.Ordinal))
                {
                    record = r;
                }
            }

            if (record == null)
            {
                // The node's own value, to go back to. See the file comment.
                record = new UINode.StyledProperty
                {
                    Name = p.Name,
                    Own = property.Get(node),
                };
                records.Add(record);
            }

            if (record.Code)
            {
                continue;
            }

            string current = CurrentText(property, node);
            if ((record.Written.Length != 0)
                && !string.Equals(current, record.Written, StringComparison.Ordinal))
            {
                // Code set it since: code's now. See the file comment.
                record.Code = true;
                continue;
            }

            object? value = ParseForProperty(property, p.Value, lengths);
            if (value == null)
            {
                continue;
            }

            // A value it holds already is not written again. See the file comment.
            string next = ValueText(value);
            if ((current.Length != 0) && string.Equals(next, current, StringComparison.Ordinal))
            {
                record.Written = current;
                continue;
            }

            property.Set(node, value);

            // Read back AFTER the set, so a setter that clamps does not look like code.
            record.Written = CurrentText(property, node);
        }

        // What the sheet set and sets no more: back to the node's own value.
        foreach (UINode.StyledProperty r in records)
        {
            if (r.Code || (r.Written.Length == 0) || style.Has(r.Name))
            {
                continue;
            }

            GuiPropertyInfo? property = typeInfo.FindCss(r.Name);
            if (property == null)
            {
                continue;
            }

            string current = CurrentText(property, node);
            if (!string.Equals(current, r.Written, StringComparison.Ordinal))
            {
                r.Code = true;
            }
            else
            {
                property.Set(node, r.Own);
            }

            r.Written = string.Empty;
        }
    }
}
