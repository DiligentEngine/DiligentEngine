using System;
using Diligent.Net.Tls;

namespace Diligent.Net.WebSocket;

/// Where a WebSocketClientSocket connects, and how.
public sealed class WebSocketClientConfig
{
    /// A name or a dotted quad.
    public string Host { get; set; } = string.Empty;

    public ushort Port { get; set; }

    /// wss:// (TLS); ws:// otherwise.
    public bool Secure { get; set; }

    public string Path { get; set; } = "/";

    /// Native wss only: the TLS backend (the application's, BORROWED, outliving the socket) and
    /// what the host's certificate is checked against (Roots: TrustedPem alone). A browser does
    /// its own TLS.
    public ITlsBackend? Tls { get; set; }

    public TlsTrust Trust { get; set; } = TlsTrust.System;

    public string TrustedPem { get; set; } = string.Empty;

    /// Native only: a host that has not upgraded the connection by then is given up on.
    public float UpgradeTimeoutSeconds { get; set; } = 10.0f;

    /// Whether <paramref name="text"/> may go into the upgrade request's request line or Host
    /// header as it is: no control characters, spaces or DEL (a line break in either would end
    /// the line and start a header of the caller's choosing).
    public static bool IsRequestTextSafe(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        foreach (char c in text)
        {
            if ((c <= ' ') || (c == 0x7F))
            {
                return false;
            }
        }

        return true;
    }

    /// Reads a join address with a scheme, "ws://host[:port][/path]" or "wss://...", into the
    /// host, port (<paramref name="defaultPort"/> when the address names none, else the scheme's
    /// own), Secure and path. False when <paramref name="address"/> has no ws:// or wss:// scheme
    /// (a bare host), names no host, or holds a control character, a space or DEL
    /// (IsRequestTextSafe).
    public bool ParseAddress(string address, ushort defaultPort)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (!IsRequestTextSafe(address))
        {
            return false;
        }

        ReadOnlySpan<char> rest;
        if ((address.Length >= 6)
            && address.AsSpan(0, 6).Equals("wss://", StringComparison.OrdinalIgnoreCase))
        {
            Secure = true;
            rest = address.AsSpan(6);
        }
        else if ((address.Length >= 5)
            && address.AsSpan(0, 5).Equals("ws://", StringComparison.OrdinalIgnoreCase))
        {
            Secure = false;
            rest = address.AsSpan(5);
        }
        else
        {
            return false;
        }

        int slash = rest.IndexOf('/');
        if (slash < 0)
        {
            slash = rest.Length;
        }

        ReadOnlySpan<char> authority = rest[..slash];
        Path = (slash < rest.Length) ? new string(rest[slash..]) : "/";

        int colon = authority.LastIndexOf(':');
        if (colon < 0)
        {
            colon = authority.Length;
        }

        Host = new string(authority[..colon]);
        Port = defaultPort;
        if (colon < authority.Length)
        {
            uint value = 0;
            ReadOnlySpan<char> digits = authority[(colon + 1)..];
            foreach (char c in digits)
            {
                if ((c < '0') || (c > '9') || (value > 65535))
                {
                    return false;
                }

                value = (value * 10) + (uint)(c - '0');
            }

            if (digits.IsEmpty || (value == 0) || (value > 65535))
            {
                return false;
            }

            Port = (ushort)value;
        }
        else if (Port == 0)
        {
            // The scheme's own, as a browser would.
            Port = Secure ? (ushort)443 : (ushort)80;
        }

        return Host.Length != 0;
    }
}
