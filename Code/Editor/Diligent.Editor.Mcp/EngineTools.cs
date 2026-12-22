using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Editor.Project;
using Diligent.Engine.Composition;
using Diligent.Engine.Project;
using Diligent.Mcp;
using Diligent.Mcp.Reflection;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Pipeline.Registration;

namespace Diligent.Editor.Mcp;

/// The engine tool surface EVERY MCP host serves, listed ONCE, so the stdio host and the editor host
/// compose through it and cannot drift.
///
/// Reflection (type_list, type_info), project_info, the asset tools (list, info, import, cook, uses,
/// creators, create, delete, data read and write), project_health, the log tools (log_read,
/// log_write, known_issues), the scene and prefab tools, shader_validate, gui_validate,
/// material_set_shader, behavior_list, the plugin tools (list, enable, disable, settings, scaffold),
/// the save tools (list, read, write, delete: play in editor's saves), export_presets and
/// export_preset_set, project_export, the docs:// and project:// resources, and the generated scene
/// format reference (docs://generated/* and component_schema). A host adds what only it can serve on
/// top: the stdio host project_create and project_open, the editor its live tools, and each its own
/// host_info.
///
/// FOUR OF THE BEEF'S TOOLS ARE NOT HERE, and the count below is four lower than its 47 for that
/// reason: script_api and script_declarations (the script surface), script_validate and
/// script_create went with the no scripting decision, since nothing in this engine compiles a game
/// script. `native_behavior_list` became `behavior_list` over the behaviour registry, which is one
/// tool for one tool: a behaviour here is a C# class that says what it offers, so there is no
/// reflected harvest to report.
public static class EngineTools
{
    /// How many tools Register registers. A new engine tool bumps this DELIBERATELY, and a lost
    /// registration fails its test loudly. host_info and the stdio host's project_create and
    /// project_open are not in it: each host registers its own.
    public const int EngineToolCount = 43;

    /// The pipeline's types and builders must already be registered: the asset tools read the two
    /// registries. The operations are how THIS host runs the cook, import and export behind their
    /// tools (IProjectOperations). `behaviors` is the registry behavior_list and the scene and health
    /// checks answer from; the process's shared one unless a host hands over its own.
    [RequiresUnreferencedCode(
        "The tool surface reads assets, settings and scenes by reflection; see open question 6.")]
    public static void Register(McpServer server, ProjectSession session, BuilderRegistry builders,
        ImporterRegistry importers, AssetCreatorRegistry creators, EditorLogBuffer logBuffer,
        EngineToolPaths paths, IProjectOperations operations, BehaviorRegistry? behaviors = null)
    {
        ArgumentNullException.ThrowIfNull(paths);

        // THE CATALOGS BEFORE THE TOOLS THAT READ THEM, and this is the composition the
        // reflection tools were missing: a catalog is generated per project and opt in, so until
        // someone calls the RegisterAlls, type_list answers with an empty array and type_info
        // says "no such type" about every type in the engine. Here rather than in each host,
        // because both hosts come through this list and a surface restated twice drifts.
        //
        // The engine's catalogs ride on its domains, the pipeline's on the pipeline root, and
        // Engine.Project's project settings types belong to neither. A plugin's register as its
        // domain joins, which is why a plugin loaded after this call is still described.
        EngineComposition.RegisterReflectionCatalogs();
        PipelineRegistration.RegisterReflectionCatalogs();
        ProjectReflection.RegisterAll();

        BehaviorClassCatalog classes = (behaviors != null)
            ? new BehaviorClassCatalog(behaviors)
            : BehaviorClassCatalog.Shared;
        ReflectionTools.Register(server);
        ProjectInfoTool.Register(server, session, builders);
        PluginTools.Register(server, session, builders);
        AssetTools.Register(server, session);
        AssetWriteTools.Register(server, session, importers, operations);
        AssetCreateTools.Register(server, session, creators, operations);
        AssetDeleteTool.Register(server, session, builders, operations);
        AssetRenameTool.Register(server, session, operations);
        AssetDataTools.Register(server, session);
        SequenceTools.Register(server, session);
        AssetUsesTool.Register(server, session, builders);
        ProjectHealthTool.Register(server, session, builders, classes);
        LogTools.Register(server, logBuffer, paths.KnownIssues, session);
        SceneTools.Register(server, session, classes);
        if (paths.ShippingDocsDir.Length > 0)
        {
            ShippingDocResources.Register(server, paths.ShippingDocsDir);
        }

        ProjectResources.Register(server, session);
        ShaderValidateTool.Register(server, paths.ShaderLibrary);
        GuiValidateTool.Register(server);
        MaterialShaderTool.Register(server, session, paths.ShaderLibrary);
        BehaviorListTool.Register(server, classes);

        // save_list, save_read, save_write, save_delete.
        SaveTools.Register(server, session);
        ExportPresetTools.Register(server, session, builders);
        ProjectExportTool.Register(server, session, operations);

        // The scene format reference, generated from this host's own registrations (a game's
        // enabled plugins' scene managers among them) each time it is read: docs://generated/* and
        // component_schema.
        SceneReference.RegisterResources(server, builders);
        SceneReference.RegisterComponentSchemaTool(server, builders);
    }
}
