using System.Collections.Generic;
using Xunit;

namespace Diligent.Net.Tests;

/// The in memory unreliable datagram sim.
public class DatagramTests
{
    [Fact]
    public void ADatagramArrivesAfterItsLatencyCarryingTheSender()
    {
        SimConditions sim = SimConditions.Create();
        sim.LatencyMs = 25.0f;
        SimDatagramNetwork network = new SimDatagramNetwork(sim);
        IDatagramSocket a = network.CreateSocket();
        IDatagramSocket b = network.CreateSocket();

        byte[] message = [0x11, 0x22, 0x33];
        a.Send(b.LocalEndpoint, message);

        List<byte> got = [];
        network.Advance(10.0f);
        Assert.False(b.Receive(out _, got));

        network.Advance(20.0f);
        Assert.True(b.Receive(out DatagramEndpoint from, got));
        Assert.Equal(a.LocalEndpoint, from);
        Assert.Equal(3, got.Count);
        Assert.Equal(0x11, got[0]);
    }

    [Fact]
    public void LossDropsDatagramsAndIsReproducible()
    {
        SimConditions sim = SimConditions.Create();
        sim.LossPct = 0.5f;
        sim.Seed = 999;

        int first = CountDelivered(sim);
        Assert.True(first > 0);
        Assert.True(first < 100);

        // The same seed gives the same outcome, which is the whole point of the sim.
        Assert.Equal(first, CountDelivered(sim));
    }

    [Fact]
    public void SocketsGetDistinctEndpoints()
    {
        SimDatagramNetwork network = new SimDatagramNetwork();
        IDatagramSocket a = network.CreateSocket();
        IDatagramSocket b = network.CreateSocket();
        IDatagramSocket c = network.CreateSocket();

        Assert.NotEqual(b.LocalEndpoint, a.LocalEndpoint);
        Assert.NotEqual(c.LocalEndpoint, b.LocalEndpoint);
        Assert.True(a.LocalEndpoint.IsValid);
    }

    private static int CountDelivered(SimConditions sim)
    {
        SimDatagramNetwork network = new SimDatagramNetwork(sim);
        IDatagramSocket a = network.CreateSocket();
        IDatagramSocket b = network.CreateSocket();

        for (int i = 0; i < 100; i++)
        {
            byte[] message = [(byte)i];
            a.Send(b.LocalEndpoint, message);
        }

        network.Advance(1.0f);

        int received = 0;
        List<byte> got = [];
        while (b.Receive(out _, got))
        {
            received++;
        }

        return received;
    }
}
