using System;
using System.Globalization;
using Diligent.Core.Logging;
using Diligent.Engine.Project;
using Diligent.Http;
using Diligent.Http.Client;
using Diligent.Net.Tls;
using Diligent.Net.Tls.MbedTls;

namespace Diligent.Editor.App;

/// Where the project manager reaches this release's files, and the client it reaches them with:
/// the Samples tab's network, which the editor's manager and the launcher share. The client is
/// Mbed TLS for https with the system's roots over the platform's client, made on first use.
/// `--release-files` points the release at a base URL or a folder (served on loopback, started on
/// first use) to try a release before it is published.
public sealed class ReleaseAccess : IDisposable
{
    /// What --release-files names; empty: the release's own URLs.
    private readonly string m_from;

    private ITlsBackend? m_tls;

    private IHttpClient? m_client;

    /// The folder --release-files names, served on loopback.
    private HttpServer? m_server;

    public ReleaseAccess(string releaseFiles)
    {
        ArgumentNullException.ThrowIfNull(releaseFiles);
        m_from = releaseFiles;
    }

    /// --release-files was given.
    public bool Overridden => m_from.Length > 0;

    /// The client, made on first use.
    public IHttpClient Client()
    {
        if (m_client == null)
        {
            m_tls = new MbedTlsBackend();
            m_client = HttpClients.Create(m_tls);
        }

        return m_client;
    }

    /// Where `file` of the release is read from: what --release-files names, a base URL or a
    /// folder served on loopback; the release's own URL when none is named or that folder cannot
    /// be served.
    public string FileUrl(string file)
    {
        if (m_from.Length == 0)
        {
            return EngineVersion.ReleaseDownloadUrl(file);
        }

        if (m_from.StartsWith("http://", StringComparison.Ordinal)
            || m_from.StartsWith("https://", StringComparison.Ordinal))
        {
            return string.Create(CultureInfo.InvariantCulture, $"{m_from.TrimEnd('/')}/{file}");
        }

        if (m_server == null)
        {
            HttpServer server = new HttpServer();
            string folder = m_from;
            server.SetHandler(request => ReleaseFolder.Serve(folder, request));
            if (!server.Start(new HttpServerConfig()))
            {
                server.Dispose();
                GlobalLogger.Log(LogLevel.Error,
                    $"Projects: --release-files: the folder {m_from} could not be served");
                return EngineVersion.ReleaseDownloadUrl(file);
            }

            m_server = server;
            GlobalLogger.Log(LogLevel.Information,
                $"Projects: --release-files: serving {m_from} on 127.0.0.1:{server.BoundPort}");
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"http://127.0.0.1:{m_server.BoundPort}/{file}");
    }

    /// Once a frame: the served folder answers what was asked of it, before the client asks again.
    public void Pump() => m_server?.Pump();

    /// The client and the server let go, after the manager (which cancels its requests as it goes).
    public void Dispose()
    {
        m_client = null;
        m_server?.Dispose();
        m_server = null;
        m_tls = null;
    }
}
