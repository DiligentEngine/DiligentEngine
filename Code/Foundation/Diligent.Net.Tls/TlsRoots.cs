using System.Collections.Generic;

namespace Diligent.Net.Tls;

/// Certificates a client trusts: a PEM bundle, and certificates in DER (the Windows store hands
/// them so). Either may be empty.
public sealed class TlsRoots
{
    public string Pem { get; set; } = string.Empty;

    public List<byte[]> Der { get; } = [];

    public bool IsEmpty => (Pem.Length == 0) && (Der.Count == 0);
}
