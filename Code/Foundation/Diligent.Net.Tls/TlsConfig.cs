using System.Collections.Generic;

namespace Diligent.Net.Tls;

/// What a client checks the server's certificate against.
public enum TlsTrust : byte
{
    /// The system's roots (TlsSystemRoots), the default.
    System,

    /// The configuration's own roots alone (a game's own CA).
    Roots,

    /// No check at all: tests only, never the default, never reachable from a script.
    InsecureForTests,
}

public enum TlsVersion : byte
{
    Tls12,
    Tls13,
}

public sealed class TlsClientConfig
{
    /// The host the client asks for (SNI) and checks the certificate is for; required unless the
    /// trust is InsecureForTests.
    public string ServerName { get; set; } = string.Empty;

    public TlsTrust Trust { get; set; } = TlsTrust.System;

    /// What a Roots trust trusts.
    public TlsRoots Roots { get; } = new TlsRoots();

    /// Protocols offered, in preference order ("http/1.1").
    public List<string> Alpn { get; } = [];

    public TlsVersion Minimum { get; set; } = TlsVersion.Tls12;

    public TlsVersion Maximum { get; set; } = TlsVersion.Tls13;

    /// Trusts the roots in <paramref name="pem"/> alone.
    public void TrustPem(string pem)
    {
        Trust = TlsTrust.Roots;
        Roots.Pem = pem;
    }
}

public sealed class TlsServerConfig
{
    /// The server's certificate first, then its issuers.
    public string CertificateChainPem { get; set; } = string.Empty;

    public string PrivateKeyPem { get; set; } = string.Empty;

    /// Protocols accepted, in preference order.
    public List<string> Alpn { get; } = [];

    public TlsVersion Minimum { get; set; } = TlsVersion.Tls12;

    public TlsVersion Maximum { get; set; } = TlsVersion.Tls13;
}
