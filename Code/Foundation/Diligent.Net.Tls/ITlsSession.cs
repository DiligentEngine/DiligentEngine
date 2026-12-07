using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Net.Tls;

public enum TlsState : byte
{
    /// Keys not yet agreed: plaintext written now waits for Open.
    Handshaking,

    /// Data flows both ways.
    Open,

    /// The peer closed (close_notify), or Close was called.
    Closed,

    /// It failed; Failure says why.
    Failed,
}

/// One connection's TLS, either end, over whatever carries its bytes.
///
/// A session is a byte engine that never touches a socket (a "memory BIO"): the caller hands it
/// what arrived from the peer, takes what it must send, and reads and writes plaintext. So any
/// transport carries it (a TcpSocket, a test's in-memory pipe), two sessions wired together run
/// a whole handshake headlessly, and a backend is only the crypto. Single-threaded.
///
/// IDISPOSABLE, where the Beef's owner deleted it: a backend's session holds native crypto
/// state, and the streams below hand it back when they close rather than at a collection.
public interface ITlsSession : IDisposable
{
    TlsState State { get; }

    /// Why it failed, said for a person ("the certificate is not for example.com"); empty
    /// otherwise.
    string Failure { get; }

    /// The protocol ALPN agreed on; empty when none was.
    string AlpnChosen { get; }

    /// The TLS version agreed on (valid once Open).
    TlsVersion Version { get; }

    /// Bytes that arrived from the peer; the handshake moves on with them. An error when the
    /// session has failed (Failure says why).
    Result Receive(ReadOnlySpan<byte> fromPeer);

    /// Appends what must go to the peer to <paramref name="toPeer"/>; answers how many bytes.
    int TakeOutgoing(List<byte> toPeer);

    /// Up to plaintext.Length bytes the peer sent, decrypted; nought when none are ready.
    int Read(Span<byte> plaintext);

    /// Plaintext to send: encrypted into the outgoing bytes once Open (held until then).
    Result Write(ReadOnlySpan<byte> plaintext);

    /// Tells the peer the connection ends (close_notify); the session is Closed after.
    void Close();
}

/// Makes sessions; the caller owns each. A session made from a configuration that cannot work (a
/// key that does not parse, no roots to trust) comes back Failed, saying why, rather than null.
/// One thread at a time.
public interface ITlsBackend
{
    string Name { get; }

    ITlsSession CreateClient(TlsClientConfig config);

    ITlsSession CreateServer(TlsServerConfig config);
}
