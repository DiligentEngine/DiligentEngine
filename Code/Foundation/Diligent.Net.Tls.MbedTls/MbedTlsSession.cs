namespace Diligent.Net.Tls.MbedTls;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core;
using static global::MbedTls.MbedTlsNative;

/// One connection's TLS through Mbed TLS, over the shim's in-memory buffers.
///
/// The Beef wrapped this whole file in `#if !BF_PLATFORM_WASM`. Nothing here is guarded: a web
/// build does not REFERENCE the project, which is the same statement made once in the build
/// rather than at the top of every file, and the browser does its own TLS.
public sealed unsafe class MbedTlsSession : ITlsSession
{
    /// Plaintext written before Open.
    private readonly List<byte> m_pending = [];

    /// OWNED: the shim's session, freed with this.
    private void* m_session;

    private TlsState m_state = TlsState.Handshaking;
    private string m_failure = string.Empty;
    private string m_alpn = string.Empty;

    public TlsState State => m_state;

    public string Failure => m_failure;

    public string AlpnChosen => m_alpn;

    public TlsVersion Version =>
        ((m_session != null) && (mbedtlsc_session_version(m_session) == 3))
            ? TlsVersion.Tls13
            : TlsVersion.Tls12;

    /// Mbed TLS's words for an error code ("SSL - ..."), for a failure's message.
    public static string ErrorText(int code)
    {
        if (code == MBEDTLSC_NOT_STARTED)
        {
            return "the crypto library did not start";
        }

        byte[] buffer = new byte[200];
        fixed (byte* text = buffer)
        {
            mbedtlsc_strerror(code, text, (nuint)buffer.Length);
            return Utf8(text);
        }
    }

    public void SetUpClient(TlsClientConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        if (!Common(0, config.Minimum, config.Maximum, config.Alpn))
        {
            return;
        }

        if (config.Trust == TlsTrust.InsecureForTests)
        {
            mbedtlsc_session_verify(m_session, 0);
        }
        else
        {
            TlsRoots system = new TlsRoots();
            string rootsFrom = (config.Trust == TlsTrust.System)
                ? TlsSystemRoots.Load(system)
                : string.Empty;
            TlsRoots roots = (config.Trust == TlsTrust.System) ? system : config.Roots;

            // A bundle may hold a certificate this build cannot read: the rest still count.
            if (roots.Pem.Length != 0)
            {
                byte[] pem = Encoding.UTF8.GetBytes(roots.Pem);
                fixed (byte* bytes = pem)
                {
                    mbedtlsc_session_add_roots_pem(m_session, bytes, (nuint)pem.Length);
                }
            }

            foreach (byte[] der in roots.Der)
            {
                fixed (byte* bytes = der)
                {
                    mbedtlsc_session_add_root_der(m_session, bytes, (nuint)der.Length);
                }
            }

            if (mbedtlsc_session_root_count(m_session) == 0)
            {
                Fail(config.Trust == TlsTrust.System
                    ? string.Create(CultureInfo.InvariantCulture,
                        $"no trusted roots: the system's were not found ({rootsFrom})")
                    : "no trusted roots: none of the given certificates could be read");
                return;
            }

            mbedtlsc_session_verify(m_session, 1);
        }

        if (!Setup())
        {
            return;
        }

        if ((config.ServerName.Length == 0) && (config.Trust != TlsTrust.InsecureForTests))
        {
            Fail("a client needs the server's name to check its certificate against");
            return;
        }

        if (config.ServerName.Length != 0)
        {
            byte[] name = Terminated(config.ServerName);
            int code;
            fixed (byte* bytes = name)
            {
                code = mbedtlsc_session_set_hostname(m_session, bytes);
            }

            if (code != 0)
            {
                Fail("the server name was refused", code);
                return;
            }
        }

        Advance(); // the ClientHello
    }

    public void SetUpServer(TlsServerConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        if (!Common(1, config.Minimum, config.Maximum, config.Alpn))
        {
            return;
        }

        byte[] chain = Encoding.UTF8.GetBytes(config.CertificateChainPem);
        byte[] key = Encoding.UTF8.GetBytes(config.PrivateKeyPem);
        int stage;
        int code;
        fixed (byte* chainBytes = chain)
        fixed (byte* keyBytes = key)
        {
            int outStage = 0;
            code = mbedtlsc_session_own_certificate(m_session, chainBytes, (nuint)chain.Length,
                keyBytes, (nuint)key.Length, &outStage);
            stage = outStage;
        }

        if (code != 0)
        {
            switch (stage)
            {
                case 0:
                    Fail("the certificate chain could not be read", code);
                    break;

                case 1:
                    Fail("the private key could not be read", code);
                    break;

                default:
                    Fail("the certificate and key were refused", code);
                    break;
            }

            return;
        }

        _ = Setup(); // the server waits for the ClientHello
    }

    public Result Receive(ReadOnlySpan<byte> fromPeer)
    {
        if (m_state == TlsState.Failed)
        {
            return Result.Fail(ErrorCode.Internal);
        }

        if (!fromPeer.IsEmpty)
        {
            fixed (byte* bytes = fromPeer)
            {
                mbedtlsc_session_receive(m_session, bytes, (nuint)fromPeer.Length);
            }
        }

        Advance();
        return (m_state == TlsState.Failed) ? Result.Fail(ErrorCode.Internal) : Result.Ok;
    }

    public int TakeOutgoing(List<byte> toPeer)
    {
        ArgumentNullException.ThrowIfNull(toPeer);

        if (m_session == null)
        {
            return 0;
        }

        int count = (int)mbedtlsc_session_outgoing(m_session);
        if (count == 0)
        {
            return 0;
        }

        // The Beef grew the list uninitialised and wrote into it; SetCount is that, and the
        // span is how the write reaches the storage.
        int start = toPeer.Count;
        CollectionsMarshal.SetCount(toPeer, start + count);
        Span<byte> into = CollectionsMarshal.AsSpan(toPeer)[start..];
        fixed (byte* bytes = into)
        {
            return (int)mbedtlsc_session_take_outgoing(m_session, bytes, (nuint)count);
        }
    }

    public int Read(Span<byte> plaintext)
    {
        if ((m_state != TlsState.Open) || plaintext.IsEmpty)
        {
            return 0;
        }

        int read;
        int code = 0;
        fixed (byte* bytes = plaintext)
        {
            int outCode = 0;
            read = mbedtlsc_session_read(m_session, bytes, (nuint)plaintext.Length, &outCode);
            code = outCode;
        }

        if (read > 0)
        {
            return read;
        }

        if (code == MBEDTLSC_READ_CLOSED)
        {
            m_state = TlsState.Closed;
        }
        else if (code != MBEDTLSC_READ_NONE)
        {
            Fail("reading failed", code);
        }

        return 0;
    }

    public Result Write(ReadOnlySpan<byte> plaintext)
    {
        if ((m_state == TlsState.Failed) || (m_state == TlsState.Closed))
        {
            return Result.Fail(ErrorCode.Internal);
        }

        if (m_state == TlsState.Handshaking)
        {
            m_pending.AddRange(plaintext);
            return Result.Ok;
        }

        return WriteNow(plaintext);
    }

    public void Close()
    {
        if (m_state == TlsState.Open)
        {
            _ = mbedtlsc_session_close_notify(m_session);
        }

        if (m_state != TlsState.Failed)
        {
            m_state = TlsState.Closed;
        }
    }

    /// Frees the shim's session, where the Beef's destructor did. The seam is IDisposable for
    /// exactly this: native crypto state handed back when the stream closes rather than at a
    /// collection.
    public void Dispose()
    {
        if (m_session == null)
        {
            return;
        }

        mbedtlsc_session_destroy(m_session);
        m_session = null;
    }

    private static int ToMbed(TlsVersion version) => (version == TlsVersion.Tls13) ? 3 : 2;

    /// A string as NUL-terminated UTF-8, which is what every `const char*` here takes.
    private static byte[] Terminated(string text)
    {
        byte[] bytes = new byte[Encoding.UTF8.GetByteCount(text) + 1];
        _ = Encoding.UTF8.GetBytes(text, bytes);
        return bytes;
    }

    private static string Utf8(byte* text)
    {
        if (text is null)
        {
            return string.Empty;
        }

        int length = 0;
        while (text[length] != 0)
        {
            length++;
        }

        return Encoding.UTF8.GetString(text, length);
    }

    private void Fail(string what, int code) =>
        Fail(string.Create(CultureInfo.InvariantCulture, $"{what}: {ErrorText(code)}"));

    private void Fail(string why)
    {
        m_state = TlsState.Failed;
        m_failure = why;
    }

    private bool Common(int server, TlsVersion minimum, TlsVersion maximum, List<string> alpn)
    {
        int code = 0;

        // Every name NUL-terminated, and an array of pointers into them. All of it has to stay
        // put for the one call, which the Beef got from `CStr()` on strings it already held and
        // this gets from pinning each one.
        byte[][] names = new byte[alpn.Count][];
        for (int i = 0; i < alpn.Count; i++)
        {
            names[i] = Terminated(alpn[i]);
        }

        GCHandle[] pins = new GCHandle[names.Length];
        try
        {
            byte** pointers = names.Length == 0
                ? null
                : (byte**)NativeMemory.Alloc((nuint)names.Length, (nuint)sizeof(byte*));
            try
            {
                for (int i = 0; i < names.Length; i++)
                {
                    pins[i] = GCHandle.Alloc(names[i], GCHandleType.Pinned);
                    pointers![i] = (byte*)pins[i].AddrOfPinnedObject();
                }

                m_session = mbedtlsc_session_create(server, ToMbed(minimum), ToMbed(maximum),
                    pointers, names.Length, &code);
            }
            finally
            {
                if (pointers != null)
                {
                    NativeMemory.Free(pointers);
                }
            }
        }
        finally
        {
            foreach (GCHandle pin in pins)
            {
                if (pin.IsAllocated)
                {
                    pin.Free();
                }
            }
        }

        if (m_session == null)
        {
            Fail("the TLS session could not be made: out of memory");
            return false;
        }

        if (code == MBEDTLSC_NOT_STARTED)
        {
            Fail("the crypto library did not start");
            return false;
        }

        if (code != 0)
        {
            Fail("the TLS configuration could not be made", code);
            return false;
        }

        return true;
    }

    private bool Setup()
    {
        int code = mbedtlsc_session_setup(m_session);
        if (code != 0)
        {
            Fail("the TLS session could not be made", code);
            return false;
        }

        return true;
    }

    private Result WriteNow(ReadOnlySpan<byte> plaintext)
    {
        if (plaintext.IsEmpty)
        {
            return Result.Ok;
        }

        int code;
        fixed (byte* bytes = plaintext)
        {
            code = mbedtlsc_session_write(m_session, bytes, (nuint)plaintext.Length);
        }

        if (code != 0)
        {
            Fail("writing failed", code);
            return Result.Fail(ErrorCode.Internal);
        }

        return Result.Ok;
    }

    /// The handshake as far as the bytes so far take it; held plaintext goes once Open.
    private void Advance()
    {
        if (m_state != TlsState.Handshaking)
        {
            return;
        }

        int step = mbedtlsc_session_handshake(m_session);
        if (step == MBEDTLSC_HANDSHAKE_WANTS)
        {
            return;
        }

        if (step == MBEDTLSC_HANDSHAKE_REFUSED)
        {
            byte[] buffer = new byte[512];
            string reasons;
            fixed (byte* info = buffer)
            {
                mbedtlsc_session_verify_info(m_session, info, (nuint)buffer.Length);
                reasons = Utf8(info);
            }

            // One reason a line from Mbed TLS: said on one line, joined by semicolons.
            reasons = reasons.TrimEnd('\n').Replace('\n', ';');
            Fail(string.Create(CultureInfo.InvariantCulture,
                $"the server's certificate was refused: {reasons}"));
            return;
        }

        if (step != MBEDTLSC_HANDSHAKE_DONE)
        {
            Fail("the handshake failed", step);
            return;
        }

        m_state = TlsState.Open;
        m_alpn = Utf8(mbedtlsc_session_alpn(m_session));

        if (m_pending.Count != 0)
        {
            byte[] held = [.. m_pending];
            m_pending.Clear();
            _ = WriteNow(held);
        }
    }
}
