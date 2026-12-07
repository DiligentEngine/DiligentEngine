using Diligent.Net.Tls;

namespace Diligent.Http.Client;

public static class HttpClients
{
    /// The platform's client: the native one (<paramref name="tls"/> BORROWED, null for http
    /// only; <paramref name="trust"/> and <paramref name="trustedPem"/> as there), or in a
    /// browser the browser's, which ignores them (the browser does TLS).
    ///
    /// The Beef chose at COMPILE time, on BF_PLATFORM_WASM. The choice is made at run time here,
    /// as everywhere else in the port: one build of this library serves every host, and a browser
    /// build of the engine is the same assembly.
    public static IHttpClient Create(ITlsBackend? tls, TlsTrust trust = TlsTrust.System,
        string trustedPem = "")
    {
        if (System.OperatingSystem.IsBrowser())
        {
            return new BrowserHttpClient();
        }

        return new NativeHttpClient(tls, trust, trustedPem);
    }
}
