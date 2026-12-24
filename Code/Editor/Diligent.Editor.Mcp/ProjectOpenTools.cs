using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.Json;
using Diligent.Mcp;

namespace Diligent.Editor.Mcp;

/// project_create and project_open: the STDIO host's additions, which let an agent scaffold and open
/// a project HEADLESSLY, the editor closed. What project_open opens goes into the owner and the
/// session is pointed at it; the editor host, whose project is the editor's own, registers neither.
public static class ProjectOpenTools
{
    /// How many tools Register registers (part of EngineTools.EngineToolCount).
    public const int ToolCount = 2;

    /// `dataRoot` lets project_create seed the new project's starter content as the editor's New
    /// Project does (ProjectSeed: the default UI font, the sky, the primitives); a host that passes
    /// none creates the bare project. `answersDirectory` holds the user's answers on a project's MCP
    /// folders (McpFolders, the user's data folder): project_open lets the tools reach those the
    /// user approved; none when it is empty.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ProjectOpenTools.Open, which reflects; see open question 6.")]
    public static void Register(McpServer server, ProjectSession session, ProjectOwner owner,
        string dataRoot = "", string answersDirectory = "")
    {
        ArgumentNullException.ThrowIfNull(server);
        McpPathPolicy paths = server.Paths;

        SchemaBuilder createSchema = new SchemaBuilder();
        _ = createSchema.Str("directory", "path to create the project at", true);
        _ = createSchema.Str("name", "the project's display name", true);
        _ = createSchema.Arr("languages", "string",
            "the script languages to enable, by plugin id; [] for none. Default: none, this engine ships no language plugin");
        server.RegisterTool("project_create",
            "Scaffold a new project (the manifest + the standard directory layout) at a directory, seeded with the editor's starter content (Roboto as the default UI font, the default sky, every primitive), with physics and its Jolt backend and audio and its miniaudio backend enabled (the physics, physics_jolt, audio and audio_miniaudio plugins). Does not open it - call project_open next.",
            createSchema.Build(), ToolAnnotations.Creates.OpenWorld,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Create(paths, dataRoot, arguments, outResult, out outError)));

        SchemaBuilder openSchema = new SchemaBuilder();
        _ = openSchema.Str("directory", "the project directory", true);
        server.RegisterTool("project_open",
            "Open a project (mounts its source + cooked content databases) as the session's current project.",
            openSchema.Build(), ToolAnnotations.Rebuilds.OpenWorld,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Open(paths, answersDirectory, session, owner, arguments,
                    outResult, out outError)));
    }

    private static bool Create(McpPathPolicy paths, string seedRoot, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        if (!paths.Check(McpTools.ArgString(arguments, "directory"), out string directory,
            out outError))
        {
            return false;
        }

        string name = McpTools.ArgString(arguments, "name");

        // The languages asked for, each an official language plugin; the new project's default when
        // none are named. THE TABLE IS EMPTY in this engine, so every named language is refused:
        // the loop is kept for the language plugin a later engine may have.
        List<string> languages = [];
        JsonValue? list = arguments.Get("languages");
        if ((list != null) && !list.IsNull)
        {
            for (int i = 0; i < list.Count; i++)
            {
                string language = list.At(i)?.AsString() ?? string.Empty;
                bool official = false;
                foreach (ProjectSettings.FormerlyBuiltIn known in
                    ProjectSettings.LanguagesBecamePlugins)
                {
                    official = official || (known.Id == language);
                }

                if (!official)
                {
                    StringBuilder refusal = new StringBuilder();
                    _ = refusal.Append(CultureInfo.InvariantCulture,
                        $"no script language '{language}' (languages: ");
                    int at = 0;
                    foreach (ProjectSettings.FormerlyBuiltIn known in
                        ProjectSettings.LanguagesBecamePlugins)
                    {
                        _ = refusal.Append(CultureInfo.InvariantCulture,
                            $"{((at == 0) ? string.Empty : ", ")}{known.Id}");
                        at++;
                    }

                    _ = refusal.Append(')');
                    outError = refusal.ToString();
                    return false;
                }

                languages.Add(language);
            }
        }
        else
        {
            languages.AddRange(ProjectScaffold.NewProjectLanguages);
        }

        if (EditorProject.Create(directory, name, languages).IsError)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"could not create project at '{directory}'");
            return false;
        }

        // The starter content, as the editor's New Project seeds it: Roboto as the default UI font,
        // the sky and the primitives.
        bool seeded = false;
        if (seedRoot.Length > 0)
        {
            EditorProject? project = EditorProject.Open(directory);
            if (project != null)
            {
                ProjectSeed.SeedStarterContent(project, seedRoot);
                seeded = project.SaveSettings().IsOk;
                project.Dispose();
            }
        }

        outResult.Set("created", JsonValue.MakeBool(true));
        outResult.Set("seeded", JsonValue.MakeBool(seeded));
        outResult.Set("directory", JsonValue.MakeString(directory));
        return true;
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ProjectOwner.Open, which reflects; see open question 6.")]
    private static bool Open(McpPathPolicy paths, string answers, ProjectSession session,
        ProjectOwner owner, JsonValue arguments, JsonValue outResult, out string outError)
    {
        if (!paths.Check(McpTools.ArgString(arguments, "directory"), out string directory,
            out outError))
        {
            return false;
        }

        EditorProject? opened = EditorProject.Open(directory);
        if (opened == null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"could not open project at '{directory}' (missing or unreadable manifest?)");
            return false;
        }

        outResult.Set("name", JsonValue.MakeString(opened.Name));
        outResult.Set("directory", JsonValue.MakeString(opened.Directory));
        owner.Open(session, opened);

        // The tools may now read and write in the project this host opened, and in the folders
        // outside it the project lists once the user approved them in the editor: opening a project
        // must not widen what an agent may touch.
        EditorProject project = session.Project!;
        McpFolderStanding folders = new McpFolderStanding();
        if (answers.Length > 0)
        {
            McpFolders.Stand(answers, project.Directory, project.Settings, folders);
        }

        paths.SetProject(project.Directory, folders.Approved);
        List<string> listed = [];
        McpFolders.Resolve(project.Directory, project.Settings, listed);
        if (listed.Count > 0)
        {
            JsonValue reached = JsonValue.MakeArray();
            JsonValue unreached = JsonValue.MakeArray();
            foreach (string folder in listed)
            {
                bool approved = false;
                foreach (string known in folders.Approved)
                {
                    approved |= known == folder;
                }

                (approved ? reached : unreached).Add(JsonValue.MakeString(folder));
            }

            outResult.Set("mcpFolders", reached);

            // The user approves them in the editor.
            outResult.Set("mcpFoldersNotApproved", unreached);
        }

        return true;
    }
}
