using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Diligent.Net;

namespace Diligent.Http;

/// A blocking one-shot HTTP client, for tests, local tooling and the acceptance loop.
///
/// NOT a game-facing fetch API: it blocks the calling thread, it speaks no TLS, and it is aimed at
/// localhost. The timeout is spent across the WHOLE exchange, so a peer that dribbles bytes cannot
/// hold the caller past its budget.
public static class HttpClient
{
    private const int ReadChunk = 4096;

    /// Sends a request and reads the whole response.
    ///
    /// The address may be a host name or a dotted quad. On failure outError is a human readable
    /// reason.
    ///
    /// The Beef returned `Result&lt;HttpResponse, String&gt;`, where the error arm carried an owned
    /// string the caller freed. Core's Result&lt;T&gt; carries an ErrorCode rather than a message,
    /// so the reason comes back through an out parameter and the result says only whether there is
    /// one.
    public static bool Fetch(string address, ushort port, HttpRequest request,
        out HttpResponse? outResponse, out string outError, uint timeoutMilliseconds = 5000)
    {
        ArgumentNullException.ThrowIfNull(request);

        outResponse = null;

        // A line break in a header, the method or the target would write lines the caller never
        // meant (a header injected, or a second request): refused before anything is sent.
        HttpHeader? bad = HttpHeader.FirstUnwritable(request.Headers);
        if (bad != null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"the header '{bad.Name}' has a line break or a character a name may not have");
            return false;
        }

        if (!HttpHeader.IsWritable("Method", request.Method)
            || !HttpHeader.IsWritable("Target", request.Target)
            || request.Target.Contains(' ', StringComparison.Ordinal))
        {
            outError = "the request's method or target has a line break or a space";
            return false;
        }

        using TcpSocket socket = TcpSocket.Connect(address, port);

        if (!socket.IsOpen)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"could not open a socket to {address}:{port}");
            return false;
        }

        // One budget for the whole exchange: connect, send and read all draw from it.
        int budget = (int)timeoutMilliseconds;

        if (!WaitForConnect(socket, ref budget, out string connectReason))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"connect to {address}:{port} {connectReason}");
            return false;
        }

        if (!SendRequest(socket, address, request, ref budget, out outError))
        {
            return false;
        }

        return ReadResponse(socket, ref budget, out outResponse, out outError);
    }

    private static bool WaitForConnect(TcpSocket socket, ref int budget, out string outReason)
    {
        while (true)
        {
            int status = socket.ConnectStatus;
            if (status > 0)
            {
                outReason = string.Empty;
                return true;
            }

            if (status < 0)
            {
                outReason = "failed";
                return false;
            }

            budget--;
            if (budget <= 0)
            {
                outReason = "timed out";
                return false;
            }

            Thread.Sleep(1);
        }
    }

    private static bool SendRequest(TcpSocket socket, string address, HttpRequest request,
        ref int budget, out string outError)
    {
        StringBuilder head = new StringBuilder();
        _ = head.Append((request.Method.Length == 0) ? "GET" : request.Method).Append(' ');
        _ = head.Append((request.Target.Length == 0) ? "/" : request.Target);
        _ = head.Append(" HTTP/1.1\r\nHost: ").Append(address).Append("\r\n");
        foreach (HttpHeader header in request.Headers)
        {
            _ = head.Append(header.Name).Append(": ").Append(header.Value).Append("\r\n");
        }

        _ = head.Append("Content-Length: ").Append(request.Body.Count).Append("\r\n");

        // One request per connection, said explicitly so the server frames its reply the same way
        // and the read ends at the close.
        _ = head.Append("Connection: close\r\n\r\n");

        List<byte> wire = [];
        wire.AddRange(Encoding.UTF8.GetBytes(head.ToString()));
        wire.AddRange(request.Body);

        byte[] bytes = wire.ToArray();
        int sent = 0;
        while (sent < bytes.Length)
        {
            long n = socket.Send(bytes.AsSpan(sent));
            if (n < 0)
            {
                outError = "connection closed while sending the request";
                return false;
            }

            if (n == 0)
            {
                budget--;
                if (budget <= 0)
                {
                    outError = "request send timed out";
                    return false;
                }

                Thread.Sleep(1);
                continue;
            }

            sent += (int)n;
        }

        outError = string.Empty;
        return true;
    }

    private static bool ReadResponse(TcpSocket socket, ref int budget,
        out HttpResponse? outResponse, out string outError)
    {
        outResponse = null;
        HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Response);
        byte[] buffer = new byte[ReadChunk];

        while (true)
        {
            long n = socket.Receive(buffer);
            if (n > 0)
            {
                HttpParseState state = parser.Push(buffer.AsSpan(0, (int)n));
                if (state == HttpParseState.Complete)
                {
                    break;
                }

                if (state == HttpParseState.Failed)
                {
                    outError = "malformed HTTP response";
                    return false;
                }

                continue;
            }

            if (n == 0)
            {
                budget--;
                if (budget <= 0)
                {
                    outError = "response read timed out";
                    return false;
                }

                Thread.Sleep(1);
                continue;
            }

            // The peer closed. That completes a close-delimited body and truncates anything else.
            if (parser.OnPeerClosed() == HttpParseState.Complete)
            {
                break;
            }

            outError = "connection closed mid-response";
            return false;
        }

        HttpResponse response = new HttpResponse
        {
            Status = parser.Status,
        };

        foreach (HttpHeader header in parser.Headers)
        {
            response.Headers.Add(new HttpHeader(header.Name, header.Value));
        }

        response.Body.AddRange(parser.Body);
        outResponse = response;
        outError = string.Empty;
        return true;
    }
}
