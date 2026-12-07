using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Xunit;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Net.Tls.MbedTls.Tests;

/// The TLS seam over its Mbed TLS backend, headless: a client and a server session wired by an
/// in-memory pipe, the server's certificate made by the test. A handshake and data both ways (TLS
/// 1.3, and 1.2 when asked), ALPN agreed, plaintext written before the handshake held and
/// delivered; the client refusing a certificate for another name, one it does not trust, and an
/// expired one, each saying why; a close seen by the peer; a configuration that cannot work
/// failing with its reason; the system's roots read where the box has them. Then a TLS server and
/// client over loopback sockets (TlsStream), and the plain stream.
public class TlsTests
{
    [Fact]
    public void AHandshakeOverTls13DataBothWaysAlpnAgreed()
    {
        Certificate cert = new Certificate("game.example");
        TlsClientConfig client = Trusting(cert, "game.example");
        client.Alpn.Add("h2");
        client.Alpn.Add("http/1.1");

        TlsServerConfig server = new TlsServerConfig();
        server.Alpn.Add("http/1.1");

        using Pair pair = new Pair(cert, client, server);
        Assert.Equal(TlsState.Open, pair.Client.State);
        Assert.Equal(TlsState.Open, pair.Server.State);
        Assert.Equal(TlsVersion.Tls13, pair.Client.Version);
        Assert.Equal("http/1.1", pair.Client.AlpnChosen);
        Assert.Equal("http/1.1", pair.Server.AlpnChosen);

        Assert.True(pair.Client.Write(Bytes("GET / HTTP/1.1\r\n\r\n")).IsOk);
        Pump(pair.Client, pair.Server);
        Assert.Equal("GET / HTTP/1.1\r\n\r\n", ReadAll(pair.Server));
        Assert.True(pair.Server.Write(Bytes("HTTP/1.1 200 OK\r\n\r\nhello")).IsOk);
        Pump(pair.Client, pair.Server);
        Assert.Equal("HTTP/1.1 200 OK\r\n\r\nhello", ReadAll(pair.Client));

        // A larger message, past one TLS record.
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < 40000; i++)
        {
            _ = builder.Append(((i % 26) == 25) ? '\n' : 'x');
        }

        string big = builder.ToString();
        Assert.True(pair.Client.Write(Bytes(big)).IsOk);
        Pump(pair.Client, pair.Server);
        Assert.Equal(big, ReadAll(pair.Server));
    }

    [Fact]
    public void Tls12WhenTheClientAsksNoHigherPlaintextWrittenEarlyWaitsForTheHandshake()
    {
        Certificate cert = new Certificate("localhost");
        TlsClientConfig client = Trusting(cert, "localhost");
        client.Maximum = TlsVersion.Tls12;

        MbedTlsBackend backend = new MbedTlsBackend();
        TlsServerConfig serverConfig = new TlsServerConfig
        {
            CertificateChainPem = cert.Pem,
            PrivateKeyPem = cert.Key,
        };
        using ITlsSession server = backend.CreateServer(serverConfig);
        using ITlsSession session = backend.CreateClient(client);
        Assert.Equal(TlsState.Handshaking, session.State);
        Assert.True(session.Write(Bytes("early")).IsOk); // held until Open
        Pump(session, server);
        Assert.Equal(TlsState.Open, session.State);
        Assert.Equal(TlsVersion.Tls12, session.Version);
        Pump(session, server);
        Assert.Equal("early", ReadAll(server));
    }

    [Fact]
    public void TheClientRefusesACertificateForAnotherNameAnUntrustedOneAndAnExpiredOneSayingWhy()
    {
        Certificate cert = new Certificate("localhost");
        using (Pair pair = new Pair(cert, Trusting(cert, "example.com")))
        {
            Assert.Equal(TlsState.Failed, pair.Client.State);
            Assert.Contains("refused", pair.Client.Failure, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("CN", pair.Client.Failure, StringComparison.OrdinalIgnoreCase);
            Assert.NotEqual(TlsState.Open, pair.Server.State);
        }

        using (Certificate other = new Certificate("localhost"))
        using (Pair pair = new Pair(cert, Trusting(other, "localhost")))
        {
            Assert.Equal(TlsState.Failed, pair.Client.State);
            Assert.Contains("trusted", pair.Client.Failure, StringComparison.OrdinalIgnoreCase);
        }

        using (Certificate expired = new Certificate("localhost", -30, -1))
        using (Pair pair = new Pair(expired, Trusting(expired, "localhost")))
        {
            Assert.Equal(TlsState.Failed, pair.Client.State);
            Assert.Contains("expired", pair.Client.Failure, StringComparison.OrdinalIgnoreCase);
        }

        // Trusting nothing in particular (a test's own), it goes through whatever the name.
        using (Pair pair = new Pair(cert, new TlsClientConfig
        {
            Trust = TlsTrust.InsecureForTests,
        }))
        {
            Assert.Equal(TlsState.Open, pair.Client.State);
        }
    }

    /// One backend serves more than one thread (a run's HTTP client on its worker while the game
    /// thread joins over wss): the crypto layer's shared state is guarded (MBEDTLS_THREADING_C).
    /// Two threads make sessions and shake hands at once, each a series of times, all from one
    /// backend.
    [Fact]
    public void OneBackendTwoThreadsShakingHandsAtOnce()
    {
        Certificate cert = new Certificate("game.example");
        MbedTlsBackend backend = new MbedTlsBackend();
        TlsServerConfig serverConfig = new TlsServerConfig
        {
            CertificateChainPem = cert.Pem,
            PrivateKeyPem = cert.Key,
        };
        TlsClientConfig clientConfig = Trusting(cert, "game.example");
        int[] opened = [0, 0];

        void Shake(int slot)
        {
            for (int i = 0; i < 12; i++)
            {
                using ITlsSession client = backend.CreateClient(clientConfig);
                using ITlsSession server = backend.CreateServer(serverConfig);
                _ = client.Write(Bytes("ping"));
                Pump(client, server);
                if ((client.State == TlsState.Open) && (server.State == TlsState.Open)
                    && string.Equals(ReadAll(server), "ping", StringComparison.Ordinal))
                {
                    opened[slot]++;
                }
            }
        }

        Thread a = new Thread(() => Shake(0));
        Thread b = new Thread(() => Shake(1));
        a.Start();
        b.Start();
        a.Join();
        b.Join();
        Assert.Equal(12, opened[0]);
        Assert.Equal(12, opened[1]);
    }

    [Fact]
    public void ACloseIsSeenByThePeer()
    {
        Certificate cert = new Certificate("localhost");
        using Pair pair = new Pair(cert, Trusting(cert, "localhost"));
        Assert.Equal(TlsState.Open, pair.Client.State);
        pair.Client.Close();
        Assert.Equal(TlsState.Closed, pair.Client.State);
        Pump(pair.Client, pair.Server);
        Assert.Empty(ReadAll(pair.Server));
        Assert.Equal(TlsState.Closed, pair.Server.State);
        Assert.True(pair.Client.Write(Bytes("after")).IsError);
    }

    [Fact]
    public void AConfigurationThatCannotWorkFailsAtOnceSayingWhy()
    {
        MbedTlsBackend backend = new MbedTlsBackend();
        Assert.Equal("Mbed TLS", backend.Name);

        using ITlsSession server = backend.CreateServer(new TlsServerConfig
        {
            CertificateChainPem = "not a certificate",
        });
        Assert.Equal(TlsState.Failed, server.State);
        Assert.Contains("certificate chain", server.Failure, StringComparison.OrdinalIgnoreCase);

        Certificate cert = new Certificate("localhost");
        TlsClientConfig nameless = new TlsClientConfig();
        nameless.TrustPem(cert.Pem);
        using ITlsSession client = backend.CreateClient(nameless);
        Assert.Equal(TlsState.Failed, client.State);
        Assert.Contains("name", client.Failure, StringComparison.OrdinalIgnoreCase);

        TlsClientConfig noRoots = new TlsClientConfig
        {
            ServerName = "localhost",
        };
        noRoots.TrustPem("nothing to trust");
        using ITlsSession rootless = backend.CreateClient(noRoots);
        Assert.Equal(TlsState.Failed, rootless.State);
        Assert.Contains("no trusted roots", rootless.Failure,
            StringComparison.OrdinalIgnoreCase);
    }

    /// A folder of certificates, a file each with text around it, is one bundle of roots: as
    /// Android keeps its roots, a file per certificate, its description before the PEM.
    [Fact]
    public void AFolderOfCertificatesAFileEachWithTextAroundItIsOneBundleOfRoots()
    {
        Certificate first = new Certificate("localhost");
        Certificate second = new Certificate("localhost");
        const string Folder = "tls-certificate-folder";
        _ = RemoveDirectoryRecursive(Folder);
        Assert.True(CreateDirectory(Folder));
        try
        {
            Write("1a2b3c4d.0", first);
            Write("5e6f7a8b.0", second);

            // Not a certificate.
            Assert.True(CreateDirectory(Core.IO.Path.Join(Folder, "nested")));

            StringBuilder bundle = new StringBuilder();
            Assert.Equal(2, TlsSystemRoots.ReadCertificateFolder(Folder, bundle));
            foreach (Certificate cert in new[] { first, second })
            {
                TlsClientConfig config = new TlsClientConfig
                {
                    ServerName = "localhost",
                };
                config.TrustPem(bundle.ToString());
                using Pair pair = new Pair(cert, config);
                Assert.Equal(TlsState.Open, pair.Client.State);
            }

            StringBuilder none = new StringBuilder();
            Assert.Equal(0, TlsSystemRoots.ReadCertificateFolder("tls-no-such-folder", none));
            Assert.Equal(0, none.Length);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Folder);
        }

        static void Write(string name, Certificate cert)
        {
            string text = "Certificate:\n    Data:\n        Version: 3 (0x2)\n"
                + "SHA1 Fingerprint=00:11\n" + cert.Pem;
            Assert.True(WriteFile(Core.IO.Path.Join(Folder, name), Bytes(text)).IsOk);
        }
    }

    [Fact]
    public void TheSystemsRootsWhereTheBoxHasThem()
    {
        TlsRoots roots = new TlsRoots();
        string rootsFrom = TlsSystemRoots.Load(roots);
        if (roots.IsEmpty)
        {
            // A box without a bundle, which is an ordinary way for a build machine to be.
            Assert.Skip($"no system TLS roots: {rootsFrom}");
            return;
        }

        // A client trusting them starts its handshake (it has roots to check a server against).
        MbedTlsBackend backend = new MbedTlsBackend();
        using ITlsSession client = backend.CreateClient(new TlsClientConfig
        {
            ServerName = "example.com",
        });
        Assert.Equal(TlsState.Handshaking, client.State);
        List<byte> hello = [];
        Assert.True(client.TakeOutgoing(hello) > 0, "its ClientHello");
    }

    [Fact]
    public void ATlsServerAndClientOverLoopbackSocketsDataBothWaysAClose()
    {
        Certificate cert = new Certificate("localhost");
        MbedTlsBackend backend = new MbedTlsBackend();
        using TcpListener listener = new TcpListener(0, true);
        Assert.True(listener.IsOpen);
        Assert.True(Connect(listener, out TcpSocket clientSocket, out TcpSocket? serverSocket));
        Assert.NotNull(serverSocket);

        TlsServerConfig serverConfig = new TlsServerConfig
        {
            CertificateChainPem = cert.Pem,
            PrivateKeyPem = cert.Key,
        };
        using TlsStream server = new TlsStream(serverSocket, backend.CreateServer(serverConfig));
        using TlsStream client = new TlsStream(clientSocket,
            backend.CreateClient(Trusting(cert, "localhost")));

        // Written before the handshake: held, then sent.
        Assert.Equal(4, client.Send(Bytes("ping")));
        Assert.True(PumpUntil(client, server, () => client.Ready && server.Ready),
            client.Failure);
        Assert.Equal("ping", ReceiveAll(server, 4, client));

        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < 100000; i++)
        {
            _ = builder.Append(((i % 61) == 60) ? '\n' : 'y');
        }

        string big = builder.ToString();
        Assert.Equal(big.Length, server.Send(Bytes(big)));
        Assert.Equal(big, ReceiveAll(client, big.Length, server));

        client.Close();
        byte[] b = new byte[16];
        Assert.True(PumpUntil(server, client, () => server.Receive(b) < 0));
    }

    [Fact]
    public void AClientRefusingTheServersCertificateFailsOverSocketsTooSayingWhy()
    {
        Certificate cert = new Certificate("localhost");
        MbedTlsBackend backend = new MbedTlsBackend();
        using TcpListener listener = new TcpListener(0, true);
        Assert.True(Connect(listener, out TcpSocket clientSocket, out TcpSocket? serverSocket));
        Assert.NotNull(serverSocket);

        TlsServerConfig serverConfig = new TlsServerConfig
        {
            CertificateChainPem = cert.Pem,
            PrivateKeyPem = cert.Key,
        };
        using TlsStream server = new TlsStream(serverSocket, backend.CreateServer(serverConfig));
        using TlsStream client = new TlsStream(clientSocket,
            backend.CreateClient(Trusting(cert, "example.com")));
        Assert.True(PumpUntil(client, server, () => !client.Pump()));
        Assert.False(client.Ready);
        Assert.Contains("refused", client.Failure, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ABareSocketAsAStreamTheSameConventions()
    {
        using TcpListener listener = new TcpListener(0, true);
        Assert.True(Connect(listener, out TcpSocket clientSocket, out TcpSocket? serverSocket));
        Assert.NotNull(serverSocket);

        using PlainStream client = new PlainStream(clientSocket);
        using PlainStream server = new PlainStream(serverSocket);
        Assert.Equal(5, client.Send(Bytes("hello")));
        Assert.True(PumpUntil(client, server, () => client.Ready && server.Ready));
        Assert.Equal("hello", ReceiveAll(server, 5, client));
        client.Close();
        byte[] b = new byte[16];
        Assert.True(PumpUntil(server, client, () => server.Receive(b) < 0));

        // Nothing listening (a port whose listener has gone): the connect fails, said so.
        ushort port;
        using (TcpListener gone = new TcpListener(0, true))
        {
            port = gone.BoundPort;
        }

        using PlainStream nowhere = new PlainStream(TcpSocket.Connect("127.0.0.1", port));
        bool ended = false;
        for (int i = 0; i < 2000; i++)
        {
            ended = !nowhere.Pump();
            if (ended)
            {
                break;
            }

            Thread.Sleep(1);
        }

        Assert.True(ended);
        Assert.Contains("could not be made", nowhere.Failure,
            StringComparison.OrdinalIgnoreCase);
    }

    /// A peer that stops reading fails the stream instead of growing its buffer. Send took every
    /// byte into the unsent buffer and reported it sent: a peer that never read (a stalled
    /// browser tab on a WebSocket server) grew the sender's memory without end.
    [Fact]
    public void APeerThatStopsReadingFailsTheStream()
    {
        using TcpListener listener = new TcpListener(0, true);
        Assert.True(Connect(listener, out TcpSocket clientSocket, out TcpSocket? serverSocket));
        Assert.NotNull(serverSocket);

        // The far end, which reads nothing.
        using TcpSocket far = serverSocket;
        using PlainStream stream = new PlainStream(clientSocket);
        for (int i = 0; (i < 2000) && !stream.Ready; i++)
        {
            _ = stream.Pump();
            Thread.Sleep(1);
        }

        Assert.True(stream.Ready);

        byte[] chunk = new byte[1 << 20];
        long queued = 0;
        bool failed = false;
        while (queued < (64L << 20))
        {
            if (stream.Send(chunk) < 0)
            {
                failed = true;
                break;
            }

            queued += chunk.Length;
            _ = stream.Pump();
        }

        Assert.True(failed, string.Create(CultureInfo.InvariantCulture,
            $"{queued >> 20} MB queued without failing"));
        Assert.Contains("stopped reading", stream.Failure, StringComparison.Ordinal);
    }

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    /// Moves each side's bytes to the other until neither has any left (or a bound is hit).
    private static void Pump(ITlsSession client, ITlsSession server)
    {
        List<byte> toServer = [];
        List<byte> toClient = [];
        for (int round = 0; round < 64; round++)
        {
            toServer.Clear();
            toClient.Clear();
            int a = client.TakeOutgoing(toServer);
            if (a > 0)
            {
                _ = server.Receive(System.Runtime.InteropServices.CollectionsMarshal
                    .AsSpan(toServer));
            }

            int b = server.TakeOutgoing(toClient);
            if (b > 0)
            {
                _ = client.Receive(System.Runtime.InteropServices.CollectionsMarshal
                    .AsSpan(toClient));
            }

            if ((a == 0) && (b == 0))
            {
                return;
            }
        }
    }

    private static string ReadAll(ITlsSession session)
    {
        StringBuilder text = new StringBuilder();
        byte[] buffer = new byte[256];
        while (true)
        {
            int n = session.Read(buffer);
            if (n == 0)
            {
                return text.ToString();
            }

            _ = text.Append(Encoding.UTF8.GetString(buffer, 0, n));
        }
    }

    private static TlsClientConfig Trusting(Certificate certificate, string name)
    {
        TlsClientConfig config = new TlsClientConfig
        {
            ServerName = name,
        };
        config.TrustPem(certificate.Pem);
        return config;
    }

    /// Pumps both streams until <paramref name="done"/> holds or about two seconds pass.
    private static bool PumpUntil(INetByteStream a, INetByteStream b, Func<bool> done)
    {
        for (int i = 0; i < 2000; i++)
        {
            _ = a.Pump();
            _ = b.Pump();
            if (done())
            {
                return true;
            }

            Thread.Sleep(1);
        }

        return false;
    }

    private static string ReceiveAll(INetByteStream stream, int want, INetByteStream other)
    {
        StringBuilder text = new StringBuilder();
        byte[] buffer = new byte[4096];
        _ = PumpUntil(stream, other, () =>
        {
            while (true)
            {
                long n = stream.Receive(buffer);
                if (n <= 0)
                {
                    break;
                }

                _ = text.Append(Encoding.UTF8.GetString(buffer, 0, (int)n));
            }

            return text.Length >= want;
        });

        return text.ToString();
    }

    /// A client connected to a loopback listener, and the server's side of it accepted.
    private static bool Connect(TcpListener listener, out TcpSocket client,
        out TcpSocket? server)
    {
        client = TcpSocket.Connect("127.0.0.1", listener.BoundPort);
        server = null;
        for (int i = 0; i < 2000; i++)
        {
            server = listener.Accept();
            if (server != null)
            {
                break;
            }

            Thread.Sleep(1);
        }

        return client.IsOpen && (server != null);
    }

    /// A self-signed certificate and its key, made by the test.
    private sealed class Certificate : IDisposable
    {
        public Certificate(string name, int fromDays = -1, int toDays = 30)
        {
            bool made = TlsCertificates.CreateSelfSigned(name, TlsCertificates.Time(fromDays),
                TlsCertificates.Time(toDays), out string pem, out string key,
                out string error);
            Assert.True(made, error);
            Pem = pem;
            Key = key;
        }

        public string Pem { get; }

        public string Key { get; }

        /// Nothing to free: the Beef's held two owned strings. Disposable only so a case can say
        /// `using` over one beside a Pair and read the same either way.
        public void Dispose()
        {
        }
    }

    /// A backend, a server serving a certificate and a client, pumped until the handshake
    /// settles.
    private sealed class Pair : IDisposable
    {
        public Pair(Certificate served, TlsClientConfig client, TlsServerConfig? server = null)
        {
            TlsServerConfig config = server ?? new TlsServerConfig();
            config.CertificateChainPem = served.Pem;
            config.PrivateKeyPem = served.Key;
            Server = Backend.CreateServer(config);
            Client = Backend.CreateClient(client);
            Pump(Client, Server);
        }

        public MbedTlsBackend Backend { get; } = new MbedTlsBackend();

        public ITlsSession Client { get; }

        public ITlsSession Server { get; }

        public void Dispose()
        {
            Client.Dispose();
            Server.Dispose();
        }
    }
}
