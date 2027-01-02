namespace Diligent.Tools.Mcp;

using System;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Pipeline.Registration;
using Diligent.VFS;

/// The headless MCP server: newline delimited JSON-RPC over stdin and stdout, so an agent gets the
/// engine's authoring surface with the editor CLOSED. STDOUT IS THE WIRE; every engine log goes to
/// stderr.
///
/// The surface: host_info, the reflection tools, the project tools (create/open/info, asset
/// list/info/import/cook, asset_uses, project_health), the scene tools (read/write/validate,
/// prefabs), project_export, the log tools with the curated known issues, and the read only
/// resources: the shipping docs as docs://&lt;name&gt; and the open project's scenes as project://.
///
/// Usage: Diligent.Tools.Mcp [--data-root &lt;dir&gt;] [--allow-path &lt;dir&gt;]...   (run it from inside
/// the engine checkout so the docs, KnownIssues.md and the data root resolve, or stage them beside
/// the executable). A tool reads or writes by a given path only in the project it opened, the
/// user-data and temp folders, the folder it started in, the data root and each --allow-path.
///
/// THE SCRIPT HALF IS GONE with the scripting decision: the Beef served script_api over its
/// pipeline script surface, and script_validate and script_create beside it. The host language is
/// the script language here, so there is no such surface and those tools do not exist.
public static class Program
{
    public static int Main(string[] args) => Diligent.CrashReport.CrashSender.Run(args, Start);

    // The entry point's body cannot carry [RequiresUnreferencedCode], which the pipeline's own surface
    // asks of its callers, so the suppression is here: this host is never trimmed (see open
    // question 6).
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches Program.Serve, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    private static int Start(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        // The plugins this host links, before anything reads the registry.
        LinkedPlugins.Link();

        // The log capture FIRST, before anything logs, so log_read sees the whole run; the stderr
        // mirror second.
        EditorLogBuffer logBuffer = new EditorLogBuffer();
        CompositeLogger logger = new CompositeLogger(LogLevel.Trace, "Mcp");
        logger.Add(logBuffer);
        logger.Add(new StderrLogger(LogLevel.Information));
        GlobalLogger.Init(logger);
        try
        {
            return Serve(args, logBuffer);
        }
        finally
        {
            GlobalLogger.Shutdown();
        }
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ProjectOpenTools.Register, which reflects; see open question 6.")]
    private static int Serve(string[] args, EditorLogBuffer logBuffer)
    {
        // The engine data root, whose Shaders the export cooks and a custom shader's cook
        // includes: --data-root, else the Data/.dataroot walk from this tool.
        string dataRoot = DataRoot.ResolveDataRoot(args);
        if (dataRoot.Length == 0)
        {
            Console.Error.WriteLine(
                "Diligent.Tools.Mcp: no data root (put Data/ with its .dataroot marker beside "
                + "the tool, or pass --data-root <dir>)");
            return 1;
        }

        // The pipeline's composition root: every type, backend and cook, then the host's builder
        // and importer sets. They outlive the server and back asset_cook, asset_import,
        // asset_uses and project_health.
        PipelineRegistration.RegisterPipelineTypes();

        BuilderRegistry builders = new BuilderRegistry();
        ImporterRegistry importers = new ImporterRegistry();
        PipelineRegistration.RegisterAllBuilders(builders, dataRoot);
        PipelineRegistration.RegisterAllImporters(importers);

        // File > New's creators, the same set the editor offers.
        AssetCreatorRegistry creators = new AssetCreatorRegistry();
        PipelineRegistration.RegisterAllCreators(creators);

        McpServer server = new McpServer();
        server.SetServerInfo("engine-mcp", Engine.Project.EngineVersion.Display);

        // Where tools may read and write by a path an agent gives: the project it opens, the
        // user-data and temp folders, the folder this host was started in (the user chose it),
        // the engine's data root, and each --allow-path <dir>.
        server.Paths.AddStandardFolders();
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        // The engine's own data (its fonts, say).
        server.Paths.AddFolder(dataRoot);
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--allow-path")
            {
                server.Paths.AddFolder(args[i + 1]);
            }
        }

        // The MCP tools a project's plugins add through their Tooling parts: served by this
        // server, and gone from it with their plugin. Before the owner, so it outlives the
        // project's plugins.
        McpPluginServices pluginTools = new McpPluginServices();

        // The session every tool works through. This host OWNS the project it opens: project_open
        // stores it in the owner and points the session at it. Both outlive the server.
        ProjectOwner owner = new ProjectOwner
        {
            // A project's plugins (those this host links) add to the registries above, and their
            // tools to this server, as it opens.
            PluginRegistries = new PipelineRegistries(builders, importers, creators),
            PluginTools = pluginTools,
        };

        ProjectSession session = new ProjectSession();
        pluginTools.AttachServer(server, session);
        try
        {
            // The engine surface every host serves, one list in Editor.Mcp, with the paths only
            // this host knows how to find: the curated docs and known issues by the walk up from
            // the executable.
            EngineToolPaths paths = new EngineToolPaths();
            paths.LocateShippingDocs(
                [FileSystem.ExecutableDirectory, FileSystem.CurrentDirectory]);

            // shader_validate compiles against the engine's shader library under the data root.
            paths.ShaderLibrary = DataRoot.DataPath(dataRoot, "Engine/Shaders");

            // This host runs the cook, import and export INLINE: the export stages the player
            // from beside this executable and cooks shaders from the data root.
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                dataRoot)
            {
                // What the pipeline makes after an import (a model's prefab), as the editor's
                // import has.
                OnImported = PipelineRegistration.AfterImport,
            };

            EngineTools.Register(server, session, builders, importers, creators, logBuffer,
                paths, operations);

            // This host's additions: an agent opens, or scaffolds, the project it wants; the last
            // argument is where the user's answers on a project's MCP folders are kept.
            ProjectOpenTools.Register(server, session, owner, dataRoot,
                SystemPaths.GetUserDataDirectory());

            // The build stamp is the executable's own write time: what was linked, whatever was
            // or was not recompiled into it.
            McpHostInfo.Register(server, Engine.Project.EngineVersion.BuildStamp(),
                outState =>
                {
                    outState.Set("projectOpen", JsonValue.MakeBool(session.IsOpen));
                    if (session.IsOpen)
                    {
                        outState.Set("projectName",
                            JsonValue.MakeString(session.Project!.Name));
                        outState.Set("projectDirectory",
                            JsonValue.MakeString(session.Project.Directory));
                    }
                });

            McpServe.Serve(server, new StdioTransport());
            return 0;
        }
        finally
        {
            pluginTools.DetachServer(server);
        }
    }
}
