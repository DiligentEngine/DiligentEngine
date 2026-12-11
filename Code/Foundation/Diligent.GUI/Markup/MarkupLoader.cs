using System;
using System.Collections.Generic;
using Diligent.Core.Logging;
using Diligent.Fonts;
using Diligent.Xml;

namespace Diligent.GUI;

// Inflating a widget tree from XML markup.
//
// An element name is a tag the loader's element table resolves to a registered element type;
// nested elements become children; an element it does not know is left out with a warning.
//
// ATTRIBUTES ARE APPLIED IN TIERS, and the order is the whole design:
//   - `id` and `class` set the widget's CSS identity,
//   - a value starting with `@` on a translatable property is a translation key, with
//     `<prop>-count` and `<prop>-args` beside it; `@@` is a literal @,
//   - a value holding `{{name}}` binds the reflected property of that name to the loader's data
//     model, writing back where the property is one the user changes,
//   - an attribute the widget claims is consumed structurally,
//   - everything else is treated as an inline CSS property.
//
// That last tier is why the whole CSS vocabulary works in markup for free, and why an unknown
// attribute is a WARNING rather than an error: it is still applied as inline style, because the
// style system may know a property this loader does not.
//
// AN INLINE STYLE IS BOTH APPLIED AND KEPT. The Beef's comment on the second call says why: the
// resolved value is applied now, and the declaration is kept on the node because it must outrank
// the sheets at every later restyle, not just this once.
//
// A `<template>` CHILD IS NOT INFLATED. It is written back out as markup and handed to its parent
// to keep, so an item view can make a row from it per item. This is where ItemView's templated
// rows come from.
//
// AN ELEMENT THAT CANNOT BE MADE TAKES ITS SUBTREE WITH IT, and says so. Silence here would make a
// typo in a tag name look like a layout bug.

/// A run of a `{{...}}` template: literal text, or a name.
public partial class MarkupTemplatePart
{
    public string Text { get; set; } = string.Empty;

    public bool IsName { get; set; }

    public void Set(MarkupTemplatePart other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Text = other.Text;
        IsName = other.IsName;
    }
}

/// An attribute an item view's row fills from its item, as `text="{{item.Name}}"`.
public partial class ItemBinding
{
    /// In the row's content, which owns it.
    public Node? Target { get; set; }

    public string Attribute { get; set; } = string.Empty;

    public List<MarkupTemplatePart> Parts { get; } = [];

    /// Copies `other`, its parts deeply, since a template's parts are rewritten per row.
    public void Set(ItemBinding other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Target = other.Target;
        Attribute = other.Attribute;
        Parts.Clear();
        foreach (MarkupTemplatePart part in other.Parts)
        {
            MarkupTemplatePart copy = new MarkupTemplatePart();
            copy.Set(part);
            Parts.Add(copy);
        }
    }
}

public partial class MarkupLoader
{
    private readonly ElementSet m_elements;
    private readonly ResourceProvider? m_resources;
    private readonly IFontService? m_fontService;
    private readonly LengthContext m_lengths;

    private DataModel? m_data;

    /// Borrowed.
    private List<ItemBinding>? m_itemBindings;

    /// Borrowed: where what it drops goes. Null means the log.
    private List<GuiDiagnostic>? m_diagnostics;

    /// `elements` is what the markup may create; `resources` and `fontService` are what the
    /// inline style loads images and resolves fonts with.
    public MarkupLoader(ElementSet elements, ResourceProvider? resources = null,
        IFontService? fontService = null)
        : this(elements, resources, fontService, new LengthContext())
    {
    }

    public MarkupLoader(ElementSet elements, ResourceProvider? resources,
        IFontService? fontService, LengthContext lengths)
    {
        ArgumentNullException.ThrowIfNull(elements);

        m_elements = elements;
        m_resources = resources;
        m_fontService = fontService;
        m_lengths = lengths;
    }

    /// Where what it drops, and a parse error, go instead of the log: a cook's warnings and
    /// errors. Null means the log.
    public void SetDiagnostics(List<GuiDiagnostic>? diagnostics) => m_diagnostics = diagnostics;

    /// The data model `{{name}}` values bind to; without one they stay as written.
    public void SetDataModel(DataModel? model) => m_data = model;

    /// Records `{{item...}}` and `{{index}}` attributes here, for a row to fill, instead of
    /// applying them.
    public void SetItemBindings(List<ItemBinding>? bindings) => m_itemBindings = bindings;

    /// Applies one attribute as markup does: the widget's own, else inline CSS. What a row's
    /// item binding writes.
    public static void ApplyAttribute(Node? node, ReadOnlySpan<char> name,
        ReadOnlySpan<char> value)
    {
        if (node is not UINode uinode)
        {
            return;
        }

        if (!uinode.SetMarkupAttribute(name, value))
        {
            uinode.SetInlineStyle(name, value);
        }
    }

    /// Inflates the root element of `markup` into a widget tree; null on a parse error or an
    /// unknown root element.
    public Node? LoadFromString(ReadOnlySpan<char> markup)
    {
        XmlDocument document = new XmlDocument();
        XmlResult result = document.Parse(markup.ToString());
        if (result != XmlResult.Ok)
        {
            Report(GuiDiagnostic.Severity.Error, (uint)Diligent.Core.Math.Max(document.ErrorLine, 0),
                $"the markup does not parse: {result.Describe()}");
            return null;
        }

        XmlElement? root = FirstElementChild(document);
        if (root == null)
        {
            Report(GuiDiagnostic.Severity.Error, 0, "the markup has no element");
            return null;
        }

        return Inflate(root);
    }

    /// Where `needle` starts in `text` at or after `from`; text.Length when it does not.
    public static int FindFrom(ReadOnlySpan<char> text, ReadOnlySpan<char> needle, int from)
    {
        for (int i = from; i + needle.Length <= text.Length; i++)
        {
            if (text.Slice(i, needle.Length).SequenceEqual(needle))
            {
                return i;
            }
        }

        return text.Length;
    }

    /// Splits `text` into its literal runs and `{{name}}`s, names trimmed, added to `parts`;
    /// false when a `{{` is not closed or a name is empty.
    public static bool SplitTemplate(ReadOnlySpan<char> text, List<MarkupTemplatePart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);

        int at = 0;
        while (at < text.Length)
        {
            int open = FindFrom(text, "{{", at);
            if (open > at)
            {
                parts.Add(new MarkupTemplatePart { Text = text[at..open].ToString() });
            }

            if (open == text.Length)
            {
                break;
            }

            int start = open + 2;
            int close = FindFrom(text, "}}", start);
            if (close == text.Length)
            {
                return false;
            }

            ReadOnlySpan<char> name = ParseUtil.Trim(text[start..close]);
            if (name.Length == 0)
            {
                return false;
            }

            parts.Add(new MarkupTemplatePart { Text = name.ToString(), IsName = true });
            at = close + 2;
        }

        return true;
    }

    /// Whether a value names the item a row shows: `{{item}}`, `{{item.X}}` or `{{index}}`.
    public static bool IsItemTemplate(ReadOnlySpan<char> value) =>
        (FindFrom(value, "{{item", 0) < value.Length)
        || (FindFrom(value, "{{index", 0) < value.Length)
        || (FindFrom(value, "{{ item", 0) < value.Length)
        || (FindFrom(value, "{{ index", 0) < value.Length);

    public static XmlElement? FirstElementChild(XmlNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        for (XmlNode? c = node.FirstChild; c != null; c = c.NextSibling)
        {
            if (c.NodeType == XmlNodeType.Element)
            {
                return (XmlElement)c;
            }
        }

        return null;
    }

    /// Said: into the diagnostics when given, else to the log.
    private void Report(GuiDiagnostic.Severity level, uint line, string message)
    {
        if (m_diagnostics != null)
        {
            m_diagnostics.Add(new GuiDiagnostic
            {
                Level = level,
                Line = line,
                Message = message,
            });
            return;
        }

        GlobalLogger.Log(LogLevel.Warning, $"GUI: markup: {message}");
    }
}
