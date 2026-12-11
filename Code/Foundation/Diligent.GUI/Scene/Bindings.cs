using System;
using System.Collections.Generic;
using Diligent.I18N;

namespace Diligent.GUI;

// Node's bindings by name: any reflected property, its type's or a base's, found by its own name
// or the CSS name markup writes it by, binds to an expression converted to the property's type.
// Native code and markup bind any widget's properties this way, a library's included; the
// properties a user changes write back; a translatable property binds to a key of the GUI's
// Localization.
//
// THE WRITE IS NOT A READ. Every binding body sets the property inside Observer.Untracked, so
// setting a property does not make the binding depend on the property it just wrote. Without that,
// every binding would re-run itself forever.
//
// BINDING A PROPERTY REPLACES ITS BINDING rather than adding a second one, which BindFor does by
// matching on the property and the direction. A property with two live bindings would flicker
// between them with no way to say which wins.
//
// A TRANSLATION ENDS WHEN THE PROPERTY IS BOUND TO SOMETHING ELSE. BindProperty drops any recorded
// translation of that property first, and BindTranslation records its own AFTER binding, because
// its own call to BindProperty would otherwise remove the record it just made. That ordering is
// the only reason the record survives.
//
// THE COUNT IS PASSED AS TEXT, not as a number. The Beef's comment gives the reason: a translation
// prints the count the way it prints any number in the sentence, so handing it along as text keeps
// one formatting path instead of two.
//
// A FALLBACK IS FOR A WIDGET'S OWN LABEL, such as "OK" standing behind "gui.ok": it shows when no
// table names the key, where an empty fallback shows the key itself, as markup's `@key` does.
//
// THE BEEF'S VARIANT PLUMBING IS GONE. Its bindings passed System.Variant and disposed each value;
// this port models a property value as `object?` throughout, so TextVariant(x) is just x, and
// ConvertVariant is GuiValue.TryCoerce. Nothing is owned, so none of the disposal survives.

public partial class Node
{
    /// Binds the reflected property named `name`, this node's type's or a base's, to
    /// `expression`'s value, converted to the property's type. False when the node has no such
    /// writable property.
    public bool BindProperty(ReadOnlySpan<char> name, Func<object?> expression)
    {
        ArgumentNullException.ThrowIfNull(expression);

        GuiPropertyInfo? property = GuiType.Find(name);
        if ((property == null) || !property.CanWrite)
        {
            return false;
        }

        // Bound again, a translation of it ends. See the file comment on the ordering.
        for (int i = 0; i < m_translations.Count; i++)
        {
            if (GuiType.Find(m_translations[i].Property) == property)
            {
                m_translations.RemoveAt(i);
                break;
            }
        }

        BindFor(property, false, () =>
        {
            object? value = expression();

            // The write is not a read. A value that does not convert to the property's type
            // sets nothing.
            Observer.Untracked(() => property.Set(this, value));
        });

        return true;
    }

    /// The reverse: `write` takes the property's value now and whenever it changes, as when the
    /// user moved a slider or typed. Only for the properties a widget's user changes, marked
    /// TwoWay; false for any other.
    public bool BindPropertyBack(ReadOnlySpan<char> name, Action<object?> write)
    {
        ArgumentNullException.ThrowIfNull(write);

        GuiPropertyInfo? property = GuiType.Find(name);
        if ((property == null) || !property.IsTwoWay)
        {
            return false;
        }

        BindFor(property, true, () =>
        {
            // Followed.
            object? value = property.Get(this);
            Observer.Untracked(() => write(value));
        });

        return true;
    }

    /// Binds `property` to `model`'s value `key`, as markup's `{{key}}` does: it follows the
    /// value, and writes it back when the property is one the user changes. False when the node
    /// has no such writable property.
    public bool BindData(ReadOnlySpan<char> property, DataModel model, ReadOnlySpan<char> key)
    {
        ArgumentNullException.ThrowIfNull(model);

        string name = key.ToString();
        if (!BindProperty(property, () => model.Get(name)))
        {
            return false;
        }

        BindPropertyBack(property, value => model.Set(name, value));
        return true;
    }

    /// Binds reflected property `property`, one marked Translatable, to the text of `key` in the
    /// GUI's Localization: resolved now and again when the language changes, the node joins a
    /// GUI, or a named argument changes. With a count, the key's plural form for it, `{0}` the
    /// count and `args` from `{1}`; else `args` from `{0}`. A key shows as written while no
    /// Localization is set or auto-translation is off. False when the property is none such.
    /// See the file comment on the fallback.
    public bool BindTranslation(ReadOnlySpan<char> property, ReadOnlySpan<char> key,
        DataModel? data, TranslationArgument? count, ReadOnlySpan<TranslationArgument> args,
        ReadOnlySpan<char> fallback = default)
    {
        GuiPropertyInfo? info = GuiType.Find(property);
        if ((info == null) || !info.IsTranslatable)
        {
            return false;
        }

        string keyText = key.ToString();
        string fallbackText = fallback.ToString();

        TranslationArgument? countCopy = null;
        if (count != null)
        {
            countCopy = new TranslationArgument();
            countCopy.Set(count);
        }

        List<TranslationArgument> argsCopy = [];
        foreach (TranslationArgument a in args)
        {
            TranslationArgument copy = new TranslationArgument();
            copy.Set(a);
            argsCopy.Add(copy);
        }

        bool bound = BindProperty(property, () =>
        {
            // The GUI it is in: a binding made before it joins one reruns when it does.
            SceneRoot? root = ObserveSceneRoot();
            Localization? loc = root?.Context.Localization;
            root?.Context.TrackLanguage();

            if ((loc == null) || !IsAutoTranslating)
            {
                return (fallbackText.Length != 0) ? fallbackText : keyText;
            }

            if ((fallbackText.Length != 0) && !loc.Has(keyText))
            {
                // No table names it: the widget's own.
                return fallbackText;
            }

            // Arguments as text, a named one read from the GUI's data and followed. The count
            // goes as text too; see the file comment.
            List<object?> values = [];
            long n = 0;
            if (countCopy != null)
            {
                object? raw = BindingsDetail.ArgumentValue(countCopy, data);
                if (GuiValue.TryCoerce(raw, typeof(long), out object? c) && (c != null))
                {
                    n = (long)c;
                }

                values.Add(n.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            foreach (TranslationArgument a in argsCopy)
            {
                values.Add(GuiValue.Format(BindingsDetail.ArgumentValue(a, data)));
            }

            if (countCopy != null)
            {
                return loc.FormatPlural(keyText, n, [.. values]);
            }

            return (argsCopy.Count != 0)
                ? loc.Format(keyText, [.. values])
                : loc.Text(keyText);
        });

        if (!bound)
        {
            return false;
        }

        // Recorded by the property's own name, which the inspector asks by, AFTER the binding.
        // See the file comment on the ordering.
        m_translations.Add(new TranslatedProperty
        {
            Property = info.Name,
            Key = keyText,
        });

        return true;
    }

    /// BindTranslation with no arguments and no fallback: markup's `@key`, or a count alone.
    public bool BindTranslation(ReadOnlySpan<char> property, ReadOnlySpan<char> key,
        DataModel? data = null, TranslationArgument? count = null) =>
        BindTranslation(property, key, data, count, default, default);
}

/// What Bindings keeps out of the public surface.
internal static class BindingsDetail
{
    /// A translation's argument as a value: a named one read from `data`, which a binding
    /// follows, anything else its text.
    public static object? ArgumentValue(Node.TranslationArgument argument, DataModel? data)
    {
        ArgumentNullException.ThrowIfNull(argument);

        return (argument.IsName && (data != null)) ? data.Get(argument.Text) : argument.Text;
    }
}
