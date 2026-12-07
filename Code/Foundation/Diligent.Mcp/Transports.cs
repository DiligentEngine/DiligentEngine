using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace Diligent.Mcp;

/// The real pipe: standard input and standard output.
///
/// NOTHING but responses may reach standard output. A stray print corrupts the stream, so a host
/// has to send its logs to standard error.
public sealed class StdioTransport : ITransport
{
    public string? ReadLine()
    {
        StringBuilder line = new StringBuilder();
        bool sawAny = false;

        while (true)
        {
            int c = Console.In.Read();
            if (c < 0)
            {
                // A final line with no trailing newline is still a message.
                return sawAny ? line.ToString() : null;
            }

            sawAny = true;
            if (c == '\n')
            {
                return line.ToString();
            }

            // A carriage return is dropped, so a peer using CRLF does not leave one on the end of
            // every message.
            if (c != '\r')
            {
                _ = line.Append((char)c);
            }
        }
    }

    public void WriteLine(string line)
    {
        Console.Out.Write(line);
        Console.Out.Write('\n');
        Console.Out.Flush();
    }
}

/// Lines in, lines out. The transport for tests and for embedding a server in a process that
/// already has its own I/O.
public sealed class InMemoryTransport : ITransport
{
    private readonly List<string> m_input = [];
    private readonly List<string> m_output = [];
    private int m_cursor;

    public int OutputCount => m_output.Count;

    /// Queues an inbound line.
    public void Push(string line) => m_input.Add(line);

    public string? ReadLine()
    {
        if (m_cursor >= m_input.Count)
        {
            return null;
        }

        return m_input[m_cursor++];
    }

    public void WriteLine(string line) => m_output.Add(line);

    /// One captured line.
    public string Output(int index) => m_output[index];
}

/// The serve loop.
public static class McpServe
{
    /// Reads, dispatches and writes until the input stream ends.
    ///
    /// Single threaded on purpose: one message is handled at a time, so a tool sees a settled
    /// world rather than one another request is halfway through changing. A tool that is not
    /// finished is re-entered with the same line after a short sleep: stdio has no frame to pump,
    /// so this loop is the pump.
    public static void Serve(McpServer server, ITransport transport)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(transport);

        while (true)
        {
            string? line = transport.ReadLine();
            if (line == null)
            {
                return;
            }

            LineState state = server.HandleLine(line, out string response);
            while (state == LineState.NotFinished)
            {
                Thread.Sleep(1);
                state = server.HandleLine(line, out response);
            }

            // A notification produces no line at all.
            if (state == LineState.Answered)
            {
                transport.WriteLine(response);
            }
        }
    }
}
