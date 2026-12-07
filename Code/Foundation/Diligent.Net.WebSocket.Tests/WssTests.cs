using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Diligent.Net.Tls;
using Diligent.Net.Tls.MbedTls;
using Xunit;

namespace Diligent.Net.WebSocket.Tests;

/// The gateway over TLS: with a backend and a certificate every connection is TLS first, then
/// the upgrade, then frames, all through the same code as ws://. A TLS client upgrades and
/// exchanges binary frames both ways; a plain client is refused; a key that does not load leaves
/// the gateway closed, saying why. Then the native client socket over wss, and its refusals: a
/// certificate it does not trust, wss with no backend, and a plain gateway.
public class WssTests
{
    private const string Upgrade =
        "GET /game HTTP/1.1\r\nHost: localhost\r\nUpgrade: websocket\r\n"
        + "Connection: Upgrade\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n"
        + "Sec-WebSocket-Version: 13\r\n\r\n";

    [Fact]
    public void ATlsClientUpgradesThroughTheGatewayAndExchangesBinaryFramesBothWays()
    {
        using Bed bed = new Bed();
        using WebSocketServerGateway gateway = new WebSocketServerGateway(0, bed.Tls);
        Assert.True(gateway.IsOpen, gateway.Failure);
        Assert.True(gateway.IsSecure);

        TlsClientConfig config = new TlsClientConfig
        {
            ServerName = "localhost",
        };
        config.TrustPem(bed.Tls.Config.CertificateChainPem);
        using TlsStream client = new TlsStream(
            TcpSocket.Connect("127.0.0.1", gateway.BoundPort),
            bed.Backend.CreateClient(config));

        Assert.True(client.Send(Bytes(Upgrade)) > 0);
        List<byte> received = [];
        Assert.True(PumpUntil(gateway, client, received,
            () => StartsWith(received, "HTTP/1.1 101")), client.Failure);

        WsGatewayEvent gatewayEvent = new WsGatewayEvent();
        bool connected = false;
        while (gateway.Poll(gatewayEvent))
        {
            connected = connected || (gatewayEvent.Kind == WsGatewayEventKind.Connected);
        }

        Assert.True(connected);

        // Client to gateway: one masked binary frame.
        byte[] payload = [1, 2, 3, 250];
        List<byte> frame = [];
        WebSocketFrame.Encode(WsOpcode.Binary, payload, true, 0x12345678, frame);
        Assert.True(client.Send(CollectionsMarshal.AsSpan(frame)) > 0);

        bool message = false;
        List<byte> got = [];
        Assert.True(PumpUntil(gateway, client, received, () =>
        {
            while (gateway.Poll(gatewayEvent))
            {
                if (gatewayEvent.Kind == WsGatewayEventKind.Message)
                {
                    message = true;
                    got.Clear();
                    got.AddRange(gatewayEvent.Payload);
                }
            }

            return message;
        }));

        Assert.Equal(payload, got);

        // Gateway to client: an unmasked binary frame after the 101's head.
        received.Clear();
        gateway.SendBinary(1, payload.AsSpan(0, 3)); // the gateway's first client
        Assert.True(PumpUntil(gateway, client, received, () => received.Count >= 5));
        Assert.Equal(0x2, received[0] & 0x0F);
        Assert.Equal(3, received[1]);
        Assert.Equal(3, received[4]);
    }

    [Fact]
    public void APlainClientGetsNoUpgradeFromATlsGateway()
    {
        using Bed bed = new Bed();
        using WebSocketServerGateway gateway = new WebSocketServerGateway(0, bed.Tls);
        Assert.True(gateway.IsOpen, gateway.Failure);

        using PlainStream client =
            new PlainStream(TcpSocket.Connect("127.0.0.1", gateway.BoundPort));
        Assert.True(client.Send(Bytes(Upgrade)) > 0);

        // The gateway reads the HTTP text as a broken handshake and drops the connection.
        List<byte> received = [];
        byte[] b = new byte[16];
        Assert.True(PumpUntil(gateway, client, received, () => client.Receive(b) < 0));
        Assert.False(StartsWith(received, "HTTP/1.1 101"));

        WsGatewayEvent gatewayEvent = new WsGatewayEvent();
        while (gateway.Poll(gatewayEvent))
        {
            Assert.NotEqual(WsGatewayEventKind.Connected, gatewayEvent.Kind);
        }
    }

    [Fact]
    public void AKeyThatDoesNotLoadLeavesTheGatewayClosedSayingWhy()
    {
        using Bed bed = new Bed();
        bed.Tls.Config.PrivateKeyPem = "not a key";
        using WebSocketServerGateway gateway = new WebSocketServerGateway(0, bed.Tls);
        Assert.False(gateway.IsOpen);
        Assert.NotEmpty(gateway.Failure);

        using WebSocketServerGateway noBackend =
            new WebSocketServerGateway(0, new WebSocketTls());
        Assert.False(noBackend.IsOpen);
        Assert.Contains("TLS backend", noBackend.Failure, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AClientJoinsTheGatewayOverWssWithTheHostsCertificateTrusted()
    {
        using Bed bed = new Bed();
        using WebSocketServerGateway gateway = new WebSocketServerGateway(0, bed.Tls);
        Assert.True(gateway.IsOpen, gateway.Failure);

        WebSocketClientConfig config = new WebSocketClientConfig
        {
            Host = "localhost",
            Port = gateway.BoundPort,
            Secure = true,
            Tls = bed.Backend,
            Trust = TlsTrust.Roots,
            TrustedPem = bed.Tls.Config.CertificateChainPem,
        };
        WebSocketClientTests.JoinAndTalk(gateway, config);
    }

    /// The three ways a wss join is refused, and each one has to be refused rather than half
    /// honoured: a certificate the client has no reason to trust, no backend to speak TLS with,
    /// and a gateway that is not speaking TLS at all.
    [Fact]
    public void ACertificateItDoesNotTrustWssWithNoBackendAndAPlainGatewayRefused()
    {
        using Bed bed = new Bed();
        using Bed other = new Bed();
        using WebSocketServerGateway gateway = new WebSocketServerGateway(0, bed.Tls);
        Assert.True(gateway.IsOpen, gateway.Failure);

        List<byte[]> got = [];
        List<byte[]> atGateway = [];

        WebSocketClientConfig config = new WebSocketClientConfig
        {
            Host = "localhost",
            Port = gateway.BoundPort,
            Secure = true,
            Tls = bed.Backend,
            Trust = TlsTrust.Roots,
            TrustedPem = other.Tls.Config.CertificateChainPem,
        };

        using (WebSocketClientSocket client = new WebSocketClientSocket(config))
        {
            uint id = 0;
            Assert.True(WebSocketClientTests.Exchange(gateway, client, got, atGateway, ref id,
                () => !client.IsOpen));
            Assert.False(client.IsConnected);
            Assert.Contains("refused", client.Failure, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0u, id);
        }

        config.Tls = null;
        using (WebSocketClientSocket client = new WebSocketClientSocket(config))
        {
            Assert.False(client.IsOpen);
            Assert.Contains("TLS backend", client.Failure, StringComparison.OrdinalIgnoreCase);
        }

        // wss to a plain gateway: the TLS hello is not an upgrade request; refused.
        using WebSocketServerGateway plain = new WebSocketServerGateway(0);
        config.Port = plain.BoundPort;
        config.Tls = bed.Backend;
        config.TrustedPem = bed.Tls.Config.CertificateChainPem;
        using (WebSocketClientSocket client = new WebSocketClientSocket(config))
        {
            uint id = 0;
            Assert.True(WebSocketClientTests.Exchange(plain, client, got, atGateway, ref id,
                () => !client.IsOpen));
            Assert.NotEmpty(client.Failure);
        }
    }

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static bool StartsWith(List<byte> bytes, string prefix) =>
        (bytes.Count >= prefix.Length)
            && string.Equals(Encoding.UTF8.GetString(bytes.ToArray(), 0, prefix.Length),
                prefix, StringComparison.Ordinal);

    /// Pumps the gateway and the client stream until <paramref name="done"/> or about three
    /// seconds.
    private static bool PumpUntil(WebSocketServerGateway gateway, INetByteStream client,
        List<byte> received, Func<bool> done)
    {
        byte[] chunk = new byte[1024];
        for (int i = 0; i < 3000; i++)
        {
            gateway.Pump();
            _ = client.Pump();
            for (long n = client.Receive(chunk); n > 0; n = client.Receive(chunk))
            {
                received.AddRange(chunk.AsSpan(0, (int)n));
            }

            if (done())
            {
                return true;
            }

            Thread.Sleep(1);
        }

        return false;
    }

    /// The gateway's TLS over a new self-signed certificate for localhost.
    private sealed class Bed : IDisposable
    {
        public Bed()
        {
            bool made = TlsCertificates.CreateSelfSigned("localhost",
                TlsCertificates.Time(-1), TlsCertificates.Time(30), out string pem,
                out string key, out string error);
            Assert.True(made, error);
            Tls.Config.CertificateChainPem = pem;
            Tls.Config.PrivateKeyPem = key;
            Tls.Backend = Backend;
        }

        public MbedTlsBackend Backend { get; } = new MbedTlsBackend();

        public WebSocketTls Tls { get; } = new WebSocketTls();

        /// Nothing to free: the Beef's held an owned backend and configuration.
        public void Dispose()
        {
        }
    }
}
