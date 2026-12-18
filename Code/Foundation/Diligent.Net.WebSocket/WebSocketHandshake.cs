using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Http;

namespace Diligent.Net.WebSocket;

/// The upgrade handshake: validation, the accept value, and the two responses.
///
/// SHA-1 is the handshake's own, not the framework's: the framework's is the platform's
/// cryptography, which on a phone's runtime (linux-bionic) is an OpenSSL the phone does not have,
/// so answering a WebSocket there would abort. Base64 is the framework's, which is plain code.
public static class WebSocketHandshake
{
    /// Fixed by RFC 6455 and concatenated to the client's key VERBATIM, with no decoding.
    /// Its only job is to make the answer specific to this protocol.
    private const string MagicGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

    /// The Sec-WebSocket-Accept value for a client's Sec-WebSocket-Key.
    public static string ComputeAccept(string clientKey)
    {
        ArgumentNullException.ThrowIfNull(clientKey);

        Span<byte> digest = stackalloc byte[Sha1Size];
        Sha1(Encoding.UTF8.GetBytes(clientKey + MagicGuid), digest);
        return Convert.ToBase64String(digest);
    }

    /// A SHA-1 digest is 20 bytes.
    public const int Sha1Size = 20;

    /// SHA-1 (RFC 3174) of <paramref name="data"/> into <paramref name="outDigest"/>, 20 bytes. For
    /// the handshake's inputs, not a general hashing service: RFC 6455 names SHA-1 for the accept
    /// value, which is an echo rather than a secret, so its broken collision resistance buys an
    /// attacker nothing here.
    public static void Sha1(ReadOnlySpan<byte> data, Span<byte> outDigest)
    {
        if (outDigest.Length < Sha1Size)
        {
            throw new ArgumentException($"A SHA-1 digest is {Sha1Size} bytes.", nameof(outDigest));
        }

        uint h0 = 0x67452301;
        uint h1 = 0xEFCDAB89;
        uint h2 = 0x98BADCFE;
        uint h3 = 0x10325476;
        uint h4 = 0xC3D2E1F0;

        // Padded message: data, 0x80, zeros, then the 64 bit big endian bit length.
        int paddedLength = ((data.Length + 8) / 64 + 1) * 64;
        byte[] padded = new byte[paddedLength];
        data.CopyTo(padded);
        padded[data.Length] = 0x80;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(
            padded.AsSpan(paddedLength - 8), (ulong)data.Length * 8);

        Span<uint> w = stackalloc uint[80];
        for (int block = 0; block < paddedLength; block += 64)
        {
            for (int i = 0; i < 16; i++)
            {
                w[i] = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(
                    padded.AsSpan(block + (i * 4)));
            }

            for (int i = 16; i < 80; i++)
            {
                w[i] = System.Numerics.BitOperations.RotateLeft(
                    w[i - 3] ^ w[i - 8] ^ w[i - 14] ^ w[i - 16], 1);
            }

            uint a = h0;
            uint b = h1;
            uint c = h2;
            uint d = h3;
            uint e = h4;
            for (int i = 0; i < 80; i++)
            {
                uint f;
                uint k;
                if (i < 20)
                {
                    f = (b & c) | (~b & d);
                    k = 0x5A827999;
                }
                else if (i < 40)
                {
                    f = b ^ c ^ d;
                    k = 0x6ED9EBA1;
                }
                else if (i < 60)
                {
                    f = (b & c) | (b & d) | (c & d);
                    k = 0x8F1BBCDC;
                }
                else
                {
                    f = b ^ c ^ d;
                    k = 0xCA62C1D6;
                }

                uint temp = System.Numerics.BitOperations.RotateLeft(a, 5) + f + e + k + w[i];
                e = d;
                d = c;
                c = System.Numerics.BitOperations.RotateLeft(b, 30);
                b = a;
                a = temp;
            }

            h0 += a;
            h1 += b;
            h2 += c;
            h3 += d;
            h4 += e;
        }

        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(outDigest, h0);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(outDigest[4..], h1);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(outDigest[8..], h2);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(outDigest[12..], h3);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(outDigest[16..], h4);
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
