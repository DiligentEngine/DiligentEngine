using System;
using System.Text;
using System.Threading;
using Diligent.Net;

namespace Diligent.Http;

/// A held Server-Sent Events connection.
///
/// The Beef made this REF COUNTED: the server held one reference, dropped when the peer went or
/// the server stopped, and the consumer held another and wrote for as long as it liked. The point
/// was that neither had to know when the other was finished, so a write after close was a safe
/// no-op returning false rather than a use after free.
///
/// The count has nothing to do here. The object lives as long as either side holds it, and a write
/// after Close finds a disposed socket, reports false and closes nothing twice. What the count was
/// protecting is what C# gives by construction; Close stays, because closing EARLY is a decision
/// the server still makes.
///
/// Safe from any ONE writer thread at a time. Writes are serialised against Close internally.
public sealed class SseStream
{
    /// How many one millisecond waits a partial send will tolerate before giving up. On loopback
    /// this is never reached; it exists so a wedged peer cannot block the writer forever.
    private const int SendPatience = 2000;

    private readonly Lock m_lock = new Lock();
    private readonly TcpSocket m_socket;

    /// Takes OWNERSHIP of the socket.
    public SseStream(TcpSocket socket) => m_socket = socket;

    public bool IsOpen
    {
        get
        {
            lock (m_lock)
            {
                return m_socket.IsOpen;
            }
        }
    }

    /// One event: an optional name, then one data field per line, then the blank line that
    /// terminates it. False once the peer is gone, and the stream closes itself.
    public bool WriteEvent(string eventName, string data)
    {
        lock (m_lock)
        {
            if (!m_socket.IsOpen)
            {
                return false;
            }

            StringBuilder payload = new StringBuilder();
            if (!string.IsNullOrEmpty(eventName))
            {
                _ = payload.Append("event: ").Append(eventName).Append('\n');
            }

            // One data field PER LINE: that is the framing rule, and a raw newline inside a field
            // would otherwise terminate the event early.
            string body = data ?? string.Empty;
            int lineStart = 0;
            for (int i = 0; i <= body.Length; i++)
            {
                if ((i == body.Length) || (body[i] == '\n'))
                {
                    _ = payload.Append("data: ").Append(body, lineStart, i - lineStart)
                        .Append('\n');
                    lineStart = i + 1;
                }
            }

            _ = payload.Append('\n');
            return SendAll(Encoding.UTF8.GetBytes(payload.ToString()));
        }
    }

    /// A comment line, which is the keep-alive idiom: it costs a few bytes and tells a proxy the
    /// stream is alive.
    public bool WriteComment(string text)
    {
        lock (m_lock)
        {
            if (!m_socket.IsOpen)
            {
                return false;
            }

            return SendAll(Encoding.UTF8.GetBytes(": " + text + "\n\n"));
        }
    }

    /// A liveness probe that READS rather than writes.
    ///
    /// A write into a freshly closed socket can still succeed, because the kernel buffers it until
    /// the reset arrives, so IsOpen alone lags behind reality. Reading is what notices promptly.
    /// False means the peer is gone and the stream has closed itself.
    public bool PollLive()
    {
        lock (m_lock)
        {
            if (!m_socket.IsOpen)
            {
                return false;
            }

            byte[] buffer = new byte[256];
            while (true)
            {
                long n = m_socket.Receive(buffer);

                // Would block: quiet, but alive.
                if (n == 0)
                {
                    return true;
                }

                if (n < 0)
                {
                    m_socket.Close();
                    return false;
                }

                // An event stream client has nothing to say. Discard and keep probing.
            }
        }
    }

    public void Close()
    {
        lock (m_lock)
        {
            m_socket.Close();
        }
    }

    /// Sends the whole buffer, tolerating partial writes. Closes and reports false when the peer
    /// is gone or has stopped reading for too long.
    private bool SendAll(byte[] bytes)
    {
        int sent = 0;
        int patience = SendPatience;
        while (sent < bytes.Length)
        {
            long n = m_socket.Send(bytes.AsSpan(sent));
            if (n < 0)
            {
                m_socket.Close();
                return false;
            }

            if (n == 0)
            {
                patience--;
                if (patience <= 0)
                {
                    m_socket.Close();
                    return false;
                }

                Thread.Sleep(1);
                continue;
            }

            sent += (int)n;
        }

        return true;
    }
}
