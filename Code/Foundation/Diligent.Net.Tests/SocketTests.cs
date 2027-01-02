namespace Diligent.Net.Tests;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Threading;
using Xunit;

/// The real socket backends, over loopback. These are the only tests here that touch the operating
/// system: everything above them runs on the sim.
public class SocketTests
{
    /// Retries a non blocking operation for up to this long. Generous, because the loopback is
    /// fast but a loaded build machine is not.
    private const int PollAttempts = 300;

    [Fact]
    public void EndpointPackingRoundTrips()
    {
        DatagramEndpoint endpoint = NetAddress.ResolveEndpoint("192.168.1.42", 7777);
        Assert.True(endpoint.IsValid);
        Assert.Equal(7777, NetAddress.EndpointPort(endpoint));

        // Host order, so the octets read left to right as they are written.
        Assert.Equal(0xC0A8012Au, NetAddress.EndpointIp(endpoint));

        Assert.False(NetAddress.ResolveEndpoint("not.an.ip", 80).IsValid);
    }

    [Fact]
    public void AHostNameResolvesThroughThePlatformResolver()
    {
        // Localhost is in every hosts file, so this exercises the resolver path without needing a
        // network.
        DatagramEndpoint endpoint = NetAddress.ResolveEndpoint("localhost", 4242);
        Assert.True(endpoint.IsValid);
        Assert.Equal(4242, NetAddress.EndpointPort(endpoint));
        Assert.Equal(0x7F000001u, NetAddress.EndpointIp(endpoint));

        // A literal resolves too, and must not depend on the resolver being reachable.
        Assert.True(NetAddress.ResolveHostIPv4("127.0.0.1", out uint literal));
        Assert.Equal(0x7F000001u, literal);

        // Windows resolves an empty name to the local host, so the refusal is ours to make.
        Assert.False(NetAddress.ResolveHostIPv4("", out _));

        // The .invalid domain is reserved by RFC 2606 and can never resolve.
        Assert.False(NetAddress.ResolveHostIPv4("no-such-host.invalid", out _));

        // The Beef case here sliced a host out of a longer string, because its resolver read the
        // view's pointer as a C string and would run past the end. A C# string carries its own
        // length, so the slice is an ordinary substring and the overread cannot happen.
        string url = "localhost:8080/path";
        Assert.True(NetAddress.ResolveHostIPv4(url[..9], out uint sliced));
        Assert.Equal(0x7F000001u, sliced);
    }

    /// A literal is read HERE rather than by the platform, so what counts as one cannot drift
    /// between an inet_pton that takes shortened forms and one that does not.
    [Fact]
    public void ADottedQuadIsReadWithoutTheResolver()
    {
        Assert.True(NetAddress.ParseIPv4("0.0.0.0", out uint zero));
        Assert.Equal(0u, zero);
        Assert.True(NetAddress.ParseIPv4("127.0.0.1", out uint loopback));
        Assert.Equal(0x7F000001u, loopback);
        Assert.True(NetAddress.ParseIPv4("255.255.255.255", out uint broadcast));
        Assert.Equal(0xFFFFFFFFu, broadcast);
        Assert.True(NetAddress.ParseIPv4("192.168.0.42", out uint lan));
        Assert.Equal(0xC0A8002Au, lan);

        Assert.False(NetAddress.ParseIPv4("", out _));
        Assert.False(NetAddress.ParseIPv4("127.0.0", out _));
        Assert.False(NetAddress.ParseIPv4("127.0.0.1.5", out _));
        Assert.False(NetAddress.ParseIPv4("127.0.0.256", out _));
        Assert.False(NetAddress.ParseIPv4("127.0.0.0001", out _));
        Assert.False(NetAddress.ParseIPv4("127.0..1", out _));
        Assert.False(NetAddress.ParseIPv4("127.0.0.1 ", out _));
        Assert.False(NetAddress.ParseIPv4(" 127.0.0.1", out _));
        Assert.False(NetAddress.ParseIPv4("127.0.0.1:80", out _));
        Assert.False(NetAddress.ParseIPv4("localhost", out _));
        Assert.False(NetAddress.ParseIPv4("-1.0.0.1", out _));
    }

    [Fact]
    public void TwoUdpSocketsBindDistinctPortsAndExchangeADatagram()
    {
        using UdpSocket a = new UdpSocket(0);
        using UdpSocket b = new UdpSocket(0);
        Assert.True(a.IsOpen);
        Assert.True(b.IsOpen);

        // A zero bind asks the operating system to choose, and BoundPort is how we learn what it
        // chose. The Beef's corlib socket never reported this, so Net declared getsockname to ask;
        // .NET's LocalEndPoint reports it, which is MEASURED in the port notes.
        Assert.NotEqual(0, a.BoundPort);
        Assert.NotEqual(0, b.BoundPort);
        Assert.NotEqual(b.BoundPort, a.BoundPort);

        byte[] message = [0xDE, 0xAD];
        a.Send(b.LocalEndpoint, message);

        List<byte> got = [];
        bool received = false;
        DatagramEndpoint from = default;
        for (int i = 0; (i < PollAttempts) && !received; i++)
        {
            if (b.Receive(out from, got))
            {
                received = true;
                break;
            }

            Thread.Sleep(1);
        }

        Assert.True(received);
        Assert.Equal(2, got.Count);
        Assert.Equal(0xDE, got[0]);

        // The sender is identified by the port it bound, which is what lets the reliable transport
        // key a connection off a datagram.
        Assert.Equal(a.BoundPort, NetAddress.EndpointPort(from));
    }

    /// An empty datagram is a datagram, and the ones behind it are read the same frame. An empty
    /// one read as "nothing waiting": the receive loop stopped there, so a stream of them held
    /// back every real packet behind them.
    [Fact]
    public void AnEmptyDatagramIsADatagramAndTheOnesBehindItAreRead()
    {
        using UdpSocket a = new UdpSocket(0);
        using UdpSocket b = new UdpSocket(0);
        Assert.True(a.IsOpen);
        Assert.True(b.IsOpen);
        a.Send(b.LocalEndpoint, default);
        a.Send(b.LocalEndpoint, [0x5A]);

        // Both are queued on loopback by then.
        Thread.Sleep(50);

        List<byte> got = [];
        Assert.True(b.Receive(out DatagramEndpoint from, got));
        Assert.Empty(got);
        Assert.Equal(a.BoundPort, NetAddress.EndpointPort(from));
        Assert.True(b.Receive(out from, got));
        Assert.Single(got);
        Assert.Equal(0x5A, got[0]);

        // And then nothing is waiting.
        Assert.False(b.Receive(out from, got));
    }

    [Fact]
    public void AConnectToARefusingPortReturnsAtOnceAndThenFails()
    {
        // A port nobody listens on: bound, read back, and closed again.
        ushort port;
        using (TcpListener listener = new TcpListener(0))
        {
            port = listener.BoundPort;
        }

        Stopwatch clock = Stopwatch.StartNew();
        using TcpSocket client = TcpSocket.Connect("127.0.0.1", port);
        clock.Stop();

        // A blocking connect waits out the refusal, seconds on Windows.
        Assert.True(clock.ElapsedMilliseconds < 250, $"Connect took {clock.ElapsedMilliseconds} ms");

        int status = client.ConnectStatus;
        for (int i = 0; (i < PollAttempts) && (status == 0); i++)
        {
            Thread.Sleep(1);
            status = client.ConnectStatus;
        }

        Assert.Equal(-1, status);
    }

    [Fact]
    public void AConnectToAnAddressThatNeverAnswersReturnsAtOnce()
    {
        // TEST-NET-1, reserved for documentation: nothing answers it. A blocking connect waits
        // for the operating system to give up, twenty seconds and more.
        Stopwatch clock = Stopwatch.StartNew();
        using TcpSocket client = TcpSocket.Connect("192.0.2.1", 9);
        clock.Stop();

        Assert.True(clock.ElapsedMilliseconds < 250, $"Connect took {clock.ElapsedMilliseconds} ms");

        // Still connecting, or refused at once by a machine with no route; never connected.
        Assert.NotEqual(1, client.ConnectStatus);
    }

    [Fact]
    public void ATcpStreamConnectsAcceptsAndCarriesBytesBothWays()
    {
        using TcpListener listener = new TcpListener(0);
        Assert.True(listener.IsOpen);
        Assert.NotEqual(0, listener.BoundPort);

        using TcpSocket client = TcpSocket.Connect("127.0.0.1", listener.BoundPort);
        Assert.True(client.IsOpen);

        using TcpSocket? server = AcceptConnected(listener, client);
        Assert.NotNull(server);
        Assert.Equal(1, client.ConnectStatus);

        byte[] outgoing = [0x01, 0x02, 0x03, 0x04];
        Assert.Equal(4, client.Send(outgoing));

        byte[] buffer = new byte[64];
        long got = 0;
        for (int i = 0; (i < PollAttempts) && (got <= 0); i++)
        {
            got = server.Receive(buffer);
            if (got <= 0)
            {
                Thread.Sleep(1);
            }
        }

        Assert.Equal(4, got);
        Assert.Equal(0x01, buffer[0]);
        Assert.Equal(0x04, buffer[3]);

        Assert.Equal(4, server.Send(buffer.AsSpan(0, 4)));

        byte[] back = new byte[64];
        long returned = 0;
        for (int i = 0; (i < PollAttempts) && (returned <= 0); i++)
        {
            returned = client.Receive(back);
            if (returned <= 0)
            {
                Thread.Sleep(1);
            }
        }

        Assert.Equal(4, returned);
        Assert.Equal(0x01, back[0]);
    }

    [Fact]
    public void ClosingOneEndIsSeenAsAClosedStreamByTheOther()
    {
        using TcpListener listener = new TcpListener(0);
        Assert.True(listener.IsOpen);

        using TcpSocket client = TcpSocket.Connect("127.0.0.1", listener.BoundPort);
        using TcpSocket? server = AcceptConnected(listener, client);
        Assert.NotNull(server);

        client.Close();

        // Minus one rather than nought: nought means nothing yet, and the difference is what lets
        // a caller tell a quiet peer from a gone one.
        byte[] buffer = new byte[64];
        long afterClose = 0;
        for (int i = 0; i < PollAttempts; i++)
        {
            afterClose = server.Receive(buffer);
            if (afterClose != 0)
            {
                break;
            }

            Thread.Sleep(1);
        }

        Assert.Equal(-1, afterClose);
    }

    [Fact]
    public void AQuietPeerReadsAsZeroAndAGonePeerAsMinusOne()
    {
        using TcpListener listener = new TcpListener(0);
        Assert.True(listener.IsOpen);

        using TcpSocket client = TcpSocket.Connect("127.0.0.1", listener.BoundPort);
        using TcpSocket? server = AcceptConnected(listener, client);
        Assert.NotNull(server);

        // Connected and silent. NOUGHT, not minus one: the difference is the whole non blocking
        // contract, and conflating them makes a server drop every live connection on its first
        // quiet read.
        byte[] buffer = new byte[64];
        Assert.Equal(0, server.Receive(buffer));
        Assert.Equal(0, client.Receive(buffer));

        client.Close();

        long afterClose = 0;
        for (int i = 0; i < PollAttempts; i++)
        {
            afterClose = server.Receive(buffer);
            if (afterClose != 0)
            {
                break;
            }

            Thread.Sleep(1);
        }

        Assert.Equal(-1, afterClose);
    }

    [Fact]
    public void ConnectingToAnUnresolvableHostFails()
    {
        using TcpSocket socket = TcpSocket.Connect("no-such-host.invalid", 80);
        Assert.Equal(-1, socket.ConnectStatus);
    }

    [Fact]
    public void ConnectByNameReachesAListenerOnLoopback()
    {
        // The dotted quad path is covered above. This one goes through the resolver, which is a
        // different branch of Connect and the one an ordinary caller takes.
        using TcpListener listener = new TcpListener(0);
        Assert.True(listener.IsOpen);

        using TcpSocket client = TcpSocket.Connect("localhost", listener.BoundPort);
        using TcpSocket? server = AcceptConnected(listener, client);
        Assert.NotNull(server);
        Assert.Equal(1, client.ConnectStatus);
    }

    [Fact]
    public void ALoopbackListenerBindsOnlyTheLocalAddress()
    {
        using TcpListener local = new TcpListener(0, true);
        Assert.True(local.IsOpen);
        Assert.Equal(NetAddress.PackIPv4(IPAddress.Loopback), local.BoundIp);

        using TcpSocket client = TcpSocket.Connect("127.0.0.1", local.BoundPort);
        using TcpSocket? server = AcceptConnected(local, client);

        // A local client still connects.
        Assert.NotNull(server);

        // The default is every interface.
        using TcpListener everywhere = new TcpListener(0);
        Assert.True(everywhere.IsOpen);
        Assert.Equal(0u, everywhere.BoundIp);
    }

    /// A port another listener holds is refused, on every platform: the reuse that lets a
    /// restarted server rebind at once must not also let two live servers share a port (what the
    /// framework's ReuseAddress allows on Linux, by setting SO_REUSEPORT beside SO_REUSEADDR).
    [Fact]
    public void ALiveListenersPortIsRefusedToASecond()
    {
        using TcpListener first = new TcpListener(0, true);
        Assert.True(first.IsOpen);

        using TcpListener second = new TcpListener(first.BoundPort, true);
        Assert.False(second.IsOpen);
    }

    /// A server that closes its side first leaves the connection in TIME_WAIT on its port for
    /// about a minute; a restarted server must still be able to listen there at once.
    [Fact]
    public void ARestartedListenerRebindsItsPortAtOnce()
    {
        ushort port;
        {
            using TcpListener first = new TcpListener(0, true);
            Assert.True(first.IsOpen);
            port = first.BoundPort;
            TcpSocket client = TcpSocket.Connect("127.0.0.1", port);
            TcpSocket? server = AcceptConnected(first, client);
            Assert.NotNull(server);

            // The server closes first: its side of the port is in TIME_WAIT.
            server.Dispose();
            Thread.Sleep(20);
            client.Dispose();
        }

        using TcpListener again = new TcpListener(port, true);

        // The port rebinds while its old connection is in TIME_WAIT.
        Assert.True(again.IsOpen);
        Assert.Equal(port, again.BoundPort);
    }

    /// No socket is handed to a child process: a relaunched editor once inherited its parent's
    /// listening socket and found its own port taken by it, with nothing answering there.
    ///
    /// The Beef had to mark each socket close-on-exec itself. MEASURED on .NET: the runtime opens
    /// them non-inheritable already, so this holds it to the property rather than to the call.
    [Fact]
    public void NoSocketIsInheritedByAChildProcess()
    {
        using TcpListener listener = new TcpListener(0, true);
        Assert.True(listener.IsOpen);

        using TcpSocket client = TcpSocket.Connect("127.0.0.1", listener.BoundPort);
        Assert.True(SocketInheritance.IsKeptFromChildren(client.Handle!));

        using TcpSocket? server = AcceptConnected(listener, client);
        Assert.NotNull(server);
        Assert.True(SocketInheritance.IsKeptFromChildren(server.Handle!));

        using UdpSocket datagrams = new UdpSocket(0);
        Assert.True(datagrams.IsOpen);
    }

    /// A second server on a game's port must not bind it too and take datagrams meant for the
    /// first. UDP sockets here never set SO_REUSEADDR; this holds them to it.
    [Fact]
    public void APortALiveSocketHoldsIsNotBoundByASecondOne()
    {
        using UdpSocket first = new UdpSocket(0);
        Assert.True(first.IsOpen);
        using UdpSocket second = new UdpSocket(first.BoundPort);

        // The held port is refused.
        Assert.False(second.IsOpen);
    }

    /// On Windows the ICMP port-unreachable for a datagram to a client that left came back as an
    /// error on the next receive, and the frame's receive loop stopped there with live peers'
    /// datagrams still queued. (Linux reports nothing on an unconnected socket; a Windows run is
    /// the one this tells apart.)
    [Fact]
    public void ASendToAPortNobodyHoldsDoesNotStopTheNextReceive()
    {
        using UdpSocket a = new UdpSocket(0);
        using UdpSocket b = new UdpSocket(0);
        Assert.True(a.IsOpen);
        Assert.True(b.IsOpen);

        DatagramEndpoint gone;
        {
            using UdpSocket left = new UdpSocket(0);
            Assert.True(left.IsOpen);
            gone = left.LocalEndpoint;
        }

        byte[] message = [0x42];
        a.Send(gone, message);

        // The port-unreachable is back by then.
        Thread.Sleep(50);
        b.Send(a.LocalEndpoint, message);
        Thread.Sleep(50);

        List<byte> got = [];
        Assert.True(a.Receive(out DatagramEndpoint from, got));
        Assert.Equal(b.BoundPort, NetAddress.EndpointPort(from));
        Assert.Single(got);
    }

    /// Everything else about the transport runs on the sim, which delivers synchronously. This one
    /// puts it on the OS stack, where a packet arrives when it arrives, so a handshake that only
    /// works against the sim's timing would show up here.
    ///
    /// This is the case the socket layer deferred: it needs the reliable transport, and lands with
    /// it rather than being dropped.
    [Fact]
    public void TheReliableTransportHandshakesAndDeliversOverRealSockets()
    {
        using UdpSocket serverSocket = new UdpSocket(0);
        using UdpSocket clientSocket = new UdpSocket(0);
        Assert.True(serverSocket.IsOpen);
        Assert.True(clientSocket.IsOpen);

        ReliableTransport server = new ReliableTransport(serverSocket);
        ReliableTransport client = new ReliableTransport(clientSocket);
        server.SetAccepting(true);
        uint peer = client.Connect(serverSocket.LocalEndpoint);

        void Pump(int count)
        {
            for (int i = 0; i < count; i++)
            {
                client.Update(10.0f);
                server.Update(10.0f);
                Thread.Sleep(1);
            }
        }

        Pump(30);

        NetEvent netEvent = new NetEvent();
        bool connected = false;
        while (server.Poll(netEvent))
        {
            if (netEvent.Kind == NetEventKind.Connected)
            {
                connected = true;
            }
        }

        Assert.True(connected);

        byte[] payload = [0xCA, 0xFE, 0xBA, 0xBE];
        client.Send(peer, 0, payload, Reliability.ReliableOrdered);

        bool delivered = false;
        for (int i = 0; (i < 100) && !delivered; i++)
        {
            Pump(2);
            while (server.Poll(netEvent))
            {
                if ((netEvent.Kind == NetEventKind.Received) && (netEvent.Payload.Count == 4)
                    && (netEvent.Payload[0] == 0xCA) && (netEvent.Payload[3] == 0xBE))
                {
                    delivered = true;
                }
            }
        }

        Assert.True(delivered);
    }

    /// Drives the non blocking connect and accept to completion, and hands back the accepted side.
    private static TcpSocket? AcceptConnected(TcpListener listener, TcpSocket client)
    {
        TcpSocket? server = null;
        for (int i = 0; i < PollAttempts; i++)
        {
            server ??= listener.Accept();
            if ((server != null) && (client.ConnectStatus == 1))
            {
                break;
            }

            Thread.Sleep(1);
        }

        return server;
    }
}
