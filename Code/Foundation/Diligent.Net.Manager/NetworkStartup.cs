namespace Diligent.Net.Manager;

/// Declarative startup, preset by an application before it configures its subsystems.
///
/// IPv4 for now: ServerHost is a dotted quad or a DNS name. Only read during the Start call it
/// is passed to.
public struct NetworkStartup
{
    public NetworkRole Role = NetworkRole.None;

    /// Server: the bind port. Client: nought lets the operating system choose.
    public ushort ListenPort = 0;

    /// Client: the address to connect to.
    public string ServerHost = "127.0.0.1";

    /// Client: the server's port.
    public ushort ServerPort = 0;

    /// Server: dedicated, with no local player, against a listen server.
    public bool Dedicated = false;

    /// Protocol tuning: keepalive, timeout, resend.
    public ReliableConfig Reliable = ReliableConfig.Create();

    public NetworkStartup()
    {
    }

    /// The constructed default, which is NOT `default`: `Reliable` would come out all zeroes,
    /// so a run started from it would keep alive never, time out at once and resend nothing.
    public static NetworkStartup Create() => new NetworkStartup();
}
