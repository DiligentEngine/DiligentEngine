# mbedtls.Net

What this binds, where it came from, and why none of Mbed TLS's own types appear in it.

| | |
|---|---|
| upstream | [Mbed TLS](https://github.com/Mbed-TLS/mbedtls), release `mbedtls-4.2.0` |
| licence | Apache-2.0 OR GPL-2.0-or-later, taken under Apache-2.0; the text beside the sources in `mbedtls/LICENSE` and `mbedtls/tf-psa-crypto/LICENSE` |
| native half | HERE, moved in when the Beef binding was deleted. `mbedtls-c` is the shim, and builds `mbedtls-c` for every target. |
| translated from | `mbedtls-Beef/src/MbedTls.bf`, in git history, declaration for declaration |

## Why a C shim rather than a direct binding

Mbed TLS passes its contexts as **structs whose layout follows its configuration**: which ciphers
are compiled in, which features, which threading. A hand written binding cannot track that, and a
layout that drifts between the library and the binding is a crash with no symptom at the call.

So `mbedtls-c` keeps every Mbed TLS type on the C side and offers plain arguments and opaque
handles. This binds that shim, not Mbed TLS. The same arrangement as `bc7enc-Beef` and
`msdfgen-Beef`, and the surface grows with what the engine's TLS backend needs rather than
covering the library.

## The surface

Twenty-four entry points, in four groups.

- **Starting**: `mbedtlsc_start` (once per process, thread-safely, with Windows' alternate
  threading functions first as Mbed TLS requires), `mbedtlsc_version`, `mbedtlsc_strerror`.
- **Hashing**: `mbedtlsc_sha256`, through PSA. It is here because it is the cheapest proof the
  PSA layer compiled, linked and runs.
- **Sessions**: one connection's TLS over **in-memory buffers**. A session never touches a
  socket: bytes from the peer go in with `mbedtlsc_session_receive`, bytes for the peer come out
  with `mbedtlsc_session_take_outgoing`, and plaintext is read and written. That is what lets the
  engine put TLS behind its own `INetByteStream` seam, so the HTTP client and the WebSocket
  client are written once for http and https, ws and wss.
- **Certificates**: `mbedtlsc_self_signed_certificate`, a new P-256 key and a certificate for a
  name, both PEM. For tests and for a host with no certificate authority.

## A negative return is Mbed TLS's own error code

Every `int` the shim answers is either one of its own `MBEDTLSC_*` constants, which are zero or
positive, or an Mbed TLS error code, which is negative. `mbedtlsc_strerror` turns one into the
words a failure message carries. `MBEDTLSC_NOT_STARTED` is positive for exactly that reason: no
Mbed TLS error is.

## What the suite pins

The Beef's probe checked three things, and they are all here: the crypto starts, starting again
answers the same, the version is the vendored release, and SHA-256 of `"abc"` is FIPS 180-2's one
block vector.

The rest is the half the probe never reached, and it is the half a TLS backend rests on:

- a self-signed certificate comes back as two PEM blocks;
- a client and a server **shake hands over nothing but byte buffers**, agree TLS 1.3 and an ALPN
  protocol, exchange plaintext both ways, and the client's `close_notify` reaches the server as a
  close rather than as an error;
- a client given the **wrong** root refuses the server's certificate and `verify_info` says why.

That last pair is what a backend's "connected" and "the certificate is not trusted" paths are
written against, so they are pinned here rather than discovered in the first consumer.

## The handshake is pumped, and the pump is bounded

Both ends are driven in rounds: handshake, move whatever is waiting across, handshake the other
end, move back. The suite's loop stops after 64 rounds, because a handshake that stops making
progress has to **fail** the case rather than hang it.
