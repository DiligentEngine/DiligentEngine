using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Xunit;

namespace Diligent.Net.WebSocket.Tests;

/// The gateway and the hybrid socket over REAL loopback sockets.
///
/// The rest of this suite feeds buffers to the codec and the handshake, which is where the
/// protocol's edges live. These cases cover what a buffer cannot reach: that an accept actually
/// completes, that a frame survives the wire in both directions, and that a browser peer and a
/// native UDP peer land as distinct endpoints on one socket. WebSocketServerGateway and
/// WebSocketHybridSocket are what NetworkManager runs a browser client on, so this is coverage
/// of shipped code rather than of a test fixture.
///
/// Every loop PUMPS. Both ends of each conversation live on the test's own thread.
public class WebSocketGatewayTests
{
    /// Port 0, so the OS picks a free one and two suites running at once cannot collide.
    private const ushort Ephemeral = 0;

    [Fact]
    public void AClientUpgradesExchangesBinaryFramesAndIsPonged()
    {
        using WebSocketServerGateway gateway = new WebSocketServerGateway(Ephemeral);
        Assert.True(gateway.IsOpen, "the gateway bound a listener");
        Assert.NotEqual(0, gateway.BoundPort);

        using WsLoopbackClient client = new WsLoopbackClient();
        Assert.True(client.ConnectAndUpgrade(gateway, gateway.BoundPort),
            "the handshake answered 101");

        // The upgrade produces a Connected event, which is what names the client.
        WsGatewayEvent gatewayEvent = new WsGatewayEvent();
        bool connected = false;
        uint clientId = 0;
        for (int i = 0; (i < 300) && !connected; i++)
        {
            gateway.Pump();
            while (gateway.Poll(gatewayEvent))
            {
                if (gatewayEvent.Kind == WsGatewayEventKind.Connected)
                {
                    connected = true;
                    clientId = gatewayEvent.Client;
                }
            }

            if (!connected)
            {
                Thread.Sleep(1);
            }
        }

        Assert.True(connected, "the upgrade raised Connected");
        Assert.Equal(1, gateway.ClientCount);

        // client -> gateway.
        byte[] hello = Encoding.UTF8.GetBytes("hi server");
        client.SendBinary(hello);

        bool received = false;
        for (int i = 0; (i < 500) && !received; i++)
        {
            gateway.Pump();
            while (gateway.Poll(gatewayEvent))
            {
                if (gatewayEvent.Kind == WsGatewayEventKind.Message)
                {
                    received = true;
                    Assert.Equal(clientId, gatewayEvent.Client);
                    Assert.Equal(hello, gatewayEvent.Payload);
                }
            }

            if (!received)
            {
                Thread.Sleep(1);
            }
        }

        Assert.True(received, "the gateway raised Message for the client's frame");

        // gateway -> client.
        byte[] reply = Encoding.UTF8.GetBytes("hi browser");
        gateway.SendBinary(clientId, reply);

        List<byte> got = [];
        Assert.True(client.ReceiveBinary(gateway, got), "the client read a binary frame back");
        Assert.Equal(reply, got);

        // A ping is answered with a pong carrying the same payload back.
        byte[] pingBody = Encoding.UTF8.GetBytes("ka");
        List<byte> wire = [];
        WebSocketFrame.Encode(WsOpcode.Ping, pingBody, true, 0x1234, wire);
        client.SendRaw(CollectionsMarshal.AsSpan(wire));

        Assert.Equal(pingBody.Length, client.WaitForOpcode(gateway, 0xA));
    }

    [Fact]
    public void GarbageOnTheAcceptSocketIsRejectedNotCrashedOn()
    {
        using WebSocketServerGateway gateway = new WebSocketServerGateway(Ephemeral);
        Assert.True(gateway.IsOpen, "the gateway bound a listener");

        // A raw socket that never speaks HTTP. The accept path reads UNTRUSTED bytes, so the
        // question is whether it drops them rather than what it makes of them.
        using TcpSocket rogue = TcpSocket.Connect("127.0.0.1", gateway.BoundPort);
        Assert.True(rogue.IsOpen, "the rogue socket opened");

        for (int i = 0; (i < 300) && (rogue.ConnectStatus == 0); i++)
        {
            gateway.Pump();
            Thread.Sleep(1);
        }

        Assert.Equal(1, rogue.ConnectStatus);

        _ = rogue.Send(Encoding.UTF8.GetBytes(
            "NOT-HTTP \x01\x02 garbage\r\nmore trash\r\n\r\n"));

        for (int i = 0; i < 200; i++)
        {
            gateway.Pump();
            Thread.Sleep(1);
        }

        // Dropped, with no upgrade and nothing to show for it.
        Assert.Equal(0, gateway.ClientCount);
    }

    [Fact]
    public void UdpAndWebSocketPeersArriveAsDistinctEndpoints()
    {
        using WebSocketHybridSocket hybrid = new WebSocketHybridSocket(Ephemeral, Ephemeral);
        Assert.True(hybrid.IsOpen, "both halves bound");
        Assert.NotEqual(0, hybrid.BoundPort);
        Assert.NotEqual(0, hybrid.WebSocketBoundPort);

        // A browser peer: its binary frame becomes a datagram carrying the WebSocket bit.
        using WsLoopbackClient browser = new WsLoopbackClient();
        Assert.True(browser.ConnectAndUpgrade(hybrid.Gateway, hybrid.WebSocketBoundPort),
            "the browser upgraded against the hybrid's gateway");

        byte[] fromBrowser = Encoding.UTF8.GetBytes("from-browser");
        browser.SendBinary(fromBrowser);

        DatagramEndpoint wsFrom = default;
        List<byte> wsPayload = [];
        bool wsGot = false;
        for (int i = 0; (i < 500) && !wsGot; i++)
        {
            List<byte> payload = [];
            while (hybrid.Receive(out DatagramEndpoint from, payload))
            {
                if (WebSocketEndpoint.IsWebSocket(from))
                {
                    wsFrom = from;
                    wsPayload.Clear();
                    wsPayload.AddRange(payload);
                    wsGot = true;
                }

                payload.Clear();
            }

            if (!wsGot)
            {
                Thread.Sleep(1);
            }
        }

        Assert.True(wsGot, "the browser's frame arrived as a datagram");
        Assert.Equal(fromBrowser, wsPayload);
        Assert.True(WebSocketEndpoint.IsWebSocket(wsFrom), "and carried the WebSocket bit");

        // Replying to that endpoint routes back out through the gateway as a frame.
        byte[] toBrowser = Encoding.UTF8.GetBytes("to-browser");
        hybrid.Send(wsFrom, toBrowser);

        List<byte> browserGot = [];
        Assert.True(browser.ReceiveBinary(hybrid.Gateway, browserGot),
            "the reply reached the browser as a binary frame");
        Assert.Equal(toBrowser, browserGot);

        // A native peer on the SAME socket keeps an ordinary endpoint, with no WebSocket bit.
        using UdpSocket udpPeer = new UdpSocket(Ephemeral);
        Assert.True(udpPeer.IsOpen, "the native peer bound");

        byte[] fromNative = Encoding.UTF8.GetBytes("from-native");
        udpPeer.Send(NetAddress.MakeEndpoint(0x7F000001, hybrid.BoundPort), fromNative);

        bool udpGot = false;
        for (int i = 0; (i < 500) && !udpGot; i++)
        {
            List<byte> payload = [];
            while (hybrid.Receive(out DatagramEndpoint from, payload))
            {
                if (!WebSocketEndpoint.IsWebSocket(from)
                    && (payload.Count == fromNative.Length))
                {
                    udpGot = true;
                }

                payload.Clear();
            }

            if (!udpGot)
            {
                Thread.Sleep(1);
            }
        }

        Assert.True(udpGot, "the native peer's datagram arrived without the WebSocket bit");
    }

    /// A connection that sent nothing held one of the gateway's 64 slots for as long as it
    /// stayed open.
    [Fact]
    public void AConnectionThatNeverUpgradesIsClosedAtTheHandshakeDeadline()
    {
        using WebSocketServerGateway gateway = new WebSocketServerGateway(Ephemeral);
        Assert.True(gateway.IsOpen, "the gateway bound a listener");
        gateway.SetDeadlines(0.2, 30.0);

        using TcpSocket silent = TcpSocket.Connect("127.0.0.1", gateway.BoundPort);
        Assert.True(silent.IsOpen, "the silent socket opened");

        PumpFor(gateway, 50);
        Assert.Equal(1, gateway.ClientCount);
        PumpFor(gateway, 400);
        Assert.Equal(0, gateway.ClientCount);
    }

    [Fact]
    public void AnUpgradedClientThatGoesQuietIsClosedAtTheIdleDeadlineAndReported()
    {
        using WebSocketServerGateway gateway = new WebSocketServerGateway(Ephemeral);
        Assert.True(gateway.IsOpen, "the gateway bound a listener");
        gateway.SetDeadlines(10.0, 0.2);

        using WsLoopbackClient browser = new WsLoopbackClient();
        Assert.True(browser.ConnectAndUpgrade(gateway, gateway.BoundPort),
            "the handshake answered 101");

        uint clientId = 0;
        Assert.Equal(1, CountGatewayEvents(gateway, WsGatewayEventKind.Connected, ref clientId));

        PumpFor(gateway, 400); // the client sends nothing
        Assert.Equal(0, gateway.ClientCount);
        Assert.Equal(1,
            CountGatewayEvents(gateway, WsGatewayEventKind.Disconnected, ref clientId));
    }

    /// A failed send marked the client dead and dropped it without the Disconnected event, so
    /// its owner kept a peer that was gone.
    [Fact]
    public void AClientWhoseSendsFailIsReportedDisconnected()
    {
        using WebSocketServerGateway gateway = new WebSocketServerGateway(Ephemeral);
        Assert.True(gateway.IsOpen, "the gateway bound a listener");

        using WsLoopbackClient browser = new WsLoopbackClient();
        Assert.True(browser.ConnectAndUpgrade(gateway, gateway.BoundPort),
            "the handshake answered 101");

        uint clientId = 0;
        Assert.Equal(1, CountGatewayEvents(gateway, WsGatewayEventKind.Connected, ref clientId));

        byte[] chunk = new byte[1 << 20];

        // The browser reads none of it.
        for (int i = 0; (i < 40) && (gateway.ClientCount > 0); i++)
        {
            gateway.SendBinary(clientId, chunk);
            gateway.Pump();
        }

        Assert.Equal(0, gateway.ClientCount);
        Assert.Equal(1,
            CountGatewayEvents(gateway, WsGatewayEventKind.Disconnected, ref clientId));
    }

    [Fact]
    public void TheHybridSocketClosesTheClientOfARemoteTheTransportLetGo()
    {
        using WebSocketHybridSocket hybrid = new WebSocketHybridSocket(Ephemeral, Ephemeral);
        Assert.True(hybrid.IsOpen, "both halves bound");

        using WsLoopbackClient browser = new WsLoopbackClient();
        Assert.True(browser.ConnectAndUpgrade(hybrid.Gateway, hybrid.WebSocketBoundPort),
            "the handshake answered 101");

        uint clientId = 0;
        Assert.Equal(1,
            CountGatewayEvents(hybrid.Gateway, WsGatewayEventKind.Connected, ref clientId));
        Assert.Equal(1, hybrid.Gateway.ClientCount);

        hybrid.CloseRemote(WebSocketEndpoint.Make(clientId));
        PumpFor(hybrid.Gateway, 20);
        Assert.Equal(0, hybrid.Gateway.ClientCount);
    }

    /// The gateway pushes a whole read into the request parser and hands what follows the
    /// request's head to the frame parser: a frame sent in the same segment arrives.
    [Fact]
    public void AFrameSentInTheSameSegmentAsTheUpgradeRequestArrives()
    {
        using WebSocketServerGateway gateway = new WebSocketServerGateway(Ephemeral);
        Assert.True(gateway.IsOpen);

        using TcpSocket socket = TcpSocket.Connect("127.0.0.1", gateway.BoundPort);
        for (int i = 0; (i < 300) && (socket.ConnectStatus == 0); i++)
        {
            gateway.Pump();
            Thread.Sleep(1);
        }

        Assert.Equal(1, socket.ConnectStatus);

        List<byte> wire = [.. Encoding.UTF8.GetBytes(
            "GET /game HTTP/1.1\r\nHost: localhost\r\nUpgrade: websocket\r\n"
            + "Connection: Upgrade\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n"
            + "Sec-WebSocket-Version: 13\r\n\r\n")];
        byte[] hello = Encoding.UTF8.GetBytes("eager");
        WebSocketFrame.Encode(WsOpcode.Binary, hello, true, 0x12345678, wire);
        _ = socket.Send(CollectionsMarshal.AsSpan(wire));

        WsGatewayEvent gatewayEvent = new WsGatewayEvent();
        bool connected = false;
        List<byte> message = [];
        for (int i = 0; (i < 500) && (message.Count == 0); i++)
        {
            gateway.Pump();
            while (gateway.Poll(gatewayEvent))
            {
                connected |= gatewayEvent.Kind == WsGatewayEventKind.Connected;
                if (gatewayEvent.Kind == WsGatewayEventKind.Message)
                {
                    message.AddRange(gatewayEvent.Payload);
                }
            }

            Thread.Sleep(1);
        }

        Assert.True(connected, "upgraded");
        Assert.Equal(hello, message);
    }

    /// The cap was a constant 64, apart from the session's own peer limit; a host now sets it to
    /// that limit.
    [Fact]
    public void TheGatewayHoldsAsManyClientsAsItIsSetToAndNoMore()
    {
        using WebSocketServerGateway gateway = new WebSocketServerGateway(Ephemeral);
        Assert.True(gateway.IsOpen);
        gateway.SetMaxClients(2);

        using TcpSocket a = TcpSocket.Connect("127.0.0.1", gateway.BoundPort);
        using TcpSocket b = TcpSocket.Connect("127.0.0.1", gateway.BoundPort);
        using TcpSocket c = TcpSocket.Connect("127.0.0.1", gateway.BoundPort);
        Assert.True(a.IsOpen && b.IsOpen && c.IsOpen);

        for (int i = 0; i < 100; i++)
        {
            gateway.Pump();
            Thread.Sleep(1);
        }

        Assert.Equal(2, gateway.ClientCount);
    }

    /// The gateway's events of <paramref name="kind"/>, drained; <paramref name="lastClient"/>
    /// gets the last one's client.
    private static int CountGatewayEvents(WebSocketServerGateway gateway,
        WsGatewayEventKind kind, ref uint lastClient)
    {
        int count = 0;
        WsGatewayEvent gatewayEvent = new WsGatewayEvent();
        while (gateway.Poll(gatewayEvent))
        {
            if (gatewayEvent.Kind == kind)
            {
                count++;
                lastClient = gatewayEvent.Client;
            }
        }

        return count;
    }

    /// Pumps the gateway for <paramref name="milliseconds"/> of wall time: a count of 1 ms
    /// sleeps is not that, since a sleep on Windows lasts a scheduler tick (about 15 ms).
    private static void PumpFor(WebSocketServerGateway gateway, int milliseconds)
    {
        Stopwatch clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < milliseconds)
        {
            gateway.Pump();
            Thread.Sleep(1);
        }
    }
}
