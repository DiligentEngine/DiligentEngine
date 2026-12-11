using System;
using System.Collections.Generic;
using Diligent.Xml;

namespace Diligent.GUI;

// Inflating one element, and its subtree, into widgets.
//
// THE ATTRIBUTE TIERS RUN IN A FIXED ORDER and the order is the design. Translation keys first,
// since `@` prefixes anything; then `id` and `class`, which are the widget's CSS identity and never
// style; then item bindings, which a row fills rather than this loader; then data bindings; then
// what the widget claims structurally; and inline CSS last, as the catch-all.
//
// INLINE CSS IS THE CATCH-ALL, AND THAT IS WHY AN UNKNOWN ATTRIBUTE IS A WARNING RATHER THAN AN
// ERROR. The style system may know a property this loader does not, so the declaration is still
// applied; but a silent drop would make a typo look like a layout bug, so it is said.
//
// AN INLINE STYLE IS APPLIED *AND* KEPT. Two calls, not one: the resolved value is applied now, and
// the declaration is kept on the node because it must outrank the sheets at every later restyle.
//
// A `<template>` CHILD IS NOT INFLATED. It is written back out as markup and handed to its parent
// to keep, so an item view can build a row from it per item. This is where templated rows come
// from, and it is the one place the loader turns a tree back into text.
//
// AN ELEMENT NO TYPE MAKES TAKES ITS SUBTREE WITH IT, and says so. Silence would make a misspelled
// tag look like a styling or layout problem rather than a typo.
//
// A CHILD GOES TO ITS PARENT'S ChildHost, NOT TO THE PARENT. A scroller's children belong in its
// content, a window's in its body, and a tree view's become model rows; asking the parent where to
// put them is what makes all three work with no special case here.

public partial class MarkupLoader
{
    private Node? Inflate(XmlElement element)
    {
        Node? widget = m_elements.Create(element.TagName);
        if (widget == null)
        {
            // An element this GUI does not make: a typo, or one its element set leaves out.
            // Said, rather than the subtree vanishing without a word.
            Report(GuiDiagnostic.Severity.Warning, element.Line,
                $"no element <{element.TagName}>; it and what it holds are left out");
            return null;
        }

        UINode? uinode = widget as UINode;
        UIWidget? uiwidget = widget as UIWidget;

        ResolvedStyle inlineStyle = new ResolvedStyle();
        foreach (XmlAttribute attr in element.Attributes)
        {
            ApplyAttributeTiers(element, widget, uinode, uiwidget, attr, inlineStyle);
        }

        if (uinode != null)
        {
            StyleApplier.ApplyStyle(uinode, inlineStyle, m_resources, m_fontService, m_lengths);
        }

        for (XmlElement? child = element.FirstChildElement; child != null;
            child = child.NextSiblingElement)
        {
            if (string.Equals(child.TagName, "template", StringComparison.Ordinal))
            {
                // Kept as markup by its parent, to make nodes from later. See the file comment.
                XmlElement? body = child.FirstChildElement;
                if ((uinode != null) && (body != null))
                {
                    System.Text.StringBuilder markup = new System.Text.StringBuilder();
                    XmlWriter writer = new XmlWriter(markup);
                    writer.WriteNode(body);
                    uinode.SetMarkupTemplate(child.GetAttribute("type"), writer.Output);
                }

                continue;
            }

            Node? childWidget = Inflate(child);
            if (childWidget != null)
            {
                // A scroller's content, a window's. See the file comment.
                widget.ChildHost.AddChild(childWidget);
            }
        }

        return widget;
    }

    /// One attribute, through the tiers in order. See the file comment.
    private void ApplyAttributeTiers(XmlElement element, Node widget, UINode? uinode,
        UIWidget? uiwidget, XmlAttribute attr, ResolvedStyle inlineStyle)
    {
        string name = attr.Name;
        ReadOnlySpan<char> value = attr.Value;

        // A translated text, its count and arguments in `<prop>-count` and `<prop>-args`; `@@`
        // is a literal @.
        if (IsTranslationExtra(element, name))
        {
            return;
        }

        if ((value.Length > 1) && (value[0] == '@'))
        {
            if (value[1] == '@')
            {
                value = value[1..];
            }
            else if (BindTranslated(element, widget, name, value[1..]))
            {
                return;
            }
        }

        if (string.Equals(name, "id", StringComparison.Ordinal))
        {
            if (uiwidget != null)
            {
                uiwidget.Id = value.ToString();
            }

            return;
        }

        if (string.Equals(name, "class", StringComparison.Ordinal))
        {
            if (uiwidget != null)
            {
                uiwidget.AddClasses(value);
            }

            return;
        }

        if ((m_itemBindings != null) && IsItemTemplate(value))
        {
            ItemBinding binding = new ItemBinding
            {
                Target = widget,
                Attribute = name,
            };
            if (SplitTemplate(value, binding.Parts))
            {
                m_itemBindings.Add(binding);
                return;
            }
        }

        if ((m_data != null) && (FindFrom(value, "{{", 0) < value.Length)
            && Bind(widget, name, value))
        {
            return;
        }

        if ((uinode != null) && uinode.SetMarkupAttribute(name, value))
        {
            return;
        }

        if (!IsStyleName(uinode, name))
        {
            Report(GuiDiagnostic.Severity.Warning, attr.Line,
                $"<{element.TagName}> has no attribute or style property '{name}'");
        }

        // An inline CSS property: applied now, and kept. See the file comment.
        inlineStyle.Set(name, value);
        if (uinode != null)
        {
            // Kept: it outranks the sheets at every restyle.
            uinode.SetInlineStyle(name, value);
        }
    }

    /// Whether an attribute names something a style sets: a property the sheets know, a
    /// shorthand of them, a custom property, or a property the widget's type takes by its CSS
    /// name.
    private static bool IsStyleName(UINode? node, ReadOnlySpan<char> name)
    {
        // A shorthand by its name: a value holding var() is only expanded once substituted.
        if ((StyleProperties.FindStyleProperty(name) != null)
            || StyleProperties.IsStyleShorthand(name)
            || ((name.Length > 2) && (name[0] == '-') && (name[1] == '-')))
        {
            return true;
        }

        return (node != null) && (node.GuiType.FindCss(name) != null);
    }

    /// A property's "-count" or "-args" attribute, beside that property set to an @key: the
    /// translation's count and arguments, which BindTranslated reads. Any other attribute so
    /// named is the widget's own, as "animation-iteration-count" is.
    public static bool IsTranslationExtra(XmlElement element, ReadOnlySpan<char> name)
    {
        ArgumentNullException.ThrowIfNull(element);

        ReadOnlySpan<char> baseName = default;
        ReadOnlySpan<string> suffixes = ["-count", "-args"];
        foreach (string suffix in suffixes)
        {
            if ((name.Length > suffix.Length)
                && name[^suffix.Length..].Equals(suffix, StringComparison.Ordinal))
            {
                baseName = name[..^suffix.Length];
            }
        }

        if (baseName.Length == 0)
        {
            return false;
        }

        string value = element.GetAttribute(baseName.ToString());
        return (value.Length > 1) && (value[0] == '@') && (value[1] != '@');
    }

    /// One argument: `{{name}}` reads the GUI's data, anything else is itself.
    public static Node.TranslationArgument TranslationArgumentOf(ReadOnlySpan<char> text)
    {
        ReadOnlySpan<char> trimmed = ParseUtil.Trim(text);
        Node.TranslationArgument argument = new Node.TranslationArgument();
        if ((trimmed.Length > 4) && trimmed[..2].Equals("{{", StringComparison.Ordinal)
            && trimmed[^2..].Equals("}}", StringComparison.Ordinal))
        {
            argument.Text = ParseUtil.Trim(trimmed[2..^2]).ToString();
            argument.IsName = true;
            return argument;
        }

        argument.Text = trimmed.ToString();
        return argument;
    }

    /// Binds `property` of `node` to the translation `key`, with the count and arguments written
    /// beside it; false when the property is not translatable.
    public bool BindTranslated(XmlElement element, Node node, ReadOnlySpan<char> property,
        ReadOnlySpan<char> key)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(node);

        string countName = string.Concat(property, "-count");
        string argsName = string.Concat(property, "-args");

        Node.TranslationArgument? count = null;
        List<Node.TranslationArgument> args = [];

        foreach (XmlAttribute attr in element.Attributes)
        {
            if (string.Equals(attr.Name, countName, StringComparison.Ordinal))
            {
                count = TranslationArgumentOf(attr.Value);
            }
            else if (string.Equals(attr.Name, argsName, StringComparison.Ordinal))
            {
                ReadOnlySpan<char> list = attr.Value;
                int start = 0;
                for (int i = 0; i <= list.Length; i++)
                {
                    if ((i == list.Length) || (list[i] == ','))
                    {
                        args.Add(TranslationArgumentOf(list[start..i]));
                        start = i + 1;
                    }
                }
            }
        }

        return node.BindTranslation(property, key, m_data, count,
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(args));
    }

    /// Binds `property` of `node` to the template `value`: one `{{name}}` alone follows the
    /// value as it is, and writes it back where the property allows; text around names follows
    /// the text built from them. False when nothing bound, so the attribute is handled as
    /// written.
    public bool Bind(Node node, ReadOnlySpan<char> property, ReadOnlySpan<char> value)
    {
        ArgumentNullException.ThrowIfNull(node);

        List<MarkupTemplatePart> parts = [];
        if (!SplitTemplate(value, parts) || (parts.Count == 0))
        {
            return false;
        }

        if ((parts.Count == 1) && parts[0].IsName)
        {
            return node.BindData(property, m_data!, parts[0].Text);
        }

        DataModel model = m_data!;
        return node.BindProperty(property, () =>
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            foreach (MarkupTemplatePart part in parts)
            {
                if (part.IsName)
                {
                    text.Append(GuiValue.Format(model.Get(part.Text)));
                }
                else
                {
                    text.Append(part.Text);
                }
            }

            return text.ToString();
        });
    }
}
