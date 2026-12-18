using System;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Mcp.Http;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App;

/// What EditorMcpHost.Start binds and writes.
public struct EditorMcpHostConfig
{
    public EditorMcpHostConfig()
    {
    }

    /// Nought lets the operating system choose (tests); the preference's port otherwise.
    public ushort Port = 0;

    /// The bearer secret; the transport refuses to serve without one.
    public string Token = string.Empty;

    /// Where mcp-token is written for a local agent; empty writes it nowhere.
    public string TokenFileDirectory = string.Empty;
}

/// The editor's MCP host. It serves the engine surface every host serves (EngineTools, pointed at the
/// editor's LIVE project: one content database, one writer) plus this host's own host_info, over
/// localhost HTTP and SSE behind a bearer token, and is pumped ONCE PER FRAME on the main thread, so a
/// tool may touch anything the editor owns. It lives for one open project, or for the project manager
/// with none (the project's tools then refuse, as the stdio host's do before project_open): the
/// application starts it once the project's services are up and stops it before they go. The token is
/// also written to a file beside the editor's settings, so a local agent configures itself.
public sealed class EditorMcpHost : IDisposable
{
    /// The token file's name under EditorMcpHostConfig.TokenFileDirectory.
    public const string TokenFileName = "mcp-token";

    private readonly McpServer m_server = new McpServer();

    private readonly McpHttpHost m_http;

    private readonly ProjectSession m_session;

    /// Registers the shared engine surface over the session (pointed at the editor's live project),
    /// this host's host_info, and every domain's MCP tool contribution on the context (what the scene
    /// editor and the like serve over the live editor); the operations are how this host runs the
    /// cook, import and export behind their tools. Every reference must outlive the host: the
    /// application owns them all for the project's life.
    [RequiresUnreferencedCode("The tool surface reads assets, settings and scenes by reflection.")]
    public EditorMcpHost(EditorContext context, ProjectSession session, EditorLogBuffer logBuffer,
        BuilderRegistry builders, ImporterRegistry importers, EngineToolPaths paths,
        IProjectOperations operations, string buildStamp)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(session);
        m_http = new McpHttpHost(m_server);
        m_session = session;

        // Distinct from the stdio host's "engine-mcp": an agent talking to both tells them apart.
        m_server.SetServerInfo("engine-editor-mcp", Engine.Project.EngineVersion.Display);
        EngineTools.Register(m_server, m_session, builders, importers, context.Creators, logBuffer,
            paths, operations);

        // The domains' live tools.
        context.ApplyMcpToolContributions(m_server);

        // An agent's write over a source asset is a change made outside its page, like an apply to
        // prefab: the open pages editing it are told and refresh by their own rule (a clean page
        // reloads, a dirty one warns and keeps its edits).
        m_session.OnAssetWritten = assetId => _ = context.NotifyAssetExternallyModified(assetId);
        m_session.OnSettingsChanged = context.NotifyProjectSettingsChanged;

        // A Game tab's run holds play in editor's saves until it stops: the save tools wait for it.
        m_session.SavesInUse = () => GameRunPages.AnyHoldsPlaySaves(context);
        McpHostInfo.Register(m_server, buildStamp, outState =>
        {
            outState.Set("kind", JsonValue.MakeString("editor"));
            EditorProject? project = m_session.Project;
            StringBuilder screen = new StringBuilder();
            if (Screen != null)
            {
                Screen(screen);
            }
            else
            {
                _ = screen.Append((project == null) ? "projectManager" : "editor");
            }

            outState.Set("screen", JsonValue.MakeString(screen.ToString()));
            outState.Set("projectOpen", JsonValue.MakeBool(project != null));
            if (project != null)
            {
                outState.Set("projectName", JsonValue.MakeString(project.Name));
                outState.Set("projectDirectory", JsonValue.MakeString(project.Directory));
            }
        });

        m_server.SetToolObserver(report => OnCall?.Invoke(report));
    }

    /// Told of each tools/call as it starts running, finishes or is abandoned, so the application
    /// can show the agent's activity.
    public System.Action<ToolCallReport>? OnCall { get; set; }

    /// What the editor shows, for host_info: "projectManager" or "editor". Null: the project manager
    /// without a project, the editor with one.
    public System.Action<StringBuilder>? Screen { get; set; }

    public bool IsRunning => m_http.IsRunning;

    public ushort BoundPort => m_http.BoundPort;

    /// An agent is waiting on a tool that is not finished: keep pumping.
    public bool HasPendingRequest => m_http.HasPendingRequest;

    public McpServer Server => m_server;

    /// Binds the port and writes the token file. False when the port is taken (another editor, most
    /// likely) or the token is empty; the host then serves nothing.
    public bool Start(EditorMcpHostConfig config)
    {
        McpHttpConfig http = McpHttpConfig.Create();
        http.Port = config.Port;
        http.Token = config.Token;
        if (!m_http.Start(http))
        {
            return false;
        }

        if (config.TokenFileDirectory.Length > 0)
        {
            // Beside the settings file, readable by the user alone: a local agent of the user's
            // reads the secret instead of the user pasting it, and no other account can.
            _ = FileSystem.CreateDirectory(config.TokenFileDirectory);
            string path = CorePath.Join(config.TokenFileDirectory, TokenFileName);
            if (FileSystem.WriteFileAtomic(path, Encoding.UTF8.GetBytes(config.Token),
                FileAccessRule.OwnerOnly).IsError)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"MCP: the token file could not be written under '{config.TokenFileDirectory}', agents must take the token from Preferences");
            }
        }

        return true;
    }

    public void Stop() => m_http.Stop();

    /// Stops, answering each call still waiting with an error that gives `why`.
    public void Stop(string why) => m_http.Stop(why);

    /// One pump of the transport: answers a waiting call, re-enters a not finished one. Once per
    /// frame, on the main thread.
    public void Pump() => m_http.Pump();

    /// The host stops and the session no longer announces to it. What the Beef's destructor did.
    public void Dispose()
    {
        Stop();

        // The session outlives this host; what it announces to must not.
        m_session.OnAssetWritten = null;
        m_session.OnSettingsChanged = null;
        m_session.SavesInUse = null;
        m_http.Dispose();
    }
}
