using System;
using System.Collections.Generic;
using System.Globalization;

namespace Diligent.Xml;

/// An XML property list read into plain values: a dict is a string-keyed dictionary of objects,
/// whose order is not the document's (a reader that needs one sorts), an array a list of objects, a
/// string a string, an integer a long, a real a double, true and false a bool. A date reads as its
/// text and data as its base64 text, which no reader here needs decoded.
///
/// The binary property list is not read: the files this serves (cocos2d sprite sheets and particle
/// systems) are XML.
public static class PropertyList
{
    /// The root value of `text`, a property list document. Fails with the parser's result for
    /// malformed XML, and SyntaxError for a document that is XML but not a property list.
    public static XmlResult Read(string text, out object? outRoot)
    {
        outRoot = null;
        XmlDocument document = new XmlDocument();
        XmlResult parsed = document.Parse(text);
        if (parsed != XmlResult.Ok)
        {
            return parsed;
        }

        XmlElement? root = document.RootElement;
        if ((root == null) || (root.TagName != "plist"))
        {
            return XmlResult.SyntaxError;
        }

        XmlElement? value = FirstElement(root.FirstChild);
        if (value == null)
        {
            return XmlResult.SyntaxError;
        }

        return ReadValue(value, out outRoot);
    }

    /// `dict[key]` when present and of type T.
    public static bool TryGet<T>(Dictionary<string, object> dict, string key, out T outValue)
    {
        ArgumentNullException.ThrowIfNull(dict);

        if (dict.TryGetValue(key, out object? value) && (value is T typed))
        {
            outValue = typed;
            return true;
        }

        outValue = default!;
        return false;
    }

    /// A number under `key`, integer or real, else `fallback`.
    public static double Number(Dictionary<string, object> dict, string key, double fallback = 0.0)
    {
        ArgumentNullException.ThrowIfNull(dict);

        return dict.TryGetValue(key, out object? value)
            ? value switch
            {
                long whole => whole,
                double real => real,
                string text when double.TryParse(text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double parsed) => parsed,
                _ => fallback,
            }
            : fallback;
    }

    private static XmlResult ReadValue(XmlElement element, out object? outValue)
    {
        outValue = null;
        switch (element.TagName)
        {
            case "dict":
                return ReadDict(element, out outValue);
            case "array":
            {
                List<object> list = [];
                for (XmlElement? item = FirstElement(element.FirstChild); item != null;
                    item = FirstElement(item.NextSibling))
                {
                    XmlResult result = ReadValue(item, out object? value);
                    if (result != XmlResult.Ok)
                    {
                        return result;
                    }

                    list.Add(value!);
                }

                outValue = list;
                return XmlResult.Ok;
            }

            case "string":
            case "date":
            case "data":
                outValue = element.InnerText;
                return XmlResult.Ok;
            case "integer":
                if (!long.TryParse(element.InnerText.Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out long whole))
                {
                    return XmlResult.SyntaxError;
                }

                outValue = whole;
                return XmlResult.Ok;
            case "real":
                if (!double.TryParse(element.InnerText.Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double real))
                {
                    return XmlResult.SyntaxError;
                }

                outValue = real;
                return XmlResult.Ok;
            case "true":
                outValue = true;
                return XmlResult.Ok;
            case "false":
                outValue = false;
                return XmlResult.Ok;
            default:
                return XmlResult.SyntaxError;
        }
    }

    /// Keys and values alternate; a key without its value is malformed.
    private static XmlResult ReadDict(XmlElement element, out object? outValue)
    {
        outValue = null;
        Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.Ordinal);
        XmlElement? key = FirstElement(element.FirstChild);
        while (key != null)
        {
            XmlElement? value = FirstElement(key.NextSibling);
            if ((key.TagName != "key") || (value == null))
            {
                return XmlResult.SyntaxError;
            }

            XmlResult result = ReadValue(value, out object? read);
            if (result != XmlResult.Ok)
            {
                return result;
            }

            dict[key.InnerText] = read!;
            key = FirstElement(value.NextSibling);
        }

        outValue = dict;
        return XmlResult.Ok;
    }

    /// `node` or the first element after it, stepping over text, comments and instructions.
    private static XmlElement? FirstElement(XmlNode? node)
    {
        while ((node != null) && (node is not XmlElement))
        {
            node = node.NextSibling;
        }

        return node as XmlElement;
    }
}
