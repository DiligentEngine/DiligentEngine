using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Http;
using Diligent.Net.Tls;

namespace Diligent.Net.WebSocket;

/// One websocket to a host's gateway, presented as an IDatagramSocket.
///
/// This is the other end of WebSocketServerGateway. Each binary frame is one datagram and
/// there is only ever one remote, so the session, reliability and replication layers above
/// cannot tell it from a UDP socket and need no branch of their own. In a browser it is the
/// browser's WebSocket; natively it is this module's own client over a plain or TLS stream, so
/// a desktop or Deck player can join a host that only speaks wss.
///
/// The handshake is ASYNC either way. A send before the upgrade QUEUES rather than being
/// dropped, which is not a nicety: the session fires its connect packet the instant it is
/// created, well inside the handshake latency, and dropping that one packet costs a whole
/// connect timeout before anything retries. Natively the name lookup in the constructor blocks,
/// as a UDP join's does.
///
/// THE BEEF WAS ONE TYPE WITH TWO `#if` HALVES, compiled to one of them. This assembly ships
/// both and picks at run time on `OperatingSystem.IsBrowser()`, as every other platform branch
/// in the port does, so the halves are two implementations behind this one public type. The
/// browser half is `System.Net.WebSockets.ClientWebSocket`, which in a browser build IS the
/// browser's WebSocket, rather than the Beef's hand written binding to emscripten's
/// websocket.js: where .NET has the facility, the binding goes.
public sealed class WebSocketClientSocket : IDatagramSocket, IDisposable
{
    private readonly IWebSocketClientTransport m_transport;

    /// Dials ws:// or wss://host:port/path. Natively the name lookup blocks; in a browser the
    /// browser resolves the host and does its own TLS. Check IsOpen.
    public WebSocketClientSocket(WebSocketClientConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        m_transport = OperatingSystem.IsBrowser()
            ? new BrowserWebSocketTransport(config)
            : new NativeWebSocketTransport(config);
    }

    /// The one remote. The server gateway numbers its clients from one, so the client end takes
    /// two for its own local endpoint and never collides.
    public static DatagramEndpoint ServerEndpoint => WebSocketEndpoint.Make(1);

    public DatagramEndpoint LocalEndpoint => WebSocketEndpoint.Make(2);

    /// Made and not failed. TRUE BEFORE THE UPGRADE COMPLETES: the caller may send at once and
    /// the queue holds it.
    public bool IsOpen => m_transport.IsOpen;

    /// The upgrade done: sends go at once.
    public bool IsConnected => m_transport.IsConnected;

    /// Why it failed or closed, said for a person; empty while it lives.
    public string Failure => m_transport.Failure;

    public void Send(DatagramEndpoint destination, ReadOnlySpan<byte> data) =>
        m_transport.Send(data);

    public bool Receive(out DatagramEndpoint outFrom, List<byte> outData)
    {
        ArgumentNullException.ThrowIfNull(outData);

        outFrom = default;
        if (!m_transport.Receive(outData))
        {
            return false;
        }

        outFrom = ServerEndpoint;
        return true;
    }

    /// A UDP socket holds nothing per remote and nor does this: there is one remote, and
    /// Dispose is what ends it.
    public void CloseRemote(DatagramEndpoint remote)
    {
    }

    public void Dispose() => m_transport.Dispose();
}

/// One half of the client socket: what differs between the browser and a native host.
internal interface IWebSocketClientTransport : IDisposable
{
    bool IsOpen { get; }

    bool IsConnected { get; }

    string Failure { get; }

    void Send(ReadOnlySpan<byte> data);

    /// One queued datagram into outData. False when none is waiting.
    bool Receive(List<byte> outData);
}

/// The native half: the client side of RFC 6455 over a plain or TLS stream. The upgrade
/// request goes at once (a TLS stream holds it until its handshake ends), the 101 is checked
/// against the key, then masked frames out and unmasked frames in. Pumped from Receive, which
/// the session drains every frame, as the hybrid socket pumps its gateway.
internal sealed class NativeWebSocketTransport : IWebSocketClientTransport
{
    private readonly WebSocketFrameParser m_frames = new WebSocketFrameParser(false);
    private readonly WsFrame m_scratchFrame = new WsFrame();

    /// Datagrams sent before the upgrade, in order.
    private readonly List<byte[]> m_pending = [];
    private readonly List<byte[]> m_received = [];

    private readonly Stopwatch m_sinceStart = Stopwatch.StartNew();
    private readonly double m_upgradeSeconds;

    /// Masking keys and the handshake key: unpredictable to a page script is what the RFC asks
    /// (they defeat cache poisoning through proxies), so seeded from the system's entropy; over
    /// wss the TLS layer makes the mask moot.
    private readonly Core.Random m_random = Core.Random.FromSystemEntropy();

    /// The Sec-WebSocket-Key sent.
    private readonly string m_key = string.Empty;

    private INetByteStream? m_stream;

    /// Live until the upgrade completes.
    private HttpMessageParser? m_handshake;

    private int m_receivedHead;
    private bool m_upgraded;
    private bool m_failed;
    private string m_failure = string.Empty;

    public NativeWebSocketTransport(WebSocketClientConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        m_upgradeSeconds = config.UpgradeTimeoutSeconds;

        // A config made by hand (not by ParseAddress) is checked too: its host and path go into
        // the request as they are.
        if (!WebSocketClientConfig.IsRequestTextSafe(config.Host)
            || !WebSocketClientConfig.IsRequestTextSafe(config.Path))
        {
            Fail("the host or path holds a space or a control character");
            return;
        }

        if (config.Secure && (config.Tls == null))
        {
            Fail("wss needs a TLS backend, and none was given");
            return;
        }

        TcpSocket socket = TcpSocket.Connect(config.Host, config.Port);
        if (!socket.IsOpen)
        {
            socket.Dispose();
            Fail(string.Create(CultureInfo.InvariantCulture,
                $"'{config.Host}' could not be found"));
            return;
        }

        if (config.Secure)
        {
            TlsClientConfig tls = new TlsClientConfig
            {
                ServerName = config.Host,
                Trust = config.Trust,
            };
            tls.Roots.Pem = config.TrustedPem;
            tls.Alpn.Add("http/1.1");
            m_stream = new TlsStream(socket, config.Tls!.CreateClient(tls));
        }
        else
        {
            m_stream = new PlainStream(socket);
        }

        byte[] nonce = new byte[16];
        for (int i = 0; i < nonce.Length; i += 4)
        {
            uint r = m_random.NextU32();
            nonce[i] = (byte)r;
            nonce[i + 1] = (byte)(r >> 8);
            nonce[i + 2] = (byte)(r >> 16);
            nonce[i + 3] = (byte)(r >> 24);
        }

        m_key = Convert.ToBase64String(nonce);
        m_handshake = new HttpMessageParser(HttpMessageMode.Response, 4096);

        string path = (config.Path.Length == 0) ? "/" : config.Path;
        string request = string.Create(CultureInfo.InvariantCulture,
            $"GET {path} HTTP/1.1\r\nHost: {config.Host}:{config.Port}\r\n"
            + $"Upgrade: websocket\r\nConnection: Upgrade\r\n"
            + $"Sec-WebSocket-Key: {m_key}\r\nSec-WebSocket-Version: 13\r\n\r\n");
        if (m_stream.Send(Encoding.UTF8.GetBytes(request)) < 0)
        {
            Fail("the connection closed before the upgrade went");
        }
    }

    public bool IsOpen => (m_stream != null) && !m_failed;

    public bool IsConnected => m_upgraded && !m_failed;

    public string Failure => m_failure;

    public void Send(ReadOnlySpan<byte> data)
    {
        if (m_failed || (m_stream == null))
        {
            return;
        }

        if (!m_upgraded)
        {
            m_pending.Add(data.ToArray());
            return;
        }

        SendFrame(WsOpcode.Binary, data);
    }

    public bool Receive(List<byte> outData)
    {
        ArgumentNullException.ThrowIfNull(outData);

        if ((m_receivedHead >= m_received.Count) && (m_stream != null))
        {
            m_received.Clear();
            m_receivedHead = 0;
            Pump();
        }

        if (m_receivedHead >= m_received.Count)
        {
            return false;
        }

        byte[] payload = m_received[m_receivedHead];
        m_receivedHead++;
        outData.Clear();
        outData.AddRange(payload);
        return true;
    }

    public void Dispose()
    {
        if (m_stream == null)
        {
            return;
        }

        if (m_upgraded && !m_failed)
        {
            SendFrame(WsOpcode.Close, default);
        }

        m_stream.Close();
        (m_stream as IDisposable)?.Dispose();
        m_stream = null;
    }

    private void Fail(string why)
    {
        if (m_failed)
        {
            return;
        }

        m_failed = true;
        m_failure = why;
    }

    private void SendFrame(WsOpcode opcode, ReadOnlySpan<byte> payload)
    {
        List<byte> frame = [];
        WebSocketFrame.Encode(opcode, payload, true, m_random.NextU32(), frame);
        if (m_stream!.Send(CollectionsMarshal.AsSpan(frame)) < 0)
        {
            Fail("the connection closed");
        }
    }

    /// The 101, checked: the status, the upgrade, and the accept key for ours.
    private void Upgrade()
    {
        if (m_handshake!.Status != 101)
        {
            Fail(string.Create(CultureInfo.InvariantCulture,
                $"the server answered {m_handshake.Status} instead of upgrading to a WebSocket"));
            return;
        }

        string accept = HttpHeader.Find(m_handshake.Headers, "Sec-WebSocket-Accept");
        if (!string.Equals(accept, WebSocketHandshake.ComputeAccept(m_key),
            StringComparison.Ordinal))
        {
            Fail("the server's upgrade does not answer this client's key");
            return;
        }

        m_upgraded = true;
        m_handshake = null;
        foreach (byte[] datagram in m_pending)
        {
            SendFrame(WsOpcode.Binary, datagram);
        }

        m_pending.Clear();
    }

    private void Pump()
    {
        if (m_failed)
        {
            return;
        }

        bool alive = m_stream!.Pump();
        byte[] chunk = new byte[4096];
        while (!m_failed)
        {
            long got = m_stream.Receive(chunk);
            if (got < 0)
            {
                Closed();
                return;
            }

            if (got == 0)
            {
                break;
            }

            int offset = 0;
            if (!m_upgraded)
            {
                // The whole read at once; what follows the 101's head (frames sent with it) is
                // left past Consumed for the frame parser.
                while ((offset < got) && !m_upgraded && !m_failed)
                {
                    HttpParseState state =
                        m_handshake!.Push(chunk.AsSpan(offset, (int)got - offset));
                    offset += m_handshake.Consumed;
                    if (state == HttpParseState.Failed)
                    {
                        Fail("the server's answer is not HTTP");
                    }
                    else if (state == HttpParseState.Complete)
                    {
                        Upgrade();
                    }
                }

                if (!m_upgraded)
                {
                    continue;
                }
            }

            m_frames.Push(chunk.AsSpan(offset, (int)got - offset));
            if (m_frames.Failed)
            {
                Fail("the server sent a frame this client does not take");
                return;
            }

            while (!m_failed && m_frames.Next(m_scratchFrame))
            {
                switch (m_scratchFrame.Opcode)
                {
                    case WsOpcode.Binary:
                        m_received.Add([.. m_scratchFrame.Payload]);
                        break;

                    case WsOpcode.Ping:
                        SendFrame(WsOpcode.Pong,
                            CollectionsMarshal.AsSpan(m_scratchFrame.Payload));
                        break;

                    case WsOpcode.Pong:
                        break;

                    case WsOpcode.Close:
                        SendFrame(WsOpcode.Close, default);
                        Fail("the server closed the connection");
                        break;

                    case WsOpcode.Continuation:
                    case WsOpcode.Text:
                    default:
                        Fail("the server sent a frame this client does not take");
                        break;
                }
            }
        }

        if (!alive && !m_failed)
        {
            Closed();
        }

        if (!m_upgraded && !m_failed
            && (m_sinceStart.Elapsed.TotalSeconds > m_upgradeSeconds))
        {
            Fail("the server did not upgrade the connection in time (is it a WebSocket host, "
                + "and ws or wss as asked?)");
        }
    }

    /// The stream ended: its own reason, or the server closing.
    private void Closed()
    {
        string why = m_stream!.Failure;
        Fail((why.Length == 0) ? "the server closed the connection" : why);
    }
}
