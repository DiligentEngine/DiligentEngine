using Diligent.Net.Tls;

namespace Diligent.Net.WebSocket;

/// What a gateway needs to speak wss://: the TLS backend and the host's certificate chain and
/// key. A browser on an https page may only open wss://.
public sealed class WebSocketTls
{
    /// BORROWED: the application's, outliving the gateway.
    public ITlsBackend? Backend { get; set; }

    public TlsServerConfig Config { get; } = new TlsServerConfig();
}
