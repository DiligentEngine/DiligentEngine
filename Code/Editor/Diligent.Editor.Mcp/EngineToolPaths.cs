using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Diligent.Pipeline.Importer;
using Diligent.Runtime;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Mcp;

/// The paths the shared surface needs that only a host can discover, each host its own way: the
/// stdio host walks up from its executable, and the editor knows its data root.
public sealed class EngineToolPaths
{
    /// The curated KnownIssues.md. Empty leaves known_issues failing with guidance.
    public string KnownIssues = string.Empty;

    /// The curated shipping docs directory, served as docs://&lt;name&gt;. Empty registers none.
    public string ShippingDocsDir = string.Empty;

    /// The engine's Shaders/ folder under the data root, shader_validate's include path. Empty
    /// resolves no include.
    public string ShaderLibrary = string.Empty;

    /// Fills KnownIssues and ShippingDocsDir, walking UP from each start directory in turn (a host
    /// passes its executable's directory, then its working directory) and checking the distribution
    /// layout first (KnownIssues.md staged beside the executable) and the engine checkout second
    /// (Documentation/Shipping). The first hit wins per field; a field left empty means not found:
    /// known_issues then fails with guidance and no docs:// resources register. The same walk for
    /// both hosts, so they agree.
    public void LocateShippingDocs(IReadOnlyList<string> starts)
    {
        ArgumentNullException.ThrowIfNull(starts);
        foreach (string start in starts)
        {
            string dir = start;
            while (dir.Length > 0)
            {
                if (KnownIssues.Length == 0)
                {
                    string staged = CorePath.Join(dir, "KnownIssues.md");
                    if (FileSystem.FileExists(staged))
                    {
                        KnownIssues = staged;
                    }
                }

                string shipping = CorePath.Join(dir, "Documentation/Shipping");
                if (FileSystem.DirectoryExists(shipping))
                {
                    if (ShippingDocsDir.Length == 0)
                    {
                        ShippingDocsDir = shipping;
                    }

                    if (KnownIssues.Length == 0)
                    {
                        string checkout = CorePath.Join(shipping, "KnownIssues.md");
                        if (FileSystem.FileExists(checkout))
                        {
                            KnownIssues = checkout;
                        }
                    }
                }

                if ((KnownIssues.Length > 0) && (ShippingDocsDir.Length > 0))
                {
                    return;
                }

                dir = new string(CorePath.Parent(dir));
            }
        }
    }
}

/// The stdio host's project ownership: project_open stores what it opened here and points the
/// session at it. The editor host has no owner, its project being the editor's own.
public sealed class ProjectOwner
{
    public EditorProject? Project { get; private set; }

    /// The open project's plugins, those this host links.
    public ToolPlugins? Plugins { get; private set; }

    /// The host's pipeline registries a project's plugins add to as it opens (BORROWED); none leaves
    /// a Pipeline part nothing to add to.
    public PipelineRegistries PluginRegistries { get; set; }

    /// What a project's plugins' Tooling parts add MCP tools through (BORROWED); null: none.
    public McpPluginServices? PluginTools { get; set; }

    /// The plugin parts a project may enable; null is the parts that registered in this binary
    /// (PluginRegistry). BORROWED.
    public IReadOnlyList<PluginPart>? PluginParts { get; set; }

    /// Takes over `project`, releasing whatever was open, and points the session at it, the plugins
    /// it enables enabled for MCP. The session is cleared first, so it never names a project that is
    /// being let go of, and the previous project's plugins go before it.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ToolPlugins.ToolPlugins, which reflects; see open question 6.")]
    public void Open(ProjectSession session, EditorProject project)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.Plugins = null;
        session.ExportHooks = null;
        Plugins?.Dispose();
        Plugins = null;
        session.Project = null;
        Project?.Dispose();
        Project = project;
        McpPluginServices? tools = PluginTools;
        Plugins = new ToolPlugins(HostRole.Mcp, project, PluginParts, PluginRegistries,
            host => tools?.Attach(host));

        // Every type the project's files are read as is registered now.
        project.PlaceAllFiles();
        // A host that writes sources brings older saves up to date; a cook reads them in memory.
        _ = project.UpgradeAssets();
        session.Project = project;
        session.PluginParts = PluginParts;
        session.Plugins = Plugins.Host;
        session.ExportHooks = Plugins.ExportHooks;
    }

    /// Lets go of what is open, in the order Open takes over in: the session cleared, then the
    /// plugins, then the project. NOT NEEDED BY THE HOST, whose process ends with the project
    /// open, and the counterpart a caller that outlives one needs (a suite that opens a scratch
    /// project and then removes its folder). Idempotent.
    public void Close(ProjectSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        session.Plugins = null;
        session.ExportHooks = null;
        session.Project = null;
        session.PluginParts = null;
        Plugins?.Dispose();
        Plugins = null;
        Project?.Dispose();
        Project = null;
    }
}
