using System.Globalization;
using System.Threading;
using Xunit;

namespace Diligent.Net.Manager.Tests;

/// Joining a host's WebSocket gateway by address: a native client given "ws://..." joins over a
/// WebSocket instead of UDP, the session and its RPCs unchanged.
///
/// THE BEEF'S SECOND CASE WAS wss, with a self-signed certificate through its MbedTLS backend.
/// Nothing in this tree implements `ITlsBackend`, so it is not here; what IS here from it is the
/// half that needs no backend, which is that a wss join refuses without one.
public class WebSocketJoinTests
{
    [Fact]
    public void AWsAddressJoinsTheHostsGatewayNatively()
    {
        ushort webSocketPort = FreePort();
        using NetworkManager? server = NetworkManager.HostServer(0, true, null, webSocketPort);
        Assert.NotNull(server);

        using NetworkManager? client = NetworkManager.JoinServer(
            string.Create(CultureInfo.InvariantCulture, $"ws://127.0.0.1:{webSocketPort}"), 0);
        Assert.NotNull(client);
        Assert.Equal(0, client.BoundPort);

        JoinAndCall(server, client);
    }

    /// From the Beef's wss case: with no backend there is no join, which needs no backend to
    /// check.
    [Fact]
    public void AWssJoinWithNoTlsBackendIsRefused() =>
        Assert.Null(NetworkManager.JoinServer("wss://localhost", FreePort()));

    /// A port nothing listens on: the probe's, closed on return (as other tests do).
    private static ushort FreePort()
    {
        using TcpListener probe = new TcpListener(0, true);
        return probe.BoundPort;
    }

    /// The client joins, then calls an RPC the host hears.
    private static void JoinAndCall(NetworkManager server, NetworkManager client)
    {
        for (int i = 0; i < 2000; i++)
        {
            if (server.Session.PeerCount != 0)
            {
                break;
            }

            server.Update(16.0f);
            client.Update(16.0f);
            Thread.Sleep(1);
        }

        Assert.Equal(1, server.Session.PeerCount);

        bool got = false;
        server.Rpc.On("wave", (sender, args) => got = true);
        client.Rpc.Call(client.Session, client.Session.ServerPeer, "wave");

        for (int i = 0; i < 2000; i++)
        {
            if (got)
            {
                break;
            }

            server.Update(16.0f);
            client.Update(16.0f);
            Thread.Sleep(1);
        }

        Assert.True(got);
    }
}
