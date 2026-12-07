using System;
using System.Collections.Generic;

namespace Diligent.Net;

/// A socket on a simulated network. Send routes through the shared network, which applies the
/// conditions when its clock advances; Receive drains what the network has delivered here.
///
/// OWNED by its network.
public sealed class SimDatagramSocket : IDatagramSocket
{
    private readonly SimDatagramNetwork m_network;
    private readonly DatagramEndpoint m_endpoint;
    private readonly List<Received> m_received = [];

    /// Where the next drain starts. The list is only compacted once it empties, so draining a
    /// tick's worth is not quadratic in the number of datagrams.
    private int m_receivedHead;

    public SimDatagramSocket(SimDatagramNetwork network, DatagramEndpoint endpoint)
    {
        m_network = network;
        m_endpoint = endpoint;
    }

    public DatagramEndpoint LocalEndpoint => m_endpoint;

    public void Send(DatagramEndpoint destination, ReadOnlySpan<byte> data) =>
        m_network?.Route(m_endpoint, destination, data);

    public bool Receive(out DatagramEndpoint outFrom, List<byte> outData)
    {
        ArgumentNullException.ThrowIfNull(outData);

        if (m_receivedHead >= m_received.Count)
        {
            outFrom = default;
            return false;
        }

        Received entry = m_received[m_receivedHead];
        m_receivedHead++;
        outFrom = entry.From;
        outData.Clear();
        outData.AddRange(entry.Data);

        if (m_receivedHead >= m_received.Count)
        {
            m_received.Clear();
            m_receivedHead = 0;
        }

        return true;
    }

    /// The network hands a delivered datagram over. The queue entry is built HERE rather than by
    /// the network, so the entry type stays this socket's business.
    internal void Deliver(DatagramEndpoint from, List<byte> data)
    {
        Received entry = new Received
        {
            From = from,
        };

        entry.Data.AddRange(data);
        m_received.Add(entry);
    }

    /// One delivered datagram waiting to be drained.
    private sealed class Received
    {
        public DatagramEndpoint From;
        public List<byte> Data = [];
    }
}
