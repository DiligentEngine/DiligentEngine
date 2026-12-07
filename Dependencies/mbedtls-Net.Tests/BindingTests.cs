using System;
using System.Globalization;
using System.Text;
using Xunit;

using static MbedTls.MbedTlsNative;

namespace MbedTls.Tests;

/// Drives the binding against the real library.
///
/// The Beef's probe checked three things: the crypto starts, the version is the vendored release,
/// and SHA-256 of "abc" is FIPS 180-2's vector, which together prove the PSA layer compiled,
/// linked and runs. Those are here, and so is the half the probe never reached: a self-signed
/// certificate, and a client and a server shaking hands over in-memory buffers and exchanging
/// plaintext both ways. That is the surface the engine's TLS backend actually uses, so it is the
/// surface worth pinning before a backend is written against it.
public unsafe class BindingTests
{
    /// The crypto starts, and starting twice answers the same: the library is started once for
    /// the process and every later call reports that first result.
    [Fact]
    public void TheCryptoStartsAndStartingAgainAnswersTheSame()
    {
        Assert.NotEqual(0, mbedtlsc_start());
        Assert.NotEqual(0, mbedtlsc_start());
    }

    [Fact]
    public void TheVersionIsTheVendoredRelease()
    {
        Assert.NotEqual(0, mbedtlsc_start());
        Assert.Equal("4.2.0", Utf8(mbedtlsc_version()));
    }

    /// FIPS 180-2's one block test vector. A hash that linked but ran wrong fails here rather
    /// than in a handshake, where it would look like a protocol fault.
    [Fact]
    public void Sha256OfAbcIsTheFipsVector()
    {
        Assert.NotEqual(0, mbedtlsc_start());

        byte[] input = "abc"u8.ToArray();
        byte[] digest = new byte[32];
        fixed (byte* data = input)
        fixed (byte* outDigest = digest)
        {
            Assert.NotEqual(0, mbedtlsc_sha256(data, (nuint)input.Length, outDigest));
        }

        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            Convert.ToHexStringLower(digest));
    }

    /// An error code comes back as Mbed TLS's own words, which is what a backend puts in its
    /// failure message.
    [Fact]
    public void AnErrorCodeIsSaidInWords()
    {
        Assert.NotEqual(0, mbedtlsc_start());

        // -0x7780 is MBEDTLS_ERR_SSL_FATAL_ALERT_MESSAGE, which names itself in the output.
        byte[] text = new byte[256];
        fixed (byte* buffer = text)
        {
            mbedtlsc_strerror(-0x7780, buffer, (nuint)text.Length);
            Assert.NotEmpty(Utf8(buffer));
        }
    }

    /// A new key and a certificate for a name, both PEM: what a test server, and the engine's
    /// own wss suites, open with.
    [Fact]
    public void ASelfSignedCertificateComesBackAsTwoPemBlocks()
    {
        Certificate certificate = MakeCertificate("localhost");
        Assert.StartsWith("-----BEGIN CERTIFICATE-----", certificate.ChainPem,
            StringComparison.Ordinal);
        Assert.Contains("-----END CERTIFICATE-----", certificate.ChainPem,
            StringComparison.Ordinal);
        Assert.Contains("PRIVATE KEY-----", certificate.KeyPem, StringComparison.Ordinal);
    }

    /// The whole point of the binding: a client and a server shake hands with nothing but byte
    /// buffers between them, agree a version and an ALPN protocol, and talk both ways.
    [Fact]
    public void AClientAndAServerShakeHandsOverBuffersAndTalkBothWays()
    {
        Certificate certificate = MakeCertificate("localhost");

        void* server = CreateSession(server: true, alpn: "http/1.1");
        void* client = CreateSession(server: false, alpn: "http/1.1");
        try
        {
            // The server's own chain and key.
            int stage = 0;
            fixed (byte* chain = Utf8Bytes(certificate.ChainPem))
            fixed (byte* key = Utf8Bytes(certificate.KeyPem))
            {
                Assert.Equal(0, mbedtlsc_session_own_certificate(server, chain,
                    (nuint)certificate.ChainPem.Length, key, (nuint)certificate.KeyPem.Length,
                    &stage));
            }

            // The client trusts that certificate and no other, and asks for the name it is for.
            fixed (byte* pem = Utf8Bytes(certificate.ChainPem))
            {
                mbedtlsc_session_add_roots_pem(client, pem, (nuint)certificate.ChainPem.Length);
            }

            Assert.Equal(1, mbedtlsc_session_root_count(client));
            mbedtlsc_session_verify(client, 1);

            Assert.Equal(0, mbedtlsc_session_setup(server));
            Assert.Equal(0, mbedtlsc_session_setup(client));
            fixed (byte* name = "localhost"u8.ToArray())
            {
                Assert.Equal(0, mbedtlsc_session_set_hostname(client, name));
            }

            Assert.True(Handshake(client, server), VerifyInfo(client));

            // Both ends agree on what they negotiated.
            Assert.Equal(3, mbedtlsc_session_version(client));
            Assert.Equal(3, mbedtlsc_session_version(server));
            Assert.Equal("http/1.1", Utf8(mbedtlsc_session_alpn(client)));
            Assert.Equal("http/1.1", Utf8(mbedtlsc_session_alpn(server)));

            // Client to server, then server to client.
            Assert.Equal("hello server", Exchange(client, server, "hello server"));
            Assert.Equal("hello client", Exchange(server, client, "hello client"));

            // The close reaches the other end as a close rather than as an error.
            Assert.Equal(0, mbedtlsc_session_close_notify(client));
            Pump(client, server);
            byte[] read = new byte[64];
            int code = 0;
            fixed (byte* buffer = read)
            {
                Assert.Equal(0, mbedtlsc_session_read(server, buffer, (nuint)read.Length,
                    &code));
            }

            Assert.Equal(MBEDTLSC_READ_CLOSED, code);
        }
        finally
        {
            mbedtlsc_session_destroy(client);
            mbedtlsc_session_destroy(server);
        }
    }

    /// A client that does not trust the server's certificate refuses it, and says why. This is
    /// the case a backend's "the certificate is not trusted" path rests on.
    [Fact]
    public void AClientThatDoesNotTrustTheCertificateRefusesAndSaysWhy()
    {
        Certificate served = MakeCertificate("localhost");
        Certificate other = MakeCertificate("elsewhere");

        void* server = CreateSession(server: true);
        void* client = CreateSession(server: false);
        try
        {
            int stage = 0;
            fixed (byte* chain = Utf8Bytes(served.ChainPem))
            fixed (byte* key = Utf8Bytes(served.KeyPem))
            {
                Assert.Equal(0, mbedtlsc_session_own_certificate(server, chain,
                    (nuint)served.ChainPem.Length, key, (nuint)served.KeyPem.Length, &stage));
            }

            // A root, but the wrong one.
            fixed (byte* pem = Utf8Bytes(other.ChainPem))
            {
                mbedtlsc_session_add_roots_pem(client, pem, (nuint)other.ChainPem.Length);
            }

            mbedtlsc_session_verify(client, 1);
            Assert.Equal(0, mbedtlsc_session_setup(server));
            Assert.Equal(0, mbedtlsc_session_setup(client));
            fixed (byte* name = "localhost"u8.ToArray())
            {
                Assert.Equal(0, mbedtlsc_session_set_hostname(client, name));
            }

            Assert.False(Handshake(client, server), "an untrusted certificate was accepted");
            Assert.NotEmpty(VerifyInfo(client));
        }
        finally
        {
            mbedtlsc_session_destroy(client);
            mbedtlsc_session_destroy(server);
        }
    }

    /// A certificate and its key, both PEM.
    private readonly record struct Certificate(string ChainPem, string KeyPem);

    private static byte[] Utf8Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static string Utf8(byte* text)
    {
        if (text is null)
        {
            return string.Empty;
        }

        int length = 0;
        while (text[length] != 0)
        {
            length++;
        }

        return Encoding.UTF8.GetString(text, length);
    }

    private static Certificate MakeCertificate(string name)
    {
        Assert.NotEqual(0, mbedtlsc_start());

        byte[] certificatePem = new byte[4096];
        byte[] keyPem = new byte[4096];
        int stage = 0;
        DateTime now = DateTime.UtcNow;
        byte[] subject = Utf8Bytes(name);
        byte[] from = Utf8Bytes(now.AddDays(-1).ToString("yyyyMMddHHmmss",
            CultureInfo.InvariantCulture));
        byte[] until = Utf8Bytes(now.AddDays(30).ToString("yyyyMMddHHmmss",
            CultureInfo.InvariantCulture));

        fixed (byte* namePtr = subject)
        fixed (byte* fromPtr = from)
        fixed (byte* untilPtr = until)
        fixed (byte* certificate = certificatePem)
        fixed (byte* key = keyPem)
        {
            Assert.Equal(0, mbedtlsc_self_signed_certificate(namePtr, fromPtr, untilPtr,
                certificate, (nuint)certificatePem.Length, key, (nuint)keyPem.Length, &stage));
            return new Certificate(Utf8(certificate), Utf8(key));
        }
    }

    private static void* CreateSession(bool server, string? alpn = null)
    {
        Assert.NotEqual(0, mbedtlsc_start());

        int code = 0;
        void* session;
        if (alpn is null)
        {
            session = mbedtlsc_session_create(server ? 1 : 0, 3, 3, null, 0, &code);
        }
        else
        {
            // One protocol, as a NUL-terminated name in an array of one pointer, which is what
            // the shim copies from.
            byte[] name = Encoding.UTF8.GetBytes(alpn + "\0");
            fixed (byte* namePtr = name)
            {
                byte** names = stackalloc byte*[1];
                names[0] = namePtr;
                session = mbedtlsc_session_create(server ? 1 : 0, 3, 3, names, 1, &code);
            }
        }

        Assert.Equal(0, code);
        Assert.True(session is not null, "a session was not made");
        return session;
    }

    /// Moves whatever one side has for the other across, both ways, once.
    private static void Pump(void* from, void* to)
    {
        MoveOneWay(from, to);
        MoveOneWay(to, from);
    }

    private static void MoveOneWay(void* from, void* to)
    {
        nuint waiting = mbedtlsc_session_outgoing(from);
        while (waiting > 0)
        {
            byte[] bytes = new byte[(int)waiting];
            fixed (byte* buffer = bytes)
            {
                nuint taken = mbedtlsc_session_take_outgoing(from, buffer, waiting);
                mbedtlsc_session_receive(to, buffer, taken);
            }

            waiting = mbedtlsc_session_outgoing(from);
        }
    }

    /// Drives both ends to a finished handshake, or answers false when one refused. Bounded,
    /// because a handshake that stops making progress must fail the case rather than hang it.
    private static bool Handshake(void* client, void* server)
    {
        bool clientDone = false;
        bool serverDone = false;
        for (int round = 0; (round < 64) && !(clientDone && serverDone); round++)
        {
            if (!clientDone)
            {
                int state = mbedtlsc_session_handshake(client);
                if (state == MBEDTLSC_HANDSHAKE_DONE)
                {
                    clientDone = true;
                }
                else if (state != MBEDTLSC_HANDSHAKE_WANTS)
                {
                    return false;
                }
            }

            MoveOneWay(client, server);

            if (!serverDone)
            {
                int state = mbedtlsc_session_handshake(server);
                if (state == MBEDTLSC_HANDSHAKE_DONE)
                {
                    serverDone = true;
                }
                else if (state != MBEDTLSC_HANDSHAKE_WANTS)
                {
                    return false;
                }
            }

            MoveOneWay(server, client);
        }

        return clientDone && serverDone;
    }

    private static string VerifyInfo(void* session)
    {
        byte[] text = new byte[512];
        fixed (byte* buffer = text)
        {
            mbedtlsc_session_verify_info(session, buffer, (nuint)text.Length);
            return Utf8(buffer);
        }
    }

    /// Writes plaintext on one end and reads it on the other.
    private static string Exchange(void* from, void* to, string message)
    {
        byte[] bytes = Utf8Bytes(message);
        fixed (byte* buffer = bytes)
        {
            Assert.Equal(0, mbedtlsc_session_write(from, buffer, (nuint)bytes.Length));
        }

        MoveOneWay(from, to);

        byte[] read = new byte[256];
        int code = 0;
        fixed (byte* buffer = read)
        {
            int got = mbedtlsc_session_read(to, buffer, (nuint)read.Length, &code);
            Assert.True(got > 0, $"read {got}, code {code}");
            return Encoding.UTF8.GetString(buffer, got);
        }
    }
}
