using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.Http;

/// An incremental HTTP/1.1 parser, for a request or a response.
///
/// Push bytes as they arrive; once Complete, the pieces are readable. A STRICT SUBSET: CRLF
/// framing, a capped head, and a caller-set body cap. A request's body is Content-Length only: a
/// chunked request fails rather than being half supported (the server's contract), because a wrong
/// body boundary is worse than a refusal. A response's body is Content-Length, chunked (what real
/// servers send, which the client reads), or read UNTIL THE PEER CLOSES, which is what the
/// connection-close model leaves as the only other framing. A response that carries no body (204,
/// 304, 1xx, or one to a HEAD: SetNoBody) is Complete at its head.
public sealed class HttpMessageParser
{
    /// The head cap. Sixteen kibibytes is far past any legitimate request line and header block,
    /// and bounds what an unauthenticated peer can make us buffer.
    private const int MaxHeadBytes = 16 * 1024;

    private readonly HttpMessageMode m_mode;
    private readonly int m_maxBody;

    /// Encoded bytes not yet decoded.
    private readonly List<byte> m_chunkRaw = [];

    /// Head accumulation. Emptied once the head is parsed; the body goes to m_body.
    private readonly List<byte> m_buffer = [];

    private readonly List<HttpHeader> m_headers = [];
    private readonly List<byte> m_body = [];

    private HttpParseState m_state = HttpParseState.NeedMore;
    private bool m_headParsed;
    private bool m_bodyUntilClose;
    private int m_bodyExpected;
    private bool m_noBody;
    private bool m_chunked;

    /// SetNoBody: kept across an interim (1xx) response.
    private bool m_headRequest;

    private bool m_tooLarge;
    private Chunk m_chunk = Chunk.Size;
    private int m_chunkLeft;

    /// Where the head terminator's search resumes in m_buffer.
    private int m_scanFrom;

    /// Consumed.
    private int m_consumed;

    private string m_method = string.Empty;
    private string m_target = string.Empty;
    private int m_status;

    /// Body bytes TakeBody moved out.
    private int m_bodyTaken;

    public HttpMessageParser(HttpMessageMode mode, int maxBodyBytes = 16 * 1024 * 1024)
    {
        m_mode = mode;
        m_maxBody = maxBodyBytes;
    }

    private enum Chunk : byte
    {
        /// A chunk's size line next.
        Size,

        /// m_chunkLeft bytes of data, then CRLF.
        Data,

        /// After the last (0) chunk: trailer lines to the blank one.
        Trailers,
    }

    public HttpParseState State => m_state;

    /// Failed because the body is larger than the cap, not because it is malformed.
    public bool TooLarge => m_tooLarge;

    // Request mode.
    public string Method => m_method;

    public string Target => m_target;

    // Response mode.
    public int Status => m_status;

    // Both.
    public List<HttpHeader> Headers => m_headers;

    public List<byte> Body => m_body;

    /// Whether the head has been read (status and headers known).
    public bool HeadParsed => m_headParsed;

    /// The body's length as its head gives it (Content-Length), or -1 when it does not (chunked,
    /// or read until the peer closes).
    public long BodyLength =>
        (m_headParsed && !m_chunked && !m_bodyUntilClose) ? m_bodyExpected : -1;

    /// How many bytes of the last Push belong to the message: all of them until it completes, and
    /// on the Push that completes it, those before what follows it (a WebSocket's first frames
    /// after the upgrade's head), which the parser does not keep.
    public int Consumed => m_consumed;

    /// The body so far, taken or kept.
    private int BodySoFar => m_bodyTaken + m_body.Count;

    /// Response mode: the request was a HEAD, so the response has headers alone.
    public void SetNoBody()
    {
        m_noBody = true;
        m_headRequest = true;
    }

    /// Response mode, to stream a body: moves the body decoded so far into outBody (replacing what
    /// it held), so the parser keeps none of it. Completion and the cap still count every byte,
    /// taken or not.
    public void TakeBody(List<byte> outBody)
    {
        ArgumentNullException.ThrowIfNull(outBody);

        outBody.Clear();
        outBody.AddRange(m_body);
        m_bodyTaken += m_body.Count;
        m_body.Clear();
    }

    /// Feeds bytes. The returned state is also what State reports afterwards.
    public HttpParseState Push(ReadOnlySpan<byte> bytes)
    {
        if (m_state != HttpParseState.NeedMore)
        {
            return m_state;
        }

        m_consumed = bytes.Length;

        if (!m_headParsed)
        {
            m_buffer.AddRange(bytes);
            if (m_buffer.Count > MaxHeadBytes)
            {
                m_state = HttpParseState.Failed;
                return m_state;
            }

            int headEnd = FindHeadEnd();
            if (headEnd < 0)
            {
                return m_state;
            }

            // Whatever followed the blank line is already body.
            byte[] spill = m_buffer.GetRange(headEnd, m_buffer.Count - headEnd).ToArray();
            m_buffer.RemoveRange(headEnd, m_buffer.Count - headEnd);

            if (!ParseHead())
            {
                m_state = HttpParseState.Failed;
                return m_state;
            }

            // An interim response (100 Continue, 103 Early Hints) comes before the real one, which
            // follows it on the same connection: it is passed over, not taken as the answer. 101
            // is final: what follows it is another protocol's.
            if ((m_mode == HttpMessageMode.Response) && (m_status >= 100) && (m_status < 200)
                && (m_status != 101))
            {
                m_status = 0;
                m_headers.Clear();
                m_noBody = m_headRequest;
                m_bodyUntilClose = false;
                m_bodyExpected = 0;
                m_chunked = false;
                m_buffer.Clear();
                m_scanFrom = 0;
                int used = bytes.Length - spill.Length;
                HttpParseState next = Push(spill);
                m_consumed += used;
                return next;
            }

            m_headParsed = true;
            m_buffer.Clear();
            if (m_noBody)
            {
                // What follows the head is not this message's.
                m_consumed = bytes.Length - spill.Length;
                m_state = HttpParseState.Complete;
                return m_state;
            }

            (m_chunked ? m_chunkRaw : m_body).AddRange(spill);
        }
        else
        {
            (m_chunked ? m_chunkRaw : m_body).AddRange(bytes);
        }

        if (m_chunked)
        {
            return DecodeChunks();
        }

        if (BodySoFar > m_maxBody)
        {
            m_tooLarge = true;
            m_state = HttpParseState.Failed;
            return m_state;
        }

        // Close delimited: there is no length to reach, so only the peer closing ends it.
        if (m_bodyUntilClose)
        {
            return m_state;
        }

        if (BodySoFar >= m_bodyExpected)
        {
            // Drop any over-read: bytes past the body are not this message's, not kept and not
            // counted consumed.
            m_consumed = bytes.Length - int.Min(bytes.Length, BodySoFar - m_bodyExpected);
            int keep = m_bodyExpected - m_bodyTaken;
            if (m_body.Count > keep)
            {
                m_body.RemoveRange(keep, m_body.Count - keep);
            }

            m_state = HttpParseState.Complete;
        }

        return m_state;
    }

    /// The peer closed. A close-delimited response body is now whole; anything else was cut off
    /// mid message.
    public HttpParseState OnPeerClosed()
    {
        if (m_state != HttpParseState.NeedMore)
        {
            return m_state;
        }

        m_state = (m_headParsed && m_bodyUntilClose)
            ? HttpParseState.Complete
            : HttpParseState.Failed;
        return m_state;
    }

    /// Digits only. False on empty, on anything else, and on a value that would overflow, because
    /// a Content-Length is attacker supplied.
    private static bool ParseUnsigned(ReadOnlySpan<char> text, out ulong outValue)
    {
        outValue = 0;
        if (text.IsEmpty)
        {
            return false;
        }

        ulong value = 0;
        foreach (char c in text)
        {
            if ((c < '0') || (c > '9'))
            {
                return false;
            }

            if (value > ((ulong.MaxValue - 9) / 10))
            {
                return false;
            }

            value = (value * 10) + (ulong)(c - '0');
        }

        outValue = value;
        return true;
    }

    /// The offset just past the blank line ending the head, or minus one when it has not arrived
    /// yet.
    private int FindHeadEnd()
    {
        // From where the last search stopped (less the terminator's length, which may straddle two
        // pushes): a head arriving a byte at a time is scanned once, not once per byte.
        for (int i = m_scanFrom; (i + 3) < m_buffer.Count; i++)
        {
            if ((m_buffer[i] == '\r') && (m_buffer[i + 1] == '\n') && (m_buffer[i + 2] == '\r')
                && (m_buffer[i + 3] == '\n'))
            {
                return i + 4;
            }
        }

        m_scanFrom = (m_buffer.Count >= 3) ? (m_buffer.Count - 3) : 0;
        return -1;
    }

    private bool ParseHead()
    {
        // The head is ASCII by definition, and Latin1 maps each byte to the same code point, so a
        // byte the specification does not allow still compares as itself rather than becoming a
        // replacement character the way a UTF-8 decode would.
        string head = Encoding.Latin1.GetString(m_buffer.ToArray());
        int lineStart = 0;
        bool firstLine = true;

        while (lineStart < head.Length)
        {
            int lineEnd = lineStart;
            while (((lineEnd + 1) < head.Length)
                && !((head[lineEnd] == '\r') && (head[lineEnd + 1] == '\n')))
            {
                lineEnd++;
            }

            string line = head[lineStart..lineEnd];
            lineStart = lineEnd + 2;

            // The blank line ends the head.
            if (line.Length == 0)
            {
                break;
            }

            if (firstLine)
            {
                firstLine = false;
                if (!ParseFirstLine(line))
                {
                    return false;
                }

                continue;
            }

            if (!ParseHeaderLine(line))
            {
                return false;
            }
        }

        return ParseBodyFraming();
    }

    /// Request: METHOD SP TARGET SP HTTP/1.x. Response: HTTP/1.x SP STATUS SP REASON.
    private bool ParseFirstLine(string line)
    {
        int firstSpace = 0;
        while ((firstSpace < line.Length) && (line[firstSpace] != ' '))
        {
            firstSpace++;
        }

        int secondSpace = firstSpace + 1;
        while ((secondSpace < line.Length) && (line[secondSpace] != ' '))
        {
            secondSpace++;
        }

        // Both separators must be PRESENT and have something after them. "complete garbage" clears
        // a `secondSpace > Length` check, because the scan stops exactly at the end, and the
        // version read below then runs one past it. A response may omit the reason phrase
        // ("HTTP/1.1 204"): only the request form needs the third part.
        if ((firstSpace >= line.Length)
            || ((m_mode == HttpMessageMode.Request) && (secondSpace >= line.Length)))
        {
            return false;
        }

        if (m_mode == HttpMessageMode.Request)
        {
            string version = line[(secondSpace + 1)..];

            // HTTP/1.x only. A 0.9 or 2 request is not something this subset can answer.
            if (!version.StartsWith("HTTP/1.", StringComparison.Ordinal))
            {
                return false;
            }

            m_method = line[..firstSpace];
            m_target = line[(firstSpace + 1)..secondSpace];
            return (m_method.Length != 0) && (m_target.Length != 0);
        }

        if (!line.StartsWith("HTTP/1.", StringComparison.Ordinal))
        {
            return false;
        }

        if (!ParseUnsigned(line.AsSpan((firstSpace + 1)..secondSpace), out ulong status)
            || (status > 999))
        {
            return false;
        }

        m_status = (int)status;
        return true;
    }

    private bool ParseHeaderLine(string line)
    {
        int colon = 0;
        while ((colon < line.Length) && (line[colon] != ':'))
        {
            colon++;
        }

        // An empty name, or no colon at all, is not a header.
        if ((colon == 0) || (colon >= line.Length))
        {
            return false;
        }

        m_headers.Add(new HttpHeader(line[..colon], line[(colon + 1)..].Trim()));
        return true;
    }

    private bool ParseBodyFraming()
    {
        // A response with no body: complete at its head (Push sees m_noBody).
        if ((m_mode == HttpMessageMode.Response)
            && (m_noBody || (m_status == 204) || (m_status == 304)
                || ((m_status >= 100) && (m_status < 200))))
        {
            m_noBody = true;
            return true;
        }

        // Chunked: a response's, which servers send. A chunked REQUEST stays outside the server's
        // subset, as does any other transfer coding: guessing at one would mean guessing where the
        // message ends.
        string transfer = HttpHeader.Find(m_headers, "Transfer-Encoding");
        if (transfer.Length != 0)
        {
            if ((m_mode != HttpMessageMode.Response)
                || !transfer.Contains("chunked", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            m_chunked = true;
            return true;
        }

        string contentLength = HttpHeader.Find(m_headers, "Content-Length");
        if (contentLength.Length != 0)
        {
            if (!ParseUnsigned(contentLength, out ulong expected))
            {
                return false;
            }

            if (expected > (ulong)m_maxBody)
            {
                m_tooLarge = true;
                return false;
            }

            m_bodyExpected = (int)expected;
            return true;
        }

        // No length on a response means read until close. A request without one has no body.
        if (m_mode == HttpMessageMode.Response)
        {
            m_bodyUntilClose = true;
        }

        return true;
    }

    /// The chunked bytes so far into m_body: hex sizes (an extension after ';' ignored), each
    /// chunk's data and CRLF, then the trailers to the blank line, which are dropped.
    private HttpParseState DecodeChunks()
    {
        int at = 0;
        while (m_state == HttpParseState.NeedMore)
        {
            if (m_chunk == Chunk.Size)
            {
                if (!NextLine(ref at, out string sizeLine))
                {
                    break;
                }

                int size = 0;
                int digits = 0;
                foreach (char c in sizeLine)
                {
                    if (c == ';')
                    {
                        break;
                    }

                    int v;
                    if ((c >= '0') && (c <= '9'))
                    {
                        v = c - '0';
                    }
                    else if ((c >= 'a') && (c <= 'f'))
                    {
                        v = c - 'a' + 10;
                    }
                    else if ((c >= 'A') && (c <= 'F'))
                    {
                        v = c - 'A' + 10;
                    }
                    else if ((c == ' ') || (c == '\t'))
                    {
                        continue;
                    }
                    else
                    {
                        m_state = HttpParseState.Failed;
                        return m_state;
                    }

                    // A size no body here reaches.
                    if (++digits > 15)
                    {
                        m_state = HttpParseState.Failed;
                        return m_state;
                    }

                    size = (size * 16) + v;
                }

                if (digits == 0)
                {
                    m_state = HttpParseState.Failed;
                    return m_state;
                }

                if (size == 0)
                {
                    m_chunk = Chunk.Trailers;
                    continue;
                }

                if (BodySoFar + size > m_maxBody)
                {
                    m_tooLarge = true;
                    m_state = HttpParseState.Failed;
                    return m_state;
                }

                m_chunk = Chunk.Data;
                m_chunkLeft = size;
            }
            else if (m_chunk == Chunk.Data)
            {
                // The chunk and its CRLF not all here yet.
                if (m_chunkRaw.Count - at < m_chunkLeft + 2)
                {
                    break;
                }

                m_body.AddRange(m_chunkRaw.GetRange(at, m_chunkLeft));
                at += m_chunkLeft;
                if ((m_chunkRaw[at] != '\r') || (m_chunkRaw[at + 1] != '\n'))
                {
                    m_state = HttpParseState.Failed;
                    return m_state;
                }

                at += 2;
                m_chunk = Chunk.Size;
            }
            else
            {
                if (!NextLine(ref at, out string trailer))
                {
                    break;
                }

                if (trailer.Length == 0)
                {
                    m_state = HttpParseState.Complete;
                }
            }
        }

        // Keep what is not decoded yet.
        if (at > 0)
        {
            m_chunkRaw.RemoveRange(0, at);
        }

        if (m_chunkRaw.Count > MaxHeadBytes + m_maxBody)
        {
            m_state = HttpParseState.Failed;
        }

        return m_state;
    }

    /// The CRLF-ended line of m_chunkRaw starting at at, moving past it; false when it has not all
    /// arrived.
    private bool NextLine(ref int at, out string outLine)
    {
        outLine = string.Empty;
        for (int i = at; (i + 1) < m_chunkRaw.Count; i++)
        {
            if ((m_chunkRaw[i] == '\r') && (m_chunkRaw[i + 1] == '\n'))
            {
                outLine = Encoding.Latin1.GetString(m_chunkRaw.GetRange(at, i - at).ToArray());
                at = i + 2;
                return true;
            }
        }

        return false;
    }
}
