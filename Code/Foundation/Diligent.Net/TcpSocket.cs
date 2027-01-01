using System;
using System.Net;
using System.Net.Sockets;

namespace Diligent.Net;

/// A connected TCP stream: a client connection, or one a listener accepted.
///
/// For the HTTP, WebSocket and debugger transports, NOT for the UDP game transport. IPv4 only.
public sealed class TcpSocket : IDisposable
{
    private Socket? m_socket;
    private bool m_connectFailed;
    private bool m_connected;

    /// An unconnected socket. Connect fills one in.
    public TcpSocket()
    {
    }

    /// Adopts an already connected socket, taking OWNERSHIP of it.
    public TcpSocket(Socket adopted)
    {
        m_socket = adopted;
        m_connected = true;
    }

    public bool IsOpen => m_socket != null;

    /// One when connected, nought while still connecting, minus one when it failed.
    public int ConnectStatus
    {
        get
        {
            if (m_connectFailed || (m_socket == null))
            {
                return -1;
            }

            if (m_connected)
            {
                return 1;
            }

            // NOT Socket.Connected, which is the state after the last call and stays false for a
            // connect that completes in the background. A connect has settled when the socket is
            // writable or in error; writable with an error pending is a refusal.
            try
            {
                if (m_socket.Poll(0, SelectMode.SelectError))
                {
                    m_connectFailed = true;
                    return -1;
                }

                if (!m_socket.Poll(0, SelectMode.SelectWrite))
                {
                    return 0;
                }

                int error = (int)m_socket.GetSocketOption(SocketOptionLevel.Socket,
                    SocketOptionName.Error)!;
                if (error != 0)
                {
                    m_connectFailed = true;
                    return -1;
                }

                m_connected = true;
                return 1;
            }
            catch (SocketException)
            {
                m_connectFailed = true;
                return -1;
            }
            catch (ObjectDisposedException)
            {
                return -1;
            }
        }
    }

    /// The socket underneath, for a caller that needs to poll several at once.
    public Socket? Handle => m_socket;

    /// Starts a connect to a host and port and returns at once: poll ConnectStatus until it
    /// settles. The host may be a dotted quad or a name; THE NAME LOOKUP BLOCKS, so this belongs at
    /// a connect edge rather than in a frame. The connect itself does not: a server that refuses
    /// or never answers would otherwise stop the calling thread for seconds.
    ///
    /// Not open when the host does not resolve.
    public static TcpSocket Connect(string host, ushort port)
    {
        TcpSocket result = new TcpSocket();
        if (!NetAddress.ResolveHostIPv4(host, out uint ip))
        {
            result.m_connectFailed = true;
            return result;
        }

        Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream,
            ProtocolType.Tcp);
        SocketInheritance.KeepFromChildren(socket);
        socket.Blocking = false;
        try
        {
            socket.Connect(new IPEndPoint(NetAddress.UnpackIPv4(ip), port));
            result.m_connected = true;
        }
        catch (SocketException error) when ((error.SocketErrorCode == SocketError.WouldBlock)
            || (error.SocketErrorCode == SocketError.InProgress))
        {
            // Under way: the usual answer of a connect that does not block.
        }
        catch (SocketException)
        {
            socket.Dispose();
            result.m_connectFailed = true;
            return result;
        }

        result.m_socket = socket;
        return result;
    }

    /// Bytes sent, which MAY BE FEWER than asked for; nought means try again, and minus one means
    /// the peer is gone.
    public long Send(ReadOnlySpan<byte> data)
    {
        if (m_socket == null)
        {
            return -1;
        }

        try
        {
            return m_socket.Send(data);
        }
        catch (SocketException error)
        {
            // The send buffer is full, which is BACKPRESSURE and not a failure. Reporting it as an
            // error would make a caller abandon a live connection.
            return (error.SocketErrorCode == SocketError.WouldBlock) ? 0 : -1;
        }
        catch (ObjectDisposedException)
        {
            return -1;
        }
    }

    /// Bytes read; nought means nothing yet, and minus one means closed.
    public long Receive(Span<byte> outData)
    {
        if (m_socket == null)
        {
            return -1;
        }

        try
        {
            int received = m_socket.Receive(outData);

            // A stream's zero IS the close, unlike a datagram socket's: the peer shut down its
            // side and there is nothing more coming.
            return (received == 0) ? -1 : received;
        }
        catch (SocketException error)
        {
            // NOTHING YET is not the same as GONE, and the whole non blocking model rests on the
            // difference: a caller that cannot tell them apart drops every live connection on its
            // first quiet read.
            return (error.SocketErrorCode == SocketError.WouldBlock) ? 0 : -1;
        }
        catch (ObjectDisposedException)
        {
            return -1;
        }
    }

    public void Close()
    {
        m_socket?.Dispose();
        m_socket = null;
        m_connected = false;
    }

    public void Dispose() => Close();
}
