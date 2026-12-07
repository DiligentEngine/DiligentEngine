using System;
using System.Globalization;

namespace Diligent.Http.Client;

/// A URL the client can fetch.
public sealed class HttpUrl
{
    /// https.
    public bool Secure { get; set; }

    public string Host { get; set; } = string.Empty;

    /// 80 or 443 when the URL names none.
    public ushort Port { get; set; }

    /// The path and query, "/" at the least.
    public string Target { get; set; } = string.Empty;

    public bool DefaultPort => Port == (Secure ? 443 : 80);

    /// <paramref name="url"/> split for a request into this; false, <paramref name="error"/>
    /// saying why, when it is not an http(s) URL this client fetches (another scheme, no host, an
    /// IPv6 literal, a bad port).
    public bool Parse(string url, out string error)
    {
        ArgumentNullException.ThrowIfNull(url);

        error = string.Empty;
        Secure = false;
        Host = string.Empty;
        Port = 0;
        Target = string.Empty;

        ReadOnlySpan<char> rest;
        if ((url.Length >= 8)
            && HttpHeader.AsciiEqualsIgnoreCase(url.AsSpan(0, 8), "https://"))
        {
            Secure = true;
            rest = url.AsSpan(8);
        }
        else if ((url.Length >= 7)
            && HttpHeader.AsciiEqualsIgnoreCase(url.AsSpan(0, 7), "http://"))
        {
            rest = url.AsSpan(7);
        }
        else
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"'{url}' is not an http:// or https:// URL");
            return false;
        }

        int end = 0;
        while ((end < rest.Length) && (rest[end] != '/') && (rest[end] != '?')
            && (rest[end] != '#'))
        {
            end++;
        }

        ReadOnlySpan<char> authority = rest[..end];
        ReadOnlySpan<char> target = rest[end..];

        int fragment = target.IndexOf('#');
        if (fragment >= 0)
        {
            target = target[..fragment]; // a fragment never goes to the server
        }

        int at = authority.LastIndexOf('@');
        if (at >= 0)
        {
            authority = authority[(at + 1)..]; // credentials are not sent
        }

        if (!authority.IsEmpty && (authority[0] == '['))
        {
            error = "an IPv6 address is not supported (the sockets are IPv4)";
            return false;
        }

        int colon = authority.LastIndexOf(':');
        if (colon < 0)
        {
            colon = authority.Length;
        }

        Host = new string(authority[..colon]);
        if (Host.Length == 0)
        {
            error = string.Create(CultureInfo.InvariantCulture, $"'{url}' names no host");
            return false;
        }

        Port = Secure ? (ushort)443 : (ushort)80;
        if (colon < authority.Length)
        {
            ReadOnlySpan<char> port = authority[(colon + 1)..];
            uint value = 0;
            foreach (char c in port)
            {
                if ((c < '0') || (c > '9') || (value > 65535))
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"'{url}' has a bad port");
                    return false;
                }

                value = (value * 10) + (uint)(c - '0');
            }

            if (port.IsEmpty || (value == 0) || (value > 65535))
            {
                error = string.Create(CultureInfo.InvariantCulture, $"'{url}' has a bad port");
                return false;
            }

            Port = (ushort)value;
        }

        if (target.IsEmpty)
        {
            Target = "/";
        }
        else if (target[0] == '?')
        {
            Target = string.Concat("/", target);
        }
        else
        {
            Target = new string(target);
        }

        return true;
    }

    /// A redirect's Location made absolute against this URL, which sent it.
    public string Resolve(string location)
    {
        ArgumentNullException.ThrowIfNull(location);

        string scheme = Secure ? "https" : "http";
        if (((location.Length >= 7)
                && HttpHeader.AsciiEqualsIgnoreCase(location.AsSpan(0, 7), "http://"))
            || ((location.Length >= 8)
                && HttpHeader.AsciiEqualsIgnoreCase(location.AsSpan(0, 8), "https://")))
        {
            return location;
        }

        if (location.StartsWith("//", StringComparison.Ordinal))
        {
            return string.Create(CultureInfo.InvariantCulture, $"{scheme}:{location}");
        }

        string origin = DefaultPort
            ? string.Create(CultureInfo.InvariantCulture, $"{scheme}://{Host}")
            : string.Create(CultureInfo.InvariantCulture, $"{scheme}://{Host}:{Port}");

        if (location.StartsWith('/'))
        {
            return origin + location;
        }

        // Relative: against this URL's directory.
        ReadOnlySpan<char> path = Target;
        int query = path.IndexOf('?');
        if (query >= 0)
        {
            path = path[..query];
        }

        int slash = path.Length;
        while ((slash > 0) && (path[slash - 1] != '/'))
        {
            slash--;
        }

        return string.Concat(origin, path[..slash], location);
    }
}
