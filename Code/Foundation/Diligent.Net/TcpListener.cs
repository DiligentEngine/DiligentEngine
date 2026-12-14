using System;
using System.Net;
using System.Net.Sockets;

namespace Diligent.Net;

/// A listening TCP socket. Accept hands back pending connections without blocking.
public sealed class TcpListener : IDisposable
{
    /// The Beef's corlib Listen default.
    private const int Backlog = 5;

    private readonly Socket? m_socket;
    private readonly ushort m_boundPort;
    private readonly uint m_boundIp;

    /// Listens on a port. Nought lets the operating system choose, and BoundPort then says which,
    /// which is how a test pairs a client to a server without picking a fixed port.
    ///
    /// loopbackOnly binds 127.0.0.1 alone, so nothing off this machine can connect: what a local
    /// tool's server wants. Otherwise every interface, what a game server wants.
    ///
    /// The port is reusable at once (SO_REUSEADDR): a server restarted after a crash or a quit
    /// does not wait out its previous run's closing connections, which the kernel holds in
    /// TIME_WAIT for about a minute. Not on Windows, where the option instead lets a second socket
    /// take a port that is live, and a closing one does not block a bind.
    public TcpListener(ushort port = 0, bool loopbackOnly = false)
    {
        // IPv4 EXPLICITLY: this module is IPv4 only, from the endpoint packing up.
        IPAddress address = loopbackOnly ? IPAddress.Loopback : IPAddress.Any;

        Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream,
            ProtocolType.Tcp);
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                // SO_REUSEADDR ALONE, set raw. The framework's ReuseAddress also sets
                // SO_REUSEPORT on Linux and macOS, and that lets a second listener bind a port
                // another is listening on: an editor would not hear that its port is taken, and
                // two of them would split the connections between them.
                bool apple = OperatingSystem.IsMacOS() || OperatingSystem.IsIOS();
                socket.SetRawSocketOption(apple ? 0xFFFF : 1, apple ? 0x4 : 0x2,
                    BitConverter.GetBytes(1));
            }

            socket.Bind(new IPEndPoint(address, port));
            socket.Listen(Backlog);
            SocketInheritance.KeepFromChildren(socket);
            socket.Blocking = false;
            m_socket = socket;
            m_boundPort = NetAddress.BoundPort(socket);
            m_boundIp = NetAddress.BoundIp(socket);
        }
        catch (SocketException)
        {
            socket.Dispose();
            m_socket = null;
        }
    }

    public bool IsOpen => m_socket != null;

    public ushort BoundPort => m_boundPort;

    /// The bound address, packed (NetAddress.PackIPv4); nought is every interface.
    public uint BoundIp => m_boundIp;

    /// One pending connection, or null when none is waiting. The caller OWNS what comes back.
    public TcpSocket? Accept()
    {
        if (m_socket == null)
        {
            return null;
        }

        try
        {
            Socket accepted = m_socket.Accept();
            SocketInheritance.KeepFromChildren(accepted);
            accepted.Blocking = false;
            return new TcpSocket(accepted);
        }
        catch (SocketException)
        {
            // WouldBlock, which is the ordinary "none waiting" on a non blocking listener.
            return null;
        }
        catch (ObjectDisposedException)
        {
            return null;
        }
    }

    public void Dispose() => m_socket?.Dispose();
}
