using System;
using Diligent.Engine.Composition;
using Diligent.Engine.Project;
using Diligent.Pipeline.Importer;
using Diligent.Runtime;

namespace Diligent.Editor.Project;

/// The plugins of a headless tool (the cook, the exporter, the MCP host): a tool has no
/// application, so its plugin host runs over a subsystem manager of its own. Made once the project
/// is open, it enables the plugins the project enables that the tool links, each the parts the
/// tool's role takes, and unloads them when it goes, before the project it read them from. An
/// Engine part is offered the engine's service as in the player and the editor, so the scene
/// managers and domains it adds join this tool's scenes and composition (a headless MCP host's
/// scene tools then know a plugin's components); a Pipeline part adds to the tool's pipeline
/// registries.
///
/// THE UNLOAD IS A DISPOSE. The Beef's destructor unloaded the host, and the field order in the
/// class was load bearing: the host had to go before the services it recorded through. A C# finalizer
/// runs in no order anyone can rely on, so this is IDisposable and the tool disposes it before the
/// project it read its plugins from.
public sealed class ToolPlugins : IDisposable
{
    private readonly SubsystemManager m_subsystems = new SubsystemManager();

    /// What the Engine parts add, reversed as they unload.
    private readonly EnginePluginServices m_engine = new EnginePluginServices();

    /// What the Pipeline parts add, reversed as they unload.
    private readonly PipelinePluginServices m_pipeline;

    /// The export hooks the Tooling parts add, reversed as they unload.
    private readonly ExportPluginServices m_export = new ExportPluginServices();

    private readonly PluginHost m_host;

    private readonly PluginLoadReport m_report = new PluginLoadReport();

    private bool m_disposed;

    /// Over `parts` (BORROWED; PluginRegistry.Parts in a tool) and `project`'s list, a Pipeline part
    /// adding to `registries` (BORROWED; those the tool has, the rest null). `attach` hands the host
    /// what else the tool offers its plugins, before they load.
    public ToolPlugins(HostRole role, EditorProject project, ReadOnlySpan<PluginPart> parts,
        PipelineRegistries registries = default, Action<PluginHost>? attach = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        m_pipeline = new PipelinePluginServices(registries);
        m_host = new PluginHost(m_subsystems, role, EngineVersion.Version);
        _ = m_engine.Attach(m_host);
        _ = m_pipeline.Attach(m_host);
        _ = m_export.Attach(m_host);
        attach?.Invoke(m_host);
        ProjectPlugins.Load(m_host, parts, project.Settings, m_report);
    }

    /// Over the parts this binary links.
    public ToolPlugins(HostRole role, EditorProject project, PipelineRegistries registries = default,
        Action<PluginHost>? attach = null)
        : this(role, project, PluginRegistry.Parts, registries, attach)
    {
    }

    public PluginHost Host => m_host;

    /// The export hooks the tool's plugins added, which its exports run. BORROWED.
    public ExportPluginServices ExportHooks => m_export;

    /// What the load did: the plugins enabled, those refused with why, those not enabled here.
    public PluginLoadReport Report => m_report;

    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        m_host.Unload();
        m_host.Dispose();
        m_subsystems.Dispose();
    }
}
