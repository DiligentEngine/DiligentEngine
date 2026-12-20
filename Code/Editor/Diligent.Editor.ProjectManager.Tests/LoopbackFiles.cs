using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Net;

namespace Diligent.Editor.ProjectManager.Tests;

/// A loopback HTTP server for the cases, pumped on the case's thread: it answers each connection
/// once with the file its path names (200, the bytes) or a 404, then closes.
internal sealed class LoopbackFiles : IDisposable
{
    private readonly TcpListener m_listener = new TcpListener(0, true);

    private readonly List<ServedFile> m_files = [];

    private readonly List<Connection> m_connections = [];

    internal ushort Port => m_listener.BoundPort;

    /// The URL `path` is served at ("/samples.json").
    internal string Url(string path) =>
        string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{Port}{path}");

    internal void Serve(string path, ReadOnlySpan<byte> body) =>
        m_files.Add(new ServedFile(path, body.ToArray()));

    internal void Serve(string path, string text) => Serve(path, Encoding.UTF8.GetBytes(text));

    internal void Pump()
    {
        for (TcpSocket? socket = m_listener.Accept(); socket != null;
            socket = m_listener.Accept())
        {
            m_connections.Add(new Connection { Socket = socket });
        }

        byte[] buffer = new byte[4096];
        foreach (Connection c in m_connections)
        {
            if (c.Socket == null)
            {
                continue;
            }

            for (long n = c.Socket.Receive(buffer); n > 0; n = c.Socket.Receive(buffer))
            {
                _ = c.Request.Append(Encoding.UTF8.GetString(buffer, 0, (int)n));
            }

            if ((c.Reply.Count == 0)
                && c.Request.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                Answer(c);
            }

            while (c.Sent < c.Reply.Count)
            {
                long n = c.Socket.Send(
                    System.Runtime.InteropServices.CollectionsMarshal.AsSpan(c.Reply)[c.Sent..]);
                if (n <= 0)
                {
                    break;
                }

                c.Sent += (int)n;
            }

            if ((c.Reply.Count != 0) && (c.Sent == c.Reply.Count))
            {
                // Closed: the body is all there.
                c.Socket.Dispose();
                c.Socket = null;
            }
        }
    }

    public void Dispose()
    {
        foreach (Connection c in m_connections)
        {
            c.Socket?.Dispose();
            c.Socket = null;
        }

        m_connections.Clear();
        m_listener.Dispose();
    }

    private void Answer(Connection c)
    {
        // "GET /path HTTP/1.1": the path between the first two spaces.
        string request = c.Request.ToString();
        int start = request.IndexOf(' ', StringComparison.Ordinal);
        int end = (start >= 0)
            ? request.IndexOf(' ', start + 1)
            : -1;
        string path = ((start >= 0) && (end > start))
            ? request[(start + 1)..end]
            : string.Empty;

        ServedFile? found = null;
        foreach (ServedFile file in m_files)
        {
            if (file.Path == path)
            {
                found = file;
            }
        }

        string head = (found != null)
            ? string.Create(CultureInfo.InvariantCulture,
                $"HTTP/1.1 200 OK\r\nContent-Length: {found.Body.Length}\r\nConnection: close\r\n\r\n")
            : "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
        c.Reply.AddRange(Encoding.UTF8.GetBytes(head));
        if (found != null)
        {
            c.Reply.AddRange(found.Body);
        }
    }

    private sealed class ServedFile(string path, byte[] body)
    {
        public string Path { get; } = path;

        public byte[] Body { get; } = body;
    }

    private sealed class Connection
    {
        public TcpSocket? Socket;

        public int Sent;

        public StringBuilder Request { get; } = new StringBuilder();

        public List<byte> Reply { get; } = [];
    }
}
