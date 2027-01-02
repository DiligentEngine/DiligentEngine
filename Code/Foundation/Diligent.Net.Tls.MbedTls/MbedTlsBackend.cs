namespace Diligent.Net.Tls.MbedTls;

using System;
using System.Globalization;
using System.Text;
using static global::MbedTls.MbedTlsNative;

/// The Mbed TLS backend of the TLS seam: TLS 1.2 and 1.3, the client checking the server's name
/// and chain against its trust, the server presenting its chain. The only project that
/// references mbedtls.Net. Desktop and the Deck compose it; a web build has none, because the
/// browser does TLS.
public sealed class MbedTlsBackend : ITlsBackend
{
    public MbedTlsBackend() => _ = mbedtlsc_start();

    public string Name => "Mbed TLS";

    public ITlsSession CreateClient(TlsClientConfig config)
    {
        MbedTlsSession session = new MbedTlsSession();
        session.SetUpClient(config);
        return session;
    }

    public ITlsSession CreateServer(TlsServerConfig config)
    {
        MbedTlsSession session = new MbedTlsSession();
        session.SetUpServer(config);
        return session;
    }
}

/// A self-signed certificate (a P-256 key, ECDSA with SHA-256): what a test serves, and what a
/// host on a LAN can serve to clients that trust it explicitly. A certificate a browser accepts
/// without asking comes from a CA (Let's Encrypt), not from here.
public static unsafe class TlsCertificates
{
    /// A certificate for <paramref name="name"/> (its subject's CN and its one DNS name), valid
    /// from <paramref name="notBefore"/> to <paramref name="notAfter"/> (UTC,
    /// "YYYYMMDDhhmmss"), with a new key. False, <paramref name="error"/> saying why, when it
    /// could not be made.
    ///
    /// The Beef appended into three caller owned strings; the two PEM blocks come back through
    /// `out` parameters, as the rest of the port answers rather than fills.
    public static bool CreateSelfSigned(string name, string notBefore, string notAfter,
        out string certificatePem, out string privateKeyPem, out string error)
    {
        ArgumentNullException.ThrowIfNull(name);

        certificatePem = string.Empty;
        privateKeyPem = string.Empty;
        error = string.Empty;

        byte[] certificate = new byte[4096];
        byte[] key = new byte[2048];
        byte[] subject = Terminated(name);
        byte[] from = Terminated(notBefore);
        byte[] until = Terminated(notAfter);

        int code;
        int stage;
        fixed (byte* namePtr = subject)
        fixed (byte* fromPtr = from)
        fixed (byte* untilPtr = until)
        fixed (byte* certificatePtr = certificate)
        fixed (byte* keyPtr = key)
        {
            int outStage = 0;
            code = mbedtlsc_self_signed_certificate(namePtr, fromPtr, untilPtr, certificatePtr,
                (nuint)certificate.Length, keyPtr, (nuint)key.Length, &outStage);
            stage = outStage;
            if (code == 0)
            {
                certificatePem = Utf8(certificatePtr);
                privateKeyPem = Utf8(keyPtr);
                return true;
            }
        }

        error = stage switch
        {
            0 => "the crypto library did not start",
            1 => "the key could not be made",
            2 => "the key could not be copied: " + MbedTlsSession.ErrorText(code),
            3 => "the certificate could not be written: " + MbedTlsSession.ErrorText(code),
            _ => "the key could not be written: " + MbedTlsSession.ErrorText(code),
        };
        return false;
    }

    /// "YYYYMMDDhhmmss" for now plus <paramref name="days"/> (negative: before now), UTC, for a
    /// certificate's validity: each field zero-padded to its width, as X.509's GeneralizedTime
    /// writes it.
    public static string Time(int days) =>
        DateTime.UtcNow.AddDays(days).ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);

    private static byte[] Terminated(string text)
    {
        byte[] bytes = new byte[Encoding.UTF8.GetByteCount(text) + 1];
        _ = Encoding.UTF8.GetBytes(text, bytes);
        return bytes;
    }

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
}
