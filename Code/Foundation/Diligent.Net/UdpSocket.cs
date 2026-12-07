using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;

namespace Diligent.Net;

/// A real UDP socket presented as an IDatagramSocket.
///
/// This is what lets ReliableTransport, proven against the deterministic sim, run over an actual
/// network with NO protocol changes. Non blocking; IPv4 only.
public sealed class UdpSocket : IDatagramSocket, IDisposable
{
    /// Comfortably larger than the reliable transport's packet budget, so a datagram is never
    /// truncated by the receive buffer.
    private const int MaxDatagram = 2048;

    /// SIO_UDP_CONNRESET, _WSAIOW(IOC_VENDOR, 12). Spelled out because IOControlCode has no
    /// member for it.
    private const int SioUdpConnReset = unchecked((int)0x9800000C);

    private readonly byte[] m_scratch = new byte[MaxDatagram];
    private readonly Socket? m_socket;
    private readonly ushort m_boundPort;

    /// Binds to a port. Nought lets the operating system choose, and BoundPort then says which.
    /// Check IsOpen afterwards.
    public UdpSocket(ushort port = 0)
    {
        Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            socket.Bind(new IPEndPoint(IPAddress.Any, port));
            SocketInheritance.KeepFromChildren(socket);
            socket.Blocking = false;

            if (OperatingSystem.IsWindows())
            {
                // A datagram to a port nobody listens on comes back as an ICMP port-unreachable,
                // which Windows reports on the next receive as a connection reset: one client that
                // left would stop the frame's receive loop with the others' datagrams still
                // queued. Off.
                _ = socket.IOControl(SioUdpConnReset, new byte[4], null);
            }

            m_socket = socket;
            m_boundPort = NetAddress.BoundPort(socket);
        }
        catch (SocketException)
        {
            // A port another socket holds, which is an answer: IsOpen is false and the caller
            // picks another.
            socket.Dispose();
            m_socket = null;
        }
    }

    public bool IsOpen => m_socket != null;

    public ushort BoundPort => m_boundPort;

    /// Loopback plus the bound port: the address a peer ON THIS HOST connects to. A real remote
    /// needs the machine's public or LAN address, which comes from ResolveEndpoint.
    public DatagramEndpoint LocalEndpoint => NetAddress.MakeEndpoint(0x7F000001, m_boundPort);

    public void Send(DatagramEndpoint destination, ReadOnlySpan<byte> data)
    {
        if (m_socket == null)
        {
            return;
        }

        IPEndPoint to = new IPEndPoint(NetAddress.UnpackIPv4(NetAddress.EndpointIp(destination)),
            NetAddress.EndpointPort(destination));
        try
        {
            _ = m_socket.SendTo(data, to);
        }
        catch (SocketException)
        {
            // A failed send is a dropped datagram, which is exactly what this layer promises.
        }
    }

    public bool Receive(out DatagramEndpoint outFrom, List<byte> outData)
    {
        ArgumentNullException.ThrowIfNull(outData);

        outFrom = default;
        if (m_socket == null)
        {
            return false;
        }

        EndPoint from = new IPEndPoint(IPAddress.Any, 0);
        int received;
        while (true)
        {
            try
            {
                received = m_socket.ReceiveFrom(m_scratch, ref from);
            }
            catch (SocketException error)
            {
                // An earlier send's ICMP error, consumed: the next datagram is still there.
                if ((error.SocketErrorCode == SocketError.ConnectionReset)
                    || (error.SocketErrorCode == SocketError.NetworkReset))
                {
                    continue;
                }

                // WouldBlock is NOTHING WAITING, and so is any other failure here.
                //
                // The Beef had to tell an empty datagram apart from a closed stream, because its
                // socket read recvfrom's 0 as a close and the receive loop stopped on the first
                // empty datagram with every real packet behind it still queued. MEASURED: .NET
                // returns 0 for an empty datagram and raises WouldBlock for none waiting, so the
                // two cannot be confused and the special case has nothing to guard.
                return false;
            }

            break;
        }

        outData.Clear();
        if (received > 0)
        {
            outData.AddRange(m_scratch.AsSpan(0, received));
        }

        IPEndPoint sender = (IPEndPoint)from;
        outFrom = NetAddress.MakeEndpoint(NetAddress.PackIPv4(sender.Address),
            (ushort)sender.Port);
        return true;
    }

    public void Dispose() => m_socket?.Dispose();
}
