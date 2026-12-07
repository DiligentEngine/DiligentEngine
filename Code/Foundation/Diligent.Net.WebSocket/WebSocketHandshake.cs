using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Diligent.Http;

namespace Diligent.Net.WebSocket;

/// The upgrade handshake: validation, the accept value, and the two responses.
///
/// THE BEEF CARRIED ITS OWN SHA-1 AND BASE64, 147 lines of them, hand rolled on the grounds that
/// both are tiny and fixed by the RFC and that the accept value is an echo rather than a secret.
/// That reasoning does not survive a platform that ships both: `SHA1.HashData` and
/// `Convert.ToBase64String` are the same two functions, and the standing rule is that where .NET
/// has the facility, the hand written version goes. Their two vector tests are kept, now aimed at
/// ComputeAccept, because what they pin is WHICH encoding the handshake needs (standard base64
/// with padding, not base64url) and that is still worth a test.
public static class WebSocketHandshake
{
    /// Fixed by RFC 6455 and concatenated to the client's key VERBATIM, with no decoding.
    /// Its only job is to make the answer specific to this protocol.
    private const string MagicGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

    /// The Sec-WebSocket-Accept value for a client's Sec-WebSocket-Key.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350",
        Justification = "RFC 6455 names SHA-1 for the accept value, so no other hash answers a "
            + "browser. It is an ECHO rather than a secret: the client proves nothing by "
            + "computing it, and SHA-1's broken collision resistance buys an attacker nothing "
            + "here. The Beef hand rolled SHA-1 for the same reason.")]
    public static string ComputeAccept(string clientKey)
    {
        ArgumentNullException.ThrowIfNull(clientKey);

        byte[] input = Encoding.UTF8.GetBytes(clientKey + MagicGuid);
        return Convert.ToBase64String(SHA1.HashData(input));
    }

    /// Whether a COMPLETE parsed request is a valid upgrade, answering the client's key in
    /// <paramref name="outKey"/>.
    ///
    /// Every condition is required by the RFC, and a request failing any of them is answered
    /// with a plain 400 rather than upgraded.
    public static bool Validate(HttpMessageParser request, out string outKey)
    {
        ArgumentNullException.ThrowIfNull(request);

        outKey = string.Empty;
        if ((request.State != HttpParseState.Complete)
            || !string.Equals(request.Method, "GET", StringComparison.Ordinal))
        {
            return false;
        }

        string upgrade = HttpHeader.Find(request.Headers, "Upgrade");
        string connection = HttpHeader.Find(request.Headers, "Connection");
        string version = HttpHeader.Find(request.Headers, "Sec-WebSocket-Version");
        string key = HttpHeader.Find(request.Headers, "Sec-WebSocket-Key");

        // Connection is a comma separated list, so the Upgrade token is searched for rather
        // than compared: a browser may well send "keep-alive, Upgrade".
        if (!upgrade.Contains("websocket", StringComparison.OrdinalIgnoreCase)
            || !connection.Contains("upgrade", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(version, "13", StringComparison.Ordinal) || (key.Length == 0))
        {
            return false;
        }

        outKey = key;
        return true;
    }

    /// The 101 response that completes an upgrade.
    public static void BuildUpgradeResponse(string clientKey, List<byte> outBytes)
    {
        ArgumentNullException.ThrowIfNull(outBytes);

        string head = "HTTP/1.1 101 Switching Protocols\r\n"
            + "Upgrade: websocket\r\n"
            + "Connection: Upgrade\r\n"
            + "Sec-WebSocket-Accept: " + ComputeAccept(clientKey) + "\r\n\r\n";
        outBytes.AddRange(Encoding.UTF8.GetBytes(head));
    }

    /// The 400 for anything that is not a valid upgrade.
    public static void BuildRejectResponse(List<byte> outBytes)
    {
        ArgumentNullException.ThrowIfNull(outBytes);

        outBytes.AddRange(Encoding.UTF8.GetBytes("HTTP/1.1 400 Bad Request\r\n"
            + "Connection: close\r\n"
            + "Content-Length: 0\r\n\r\n"));
    }
}
