using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Net.WebSocket;

/// ONE datagram socket carrying both native UDP peers and browser websocket peers.
///
/// This is the whole point of the module. A browser cannot open a raw UDP socket, so its only
/// game usable transport is a websocket over TCP; presenting both behind the datagram seam
/// means the session, reliability and replication layers above CANNOT TELL THEM APART and
/// need no branch of their own.
///
/// The reliability layer runs unchanged over a websocket. TCP already guarantees delivery, so
/// the resends simply never fire: acks still flow, which is redundant but correct, and that
/// is cheaper than a second protocol path to keep honest.
public sealed class WebSocketHybridSocket : IDatagramSocket, IDisposable
{
    private readonly UdpSocket m_udp;
    private readonly WsGatewayEvent m_scratchEvent = new WsGatewayEvent();

    /// Binds the UDP socket and the websocket listener. Either port may be nought to let the
    /// operating system choose; with <paramref name="tls"/> the listener speaks wss://. Check
    /// IsOpen.
    public WebSocketHybridSocket(ushort udpPort, ushort webSocketPort, WebSocketTls? tls = null)
    {
        m_udp = new UdpSocket(udpPort);
        Gateway = new WebSocketServerGateway(webSocketPort, tls);
    }

    public bool IsOpen => m_udp.IsOpen && Gateway.IsOpen;

    public ushort BoundPort => m_udp.BoundPort;

    public ushort WebSocketBoundPort => Gateway.BoundPort;

    public WebSocketServerGateway Gateway { get; }

    public DatagramEndpoint LocalEndpoint => m_udp.LocalEndpoint;

    public void Send(DatagramEndpoint destination, ReadOnlySpan<byte> data)
    {
        if (WebSocketEndpoint.IsWebSocket(destination))
        {
            Gateway.SendBinary(WebSocketEndpoint.Client(destination), data);
        }
        else
        {
            m_udp.Send(destination, data);
        }
    }

    public bool Receive(out DatagramEndpoint outFrom, List<byte> outData)
    {
        ArgumentNullException.ThrowIfNull(outData);

        if (m_udp.Receive(out outFrom, outData))
        {
            return true;
        }

        // The session drains Receive to exhaustion every frame, so pumping the gateway here
        // keeps it serviced without adding an update hook to the datagram seam.
        Gateway.Pump();

        while (Gateway.Poll(m_scratchEvent))
        {
            // Presence at the session level comes from session packets, not from the TCP
            // connection coming and going.
            if (m_scratchEvent.Kind != WsGatewayEventKind.Message)
            {
                continue;
            }

            outFrom = WebSocketEndpoint.Make(m_scratchEvent.Client);
            outData.Clear();
            outData.AddRange(CollectionsMarshal.AsSpan(m_scratchEvent.Payload));
            return true;
        }

        outFrom = default;
        return false;
    }

    /// The transport dropped the peer at a WebSocket address: its client is closed.
    public void CloseRemote(DatagramEndpoint remote)
    {
        if (WebSocketEndpoint.IsWebSocket(remote))
        {
            Gateway.DisconnectClient(WebSocketEndpoint.Client(remote));
        }
    }

    public void Dispose()
    {
        Gateway.Dispose();
        m_udp.Dispose();
    }
}
