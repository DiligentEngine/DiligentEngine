using System;
using System.Collections.Generic;
using System.Globalization;
using Xunit;

namespace Diligent.Net.Tests;

/// Reliable UDP over the lossy datagram sim: handshake, ordering, resend, fragmentation and
/// timeout. No sockets are involved.
public class ReliableTests
{
    /// A request alone makes no peer; it draws one challenge no bigger than itself. A connection
    /// was made for any ConnectRequest, spoofed addresses included, so a flood of them filled the
    /// server with peers. Now a request is answered with a cookie and nothing is kept.
    [Fact]
    public void ARequestAloneMakesNoPeerAndDrawsOneChallengeNoBiggerThanItself()
    {
        Fixture fixture = new Fixture(Conditions(0.0f));
        fixture.Server.SetAccepting(true);
        IDatagramSocket raw = fixture.Network.CreateSocket();
        List<byte> request = [];
        Handshake(0, 1234, 0, request);
        raw.Send(fixture.ServerSocket.LocalEndpoint, request.ToArray());

        // Too short to answer.
        List<byte> unpadded = [];
        Handshake(0, 1234, 0, unpadded, false);
        raw.Send(fixture.ServerSocket.LocalEndpoint, unpadded.ToArray());
        fixture.Pump(5);
        Assert.Equal(0, CountKind(fixture.Server, NetEventKind.Connected));
        List<ReceivedPacket> got = [];
        ReceiveAll(raw, got);

        // The padded one, once: a challenge.
        Assert.Single(got);
        Assert.Equal(4, got[0].Type);
        Assert.Equal(1234u, got[0].Token);
        Assert.True(got[0].Size <= request.Count);

        // A response with any other cookie makes no peer either; the challenge's does.
        List<byte> wrong = [];
        Handshake(5, 1234, got[0].Cookie ^ 1, wrong);
        raw.Send(fixture.ServerSocket.LocalEndpoint, wrong.ToArray());
        fixture.Pump(5);
        Assert.Equal(0, CountKind(fixture.Server, NetEventKind.Connected));
        List<ReceivedPacket> none = [];
        ReceiveAll(raw, none);
        Assert.Empty(none);

        List<byte> right = [];
        Handshake(5, 1234, got[0].Cookie, right);
        raw.Send(fixture.ServerSocket.LocalEndpoint, right.ToArray());
        fixture.Pump(5);
        Assert.Equal(1, CountKind(fixture.Server, NetEventKind.Connected));
        List<ReceivedPacket> accepted = [];
        ReceiveAll(raw, accepted);
        Assert.NotEmpty(accepted);

        // ConnectAccept.
        Assert.Equal(1, accepted[0].Type);
    }

    /// A server at its peer limit refuses the next client, who stops.
    [Fact]
    public void AServerAtItsPeerLimitRefusesTheNextClient()
    {
        ReliableConfig config = ReliableConfig.Create();
        config.MaxPeers = 1;
        Fixture fixture = new Fixture(Conditions(10.0f), config);
        fixture.Server.SetAccepting(true);
        _ = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        fixture.Pump(20);
        Assert.True(AnyKind(fixture.Client, NetEventKind.Connected));

        IDatagramSocket second = fixture.Network.CreateSocket();
        ReliableTransport late = new ReliableTransport(second, config);
        _ = late.Connect(fixture.ServerSocket.LocalEndpoint);
        bool refused = false;
        bool connected = false;
        NetEvent netEvent = new NetEvent();
        for (int step = 0; step < 40; step++)
        {
            fixture.Step();
            late.Update(10.0f);
            while (late.Poll(netEvent))
            {
                refused = refused || (netEvent.Kind == NetEventKind.Disconnected);
                connected = connected || (netEvent.Kind == NetEventKind.Connected);
            }
        }

        Assert.True(refused);
        Assert.False(connected);

        // The first client only.
        Assert.Equal(1, CountKind(fixture.Server, NetEventKind.Connected));
    }

    /// A data packet of another session at the peer's address is dropped. Data packets carried no
    /// session token: one from an earlier session at the same address (or forged with it) was read
    /// as this session's.
    [Fact]
    public void ADataPacketOfAnotherSessionAtThePeersAddressIsDropped()
    {
        SimDatagramNetwork network = new SimDatagramNetwork(Conditions(0.0f));
        IDatagramSocket clientRaw = network.CreateSocket();
        IDatagramSocket serverSocket = network.CreateSocket();
        HoldDataSocket clientSocket = new HoldDataSocket(clientRaw);
        ReliableTransport client = new ReliableTransport(clientSocket);
        ReliableTransport server = new ReliableTransport(serverSocket);
        server.SetAccepting(true);
        uint serverPeer = client.Connect(serverSocket.LocalEndpoint);
        for (int i = 0; i < 20; i++)
        {
            network.Advance(10.0f);
            client.Update(10.0f);
            server.Update(10.0f);
        }

        Assert.True(AnyKind(client, NetEventKind.Connected));
        List<byte> drained = [];
        DrainReceived(server, drained);

        clientSocket.Arm = true;
        client.Send(serverPeer, 1, [42], Reliability.Unreliable);
        network.Advance(10.0f);
        client.Update(10.0f);
        server.Update(10.0f);
        Assert.NotEmpty(clientSocket.Held);

        byte[] forged = clientSocket.Held.ToArray();

        // The token's first byte.
        forged[3] ^= 0xFF;
        clientSocket.SendRaw(forged);
        for (int i = 0; i < 2; i++)
        {
            network.Advance(10.0f);
            client.Update(10.0f);
            server.Update(10.0f);
        }

        List<byte> afterForged = [];
        DrainReceived(server, afterForged);
        Assert.Empty(afterForged);

        // The same packet with its own token.
        clientSocket.SendRaw(clientSocket.Held.ToArray());
        for (int i = 0; i < 2; i++)
        {
            network.Advance(10.0f);
            client.Update(10.0f);
            server.Update(10.0f);
        }

        List<byte> delivered = [];
        DrainReceived(server, delivered);
        Assert.Single(delivered);
        Assert.Equal(42, delivered[0]);
    }

    /// Before a round trip is measured, resends back off. With no sample yet the resend timeout
    /// was the 20 ms floor: a message sent the moment a connection opened, to a peer that went
    /// quiet, was resent fifty times a second.
    [Fact]
    public void BeforeARoundTripIsMeasuredResendsBackOff()
    {
        SimDatagramNetwork network = new SimDatagramNetwork(Conditions(0.0f));
        IDatagramSocket clientRaw = network.CreateSocket();
        IDatagramSocket serverSocket = network.CreateSocket();
        MessagePacketCounter clientSocket = new MessagePacketCounter(clientRaw);

        // InitialResendMs 200, MaxResendMs 1000.
        ReliableTransport client = new ReliableTransport(clientSocket);
        ReliableTransport server = new ReliableTransport(serverSocket);
        server.SetAccepting(true);
        uint serverPeer = client.Connect(serverSocket.LocalEndpoint);
        bool connected = false;
        for (int step = 0; (step < 50) && !connected; step++)
        {
            network.Advance(10.0f);
            client.Update(10.0f);
            server.Update(10.0f);
            connected = AnyKind(client, NetEventKind.Connected);
        }

        Assert.True(connected);

        client.Send(serverPeer, 0, [7], Reliability.ReliableOrdered);

        // Two seconds, the server silent.
        for (int step = 0; step < 200; step++)
        {
            network.Advance(10.0f);
            client.Update(10.0f);
        }

        // Sent at 0 and resent after 200, 400, 800 and 1000 ms (the ceiling): at 0, 200, 600 and
        // 1400.
        Assert.True((clientSocket.MessagePackets >= 3) && (clientSocket.MessagePackets <= 5),
            string.Create(CultureInfo.InvariantCulture,
                $"{clientSocket.MessagePackets} message packets in two seconds"));
    }

    /// A peer that stops acking past the queue cap is disconnected. The unacked queue grew without
    /// end while a peer stayed connected and acked nothing.
    [Fact]
    public void APeerThatStopsAckingPastTheQueueCapIsDisconnected()
    {
        SimDatagramNetwork network = new SimDatagramNetwork(Conditions(0.0f));
        IDatagramSocket clientSocket = network.CreateSocket();
        IDatagramSocket serverSocket = network.CreateSocket();
        ReliableConfig config = ReliableConfig.Create();
        config.MaxQueuedReliable = 10;
        ReliableTransport client = new ReliableTransport(clientSocket, config);
        ReliableTransport server = new ReliableTransport(serverSocket, config);
        server.SetAccepting(true);
        uint serverPeer = client.Connect(serverSocket.LocalEndpoint);
        for (int i = 0; i < 10; i++)
        {
            network.Advance(10.0f);
            client.Update(10.0f);
            server.Update(10.0f);
        }

        Assert.True(AnyKind(client, NetEventKind.Connected));

        // The server is silent from here: nothing is acked.
        for (int i = 0; i < 10; i++)
        {
            client.Send(serverPeer, 0, [1], Reliability.ReliableOrdered);
        }

        Assert.Equal(0, CountKind(client, NetEventKind.Disconnected));

        // The eleventh.
        client.Send(serverPeer, 0, [1], Reliability.ReliableOrdered);
        Assert.Equal(1, CountKind(client, NetEventKind.Disconnected));
    }

    /// With nothing acked, no message past the window goes out. The sender sent every queued
    /// message: ids could run past the receiver's buffer and, past 32768 in flight, past where
    /// sixteen bit ids still tell older from newer.
    [Fact]
    public void WithNothingAckedNoMessagePastTheWindowGoesOut()
    {
        SimDatagramNetwork network = new SimDatagramNetwork(Conditions(0.0f));
        IDatagramSocket clientRaw = network.CreateSocket();
        IDatagramSocket serverSocket = network.CreateSocket();
        ReliableIdRecorder recorder = new ReliableIdRecorder(clientRaw);
        ReliableTransport client = new ReliableTransport(recorder);
        ReliableTransport server = new ReliableTransport(serverSocket);
        server.SetAccepting(true);
        uint serverPeer = client.Connect(serverSocket.LocalEndpoint);
        for (int i = 0; i < 10; i++)
        {
            network.Advance(10.0f);
            client.Update(10.0f);
            server.Update(10.0f);
        }

        Assert.True(AnyKind(client, NetEventKind.Connected));
        for (int i = 0; i < 3000; i++)
        {
            client.Send(serverPeer, 0, [1], Reliability.ReliableOrdered);
        }

        // Three seconds, the server silent.
        for (int i = 0; i < 300; i++)
        {
            network.Advance(10.0f);
            client.Update(10.0f);
        }

        Assert.NotEmpty(recorder.Ids);
        ushort highest = 0;
        foreach (ushort id in recorder.Ids)
        {
            highest = ushort.Max(highest, id);
        }

        // Ids 0 to 1023, the window from the oldest unacked.
        Assert.True(highest == 1023, string.Create(CultureInfo.InvariantCulture,
            $"the highest id sent is {highest}"));
    }

    /// A message past the receive window is not buffered. Early arrivals were buffered at any
    /// distance ahead: a peer could park 32767 messages each.
    [Fact]
    public void AMessagePastTheReceiveWindowIsNotBuffered()
    {
        SimDatagramNetwork network = new SimDatagramNetwork(Conditions(0.0f));
        IDatagramSocket raw = network.CreateSocket();
        IDatagramSocket serverSocket = network.CreateSocket();
        ReliableTransport server = new ReliableTransport(serverSocket);
        server.SetAccepting(true);
        DatagramEndpoint endpoint = serverSocket.LocalEndpoint;
        Assert.True(RawConnect(network, raw, server, endpoint, 99));
        Assert.Equal(1, CountKind(server, NetEventKind.Connected));

        ushort seq = 0;

        // 1029 ahead of the next expected id, nought: past the window of 1024.
        DeliverReliable(network, raw, server, endpoint, 99, ref seq, 1029);
        for (ushort id = 0; id < 1029; id++)
        {
            DeliverReliable(network, raw, server, endpoint, 99, ref seq, id);
        }

        // Nought to 1028; 1029 was never kept.
        Assert.Equal(1029, CountKind(server, NetEventKind.Received));

        // Sent again once inside the window, it goes through.
        DeliverReliable(network, raw, server, endpoint, 99, ref seq, 1029);
        Assert.Equal(1, CountKind(server, NetEventKind.Received));
    }

    /// A fragmented message over MaxMessageBytes is not reassembled. The limit was checked when
    /// sending only: a peer's fragments were appended without end.
    [Fact]
    public void AFragmentedMessageOverMaxMessageBytesIsNotReassembled()
    {
        SimDatagramNetwork network = new SimDatagramNetwork(Conditions(0.0f));
        IDatagramSocket raw = network.CreateSocket();
        IDatagramSocket serverSocket = network.CreateSocket();
        ReliableConfig config = ReliableConfig.Create();
        config.MaxMessageBytes = 4096;
        ReliableTransport server = new ReliableTransport(serverSocket, config);
        server.SetAccepting(true);
        DatagramEndpoint endpoint = serverSocket.LocalEndpoint;
        Assert.True(RawConnect(network, raw, server, endpoint, 7));
        Assert.Equal(1, CountKind(server, NetEventKind.Connected));

        ushort seq = 0;
        ushort id = 0;

        // Six fragments of 1000 bytes: 6000, over 4096.
        for (uint i = 0; i < 6; i++)
        {
            DeliverFragment(network, raw, server, endpoint, 7, ref seq, ref id, 1, i, 6, 1000);
        }

        // A first fragment claiming more pieces than 4096 bytes can hold.
        DeliverFragment(network, raw, server, endpoint, 7, ref seq, ref id, 2, 0, 100000, 10);
        Assert.Equal(0, CountKind(server, NetEventKind.Received));

        // Then one that fits: delivered whole.
        for (uint i = 0; i < 3; i++)
        {
            DeliverFragment(network, raw, server, endpoint, 7, ref seq, ref id, 3, i, 3, 1000);
        }

        int received = 0;
        int size = 0;
        NetEvent netEvent = new NetEvent();
        while (server.Poll(netEvent))
        {
            if (netEvent.Kind == NetEventKind.Received)
            {
                received++;
                size = netEvent.Payload.Count;
            }
        }

        Assert.Equal(1, received);
        Assert.Equal(3000, size);
    }

    [Fact]
    public void TheHandshakeConnectsBothSides()
    {
        Fixture fixture = new Fixture(Conditions(20.0f));
        fixture.Server.SetAccepting(true);

        uint serverPeer = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        Assert.NotEqual(Peer.Invalid, serverPeer);

        fixture.Pump(20);
        Assert.True(AnyKind(fixture.Client, NetEventKind.Connected));
        Assert.True(AnyKind(fixture.Server, NetEventKind.Connected));
    }

    [Fact]
    public void ANonAcceptingServerRefusesToConnect()
    {
        Fixture fixture = new Fixture(Conditions(20.0f));

        // Accepting is off by default, so a client's socket does not quietly become a server.
        _ = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        fixture.Pump(20);
        Assert.False(AnyKind(fixture.Client, NetEventKind.Connected));
    }

    [Fact]
    public void EveryReliableMessageArrivesInOrderDespiteHeavyLoss()
    {
        Fixture fixture = new Fixture(Conditions(20.0f, 0.5f, 0.0f, 0.2f, 5));
        fixture.Server.SetAccepting(true);
        uint serverPeer = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        fixture.Pump(40);
        _ = AnyKind(fixture.Server, NetEventKind.Connected);

        for (byte i = 0; i < 20; i++)
        {
            fixture.Client.Send(serverPeer, 0, [i], Reliability.ReliableOrdered);
        }

        List<byte> got = [];
        for (int step = 0; step < 200; step++)
        {
            fixture.Step();
            DrainReceived(fixture.Server, got);
            if (got.Count >= 20)
            {
                break;
            }
        }

        Assert.Equal(20, got.Count);

        // In order and exactly once, which is what the ordered release plus the duplicate check
        // together promise.
        for (int i = 0; i < got.Count; i++)
        {
            Assert.Equal((byte)i, got[i]);
        }
    }

    /// More than a packet's worth due at once (a replication delta of a crowd) goes out the same
    /// update, not a packet an update: at one an update a big delta drained over several updates
    /// while the next ones queued behind it, and the delay grew without end.
    [Fact]
    public void ABurstBiggerThanAPacketGoesOutInOneUpdate()
    {
        Fixture fixture = new Fixture(Conditions(10.0f, 0.0f, 0.0f, 0.0f, 1));
        fixture.Server.SetAccepting(true);
        uint serverPeer = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        fixture.Pump(20);
        DrainReceived(fixture.Server, []);

        for (byte i = 0; i < 20; i++)
        {
            // One to a packet.
            byte[] message = new byte[1000];
            message[0] = i;
            fixture.Client.Send(serverPeer, 1, message, Reliability.ReliableOrdered);
        }

        // The latency and a step or two: far fewer updates than messages.
        fixture.Pump(3);
        List<byte> got = [];
        DrainReceived(fixture.Server, got);
        Assert.True(got.Count == 20,
            string.Create(CultureInfo.InvariantCulture, $"{got.Count} of 20 arrived"));
        for (int i = 0; i < got.Count; i++)
        {
            Assert.Equal((byte)i, got[i]);
        }
    }

    /// Unreliable messages that do not fit the packet wait for the next one; they used to be
    /// dropped.
    [Fact]
    public void UnreliableMessagesBeyondOnePacketAreSentNotDropped()
    {
        Fixture fixture = new Fixture(Conditions(10.0f, 0.0f, 0.0f, 0.0f, 1));
        fixture.Server.SetAccepting(true);
        uint serverPeer = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        fixture.Pump(20);
        DrainReceived(fixture.Server, []);

        for (byte i = 0; i < 10; i++)
        {
            // Two do not fit one packet.
            byte[] message = new byte[600];
            message[0] = i;
            fixture.Client.Send(serverPeer, 1, message, Reliability.Unreliable);
        }

        fixture.Pump(3);
        List<byte> got = [];
        DrainReceived(fixture.Server, got);
        Assert.True(got.Count == 10, string.Create(CultureInfo.InvariantCulture,
            $"{got.Count} of 10: no loss in the sim, so all of them"));
    }

    [Fact]
    public void DuplicationNeverDoubleDelivers()
    {
        Fixture fixture = new Fixture(Conditions(20.0f, 0.0f, 1.0f, 0.0f, 11));
        fixture.Server.SetAccepting(true);
        uint serverPeer = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        fixture.Pump(30);
        _ = AnyKind(fixture.Server, NetEventKind.Connected);

        for (byte i = 0; i < 10; i++)
        {
            fixture.Client.Send(serverPeer, 0, [i], Reliability.ReliableOrdered);
        }

        List<byte> got = [];
        for (int step = 0; step < 200; step++)
        {
            fixture.Step();
            DrainReceived(fixture.Server, got);
        }

        Assert.Equal(10, got.Count);
        for (int i = 0; i < got.Count; i++)
        {
            Assert.Equal((byte)i, got[i]);
        }
    }

    [Fact]
    public void UnreliableMessagesCanDropBecauseNothingResendsThem()
    {
        Fixture fixture = new Fixture(Conditions(20.0f, 0.6f, 0.0f, 0.0f, 3));
        fixture.Server.SetAccepting(true);
        uint serverPeer = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);

        // The handshake's four legs (request, challenge, response, accept) take a few resends at
        // 60% loss.
        bool connected = false;
        for (int step = 0; (step < 1000) && !connected; step++)
        {
            fixture.Step();
            connected = AnyKind(fixture.Client, NetEventKind.Connected);
        }

        Assert.True(connected);
        fixture.Pump(30);
        _ = AnyKind(fixture.Server, NetEventKind.Connected);

        for (byte i = 0; i < 40; i++)
        {
            fixture.Client.Send(serverPeer, 0, [i], Reliability.Unreliable);
            fixture.Step();
        }

        fixture.Pump(40);

        List<byte> got = [];
        DrainReceived(fixture.Server, got);
        Assert.True(got.Count < 40);
    }

    [Fact]
    public void TheRoundTripIsEstimatedFromAcks()
    {
        Fixture fixture = new Fixture(Conditions(40.0f));
        fixture.Server.SetAccepting(true);
        uint serverPeer = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        fixture.Pump(10);

        for (int i = 0; i < 5; i++)
        {
            fixture.Client.Send(serverPeer, 0, [1], Reliability.ReliableOrdered);
            fixture.Pump(10);
        }

        TransportStats stats = fixture.Client.Stats(serverPeer);

        // At least one one-way trip, and realistically about two.
        Assert.True(stats.RttMs > 40.0f);
        Assert.True(stats.RttMs < 200.0f);
    }

    [Fact]
    public void ASilentPeerTimesOut()
    {
        ReliableConfig config = ReliableConfig.Create();
        config.TimeoutMs = 500.0f;
        Fixture fixture = new Fixture(Conditions(10.0f), config);
        fixture.Server.SetAccepting(true);
        _ = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        fixture.Pump(20);
        Assert.True(AnyKind(fixture.Client, NetEventKind.Connected));

        // The server goes dark: only the client and the network are ticked from here.
        bool disconnected = false;
        for (int step = 0; step < 100; step++)
        {
            fixture.Network.Advance(10.0f);
            fixture.Client.Update(10.0f);
            if (AnyKind(fixture.Client, NetEventKind.Disconnected))
            {
                disconnected = true;
                break;
            }
        }

        Assert.True(disconnected);
    }

    [Fact]
    public void ALargeMessageFragmentsAndReassemblesIntactOverLoss()
    {
        Fixture fixture = new Fixture(Conditions(20.0f, 0.3f, 0.0f, 0.2f, 31));
        fixture.Server.SetAccepting(true);
        uint serverPeer = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        fixture.Pump(20);
        _ = AnyKind(fixture.Server, NetEventKind.Connected);

        // Several times one datagram, so this has to fragment.
        byte[] payload = new byte[5000];
        for (int i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)(i * 7);
        }

        fixture.Client.Send(serverPeer, 0, payload, Reliability.ReliableOrdered);

        List<byte> received = [];
        NetEvent netEvent = new NetEvent();
        for (int step = 0; step < 400; step++)
        {
            fixture.Step();
            while (fixture.Server.Poll(netEvent))
            {
                if ((netEvent.Kind == NetEventKind.Received) && (netEvent.Payload.Count > 1))
                {
                    received.Clear();
                    received.AddRange(netEvent.Payload);
                }
            }

            if (received.Count == payload.Length)
            {
                break;
            }
        }

        // Whole, and byte for byte: a fragment that arrived twice or out of order would show up
        // here rather than as a plausible-looking wrong message.
        Assert.Equal(payload.Length, received.Count);
        for (int i = 0; i < payload.Length; i++)
        {
            Assert.Equal(payload[i], received[i]);
        }
    }

    [Fact]
    public void ResendIsRoundTripTimedRatherThanPerTick()
    {
        // Nothing gets through, so the message stays unacked and every packet is a resend.
        Fixture fixture = new Fixture(Conditions(20.0f, 1.0f));
        fixture.Server.SetAccepting(true);
        uint serverPeer = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        fixture.Pump(5);

        byte[] message = [7];
        fixture.Client.Send(serverPeer, 0, message, Reliability.ReliableOrdered);

        uint before = fixture.Client.Stats(serverPeer).SentBytes;

        // A hundred one-millisecond ticks. A per-tick resend would send about a hundred packets;
        // the floor allows about five.
        for (int step = 0; step < 100; step++)
        {
            fixture.Step(1.0f);
        }

        uint sent = fixture.Client.Stats(serverPeer).SentBytes - before;

        Assert.True(sent > 0);
        Assert.True(sent < (40 * (uint)message.Length) + 2000);
    }

    [Fact]
    public void AnExplicitDisconnectNotifiesThePeer()
    {
        Fixture fixture = new Fixture(Conditions(10.0f));
        fixture.Server.SetAccepting(true);
        uint serverPeer = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        fixture.Pump(20);
        _ = AnyKind(fixture.Server, NetEventKind.Connected);

        fixture.Client.Disconnect(serverPeer);
        fixture.Pump(10);
        Assert.True(AnyKind(fixture.Server, NetEventKind.Disconnected));
    }

    /// A reliable message in a connection's very first Data packet is resent when that packet is
    /// lost: the far end, having received nothing, acks nothing. The resend waits longer than the
    /// far end's first keepalive, so an ack of a packet never received would retire it first.
    [Fact]
    public void AReliableMessageInTheFirstPacketIsResentWhenThatPacketIsLost()
    {
        ReliableConfig config = ReliableConfig.Create();
        config.KeepAliveMs = 50.0f;
        config.MinResendMs = 500.0f;
        SimDatagramNetwork network = new SimDatagramNetwork(Conditions(10.0f));
        IDatagramSocket serverSocket = network.CreateSocket();
        DropFirstDataSocket dropping = new DropFirstDataSocket(network.CreateSocket());
        ReliableTransport client = new ReliableTransport(dropping, config);
        ReliableTransport server = new ReliableTransport(serverSocket, config);
        server.SetAccepting(true);

        uint serverPeer = client.Connect(serverSocket.LocalEndpoint);

        // Queued while connecting, so it goes in the first Data packet, which is lost.
        client.Send(serverPeer, 0, [42], Reliability.ReliableOrdered);
        List<byte> got = [];
        for (int step = 0; step < 200; step++)
        {
            network.Advance(10.0f);
            client.Update(10.0f);
            server.Update(10.0f);
            DrainReceived(server, got);
        }

        Assert.Equal(1, dropping.Dropped);

        // Resent, and delivered once.
        Assert.Single(got);
        Assert.Equal(42, got[0]);
    }

    /// A client that restarts and connects again from the same address starts a new session: the
    /// server ends the old one and accepts the new, whose messages arrive though their ids start
    /// over.
    [Fact]
    public void AClientRestartingAtTheSameAddressConnectsAgain()
    {
        Fixture fixture = new Fixture(Conditions(10.0f));
        fixture.Server.SetAccepting(true);
        uint first = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        fixture.Pump(20);
        for (byte i = 0; i < 3; i++)
        {
            fixture.Client.Send(first, 0, [i], Reliability.ReliableOrdered);
        }

        fixture.Pump(20);
        List<byte> before = [];
        DrainReceived(fixture.Server, before);
        Assert.Equal(3, before.Count);

        // The client process restarts on the same socket address.
        fixture.Client = new ReliableTransport(fixture.ClientSocket);
        uint second = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        fixture.Pump(20);
        Assert.True(AnyKind(fixture.Client, NetEventKind.Connected));
        int disconnected = 0;
        int connected = 0;
        NetEvent netEvent = new NetEvent();
        while (fixture.Server.Poll(netEvent))
        {
            if (netEvent.Kind == NetEventKind.Disconnected)
            {
                disconnected++;
            }
            else if (netEvent.Kind == NetEventKind.Connected)
            {
                connected++;
            }
        }

        // The old session ends, the new one starts.
        Assert.Equal(1, disconnected);
        Assert.Equal(1, connected);

        fixture.Client.Send(second, 0, [7], Reliability.ReliableOrdered);
        fixture.Pump(20);
        List<byte> after = [];
        DrainReceived(fixture.Server, after);

        // The new session's first message arrives.
        Assert.Single(after);
        Assert.Equal(7, after[0]);
    }

    /// A client that disconnects and connects again to the same server gets a working session.
    [Fact]
    public void AClientThatDisconnectedConnectsAgain()
    {
        Fixture fixture = new Fixture(Conditions(10.0f));
        fixture.Server.SetAccepting(true);
        uint first = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        fixture.Pump(20);
        fixture.Client.Send(first, 0, [1], Reliability.ReliableOrdered);
        fixture.Pump(20);
        fixture.Client.Disconnect(first);
        fixture.Pump(10);
        Assert.True(AnyKind(fixture.Server, NetEventKind.Disconnected));

        uint second = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        fixture.Pump(20);
        Assert.True(AnyKind(fixture.Client, NetEventKind.Connected));
        fixture.Client.Send(second, 0, [9], Reliability.ReliableOrdered);
        fixture.Pump(20);
        List<byte> got = [];
        DrainReceived(fixture.Server, got);

        // The new session's message arrives.
        Assert.Single(got);
        Assert.Equal(9, got[0]);
    }

    /// Sequenced messages never arrive out of order: over a link that reorders, a stale one is
    /// dropped rather than delivered after a newer one.
    [Fact]
    public void SequencedMessagesNeverArriveOutOfOrder()
    {
        Fixture fixture = new Fixture(Conditions(20.0f, 0.0f, 0.1f, 0.5f, 11));
        fixture.Server.SetAccepting(true);
        uint serverPeer = fixture.Client.Connect(fixture.ServerSocket.LocalEndpoint);
        fixture.Pump(20);
        _ = AnyKind(fixture.Server, NetEventKind.Connected);

        List<byte> got = [];
        for (byte i = 0; i < 200; i++)
        {
            fixture.Client.Send(serverPeer, 3, [i], Reliability.UnreliableSequenced);
            fixture.Step();
            DrainReceived(fixture.Server, got);
        }

        fixture.Pump(20);
        DrainReceived(fixture.Server, got);

        // Most arrive, each newer than the one before.
        Assert.True(got.Count > 50);
        for (int i = 1; i < got.Count; i++)
        {
            Assert.True(got[i] > got[i - 1]);
        }
    }

    /// The transport dropped a peer and its socket never heard: a WebSocket client behind it kept
    /// its gateway slot until the browser closed the TCP connection.
    [Fact]
    public void AConnectionThatEndsTellsItsSocketTheRemoteIsDone()
    {
        SimDatagramNetwork network = new SimDatagramNetwork(Conditions(0.0f));
        IDatagramSocket clientSocket = network.CreateSocket();
        CloseRecorder recorder = new CloseRecorder(network.CreateSocket());
        ReliableTransport client = new ReliableTransport(clientSocket);
        ReliableTransport server = new ReliableTransport(recorder);
        server.SetAccepting(true);

        uint serverPeer = client.Connect(recorder.LocalEndpoint);
        for (int step = 0; step < 10; step++)
        {
            network.Advance(10.0f);
            client.Update(10.0f);
            server.Update(10.0f);
        }

        // The server accepted, and a live connection's remote stays open.
        Assert.True(AnyKind(server, NetEventKind.Connected));
        Assert.Empty(recorder.Closed);

        client.Disconnect(serverPeer);
        for (int step = 0; step < 10; step++)
        {
            network.Advance(10.0f);
            client.Update(10.0f);
            server.Update(10.0f);
        }

        Assert.True(recorder.Closed.Count == 1, string.Create(CultureInfo.InvariantCulture,
            $"closed {recorder.Closed.Count} remotes"));

        // The ended connection's remote.
        Assert.Equal(clientSocket.LocalEndpoint, recorder.Closed[0]);
    }

    /// The first byte of every Received payload, in arrival order.
    private static void DrainReceived(INetTransport transport, List<byte> outFirstBytes)
    {
        NetEvent netEvent = new NetEvent();
        while (transport.Poll(netEvent))
        {
            if ((netEvent.Kind == NetEventKind.Received) && (netEvent.Payload.Count > 0))
            {
                outFirstBytes.Add(netEvent.Payload[0]);
            }
        }
    }

    private static bool AnyKind(INetTransport transport, NetEventKind kind)
    {
        bool found = false;
        NetEvent netEvent = new NetEvent();
        while (transport.Poll(netEvent))
        {
            if (netEvent.Kind == kind)
            {
                found = true;
            }
        }

        return found;
    }

    private static SimConditions Conditions(float latencyMs, float lossPct = 0.0f,
        float dupPct = 0.0f, float reorderPct = 0.0f, ulong seed = 0x9E3779B97F4A7C15UL) =>
        new SimConditions
        {
            LatencyMs = latencyMs,
            LossPct = lossPct,
            DupPct = dupPct,
            ReorderPct = reorderPct,
            Seed = seed,
        };

    private static int CountKind(INetTransport transport, NetEventKind kind)
    {
        int count = 0;
        NetEvent netEvent = new NetEvent();
        while (transport.Poll(netEvent))
        {
            if (netEvent.Kind == kind)
            {
                count++;
            }
        }

        return count;
    }

    /// A handshake packet as the transport writes it: protocol, type, token, and a cookie or
    /// padding.
    private static void Handshake(byte type, uint token, ulong cookie, List<byte> outBytes,
        bool padded = true)
    {
        BitWriter writer = new BitWriter();
        writer.WriteU16(0xDCE8);
        writer.WriteU8(type);
        writer.WriteU32(token);
        if (padded)
        {
            writer.WriteU64(cookie);
        }

        outBytes.Clear();
        outBytes.AddRange(writer.Data);
    }

    private static void ReceiveAll(IDatagramSocket socket, List<ReceivedPacket> outPackets)
    {
        List<byte> data = [];
        while (socket.Receive(out _, data))
        {
            BitReader reader = new BitReader(data.ToArray());
            _ = reader.ReadU16();
            ReceivedPacket packet = default;
            packet.Type = reader.ReadU8();
            packet.Token = reader.ReadU32();
            packet.Size = data.Count;
            if (packet.Type == 4)
            {
                packet.Cookie = reader.ReadU64();
            }

            outPackets.Add(packet);
        }
    }

    /// The reliable message ids in a Data packet, read as the transport writes them.
    private static void ReliableIdsIn(ReadOnlySpan<byte> data, List<ushort> outIds)
    {
        BitReader reader = new BitReader(data.ToArray());
        _ = reader.ReadU16();
        if (reader.ReadU8() != 2)
        {
            return;
        }

        _ = reader.ReadU32();
        _ = reader.ReadU16();
        if (reader.ReadBool())
        {
            _ = reader.ReadU16();
            _ = reader.ReadU32();
        }

        uint count = reader.ReadVarU32();
        for (uint i = 0; (i < count) && reader.Ok; i++)
        {
            _ = reader.ReadU8();
            bool reliable = reader.ReadBool();
            ushort id = 0;
            if (!reliable)
            {
                if (reader.ReadBool())
                {
                    _ = reader.ReadU16();
                }
            }
            else
            {
                id = reader.ReadU16();
                if (reader.ReadBool())
                {
                    _ = reader.ReadVarU32();
                    _ = reader.ReadVarU32();
                    _ = reader.ReadVarU32();
                }
            }

            uint length = reader.ReadVarU32();
            for (uint b = 0; b < length; b++)
            {
                _ = reader.ReadU8();
            }

            if (reliable && reader.Ok)
            {
                outIds.Add(id);
            }
        }
    }

    /// A connection made by hand: the handshake through a raw socket, with token.
    private static bool RawConnect(SimDatagramNetwork network, IDatagramSocket raw,
        ReliableTransport server, DatagramEndpoint serverEndpoint, uint token)
    {
        List<byte> bytes = [];
        Handshake(0, token, 0, bytes);
        raw.Send(serverEndpoint, bytes.ToArray());
        network.Advance(10.0f);
        server.Update(10.0f);
        network.Advance(10.0f);
        List<ReceivedPacket> challenge = [];
        ReceiveAll(raw, challenge);
        if ((challenge.Count == 0) || (challenge[0].Type != 4))
        {
            return false;
        }

        Handshake(5, token, challenge[0].Cookie, bytes);
        raw.Send(serverEndpoint, bytes.ToArray());
        network.Advance(10.0f);
        server.Update(10.0f);
        network.Advance(10.0f);
        List<ReceivedPacket> rest = [];
        ReceiveAll(raw, rest);
        return true;
    }

    /// One Data packet carrying one reliable message of one byte, through a raw socket, and the
    /// server's update after it.
    private static void DeliverReliable(SimDatagramNetwork network, IDatagramSocket raw,
        ReliableTransport server, DatagramEndpoint serverEndpoint, uint token, ref ushort seq,
        ushort id)
    {
        BitWriter writer = new BitWriter();
        writer.WriteU16(0xDCE8);
        writer.WriteU8(2);
        writer.WriteU32(token);
        writer.WriteU16(seq);
        seq++;

        // No ack.
        writer.WriteBool(false);
        writer.WriteVarU32(1);

        // Channel.
        writer.WriteU8(0);

        // Reliable.
        writer.WriteBool(true);
        writer.WriteU16(id);

        // Not fragmented.
        writer.WriteBool(false);
        writer.WriteVarU32(1);
        writer.WriteU8((byte)id);
        raw.Send(serverEndpoint, writer.Data);
        network.Advance(10.0f);
        server.Update(10.0f);
    }

    /// One Data packet carrying one fragment of bytes bytes, through a raw socket, and the
    /// server's update after it.
    private static void DeliverFragment(SimDatagramNetwork network, IDatagramSocket raw,
        ReliableTransport server, DatagramEndpoint serverEndpoint, uint token, ref ushort seq,
        ref ushort id, uint group, uint index, uint count, uint bytes)
    {
        BitWriter writer = new BitWriter();
        writer.WriteU16(0xDCE8);
        writer.WriteU8(2);
        writer.WriteU32(token);
        writer.WriteU16(seq);
        seq++;

        // No ack.
        writer.WriteBool(false);
        writer.WriteVarU32(1);

        // Channel.
        writer.WriteU8(0);

        // Reliable.
        writer.WriteBool(true);
        writer.WriteU16(id);
        id++;

        // Fragmented.
        writer.WriteBool(true);
        writer.WriteVarU32(group);
        writer.WriteVarU32(index);
        writer.WriteVarU32(count);
        writer.WriteVarU32(bytes);
        for (uint b = 0; b < bytes; b++)
        {
            writer.WriteU8((byte)b);
        }

        raw.Send(serverEndpoint, writer.Data);
        network.Advance(10.0f);
        server.Update(10.0f);
    }

    /// A packet a socket received, by type.
    private struct ReceivedPacket
    {
        public byte Type;
        public uint Token;
        public ulong Cookie;
        public int Size;
    }

    /// A client and server pair over one sim network, with a pump.
    private sealed class Fixture
    {
        public Fixture(SimConditions sim)
            : this(sim, ReliableConfig.Create())
        {
        }

        public Fixture(SimConditions sim, ReliableConfig config)
        {
            Network = new SimDatagramNetwork(sim);
            ClientSocket = Network.CreateSocket();
            ServerSocket = Network.CreateSocket();
            Client = new ReliableTransport(ClientSocket, config);
            Server = new ReliableTransport(ServerSocket, config);
        }

        public SimDatagramNetwork Network { get; }

        public IDatagramSocket ClientSocket { get; }

        public IDatagramSocket ServerSocket { get; }

        /// Settable, because one case restarts the client process on the same socket address.
        public ReliableTransport Client { get; set; }

        public ReliableTransport Server { get; }

        public void Step(float deltaMs = 10.0f)
        {
            Network.Advance(deltaMs);
            Client.Update(deltaMs);
            Server.Update(deltaMs);
        }

        public void Pump(int steps, float deltaMs = 10.0f)
        {
            for (int i = 0; i < steps; i++)
            {
                Step(deltaMs);
            }
        }
    }

    /// A socket that loses the first Data packet sent through it, and passes everything else.
    private sealed class DropFirstDataSocket : IDatagramSocket
    {
        private readonly IDatagramSocket m_inner;

        public DropFirstDataSocket(IDatagramSocket inner) => m_inner = inner;

        public int Dropped { get; private set; }

        public DatagramEndpoint LocalEndpoint => m_inner.LocalEndpoint;

        public void Send(DatagramEndpoint destination, ReadOnlySpan<byte> data)
        {
            BitReader reader = new BitReader(data.ToArray());
            _ = reader.ReadU16();
            byte type = reader.ReadU8();

            // Data.
            if ((Dropped == 0) && reader.Ok && (type == 2))
            {
                Dropped++;
                return;
            }

            m_inner.Send(destination, data);
        }

        public bool Receive(out DatagramEndpoint outFrom, List<byte> outData) =>
            m_inner.Receive(out outFrom, outData);
    }

    /// Records the remotes the transport closes, and passes everything else through.
    private sealed class CloseRecorder : IDatagramSocket
    {
        private readonly IDatagramSocket m_inner;

        public CloseRecorder(IDatagramSocket inner) => m_inner = inner;

        public List<DatagramEndpoint> Closed { get; } = [];

        public DatagramEndpoint LocalEndpoint => m_inner.LocalEndpoint;

        public void Send(DatagramEndpoint destination, ReadOnlySpan<byte> data) =>
            m_inner.Send(destination, data);

        public bool Receive(out DatagramEndpoint outFrom, List<byte> outData) =>
            m_inner.Receive(out outFrom, outData);

        public void CloseRemote(DatagramEndpoint remote) => Closed.Add(remote);
    }

    /// Holds back the first Data packet that carries a message, for the test to replay.
    private sealed class HoldDataSocket : IDatagramSocket
    {
        private readonly IDatagramSocket m_inner;

        public HoldDataSocket(IDatagramSocket inner) => m_inner = inner;

        public bool Arm { get; set; }

        public List<byte> Held { get; } = [];

        public DatagramEndpoint HeldTo { get; private set; }

        public DatagramEndpoint LocalEndpoint => m_inner.LocalEndpoint;

        public void Send(DatagramEndpoint destination, ReadOnlySpan<byte> data)
        {
            BitReader reader = new BitReader(data.ToArray());
            _ = reader.ReadU16();
            byte type = reader.ReadU8();

            // A Data packet with a message.
            if (Arm && (Held.Count == 0) && (type == 2) && (data.Length > 16))
            {
                Held.AddRange(data);
                HeldTo = destination;
                return;
            }

            m_inner.Send(destination, data);
        }

        public bool Receive(out DatagramEndpoint outFrom, List<byte> outData) =>
            m_inner.Receive(out outFrom, outData);

        public void SendRaw(ReadOnlySpan<byte> data) => m_inner.Send(HeldTo, data);
    }

    /// Counts the Data packets bigger than a bare keepalive: the ones carrying a message.
    private sealed class MessagePacketCounter : IDatagramSocket
    {
        private readonly IDatagramSocket m_inner;

        public MessagePacketCounter(IDatagramSocket inner) => m_inner = inner;

        public int MessagePackets { get; private set; }

        public DatagramEndpoint LocalEndpoint => m_inner.LocalEndpoint;

        public void Send(DatagramEndpoint destination, ReadOnlySpan<byte> data)
        {
            BitReader reader = new BitReader(data.ToArray());
            _ = reader.ReadU16();

            // A keepalive from a client that has received nothing carries no ack fields: 11 bytes.
            if ((reader.ReadU8() == 2) && (data.Length > 11))
            {
                MessagePackets++;
            }

            m_inner.Send(destination, data);
        }

        public bool Receive(out DatagramEndpoint outFrom, List<byte> outData) =>
            m_inner.Receive(out outFrom, outData);
    }

    /// Records the reliable ids of every Data packet sent through it.
    private sealed class ReliableIdRecorder : IDatagramSocket
    {
        private readonly IDatagramSocket m_inner;

        public ReliableIdRecorder(IDatagramSocket inner) => m_inner = inner;

        public List<ushort> Ids { get; } = [];

        public DatagramEndpoint LocalEndpoint => m_inner.LocalEndpoint;

        public void Send(DatagramEndpoint destination, ReadOnlySpan<byte> data)
        {
            ReliableIdsIn(data, Ids);
            m_inner.Send(destination, data);
        }

        public bool Receive(out DatagramEndpoint outFrom, List<byte> outData) =>
            m_inner.Receive(out outFrom, outData);
    }
}
