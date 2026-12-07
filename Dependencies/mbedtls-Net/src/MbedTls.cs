using System.Runtime.InteropServices;

namespace MbedTls;

/*
 * Mbed TLS - TLS 1.2 and 1.3, X.509 certificates, and the PSA crypto beneath them.
 *
 * Source: https://github.com/Mbed-TLS/mbedtls (release mbedtls-4.2.0)
 * License: Apache-2.0 OR GPL-2.0-or-later, taken under Apache-2.0 (see mbedtls/LICENSE and
 * mbedtls/tf-psa-crypto/LICENSE).
 *
 * Mbed TLS passes its contexts as structs whose layout follows its configuration, which a hand
 * written binding cannot track, so mbedtls-c/ keeps every Mbed TLS type on the C side behind
 * plain arguments and opaque handles, and this binds that. The surface grows with what the
 * engine's TLS backend needs.
 *
 * A session never touches a socket: bytes from the peer go in (mbedtlsc_session_receive), bytes
 * for the peer come out (mbedtlsc_session_take_outgoing), and plaintext is read and written. A
 * negative return is Mbed TLS's own error code, which mbedtlsc_strerror says in words.
 */
public static unsafe partial class MbedTlsNative
{
    /// mbedtlsc_session_handshake's answers besides an error code (negative).
    public const int MBEDTLSC_HANDSHAKE_DONE = 0;

    /// More bytes from the peer, or bytes to send first.
    public const int MBEDTLSC_HANDSHAKE_WANTS = 1;

    /// The peer's certificate failed its checks; verify_info says why.
    public const int MBEDTLSC_HANDSHAKE_REFUSED = 2;

    /// What mbedtlsc_session_read leaves in its code when it reads nothing.
    public const int MBEDTLSC_READ_NONE = 0;
    public const int MBEDTLSC_READ_CLOSED = 1;

    /// The crypto library did not start (positive, as no Mbed TLS error is).
    public const int MBEDTLSC_NOT_STARTED = 1;

    private const string LibraryName = "mbedtls-c";

    /// Starts the crypto library once, thread-safely (on Windows the alternate threading
    /// functions first, as Mbed TLS requires). Every later call answers the first's result.
    /// Nonzero when started.
    [LibraryImport(LibraryName)]
    public static partial int mbedtlsc_start();

    /// The library's version, "4.2.0". Static storage.
    [LibraryImport(LibraryName)]
    public static partial byte* mbedtlsc_version();

    /// SHA-256 of `length` bytes into `out` (32 bytes) through PSA. Nonzero when hashed.
    [LibraryImport(LibraryName)]
    public static partial int mbedtlsc_sha256(byte* data, nuint length, byte* @out);

    /// Mbed TLS's words for an error code, NUL-terminated into `out`.
    [LibraryImport(LibraryName)]
    public static partial void mbedtlsc_strerror(int code, byte* @out, nuint size);

    // ---- sessions: one connection's TLS over in-memory buffers ------------------------------

    /// Server 0 for a client, 1 for a server; versions 2 (TLS 1.2) or 3 (TLS 1.3). Null only out
    /// of memory; a configuration that failed leaves `outCode` nonzero.
    [LibraryImport(LibraryName)]
    public static partial void* mbedtlsc_session_create(int server, int minimum, int maximum,
        byte** alpn, int alpnCount, int* outCode);

    [LibraryImport(LibraryName)]
    public static partial void mbedtlsc_session_destroy(void* session);

    [LibraryImport(LibraryName)]
    public static partial void mbedtlsc_session_add_roots_pem(void* session, byte* pem,
        nuint length);

    [LibraryImport(LibraryName)]
    public static partial void mbedtlsc_session_add_root_der(void* session, byte* der,
        nuint length);

    [LibraryImport(LibraryName)]
    public static partial int mbedtlsc_session_root_count(void* session);

    /// Verify 0 checks nothing (tests only), 1 requires the chain to reach the roots.
    [LibraryImport(LibraryName)]
    public static partial void mbedtlsc_session_verify(void* session, int verify);

    /// 0, or an error code with `outStage` 0 (the chain), 1 (the key) or 2 (the pair refused).
    [LibraryImport(LibraryName)]
    public static partial int mbedtlsc_session_own_certificate(void* session, byte* chainPem,
        nuint chainLength, byte* keyPem, nuint keyLength, int* outStage);

    [LibraryImport(LibraryName)]
    public static partial int mbedtlsc_session_setup(void* session);

    [LibraryImport(LibraryName)]
    public static partial int mbedtlsc_session_set_hostname(void* session, byte* name);

    [LibraryImport(LibraryName)]
    public static partial void mbedtlsc_session_receive(void* session, byte* bytes, nuint length);

    [LibraryImport(LibraryName)]
    public static partial nuint mbedtlsc_session_outgoing(void* session);

    [LibraryImport(LibraryName)]
    public static partial nuint mbedtlsc_session_take_outgoing(void* session, byte* @out,
        nuint capacity);

    [LibraryImport(LibraryName)]
    public static partial int mbedtlsc_session_handshake(void* session);

    [LibraryImport(LibraryName)]
    public static partial void mbedtlsc_session_verify_info(void* session, byte* @out,
        nuint size);

    /// Bytes read, or 0 with `outCode` MBEDTLSC_READ_* or an error code.
    [LibraryImport(LibraryName)]
    public static partial int mbedtlsc_session_read(void* session, byte* @out, nuint capacity,
        int* outCode);

    [LibraryImport(LibraryName)]
    public static partial int mbedtlsc_session_write(void* session, byte* bytes, nuint length);

    [LibraryImport(LibraryName)]
    public static partial int mbedtlsc_session_close_notify(void* session);

    /// Null when ALPN agreed on none.
    [LibraryImport(LibraryName)]
    public static partial byte* mbedtlsc_session_alpn(void* session);

    /// 3 for TLS 1.3, 2 for TLS 1.2.
    [LibraryImport(LibraryName)]
    public static partial int mbedtlsc_session_version(void* session);

    // ---- certificates -----------------------------------------------------------------------

    /// A self-signed certificate for `name`, valid from `notBefore` to `notAfter` (UTC,
    /// "YYYYMMDDhhmmss"), with a new P-256 key: both PEM, NUL-terminated. 0, or nonzero with
    /// `outStage` saying where (0 start, 1 key made, 2 key copied, 3 certificate, 4 key written).
    [LibraryImport(LibraryName)]
    public static partial int mbedtlsc_self_signed_certificate(byte* name, byte* notBefore,
        byte* notAfter, byte* certificatePem, nuint certificateSize, byte* keyPem, nuint keySize,
        int* outStage);
}
