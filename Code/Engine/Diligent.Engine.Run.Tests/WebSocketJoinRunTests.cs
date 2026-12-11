using System.Threading;
using Diligent.Core;
using Diligent.Net;
using Xunit;

namespace Diligent.Engine.Run.Tests;

/// A ws:// join address: a native client joins the host's browser gateway, at the game port + 1
/// (the StartServer convention) since the address names none.
[Collection("RunNetworking")]
public sealed class WebSocketJoinRunTests
{
    [Fact]
    public void AWsAddressJoinsTheHostsGatewayAtPortPlusOneNatively()
    {
        // Two free ports in a row (the game's and its gateway's), searched among ordinary ports
        // from a start that differs run to run. Not beside an ephemeral port the system hands out:
        // on Windows the next one up is often taken or reserved.
        ushort port = 0;
        long start = 20000 + ((WallClock.UnixTime % 1000) * 30);
        for (long candidate = start; candidate < start + 2000; candidate += 2)
        {
            using TcpListener game = new TcpListener((ushort)candidate, true);
            using TcpListener gateway = new TcpListener((ushort)(candidate + 1), true);
            if (game.IsOpen && gateway.IsOpen)
            {
                port = (ushort)candidate;
                break;
            }
        }

        Assert.NotEqual(0, port);

        using ApplicationRun server = new ApplicationRun();
        using ApplicationRun client = new ApplicationRun();
        Assert.True(server.StartServer(port, true));
        Assert.NotNull(server.NetEndpoint);
        Assert.Equal(port + 1, server.NetEndpoint.WebSocketBoundPort);

        Assert.True(client.Connect("ws://127.0.0.1", port));
        Assert.NotNull(client.NetEndpoint);
        Assert.True(client.NetEndpoint.BoundPort == 0, "a websocket, not a UDP socket");
        for (int i = 0; i < 2000; i++)
        {
            if (server.NetEndpoint.Session.PeerCount != 0)
            {
                break;
            }

            server.NetEndpoint.UpdateTransport(16.0f);
            client.NetEndpoint.UpdateTransport(16.0f);
            Thread.Sleep(1);
        }

        Assert.Equal(1, server.NetEndpoint.Session.PeerCount);
    }
}
