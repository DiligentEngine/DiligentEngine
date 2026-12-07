using System.Globalization;
using System.Threading;
using Diligent.Net.Tls;
using Diligent.Net.Tls.MbedTls;
using Diligent.Net.WebSocket;
using Xunit;

namespace Diligent.Net.Manager.Tests;

/// Joining a host's WebSocket gateway by address: a native client given "ws://..." joins over a
/// WebSocket instead of UDP, the session and its RPCs unchanged.
///
/// Then wss, with a self-signed certificate through the Mbed TLS backend, which is the case the
/// Beef had and this suite could not run until the backend landed.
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

    /// wss end to end through the gateway: the host serves its own certificate, the client
    /// trusts that one and no other, and the session and its RPCs run over it unchanged.
    [Fact]
    public void AWssAddressJoinsAHostWithACertificateTrusted()
    {
        MbedTlsBackend backend = new MbedTlsBackend();
        WebSocketTls tls = new WebSocketTls
        {
            Backend = backend,
        };

        bool made = TlsCertificates.CreateSelfSigned("localhost", TlsCertificates.Time(-1),
            TlsCertificates.Time(30), out string pem, out string key, out string error);
        Assert.True(made, error);
        tls.Config.CertificateChainPem = pem;
        tls.Config.PrivateKeyPem = key;

        ushort webSocketPort = FreePort();
        using NetworkManager? server = NetworkManager.HostServer(0, true, null, webSocketPort,
            tls);
        Assert.NotNull(server);

        using NetworkManager? client = NetworkManager.JoinServer("wss://localhost",
            webSocketPort, null, backend, TlsTrust.Roots, pem);
        Assert.NotNull(client);
        JoinAndCall(server, client);

        // wss with no backend: no join; and a host whose key does not load: no host.
        Assert.Null(NetworkManager.JoinServer("wss://localhost", webSocketPort));
        tls.Config.PrivateKeyPem = "not a key";
        Assert.Null(NetworkManager.HostServer(0, true, null, FreePort(), tls));
    }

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
