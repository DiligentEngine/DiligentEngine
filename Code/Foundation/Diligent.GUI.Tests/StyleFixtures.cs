using System;
using System.Collections.Generic;

namespace Diligent.GUI.Tests;

/// What the selector, sheet, cascade and parser suites share.
///
/// NO RELEASE, WHERE THE BEEF'S FIXTURES RELEASED EVERY WIDGET. The Beef's `Widget` handed back a
/// widget the caller had to release, and `Row` released its parent and every child in its
/// destructor; the collector does that here, so each helper simply returns the widget and the
/// suites lose the `defer w.ReleaseRef()` that followed every one of these calls.
public static class StyleFixtures
{
    /// A new widget tagged `tag`.
    public static UIWidget Widget(ReadOnlySpan<char> tag)
    {
        UIWidget w = new UIWidget
        {
            Tag = tag.ToString(),
        };
        return w;
    }

    /// A new widget tagged `tag` with the id `id`.
    public static UIWidget Widget(ReadOnlySpan<char> tag, ReadOnlySpan<char> id)
    {
        UIWidget w = Widget(tag);
        w.Id = id.ToString();
        return w;
    }

    /// Whether `selector` matches `element`.
    public static bool Selects(ReadOnlySpan<char> selector, UIWidget element,
        bool applyPseudo = true) =>
        new StyleSelector(selector).Select(element, applyPseudo);

    /// `selector`'s specificity.
    public static long SpecificityOf(ReadOnlySpan<char> selector) =>
        new StyleSelector(selector).Specificity;

    /// How many rules `css` parses into.
    public static int RuleCountOf(ReadOnlySpan<char> css)
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        return sheet.RuleCount;
    }

    /// Whether any of `all` says something holding `part`.
    public static bool Says(List<GuiDiagnostic> all, ReadOnlySpan<char> part)
    {
        ArgumentNullException.ThrowIfNull(all);

        string text = part.ToString();
        foreach (GuiDiagnostic d in all)
        {
            if (d.Message.Contains(text, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}

/// A parent widget holding a child per letter of its tags: 'b' a button, 'l' a label, in order.
public sealed class Row
{
    private readonly List<UIWidget> m_kids = [];

    public Row(ReadOnlySpan<char> tags)
    {
        foreach (char t in tags)
        {
            UIWidget w = StyleFixtures.Widget((t == 'b') ? "button" : "label");
            Parent.AddChild(w);
            m_kids.Add(w);
        }
    }

    public UIWidget Parent { get; } = new UIWidget();

    public UIWidget this[int i] => m_kids[i];
}
