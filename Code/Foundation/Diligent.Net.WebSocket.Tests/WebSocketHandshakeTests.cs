using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Http;
using Xunit;

namespace Diligent.Net.WebSocket.Tests;

/// Upgrade validation: what counts as a websocket handshake and what does not.
public class WebSocketHandshakeTests
{
    private const string GoodRequest =
        "GET /game HTTP/1.1\r\n"
        + "Host: localhost\r\n"
        + "Upgrade: websocket\r\n"
        + "Connection: keep-alive, Upgrade\r\n"
        + "Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n"
        + "Sec-WebSocket-Version: 13\r\n"
        + "\r\n";

    [Fact]
    public void AValidUpgradeIsAcceptedAndAnswered()
    {
        HttpMessageParser parser = Parse(GoodRequest);
        Assert.Equal(HttpParseState.Complete, parser.State);

        Assert.True(WebSocketHandshake.Validate(parser, out string key));
        Assert.Equal("dGhlIHNhbXBsZSBub25jZQ==", key);

        List<byte> response = [];
        WebSocketHandshake.BuildUpgradeResponse(key, response);
        string text = Encoding.UTF8.GetString(response.ToArray());

        Assert.StartsWith("HTTP/1.1 101", text, StringComparison.Ordinal);

        // The accept value is what proves to the client that we understood the protocol
        // rather than merely returning 101.
        Assert.Contains("s3pPLMBiTxaQ9kYGzzhZRbK+xOo=", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheConnectionTokenIsFoundInAList()
    {
        // A browser routinely sends "keep-alive, Upgrade", so the header is searched for a
        // token rather than compared whole.
        Assert.True(WebSocketHandshake.Validate(Parse(GoodRequest), out _));
    }

    [Fact]
    public void APostIsRefused() => Assert.False(WebSocketHandshake.Validate(Parse(
        "POST /game HTTP/1.1\r\n"
        + "Upgrade: websocket\r\n"
        + "Connection: Upgrade\r\n"
        + "Sec-WebSocket-Key: aaaa\r\n"
        + "Sec-WebSocket-Version: 13\r\n"
        + "\r\n"), out _));

    [Fact]
    public void AMissingKeyIsRefused() => Assert.False(WebSocketHandshake.Validate(Parse(
        "GET / HTTP/1.1\r\n"
        + "Upgrade: websocket\r\n"
        + "Connection: Upgrade\r\n"
        + "Sec-WebSocket-Version: 13\r\n"
        + "\r\n"), out _));

    /// Only thirteen is RFC 6455. An older draft speaks a different wire.
    [Fact]
    public void TheWrongVersionIsRefused() => Assert.False(WebSocketHandshake.Validate(Parse(
        "GET / HTTP/1.1\r\n"
        + "Upgrade: websocket\r\n"
        + "Connection: Upgrade\r\n"
        + "Sec-WebSocket-Key: aaaa\r\n"
        + "Sec-WebSocket-Version: 8\r\n"
        + "\r\n"), out _));

    [Fact]
    public void AMissingUpgradeHeaderIsRefused() => Assert.False(
        WebSocketHandshake.Validate(Parse(
            "GET / HTTP/1.1\r\n"
            + "Connection: Upgrade\r\n"
            + "Sec-WebSocket-Key: aaaa\r\n"
            + "Sec-WebSocket-Version: 13\r\n"
            + "\r\n"), out _));

    [Fact]
    public void AConnectionWithoutTheUpgradeTokenIsRefused() => Assert.False(
        WebSocketHandshake.Validate(Parse(
            "GET / HTTP/1.1\r\n"
            + "Upgrade: websocket\r\n"
            + "Connection: close\r\n"
            + "Sec-WebSocket-Key: aaaa\r\n"
            + "Sec-WebSocket-Version: 13\r\n"
            + "\r\n"), out _));

    [Fact]
    public void AnIncompleteRequestIsRefused()
    {
        HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Request);

        // The head has not ended, so nothing about it is decided yet.
        _ = parser.Push(Encoding.UTF8.GetBytes("GET / HTTP/1.1\r\nUpgrade: websocket\r\n"));
        Assert.Equal(HttpParseState.NeedMore, parser.State);
        Assert.False(WebSocketHandshake.Validate(parser, out _));
    }

    [Fact]
    public void HeaderNamesAndTokensAreCaseInsensitive() => Assert.True(
        WebSocketHandshake.Validate(Parse(
            "GET / HTTP/1.1\r\n"
            + "upgrade: WebSocket\r\n"
            + "connection: UPGRADE\r\n"
            + "sec-websocket-key: aaaa\r\n"
            + "sec-websocket-version: 13\r\n"
            + "\r\n"), out _));

    [Fact]
    public void TheRejectResponseIsAPlain400()
    {
        List<byte> response = [];
        WebSocketHandshake.BuildRejectResponse(response);
        string text = Encoding.UTF8.GetString(response.ToArray());

        Assert.StartsWith("HTTP/1.1 400", text, StringComparison.Ordinal);

        // A length and a close, so a client is not left waiting on a body that never comes.
        Assert.Contains("Content-Length: 0", text, StringComparison.Ordinal);
        Assert.Contains("Connection: close", text, StringComparison.Ordinal);
    }

    /// Parses request text into a completed parser.
    private static HttpMessageParser Parse(string text)
    {
        HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Request);
        _ = parser.Push(Encoding.UTF8.GetBytes(text));
        return parser;
    }
}
