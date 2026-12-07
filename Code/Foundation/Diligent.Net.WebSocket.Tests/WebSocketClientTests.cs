using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Xunit;

namespace Diligent.Net.WebSocket.Tests;

/// The native client socket against the gateway: it joins over ws, datagrams go both ways and
/// the ones sent before the upgrade are held, it gives up on a host that never upgrades, it
/// refuses wss with no backend and an address or config with a line break in it, and its frame
/// parser takes a server's unmasked frames only.
///
/// THE BEEF'S SUITE WAS `WssTests` AND MOSTLY TLS. Six of its ten cases need a real TLS backend
/// (the gateway over TLS, a plain client refused by it, a key that does not load, a join over
/// wss, a certificate the client does not trust, and a wss client meeting a plain gateway), and
/// nothing in this tree implements `ITlsBackend`. Those are the module's remaining gap, named on
/// its row; everything here is what the same code does over ws, which is the same code path up
/// to the stream it runs on.
public class WebSocketClientTests
{
    [Fact]
    public void AClientJoinsTheGatewayOverWsDatagramsBothWaysSendsBeforeTheUpgradeHeld()
    {
        using WebSocketServerGateway gateway = new WebSocketServerGateway(0);
        Assert.True(gateway.IsOpen);

        WebSocketClientConfig config = new WebSocketClientConfig
        {
            Host = "127.0.0.1",
            Port = gateway.BoundPort,
        };
        JoinAndTalk(gateway, config);
    }

    [Fact]
    public void AHostThatNeverUpgradesIsGivenUpOnSayingSo()
    {
        // Accepts (the operating system does), never answers.
        using TcpListener silent = new TcpListener(0, true);

        WebSocketClientConfig config = new WebSocketClientConfig
        {
            Host = "127.0.0.1",
            Port = silent.BoundPort,
            UpgradeTimeoutSeconds = 0.3f,
        };

        using WebSocketClientSocket client = new WebSocketClientSocket(config);
        Assert.True(client.IsOpen, client.Failure);

        List<byte> datagram = [];
        for (int i = 0; i < 3000; i++)
        {
            if (!client.IsOpen)
            {
                break;
            }

            _ = client.Receive(out _, datagram);
            Thread.Sleep(1);
        }

        Assert.False(client.IsOpen);
        Assert.Contains("in time", client.Failure, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheClientSidesParserTakesUnmaskedFramesAndRefusesMaskedOnes()
    {
        byte[] payload = [1, 2];

        List<byte> unmasked = [];
        WebSocketFrame.Encode(WsOpcode.Binary, payload, false, 0, unmasked);
        WebSocketFrameParser client = new WebSocketFrameParser(false);
        client.Push(CollectionsMarshal.AsSpan(unmasked));

        WsFrame frame = new WsFrame();
        Assert.True(client.Next(frame));
        Assert.Equal(2, frame.Payload.Count);

        List<byte> masked = [];
        WebSocketFrame.Encode(WsOpcode.Binary, payload, true, 0x01020304, masked);
        WebSocketFrameParser strict = new WebSocketFrameParser(false);
        strict.Push(CollectionsMarshal.AsSpan(masked));
        Assert.False(strict.Next(frame));
        Assert.True(strict.Failed);
    }

    [Fact]
    public void JoinAddressesWithASchemeAreReadABareHostIsNotOne()
    {
        WebSocketClientConfig c = new WebSocketClientConfig();
        Assert.True(c.ParseAddress("wss://play.example.com/ball", 7000));
        Assert.True(c.Secure);
        Assert.Equal("play.example.com", c.Host);
        Assert.Equal(7000, c.Port);
        Assert.Equal("/ball", c.Path);

        Assert.True(c.ParseAddress("WS://10.0.0.2:7010", 7000));
        Assert.False(c.Secure);
        Assert.Equal("10.0.0.2", c.Host);
        Assert.Equal(7010, c.Port);
        Assert.Equal("/", c.Path);

        Assert.True(c.ParseAddress("wss://host", 0));
        Assert.Equal(443, c.Port);

        Assert.False(c.ParseAddress("10.0.0.2", 7000));
        Assert.False(c.ParseAddress("https://host/", 7000));
        Assert.False(c.ParseAddress("wss://", 7000));
        Assert.False(c.ParseAddress("ws://host:99999", 7000));
    }

    [Fact]
    public void AnAddressOrConfigWithALineBreakInItsHostOrPathIsRefused()
    {
        WebSocketClientConfig parsed = new WebSocketClientConfig();
        Assert.False(parsed.ParseAddress("ws://host/ball\r\nX-Injected: 1", 7000));
        Assert.False(parsed.ParseAddress("ws://ho\nst/", 7000));
        Assert.False(parsed.ParseAddress("ws://host/a b", 7000));
        Assert.True(parsed.ParseAddress("ws://host/ball", 7000));

        WebSocketClientConfig config = new WebSocketClientConfig
        {
            Host = "127.0.0.1",
            Port = 1,
            Path = "/ball\r\nX-Injected: 1",
        };

        using WebSocketClientSocket client = new WebSocketClientSocket(config);
        Assert.False(client.IsOpen);
        Assert.Contains("control character", client.Failure, StringComparison.Ordinal);
    }

    /// The TLS-free half of the Beef's refusals case. The other two halves, a certificate the
    /// client does not trust and a wss client meeting a plain gateway, both need a backend to
    /// get as far as a handshake.
    [Fact]
    public void WssWithNoTlsBackendIsRefused()
    {
        WebSocketClientConfig config = new WebSocketClientConfig
        {
            Host = "localhost",
            Port = 1,
            Secure = true,
            Tls = null,
        };

        using WebSocketClientSocket client = new WebSocketClientSocket(config);
        Assert.False(client.IsOpen);
        Assert.Contains("TLS backend", client.Failure, StringComparison.OrdinalIgnoreCase);
    }

    private static void JoinAndTalk(WebSocketServerGateway gateway,
        WebSocketClientConfig config)
    {
        using WebSocketClientSocket client = new WebSocketClientSocket(config);
        Assert.True(client.IsOpen, client.Failure);

        // Sent before the upgrade: held, then delivered in order.
        byte[] first = [7];
        byte[] second = [8, 9];
        client.Send(WebSocketClientSocket.ServerEndpoint, first);
        client.Send(WebSocketClientSocket.ServerEndpoint, second);

        List<byte[]> got = [];
        List<byte[]> atGateway = [];
        uint id = 0;
        Assert.True(Exchange(gateway, client, got, atGateway, ref id,
            () => atGateway.Count == 2), client.Failure);
        Assert.True(client.IsConnected);
        Assert.Single(atGateway[0]);
        Assert.Equal(9, atGateway[1][1]);

        // A big one each way (16-bit and 64-bit lengths), then a small one back.
        byte[] big = new byte[70000];
        for (int i = 0; i < big.Length; i++)
        {
            big[i] = (byte)(i * 31);
        }

        client.Send(WebSocketClientSocket.ServerEndpoint, big);
        gateway.SendBinary(id, big);
        gateway.SendBinary(id, second);
        Assert.True(Exchange(gateway, client, got, atGateway, ref id,
            () => (atGateway.Count == 3) && (got.Count == 2)));
        Assert.Equal(big, atGateway[2]);
        Assert.Equal(big, got[0]);
        Assert.Equal(2, got[1].Length);

        // The gateway drops it: the client sees the close.
        gateway.DisconnectClient(id);
        Assert.True(Exchange(gateway, client, got, atGateway, ref id, () => !client.IsOpen));
        Assert.Contains("closed", client.Failure, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Exchange(WebSocketServerGateway gateway, WebSocketClientSocket client,
        List<byte[]> got, List<byte[]> atGateway, ref uint clientId, Func<bool> done)
    {
        WsGatewayEvent gatewayEvent = new WsGatewayEvent();
        List<byte> datagram = [];
        for (int i = 0; i < 3000; i++)
        {
            gateway.Pump();
            while (gateway.Poll(gatewayEvent))
            {
                if (gatewayEvent.Kind == WsGatewayEventKind.Connected)
                {
                    clientId = gatewayEvent.Client;
                }
                else if (gatewayEvent.Kind == WsGatewayEventKind.Message)
                {
                    atGateway.Add([.. gatewayEvent.Payload]);
                }
            }

            while (client.Receive(out DatagramEndpoint source, datagram))
            {
                Assert.Equal(WebSocketClientSocket.ServerEndpoint, source);
                got.Add([.. datagram]);
            }

            if (done())
            {
                return true;
            }

            Thread.Sleep(1);
        }

        return false;
    }
}
