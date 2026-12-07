using System;
using System.Collections.Generic;

namespace Diligent.Http;

/// One header field.
public sealed class HttpHeader
{
    public string Name = string.Empty;
    public string Value = string.Empty;

    public HttpHeader()
    {
    }

    public HttpHeader(string name, string value)
    {
        Name = name;
        Value = value;
    }

    /// Whether `name: value` may be written into a message head as one header: a name of token
    /// characters, and a value with no line break or NUL. A CR or LF in either would end the line
    /// and start a header (or a body) the caller never wrote.
    public static bool IsWritable(string name, string value)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        foreach (char c in name)
        {
            if ((c <= 0x20) || (c >= 0x7F))
            {
                return false;
            }

            switch (c)
            {
                case ':':
                case '(':
                case ')':
                case '<':
                case '>':
                case '@':
                case ',':
                case ';':
                case '\\':
                case '"':
                case '/':
                case '[':
                case ']':
                case '?':
                case '=':
                case '{':
                case '}':
                    return false;
                default:
                    break;
            }
        }

        foreach (char c in value ?? string.Empty)
        {
            if ((c == '\r') || (c == '\n') || (c == '\0'))
            {
                return false;
            }
        }

        return true;
    }

    /// The first of headers that may not be written (IsWritable), or null when all may.
    public static HttpHeader? FirstUnwritable(List<HttpHeader> headers)
    {
        ArgumentNullException.ThrowIfNull(headers);

        foreach (HttpHeader header in headers)
        {
            if (!IsWritable(header.Name, header.Value))
            {
                return header;
            }
        }

        return null;
    }

    /// A header's value, or an empty string when absent.
    ///
    /// CASE INSENSITIVE over ASCII, because the field name is case insensitive per the
    /// specification and a peer is free to send "content-length".
    public static string Find(List<HttpHeader> headers, string name)
    {
        ArgumentNullException.ThrowIfNull(headers);

        foreach (HttpHeader header in headers)
        {
            if (AsciiEqualsIgnoreCase(header.Name, name))
            {
                return header.Value;
            }
        }

        return string.Empty;
    }

    /// ASCII only on purpose: a header field name is ASCII by definition, and a full Unicode fold
    /// would be both slower and wrong for a wire protocol.
    ///
    /// Spelled out rather than deferred to OrdinalIgnoreCase, which folds beyond ASCII: a name
    /// carrying a Kelvin sign would compare equal to one carrying 'k', and a wire protocol's field
    /// names must not.
    public static bool AsciiEqualsIgnoreCase(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (int i = 0; i < a.Length; i++)
        {
            char ca = a[i];
            char cb = b[i];
            if ((ca >= 'A') && (ca <= 'Z'))
            {
                ca = (char)(ca + ('a' - 'A'));
            }

            if ((cb >= 'A') && (cb <= 'Z'))
            {
                cb = (char)(cb + ('a' - 'A'));
            }

            if (ca != cb)
            {
                return false;
            }
        }

        return true;
    }
}
