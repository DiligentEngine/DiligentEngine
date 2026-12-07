using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;

namespace Diligent.Net.WebSocket;

/// The browser half of the client socket: the browser's own WebSocket.
///
/// THE BEEF BOUND emscripten's websocket.js BY HAND, six entry points and four event structs
/// that had to match the emsdk's header field for field, under `#if BF_PLATFORM_WASM`.
/// `ClientWebSocket` IS the browser's WebSocket on a browser build, so the binding has no
/// counterpart here and the standing rule applies: where .NET has the facility, the binding
/// goes. The CONTRACT is kept, because that is what a session sees: open before the handshake
/// completes, a send before it queues, received frames wait for a Receive, and the failure
/// reason is as much as the page is told.
///
/// The Beef's callbacks ran on the browser's event loop, which is the frame runner's thread, so
/// its queues needed no lock. A task completion here can land on any thread, so both queues are
/// locked. Text frames are ignored, as there: the wire is binary.
internal sealed class BrowserWebSocketTransport : IWebSocketClientTransport
{
    private readonly ClientWebSocket m_socket = new ClientWebSocket();
    private readonly CancellationTokenSource m_cancellation = new CancellationTokenSource();
    private readonly object m_lock = new object();

    /// Sends made before the socket opened, in order.
    private readonly List<byte[]> m_pending = [];
    private readonly Queue<byte[]> m_received = [];

    private bool m_open;
    private bool m_failed;
    private bool m_disposed;
    private string m_failure = string.Empty;

    public BrowserWebSocketTransport(WebSocketClientConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        if (!WebSocketClientConfig.IsRequestTextSafe(config.Host)
            || !WebSocketClientConfig.IsRequestTextSafe(config.Path))
        {
            Fail("the host or path holds a space or a control character");
            return;
        }

        string path = (config.Path.Length == 0) ? "/" : config.Path;
        string url = string.Create(CultureInfo.InvariantCulture,
            $"{(config.Secure ? "wss" : "ws")}://{config.Host}:{config.Port}{path}");

        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? address))
        {
            Fail("the address is not a ws:// or wss:// URL");
            return;
        }

        _ = Task.Run(() => RunAsync(address));
    }

    /// Created and not yet failed. TRUE BEFORE THE HANDSHAKE COMPLETES, which is the point:
    /// the caller may send immediately and the queue holds it.
    public bool IsOpen
    {
        get
        {
            lock (m_lock)
            {
                return !m_failed && !m_disposed;
            }
        }
    }

    /// Whether the handshake has actually completed, for a caller that wants to wait.
    public bool IsConnected
    {
        get
        {
            lock (m_lock)
            {
                return m_open && !m_failed;
            }
        }
    }

    public string Failure
    {
        get
        {
            lock (m_lock)
            {
                return m_failure;
            }
        }
    }

    public void Send(ReadOnlySpan<byte> data)
    {
        byte[] copy = data.ToArray();
        lock (m_lock)
        {
            if (m_failed || m_disposed)
            {
                return;
            }

            if (!m_open)
            {
                m_pending.Add(copy);
                return;
            }
        }

        SendNow(copy);
    }

    public bool Receive(List<byte> outData)
    {
        ArgumentNullException.ThrowIfNull(outData);

        byte[] payload;
        lock (m_lock)
        {
            if (m_received.Count == 0)
            {
                return false;
            }

            payload = m_received.Dequeue();
        }

        outData.Clear();
        outData.AddRange(payload);
        return true;
    }

    public void Dispose()
    {
        lock (m_lock)
        {
            if (m_disposed)
            {
                return;
            }

            m_disposed = true;
        }

        m_cancellation.Cancel();
        m_socket.Dispose();
        m_cancellation.Dispose();
    }

    private void Fail(string why)
    {
        lock (m_lock)
        {
            if (m_failed)
            {
                return;
            }

            m_failed = true;
            m_open = false;
            m_failure = why;
        }
    }

    private void SendNow(byte[] payload)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await m_socket.SendAsync(payload, WebSocketMessageType.Binary, true,
                    m_cancellation.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException
                or ObjectDisposedException or InvalidOperationException)
            {
                Fail("the WebSocket connection failed or closed");
            }
        });
    }

    private async Task RunAsync(Uri address)
    {
        List<byte[]> queued;
        try
        {
            await m_socket.ConnectAsync(address, m_cancellation.Token).ConfigureAwait(false);

            lock (m_lock)
            {
                m_open = true;
                queued = [.. m_pending];
                m_pending.Clear();
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException
            or ObjectDisposedException or InvalidOperationException)
        {
            Fail("the WebSocket connection failed or closed");
            return;
        }

        // Everything held back during the handshake, in the order it was written.
        foreach (byte[] payload in queued)
        {
            SendNow(payload);
        }

        await ReadAsync().ConfigureAwait(false);
    }

    private async Task ReadAsync()
    {
        byte[] chunk = new byte[4096];
        List<byte> message = [];
        try
        {
            while (!m_cancellation.IsCancellationRequested)
            {
                ValueWebSocketReceiveResult got = await m_socket
                    .ReceiveAsync(chunk.AsMemory(), m_cancellation.Token)
                    .ConfigureAwait(false);

                if (got.MessageType == WebSocketMessageType.Close)
                {
                    Fail("the WebSocket connection failed or closed");
                    return;
                }

                // The wire is binary; a stray text message is ignored, as the Beef ignored one.
                if (got.MessageType == WebSocketMessageType.Text)
                {
                    message.Clear();
                    continue;
                }

                message.AddRange(chunk.AsSpan(0, got.Count));
                if (!got.EndOfMessage)
                {
                    continue;
                }

                lock (m_lock)
                {
                    m_received.Enqueue([.. message]);
                }

                message.Clear();
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException
            or ObjectDisposedException or InvalidOperationException)
        {
            Fail("the WebSocket connection failed or closed");
        }
    }
}
