using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Xunit;

namespace Diligent.Http.Tests;

/// The incremental parser, which is the piece that has to survive whatever a peer sends.
public class HttpParserTests
{
    [Fact]
    public void ARequestParsesFromArbitrarilySplitPushes()
    {
        const string wire = "POST /mcp?x=1 HTTP/1.1\r\n"
            + "Host: local\r\n"
            + "content-type: application/json\r\n"
            + "Content-Length: 11\r\n"
            + "\r\n"
            + "{\"ok\":true}";

        // ONE BYTE AT A TIME, which is the harshest framing a peer can produce and the case an
        // accumulate-then-scan parser gets wrong.
        HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Request);
        HttpParseState state = HttpParseState.NeedMore;
        byte[] bytes = Bytes(wire);
        for (int i = 0; i < bytes.Length; i++)
        {
            state = parser.Push(bytes.AsSpan(i, 1));
        }

        Assert.Equal(HttpParseState.Complete, state);
        Assert.Equal("POST", parser.Method);
        Assert.Equal("/mcp?x=1", parser.Target);

        // The lookup finds a lower case spelling, because field names are case insensitive.
        Assert.Equal("application/json", HttpHeader.Find(parser.Headers, "Content-Type"));
        Assert.Equal(11, parser.Body.Count);
    }

    [Fact]
    public void GarbageIsRefused()
    {
        HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Request);
        Assert.Equal(HttpParseState.Failed, parser.Push(Bytes("this is not http\r\n\r\n")));
    }

    /// A request line missing its version, or ending on its second separator, is refused and never
    /// read past; a response may leave out its reason phrase, which is legal.
    [Fact]
    public void ARequestNeedsItsVersionAndAResponseMayOmitItsReason()
    {
        Assert.Equal(HttpParseState.Failed,
            new HttpMessageParser(HttpMessageMode.Request).Push(Bytes("GET /path\r\n\r\n")));
        Assert.Equal(HttpParseState.Failed,
            new HttpMessageParser(HttpMessageMode.Request).Push(Bytes("GET\r\n\r\n")));

        // An empty version.
        Assert.Equal(HttpParseState.Failed,
            new HttpMessageParser(HttpMessageMode.Request).Push(Bytes("GET /path \r\n\r\n")));

        HttpMessageParser response = new HttpMessageParser(HttpMessageMode.Response);
        Assert.NotEqual(HttpParseState.Failed,
            response.Push(Bytes("HTTP/1.1 204\r\nContent-Length: 0\r\n\r\n")));
        Assert.Equal(204, response.Status);
    }

    [Fact]
    public void ChunkedTransferIsRefusedRatherThanHalfSupported()
    {
        HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Request);

        // Guessing at a chunked body means guessing where the message ends, so this refuses.
        Assert.Equal(HttpParseState.Failed,
            parser.Push(Bytes("POST / HTTP/1.1\r\nTransfer-Encoding: chunked\r\n\r\n")));
    }

    [Fact]
    public void AnOversizedHeadIsRefused()
    {
        HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Request);
        string huge = "GET / HTTP/1.1\r\nX: " + new string('a', 20000);

        // The cap is what stops an unauthenticated peer from making the server buffer without
        // bound.
        Assert.Equal(HttpParseState.Failed, parser.Push(Bytes(huge)));
    }

    [Fact]
    public void ABodyPastTheCapIsRefusedFromTheHeaderAlone()
    {
        HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Request, 8);

        // Refused on the declared length, before a single body byte is buffered.
        Assert.Equal(HttpParseState.Failed,
            parser.Push(Bytes("POST / HTTP/1.1\r\nContent-Length: 9\r\n\r\n")));
    }

    [Fact]
    public void ANonNumericContentLengthIsRefused()
    {
        HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Request);
        Assert.Equal(HttpParseState.Failed,
            parser.Push(Bytes("POST / HTTP/1.1\r\nContent-Length: 12x\r\n\r\n")));
    }

    [Fact]
    public void ACloseDelimitedResponseBodyCompletesOnClose()
    {
        HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Response);

        // No Content-Length: the only framing left is the peer hanging up.
        Assert.Equal(HttpParseState.NeedMore,
            parser.Push(Bytes("HTTP/1.1 200 OK\r\nX-Kind: raw\r\n\r\nhello")));
        Assert.Equal(HttpParseState.NeedMore, parser.Push(Bytes(" world")));
        Assert.Equal(HttpParseState.Complete, parser.OnPeerClosed());
        Assert.Equal(200, parser.Status);
        Assert.Equal(11, parser.Body.Count);
    }

    [Fact]
    public void ACloseMidMessageFails()
    {
        HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Request);
        Assert.Equal(HttpParseState.NeedMore,
            parser.Push(Bytes("POST / HTTP/1.1\r\nContent-Length: 10\r\n\r\nabc")));

        // Cut off before the declared body arrived: that is a truncated request, not a short one.
        Assert.Equal(HttpParseState.Failed, parser.OnPeerClosed());
    }

    [Fact]
    public void ARequestWithNoBodyCompletesAtTheBlankLine()
    {
        HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Request);
        Assert.Equal(HttpParseState.Complete,
            parser.Push(Bytes("GET /health HTTP/1.1\r\nHost: local\r\n\r\n")));
        Assert.Equal("GET", parser.Method);
        Assert.Equal("/health", parser.Target);
        Assert.Empty(parser.Body);
    }

    [Fact]
    public void OverReadPastTheDeclaredLengthIsDropped()
    {
        HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Request);

        // One connection carries one request, so bytes past the length are not ours to keep.
        Assert.Equal(HttpParseState.Complete,
            parser.Push(Bytes("POST / HTTP/1.1\r\nContent-Length: 2\r\n\r\nabcdef")));
        Assert.Equal(2, parser.Body.Count);
    }

    [Fact]
    public void HeaderLookupIsCaseInsensitiveAndValuesAreTrimmed()
    {
        HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Request);
        _ = parser.Push(Bytes("GET / HTTP/1.1\r\nX-Odd-Case:   spaced   \r\n\r\n"));
        Assert.Equal("spaced", HttpHeader.Find(parser.Headers, "x-ODD-case"));
        Assert.Empty(HttpHeader.Find(parser.Headers, "absent"));
    }

    /// A chunked response body, split anywhere, extensions and trailers dropped; a bad size line
    /// and chunk data not ended by CRLF refused; past the cap refused as too large.
    [Fact]
    public void AChunkedResponseBodySplitAnywhereExtensionsAndTrailersDropped()
    {
        const string wire = "HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n"
            + "5\r\nhello\r\n7;ext=1\r\n, world\r\nA\r\n0123456789\r\n0\r\nX-Trailer: t\r\n\r\n";
        byte[] bytes = Bytes(wire);

        // Whole, then a byte at a time, then three: the same body.
        int[] steps = [bytes.Length, 1, 3];
        foreach (int step in steps)
        {
            HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Response);
            HttpParseState state = HttpParseState.NeedMore;
            for (int at = 0; at < bytes.Length; at += step)
            {
                int n = int.Min(step, bytes.Length - at);
                state = parser.Push(bytes.AsSpan(at, n));
                if (at + n < bytes.Length)
                {
                    Assert.Equal(HttpParseState.NeedMore, state);
                }
            }

            Assert.Equal(HttpParseState.Complete, state);
            Assert.Equal(200, parser.Status);
            Assert.Equal("hello, world0123456789", Text(parser.Body));
        }

        {
            HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Response);
            Assert.Equal(HttpParseState.Failed, parser.Push(
                Bytes("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\nzz\r\n")));
            Assert.False(parser.TooLarge);
        }

        {
            HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Response);
            Assert.Equal(HttpParseState.Failed, parser.Push(
                Bytes("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n2\r\nabcd\r\n")));
        }

        {
            HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Response, 8);
            Assert.Equal(HttpParseState.Failed, parser.Push(
                Bytes("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n5\r\nhello\r\n5\r\n")));
            Assert.True(parser.TooLarge);
        }
    }

    /// A body taken as it arrives still completes, has its over-read trimmed and is capped, all by
    /// every byte, taken or kept.
    [Fact]
    public void ABodyTakenAsItArrivesStillCompletesTrimsAndCapsByEveryByte()
    {
        // With a length: taken piece by piece, the over-read past it dropped.
        HttpMessageParser p = new HttpMessageParser(HttpMessageMode.Response, 64);
        Assert.False(p.HeadParsed);
        Assert.Equal(HttpParseState.NeedMore,
            p.Push(Bytes("HTTP/1.1 200 OK\r\nContent-Length: 10\r\n\r\nhello")));
        Assert.True(p.HeadParsed);
        Assert.Equal(10, p.BodyLength);
        StringBuilder all = new StringBuilder();
        List<byte> piece = [];
        p.TakeBody(piece);
        _ = all.Append(Text(piece));
        Assert.Empty(p.Body);

        // Two bytes over.
        Assert.Equal(HttpParseState.Complete, p.Push(Bytes("world!!")));
        p.TakeBody(piece);
        _ = all.Append(Text(piece));
        Assert.Equal("helloworld", all.ToString());

        // Chunked: no length; the pieces are the decoded chunks.
        HttpMessageParser c = new HttpMessageParser(HttpMessageMode.Response, 64);
        Assert.Equal(HttpParseState.NeedMore, c.Push(
            Bytes("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n4\r\nWiki\r\n")));
        Assert.Equal(-1, c.BodyLength);
        c.TakeBody(piece);
        Assert.Equal("Wiki", Text(piece));
        Assert.Equal(HttpParseState.Complete, c.Push(Bytes("5\r\npedia\r\n0\r\n\r\n")));
        c.TakeBody(piece);
        Assert.Equal("pedia", Text(piece));

        // The cap counts what was taken: 8 taken, then 8 more is past 12. (A length past the cap
        // is refused at the head; a chunked body is counted as it comes.)
        HttpMessageParser capped = new HttpMessageParser(HttpMessageMode.Response, 12);
        Assert.Equal(HttpParseState.NeedMore, capped.Push(
            Bytes("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n8\r\n12345678\r\n")));
        capped.TakeBody(piece);
        Assert.Equal(HttpParseState.Failed, capped.Push(Bytes("8\r\n12345678\r\n")));
        Assert.True(capped.TooLarge);
    }

    /// Responses with no body (204, 304, 1xx, a HEAD's) complete at their head; a Content-Length
    /// past the cap is too large, not malformed.
    [Fact]
    public void ResponsesWithNoBodyCompleteAtTheirHead()
    {
        string[] heads =
        [
            "HTTP/1.1 204 No Content\r\n\r\n",
            "HTTP/1.1 304 Not Modified\r\nContent-Length: 50\r\n\r\n",
        ];

        foreach (string head in heads)
        {
            HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Response);
            Assert.Equal(HttpParseState.Complete, parser.Push(Bytes(head)));
            Assert.Empty(parser.Body);
        }

        HttpMessageParser headOnly = new HttpMessageParser(HttpMessageMode.Response);
        headOnly.SetNoBody();
        Assert.Equal(HttpParseState.Complete,
            headOnly.Push(Bytes("HTTP/1.1 200 OK\r\nContent-Length: 1234\r\n\r\n")));
        Assert.Equal(200, headOnly.Status);

        HttpMessageParser capped = new HttpMessageParser(HttpMessageMode.Response, 8);
        Assert.Equal(HttpParseState.Failed,
            capped.Push(Bytes("HTTP/1.1 200 OK\r\nContent-Length: 9\r\n\r\n")));
        Assert.True(capped.TooLarge);
    }

    /// A WebSocket upgrade's first frames can follow its head in one read. Push reported no count,
    /// so the gateways pushed a byte at a time (and the head search rescanned the buffer each
    /// time).
    [Fact]
    public void WhatFollowsAMessageIsNotConsumedSoACallerCanHandItOn()
    {
        const string head = "GET /ws HTTP/1.1\r\nHost: x\r\nUpgrade: websocket\r\n\r\n";
        byte[] wire = Bytes(head + "FRAME");
        HttpMessageParser request = new HttpMessageParser(HttpMessageMode.Request);
        Assert.Equal(HttpParseState.Complete, request.Push(wire));
        Assert.True(request.Consumed == head.Length,
            string.Create(CultureInfo.InvariantCulture, $"consumed {request.Consumed}"));

        // Split: the part before the head's end is all consumed, then the rest of the head only.
        HttpMessageParser split = new HttpMessageParser(HttpMessageMode.Request);
        Assert.Equal(HttpParseState.NeedMore, split.Push(wire.AsSpan(0, 10)));
        Assert.Equal(10, split.Consumed);
        Assert.Equal(HttpParseState.Complete, split.Push(wire.AsSpan(10)));
        Assert.Equal(head.Length - 10, split.Consumed);

        // A 101 with bytes after it, and a body with bytes after it.
        const string switching =
            "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\n\r\n";
        HttpMessageParser response = new HttpMessageParser(HttpMessageMode.Response);
        Assert.Equal(HttpParseState.Complete, response.Push(Bytes(switching + "xy")));
        Assert.True(response.Consumed == switching.Length, string.Create(
            CultureInfo.InvariantCulture, $"101 consumed {response.Consumed}"));

        const string sized = "HTTP/1.1 200 OK\r\nContent-Length: 3\r\n\r\nabc";
        HttpMessageParser body = new HttpMessageParser(HttpMessageMode.Response);
        Assert.Equal(HttpParseState.Complete, body.Push(Bytes(sized + "zz")));
        Assert.True(body.Consumed == sized.Length, string.Create(CultureInfo.InvariantCulture,
            $"body consumed {body.Consumed}"));
    }

    /// A 1xx response completed the parse at its head, so a server's 100 Continue or 103 Early
    /// Hints was taken as the answer and the real response was never read.
    [Fact]
    public void AnInterimResponseIsPassedOverForTheOneAfterItAndA101IsFinal()
    {
        const string wire = "HTTP/1.1 100 Continue\r\n\r\n"
            + "HTTP/1.1 103 Early Hints\r\nLink: </a>\r\n\r\n"
            + "HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nok";
        byte[] bytes = Bytes(wire);
        HttpMessageParser whole = new HttpMessageParser(HttpMessageMode.Response);
        Assert.Equal(HttpParseState.Complete, whole.Push(bytes));
        Assert.True(whole.Status == 200,
            string.Create(CultureInfo.InvariantCulture, $"status {whole.Status}"));

        // The final response's own headers.
        Assert.Single(whole.Headers);
        Assert.True(whole.Consumed == bytes.Length,
            string.Create(CultureInfo.InvariantCulture, $"consumed {whole.Consumed}"));

        // A byte at a time.
        HttpMessageParser split = new HttpMessageParser(HttpMessageMode.Response);
        HttpParseState state = HttpParseState.NeedMore;
        for (int i = 0; (i < bytes.Length) && (state == HttpParseState.NeedMore); i++)
        {
            state = split.Push(bytes.AsSpan(i, 1));
        }

        Assert.Equal(HttpParseState.Complete, state);
        Assert.Equal(200, split.Status);

        // A HEAD's answer stays bodiless.
        HttpMessageParser head = new HttpMessageParser(HttpMessageMode.Response);
        head.SetNoBody();
        Assert.Equal(HttpParseState.Complete, head.Push(Bytes(
            "HTTP/1.1 100 Continue\r\n\r\nHTTP/1.1 200 OK\r\nContent-Length: 9\r\n\r\n")));
        Assert.Equal(200, head.Status);

        HttpMessageParser upgrade = new HttpMessageParser(HttpMessageMode.Response);
        Assert.Equal(HttpParseState.Complete,
            upgrade.Push(Bytes("HTTP/1.1 101 Switching Protocols\r\n\r\n")));
        Assert.Equal(101, upgrade.Status);
    }

    /// The Beef reinterpreted a string's chars as bytes, which only works for ASCII. These wires
    /// are ASCII, and Latin1 maps each char to the one byte it stands for either way.
    internal static byte[] Bytes(string text) => Encoding.Latin1.GetBytes(text);

    internal static string Text(List<byte> bytes) => Encoding.Latin1.GetString(bytes.ToArray());
}
