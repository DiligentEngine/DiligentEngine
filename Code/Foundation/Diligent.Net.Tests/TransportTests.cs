using System.Collections.Generic;
using Xunit;

namespace Diligent.Net.Tests;

/// The loopback sim transport: deterministic latency, loss, reorder and duplication.
public class TransportTests
{
    [Fact]
    public void BothSidesSeeConnectedWhenTheLinkIsMade()
    {
        LoopbackLink link = new LoopbackLink();
        NetEvent netEvent = new NetEvent();

        Assert.True(link.A.Poll(netEvent));
        Assert.Equal(NetEventKind.Connected, netEvent.Kind);
        Assert.Equal(LoopbackLink.RemotePeer, netEvent.PeerId);
        Assert.False(link.A.Poll(netEvent));

        Assert.True(link.B.Poll(netEvent));
        Assert.Equal(NetEventKind.Connected, netEvent.Kind);
    }

    [Fact]
    public void AMessageArrivesAfterItsLatencyAndNotBefore()
    {
        SimConditions sim = SimConditions.Create();
        sim.LatencyMs = 50.0f;
        LoopbackLink link = new LoopbackLink(sim);
        _ = Drain(link.A);
        _ = Drain(link.B);

        byte[] message = [0xDE, 0xAD, 0xBE, 0xEF];
        link.A.Send(LoopbackLink.RemotePeer, 0, message, Reliability.ReliableOrdered);

        link.Advance(30.0f);
        Assert.Equal(0, Drain(link.B));

        link.Advance(30.0f);
        NetEvent netEvent = new NetEvent();
        Assert.True(link.B.Poll(netEvent));
        Assert.Equal(NetEventKind.Received, netEvent.Kind);
        Assert.Equal(4, netEvent.Payload.Count);
        Assert.Equal(0xDE, netEvent.Payload[0]);
        Assert.Equal(0xEF, netEvent.Payload[3]);
    }

    [Fact]
    public void TheReliableChannelSurvivesTotalLoss()
    {
        SimConditions sim = SimConditions.Create();

        // Everything droppable is dropped, and a reliable message is not droppable HERE: the
        // loopback treats reliability as guaranteed, and the real ack and resend behaviour is
        // exercised against the datagram sim instead.
        sim.LossPct = 1.0f;
        LoopbackLink link = new LoopbackLink(sim);
        _ = Drain(link.A);
        _ = Drain(link.B);

        for (int i = 0; i < 10; i++)
        {
            link.A.Send(LoopbackLink.RemotePeer, 0, [(byte)i], Reliability.ReliableOrdered);
        }

        link.Advance(1.0f);
        Assert.Equal(10, Drain(link.B));
    }

    [Fact]
    public void TheUnreliableChannelDropsUnderLossAndIsReproducible()
    {
        SimConditions sim = SimConditions.Create();
        sim.LossPct = 0.5f;
        sim.Seed = 42;

        int first = CountUnreliableDelivered(sim);
        Assert.True(first > 0);
        Assert.True(first < 100);
        Assert.Equal(first, CountUnreliableDelivered(sim));
    }

    [Fact]
    public void ReorderCanDeliverUnreliableOutOfOrder()
    {
        SimConditions sim = SimConditions.Create();
        sim.LatencyMs = 20.0f;
        sim.ReorderPct = 1.0f;
        sim.Seed = 7;
        LoopbackLink link = new LoopbackLink(sim);
        _ = Drain(link.A);
        _ = Drain(link.B);

        for (byte i = 0; i < 20; i++)
        {
            link.A.Send(LoopbackLink.RemotePeer, 0, [i], Reliability.Unreliable);
        }

        link.Advance(500.0f);

        List<byte> order = [];
        _ = Drain(link.B, order);
        Assert.NotEmpty(order);

        bool sawOutOfOrder = false;
        for (int i = 1; i < order.Count; i++)
        {
            if (order[i] < order[i - 1])
            {
                sawOutOfOrder = true;
            }
        }

        Assert.True(sawOutOfOrder);
    }

    [Fact]
    public void TheReliableChannelStaysInOrderDespiteReorderSettings()
    {
        SimConditions sim = SimConditions.Create();
        sim.LatencyMs = 20.0f;
        sim.ReorderPct = 1.0f;
        sim.Seed = 7;
        LoopbackLink link = new LoopbackLink(sim);
        _ = Drain(link.A);
        _ = Drain(link.B);

        for (byte i = 0; i < 20; i++)
        {
            link.A.Send(LoopbackLink.RemotePeer, 0, [i], Reliability.ReliableOrdered);
        }

        link.Advance(500.0f);

        List<byte> order = [];
        _ = Drain(link.B, order);
        Assert.Equal(20, order.Count);
        for (int i = 0; i < order.Count; i++)
        {
            Assert.Equal((byte)i, order[i]);
        }
    }

    [Fact]
    public void DisconnectNotifiesTheOtherSide()
    {
        LoopbackLink link = new LoopbackLink();
        _ = Drain(link.A);
        _ = Drain(link.B);

        link.A.Disconnect(LoopbackLink.RemotePeer);
        Assert.True(AnyKind(link.B, NetEventKind.Disconnected));
    }

    [Fact]
    public void UpdatingOneEndpointAdvancesTheSharedClock()
    {
        SimConditions sim = SimConditions.Create();
        sim.LatencyMs = 50.0f;
        LoopbackLink link = new LoopbackLink(sim);
        _ = Drain(link.A);
        _ = Drain(link.B);

        link.A.Send(LoopbackLink.RemotePeer, 0, [1], Reliability.ReliableOrdered);

        // The clock belongs to the LINK, so pumping either side moves the pair.
        link.A.Update(60.0f);
        Assert.Equal(1, Drain(link.B));
    }

    /// Drains everything queued, returning the first byte of each Received payload and counting
    /// the rest.
    private static int Drain(INetTransport transport, List<byte>? outFirstBytes = null)
    {
        int count = 0;
        NetEvent netEvent = new NetEvent();
        while (transport.Poll(netEvent))
        {
            count++;
            if ((outFirstBytes != null) && (netEvent.Kind == NetEventKind.Received)
                && (netEvent.Payload.Count > 0))
            {
                outFirstBytes.Add(netEvent.Payload[0]);
            }
        }

        return count;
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

    private static int CountUnreliableDelivered(SimConditions sim)
    {
        LoopbackLink link = new LoopbackLink(sim);
        _ = Drain(link.A);
        _ = Drain(link.B);

        for (int i = 0; i < 100; i++)
        {
            link.A.Send(LoopbackLink.RemotePeer, 0, [(byte)i], Reliability.Unreliable);
        }

        link.Advance(1.0f);
        return Drain(link.B);
    }
}
