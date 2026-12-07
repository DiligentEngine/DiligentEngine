using System;
using System.Collections.Generic;

namespace Diligent.Net.Tls;

/// A bare TcpSocket as a stream (http://, ws://).
///
/// DISPOSABLE where the Beef's destructor deleted the socket it owned.
public sealed class PlainStream : INetByteStream, IDisposable
{
    /// What the socket did not take yet, from m_outHead.
    private readonly List<byte> m_out = [];

    /// OWNED.
    private readonly TcpSocket m_socket;

    private int m_outHead;
    private bool m_connected;
    private bool m_done;

    /// Takes OWNERSHIP of <paramref name="socket"/>.
    public PlainStream(TcpSocket socket)
    {
        ArgumentNullException.ThrowIfNull(socket);
        m_socket = socket;
    }

    public bool Ready => m_connected && !m_done;

    public string Failure { get; private set; } = string.Empty;

    public void Dispose() => m_socket.Dispose();

    public bool Pump()
    {
        if (m_done)
        {
            return false;
        }

        int status = NetByteStreams.Connecting(m_socket, ref m_connected);
        if (status < 0)
        {
            m_done = true;
            Failure = "the connection could not be made";
            return false;
        }

        if (status == 0)
        {
            return true;
        }

        if (!NetByteStreams.SendSome(m_socket, m_out, ref m_outHead))
        {
            m_done = true;
            Failure = "the connection closed while sending";
        }

        return !m_done;
    }

    public long Send(ReadOnlySpan<byte> data)
    {
        if (m_done)
        {
            return -1;
        }

        int unsent = m_out.Count - m_outHead;
        if ((unsent + data.Length) > NetByteStreams.MaxUnsentBytes)
        {
            m_done = true;
            Failure = $"the peer stopped reading ({unsent} bytes unsent)";
            return -1;
        }

        m_out.AddRange(data);
        if (m_connected && !NetByteStreams.SendSome(m_socket, m_out, ref m_outHead))
        {
            m_done = true;
            Failure = "the connection closed while sending";
            return -1;
        }

        return data.Length;
    }

    public long Receive(Span<byte> outData)
    {
        if (m_done)
        {
            return -1;
        }

        if (!m_connected)
        {
            return 0;
        }

        long n = m_socket.Receive(outData);
        if (n < 0)
        {
            m_done = true; // the peer closed (or the connection broke)
        }

        return n;
    }

    public void Close()
    {
        _ = NetByteStreams.SendSome(m_socket, m_out, ref m_outHead);
        m_socket.Close();
        m_done = true;
    }
}
