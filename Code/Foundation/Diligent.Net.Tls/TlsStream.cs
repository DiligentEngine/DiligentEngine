using System;
using System.Collections.Generic;

namespace Diligent.Net.Tls;

/// A TcpSocket carrying a TLS session (https://, wss://): the session's bytes to and from the
/// socket, the socket's connect first. Plaintext sent before the handshake ends waits in the
/// session.
///
/// DISPOSABLE where the Beef's destructor deleted the socket and the session it owned.
public sealed class TlsStream : INetByteStream, IDisposable
{
    /// Ciphertext the socket did not take yet, from m_outHead.
    private readonly List<byte> m_out = [];

    /// OWNED.
    private readonly TcpSocket m_socket;

    private int m_outHead;
    private bool m_connected;
    private bool m_socketGone;
    private string m_failure = string.Empty;

    /// Takes OWNERSHIP of <paramref name="socket"/> and <paramref name="session"/>.
    public TlsStream(TcpSocket socket, ITlsSession session)
    {
        ArgumentNullException.ThrowIfNull(socket);
        ArgumentNullException.ThrowIfNull(session);

        m_socket = socket;
        Session = session;
    }

    /// BORROWED: the stream's own.
    public ITlsSession Session { get; }

    public bool Ready => m_connected && !m_socketGone && (Session.State == TlsState.Open);

    public string Failure => (m_failure.Length != 0) ? m_failure : Session.Failure;

    public void Dispose()
    {
        Session.Dispose();
        m_socket.Dispose();
    }

    public bool Pump()
    {
        if ((Session.State == TlsState.Failed) || m_socketGone)
        {
            return false;
        }

        int status = NetByteStreams.Connecting(m_socket, ref m_connected);
        if (status < 0)
        {
            m_socketGone = true;
            m_failure = "the connection could not be made";
            return false;
        }

        if (status == 0)
        {
            return true;
        }

        _ = Flush();

        Span<byte> buffer = stackalloc byte[16 * 1024];
        while (!m_socketGone)
        {
            long n = m_socket.Receive(buffer);
            if (n == 0)
            {
                break;
            }

            if (n < 0)
            {
                m_socketGone = true;
                break;
            }

            _ = Session.Receive(buffer[..(int)n]);
        }

        _ = Flush(); // the handshake's answers
        TlsState state = Session.State;
        return (state != TlsState.Failed) && (state != TlsState.Closed) && !m_socketGone;
    }

    public long Send(ReadOnlySpan<byte> data)
    {
        TlsState state = Session.State;
        if (m_socketGone || (state == TlsState.Failed) || (state == TlsState.Closed))
        {
            return -1;
        }

        if (Session.Write(data).IsError)
        {
            return -1;
        }

        _ = Flush();

        // A peer that stopped reading: the ciphertext would pile up without end.
        int unsent = m_out.Count - m_outHead;
        if (unsent > NetByteStreams.MaxUnsentBytes)
        {
            m_socketGone = true;
            m_failure = $"the peer stopped reading ({unsent} bytes unsent)";
            return -1;
        }

        return data.Length;
    }

    public long Receive(Span<byte> outData)
    {
        int n = Session.Read(outData);
        if (n > 0)
        {
            return n;
        }

        TlsState state = Session.State;
        if ((state == TlsState.Failed) || (state == TlsState.Closed) || m_socketGone)
        {
            return -1;
        }

        return 0;
    }

    public void Close()
    {
        Session.Close();
        _ = Flush(); // the close_notify
        m_socket.Close();
        m_socketGone = true;
    }

    /// The session's bytes to the socket; false when the socket is gone.
    private bool Flush()
    {
        _ = Session.TakeOutgoing(m_out);
        if (!m_connected || m_socketGone)
        {
            return !m_socketGone;
        }

        if (!NetByteStreams.SendSome(m_socket, m_out, ref m_outHead))
        {
            m_socketGone = true;
        }

        return !m_socketGone;
    }
}
