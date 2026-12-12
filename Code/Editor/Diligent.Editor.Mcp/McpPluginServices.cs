using System;
using System.Collections.Generic;
using Diligent.Core.Logging;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Runtime;

namespace Diligent.Editor.Mcp;

/// Where a Tooling part registers its tools: the server being served and the session its tools work
/// through.
public sealed class PluginToolTarget
{
    private readonly McpServer m_server;
    private readonly List<string> m_registered;

    /// All three BORROWED, for the registrar's call.
    public PluginToolTarget(McpServer server, ProjectSession session, List<string> registered)
    {
        m_server = server;
        Session = session;
        m_registered = registered;
    }

    public ProjectSession Session { get; }

    /// Registers a tool, as McpServer.RegisterTool takes it; false (nothing registered, a warning
    /// logged) when the name is served.
    public bool RegisterTool(string name, string description, JsonValue inputSchema,
        ToolAnnotations annotations, Tool.Handler handler)
    {
        if (!Claim(name))
        {
            return false;
        }

        m_registered.Add(name);
        m_server.RegisterTool(name, description, inputSchema, annotations, handler);
        return true;
    }

    /// A tool whose handler sees its call (one answering NotFinished), as McpServer takes it.
    public bool RegisterTool(string name, string description, JsonValue inputSchema,
        ToolAnnotations annotations, Tool.CallHandler handler)
    {
        if (!Claim(name))
        {
            return false;
        }

        m_registered.Add(name);
        m_server.RegisterTool(name, description, inputSchema, annotations, handler);
        return true;
    }

    private bool Claim(string name)
    {
        if (!m_server.HasTool(name))
        {
            return true;
        }

        GlobalLogger.Log(LogLevel.Warning,
            $"Plugins: a plugin's MCP tool '{name}' is not served: the name is taken");
        return false;
    }
}

/// Registers a plugin's tools into one server.
public delegate void McpToolRegistrar(PluginToolTarget tools);

/// What a plugin's Tooling part adds over MCP, through the service its host provides
/// (PluginContext.Find&lt;McpPluginServices&gt;): tools, which every MCP server the service serves
/// offers, one there before the plugin loaded and one started after alike. The service keeps each
/// plugin's tool registrations, applies them to a server as it is served, and takes the tools out of
/// every server when their plugin unloads. A plugin's tool may not take a name already served: the
/// engine's tools and other plugins' keep theirs.
public sealed class McpPluginServices : IRegistrationRecorder
{
    private readonly List<Contribution> m_contributions = [];

    /// The servers served, and the session each one's tools work through. BORROWED.
    private readonly List<McpServer> m_servers = [];
    private readonly List<ProjectSession> m_sessions = [];

    /// The armed part's sink. BORROWED, the loader's; null while none loads.
    private List<ulong>? m_sink;

    private ulong m_nextToken = 1;

    /// Hands this service to `host`'s plugins and records what they add through it. Before the host
    /// enables any; this outlives the host.
    public bool Attach(PluginHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (!host.Provide(this))
        {
            return false;
        }

        host.Loader.AddRecorder(this);
        return true;
    }

    /// Serves `server` (its tools working through `session`, both BORROWED until DetachServer):
    /// every loaded plugin's tools join it now, and a plugin loaded later adds its own.
    public void AttachServer(McpServer server, ProjectSession session)
    {
        if (m_servers.Contains(server))
        {
            return;
        }

        m_servers.Add(server);
        m_sessions.Add(session);
        foreach (Contribution contribution in m_contributions)
        {
            Apply(contribution, server, session);
        }
    }

    /// Stops serving `server`: the plugins' tools leave it (a server going away calls this first).
    public void DetachServer(McpServer server)
    {
        foreach (Contribution contribution in m_contributions)
        {
            Withdraw(contribution, server);
        }

        int index = m_servers.IndexOf(server);
        if (index < 0)
        {
            return;
        }

        m_servers.RemoveAt(index);
        m_sessions.RemoveAt(index);
    }

    /// Adds the tools `registrar` registers to every server this service serves, and to each it
    /// serves later; they leave with the plugin. False for a null registrar.
    public bool AddTools(McpToolRegistrar? registrar)
    {
        if (registrar == null)
        {
            return false;
        }

        Contribution contribution = new Contribution(m_nextToken++, registrar);
        m_contributions.Add(contribution);
        for (int i = 0; i < m_servers.Count; i++)
        {
            Apply(contribution, m_servers[i], m_sessions[i]);
        }

        m_sink?.Add(contribution.Token);
        return true;
    }

    /// The tools the plugins added to `server`, by name, appended.
    public void ToolsServedBy(McpServer server, List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);
        foreach (Contribution contribution in m_contributions)
        {
            foreach (Applied applied in contribution.Applied)
            {
                if (applied.Server != server)
                {
                    continue;
                }

                outNames.AddRange(applied.Names);
            }
        }
    }

    /// Armed around each part's load, so what it added is recorded against it.
    public void Arm(List<ulong> sink) => m_sink = sink;

    public void Disarm() => m_sink = null;

    public void Reverse(ulong id)
    {
        for (int i = 0; i < m_contributions.Count; i++)
        {
            Contribution contribution = m_contributions[i];
            if (contribution.Token != id)
            {
                continue;
            }

            foreach (McpServer server in m_servers)
            {
                Withdraw(contribution, server);
            }

            m_contributions.RemoveAt(i);
            return;
        }
    }

    private static void Apply(Contribution contribution, McpServer server, ProjectSession session)
    {
        Applied applied = new Applied(server);
        contribution.Applied.Add(applied);
        contribution.Registrar(new PluginToolTarget(server, session, applied.Names));
    }

    private static void Withdraw(Contribution contribution, McpServer server)
    {
        for (int i = 0; i < contribution.Applied.Count; i++)
        {
            Applied applied = contribution.Applied[i];
            if (applied.Server != server)
            {
                continue;
            }

            foreach (string name in applied.Names)
            {
                _ = server.UnregisterTool(name);
            }

            contribution.Applied.RemoveAt(i);
            return;
        }
    }

    private sealed class Applied
    {
        public Applied(McpServer server) => Server = server;

        /// BORROWED.
        public McpServer Server { get; }

        public List<string> Names { get; } = [];
    }

    private sealed class Contribution
    {
        public Contribution(ulong token, McpToolRegistrar registrar)
        {
            Token = token;
            Registrar = registrar;
        }

        /// This service's, what the recording keeps.
        public ulong Token { get; }

        public McpToolRegistrar Registrar { get; }

        public List<Applied> Applied { get; } = [];
    }
}
