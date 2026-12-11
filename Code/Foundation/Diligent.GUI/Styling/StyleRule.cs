using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// A CSS declaration block: one selector paired with a list of name and value declarations.
//
// A DECLARATION'S LONGHANDS ARE PARSED ONCE, by the first cascade that reaches it, and the result
// is kept on the declaration rather than recomputed per element. A sheet's rule may match
// thousands of widgets and its text does not change between them.
//
// THE CACHE IS TWO FLAGS, NOT ONE. `Cached` says the expansion has been attempted; `CacheValid`
// says the result may be reused. A declaration holding var() is attempted and then marked invalid,
// because its value depends on the element's custom properties and must be expanded again for
// each; without the second flag that case would either be re-attempted for ever or wrongly
// shared.
//
// SETTING A DECLARATION AGAIN CLEARS ITS CACHE, which is the whole reason SetProperty does not
// simply append: a sheet edited at run time, or a rule given a property twice, must not keep the
// longhands of the value it no longer has.
//
// A MEDIA CONDITION IS COPIED, NOT HELD. The rule owns its query, so a caller that hands one in
// keeps its own, which is what lets a parser reuse a single query object while reading a block.

/// One longhand a declaration sets, with its value parsed; Kind None when it does not parse.
public partial class StyleLonghandValue
{
    public string Name { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;

    public StyleValue Value { get; } = new StyleValue();

    public void Set(StyleLonghandValue other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Name = other.Name;
        Text = other.Text;
        Value.Set(other.Value);
    }
}

/// One declaration of a rule: a name, its value as written, and its longhands once parsed.
public partial class StyleProperty
{
    public StyleProperty()
    {
    }

    public StyleProperty(ReadOnlySpan<char> name, ReadOnlySpan<char> value,
        bool important = false)
    {
        Name = name.ToString();
        Value = value.ToString();
        Important = important;
    }

    public string Name { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    public bool Important { get; set; }

    /// The expansion has been attempted. See the file comment on the two flags.
    public bool Cached { get; set; }

    /// The expansion may be reused; false for a declaration holding var().
    public bool CacheValid { get; set; }

    /// The longhands this declaration sets, parsed once.
    public List<StyleLonghandValue> Longhands { get; } = [];

    public void Set(StyleProperty other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Name = other.Name;
        Value = other.Value;
        Important = other.Important;
        Cached = other.Cached;
        CacheValid = other.CacheValid;

        Longhands.Clear();
        foreach (StyleLonghandValue l in other.Longhands)
        {
            StyleLonghandValue copy = new StyleLonghandValue();
            copy.Set(l);
            Longhands.Add(copy);
        }
    }
}

public partial class StyleRule
{
    private readonly List<StyleProperty> m_properties = [];
    private readonly MediaQuery m_media = new MediaQuery();

    private readonly StyleSelector m_selector;
    private string m_selectorText = string.Empty;
    private uint m_line;

    public StyleRule() => m_selector = new StyleSelector();

    /// The rule takes `selector` as its own; the Beef transferred ownership of it here.
    public StyleRule(StyleSelector selector) => m_selector = selector;

    public StyleRule(ReadOnlySpan<char> selector) => m_selector = new StyleSelector(selector);

    public StyleSelector Selector => m_selector;

    /// Its selector's specificity, which is what orders it in the cascade.
    public long Specificity => m_selector.Specificity;

    public IReadOnlyList<StyleProperty> Properties => m_properties;

    public int PropertyCount => m_properties.Count;

    /// Its selector as written; empty when it came from no sheet.
    public string SelectorText => m_selectorText;

    /// Its line in its sheet; 0 when it came from no sheet.
    public uint Line => m_line;

    /// The @media condition this rule is nested in; empty means always active. See the file
    /// comment on it being copied.
    public MediaQuery Media
    {
        get => m_media;
        set => m_media.Set(value);
    }

    public void Set(StyleRule other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        m_selector.Set(other.m_selector);

        m_properties.Clear();
        foreach (StyleProperty p in other.m_properties)
        {
            StyleProperty copy = new StyleProperty();
            copy.Set(p);
            m_properties.Add(copy);
        }

        m_media.Set(other.m_media);
        m_selectorText = other.m_selectorText;
        m_line = other.m_line;
    }

    /// Sets, or overrides, a declaration. See the file comment on clearing the cache.
    public void SetProperty(ReadOnlySpan<char> name, ReadOnlySpan<char> value,
        bool important = false)
    {
        foreach (StyleProperty p in m_properties)
        {
            if (name.Equals(p.Name, StringComparison.Ordinal))
            {
                p.Value = value.ToString();
                p.Important = important;

                // Re-expanded and re-parsed on the next cascade.
                p.Cached = false;
                p.CacheValid = false;
                p.Longhands.Clear();
                return;
            }
        }

        m_properties.Add(new StyleProperty(name, value, important));
    }

    /// Where it was written.
    public void SetSource(ReadOnlySpan<char> selectorText, uint line)
    {
        m_selectorText = selectorText.ToString();
        m_line = line;
    }
}
