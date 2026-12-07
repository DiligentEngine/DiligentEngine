using System;

namespace Diligent.Net.Manager;

/// A started net home: the socket the manager borrows, and the manager itself.
///
/// Both are OWNED here and torn down in the right order, which is what the bundle is for. Both
/// are null for a run that never went online.
public sealed class NetworkRuntime : IDisposable
{
    private NetworkRuntime()
    {
    }

    public UdpSocket? Socket { get; private set; }

    public NetworkManager? Manager { get; private set; }

    public bool IsActive => Manager != null;

    /// Opens the socket, builds the manager, and enters the role.
    ///
    /// Always returns a runtime; one started with role None is simply inactive, which is what
    /// single player is. A socket that fails to open leaves the runtime inactive too, and the
    /// caller logs it and runs offline.
    public static NetworkRuntime Start(NetworkStartup config)
    {
        NetworkRuntime runtime = new NetworkRuntime();
        if (config.Role == NetworkRole.None)
        {
            return runtime;
        }

        // A server binds its listen port; a client binds ephemeral unless one is forced.
        runtime.Socket = new UdpSocket(config.ListenPort);
        if (!runtime.Socket.IsOpen)
        {
            runtime.Socket.Dispose();
            runtime.Socket = null;
            return runtime;
        }

        runtime.Manager = new NetworkManager(runtime.Socket, config.Reliable);
        if (config.Role == NetworkRole.Server)
        {
            runtime.Manager.StartServer(config.Dedicated);
        }
        else
        {
            _ = runtime.Manager.ConnectTo(
                NetAddress.ResolveEndpoint(config.ServerHost, config.ServerPort));
        }

        return runtime;
    }

    /// The manager BORROWS the socket, so the order matters: the Beef's destructor stated it and
    /// this states it the same way.
    public void Dispose()
    {
        Manager?.Dispose();
        Manager = null;
        Socket?.Dispose();
        Socket = null;
    }
}
