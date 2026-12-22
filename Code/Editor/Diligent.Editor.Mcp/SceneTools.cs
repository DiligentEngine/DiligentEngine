using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Diligent.Behavior.Resource;
using Diligent.Content;
using Diligent.Core;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Scenes.Resource;

namespace Diligent.Editor.Mcp;

/// scene_read / scene_write / scene_validate + prefab_read / prefab_write, over the XML TEXT
/// sources: files are truth and the editor is not involved. This is what makes an agent scene
/// capable headlessly, structural authoring through the same stream the editor saves.
///
/// Writes validate FIRST and refuse with the reasons; a passing write stores the scene as the editor
/// saves it (SceneStorage.SourceText over the validated scratch), so a generated file reads like a
/// saved one.
public static class SceneTools
{
    [RequiresUnreferencedCode("The scene parse walks every manager by reflection.")]
    public static void Register(McpServer server, ProjectSession session,
        BehaviorClassCatalog classes)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(classes);
        RegisterRead(server, session, "scene_read", McpTools.SceneDocument, "prefab_read", "scene");
        RegisterRead(server, session, "prefab_read", McpTools.PrefabDocument, "scene_read",
            "prefab");

        SchemaBuilder validateSchema = new SchemaBuilder();
        _ = validateSchema.Str("xml", "scene XML text to validate");
        _ = validateSchema.Str("guid", "a scene/prefab asset guid whose stored stream to validate");
        server.RegisterTool("scene_validate",
            "Validate scene/prefab XML without writing anything - use this as the validation loop when authoring scenes. Pass `xml` (raw text) OR `guid` (validate the stored stream). Returns {valid, error?, warnings[], sceneName, entityCount, rootCount, prefabInstances}: entityCount is the scene's own entities; a prefab instance's spawn from its prefab at load, and one whose prefab is not in the project is a warning. A behaviour or Level naming a class the game's code does not register (or one of the wrong kind: an EntityBehavior on an entity, a SceneBehavior as the Level) is a warning too. Component payloads are parsed through every engine manager, so a warning names a genuinely unknown component type.",
            validateSchema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Validate(session, classes, arguments, outResult, out outError)));

        RegisterWrite(server, session, classes, "scene_write", McpTools.SceneDocument,
            "prefab_write", "scene", false);
        RegisterWrite(server, session, classes, "prefab_write", McpTools.PrefabDocument,
            "scene_write", "prefab", true);
    }

    [RequiresUnreferencedCode("The scene parse walks every manager by reflection.")]
    private static void RegisterRead(McpServer server, ProjectSession session, string tool,
        string wantedType, string sibling, string kind)
    {
        Document document = new Document(session, wantedType, sibling, kind, false);
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("guid", $"the {kind} asset's guid", true);
        server.RegisterTool(tool,
            $"Read a {kind}'s XML source (the exact text the editor saves and the cook consumes). Returns {{name, xml}}. Read this before editing; write changes back with {kind}_write.",
            schema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Read(document, arguments, outResult, out outError)));
    }

    [RequiresUnreferencedCode("The scene parse walks every manager by reflection.")]
    private static void RegisterWrite(McpServer server, ProjectSession session,
        BehaviorClassCatalog classes, string tool, string wantedType, string sibling, string kind,
        bool singleRoot)
    {
        Document document = new Document(session, wantedType, sibling, kind, singleRoot)
        {
            Classes = classes,
        };
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("xml", $"the {kind} XML text to store", true);
        _ = schema.Str("guid", $"an existing {kind} asset to overwrite");
        _ = schema.Str("name", "name for a NEW asset (when no guid)");
        _ = schema.Str("group", "slash-joined group path for a NEW asset (default root)");
        server.RegisterTool(tool,
            $"Write a {kind}'s XML source. VALIDATES FIRST and refuses with the reasons on failure (nothing is written then). Pass `guid` to overwrite an existing {kind} OR `name` (+ optional `group` path) to create a new one. On success the scene is stored as the asset's source of truth exactly as the editor saves it (its layout and number formatting), however it was passed.",
            schema.Build(), ToolAnnotations.Overwrites,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Write(document, arguments, outResult, out outError)));
    }

    /// {guid} resolved to an instance of the wanted document type; a wrong type hit says which
    /// sibling tool to use instead.
    private static Instance? ResolveDocument(Document document, string guidText,
        out string outError)
    {
        outError = string.Empty;
        if (!document.Session.IsOpen)
        {
            outError = McpTools.NoProject;
            return null;
        }

        StringBuilder error = new StringBuilder();
        if (!McpTools.ParseGuid(guidText, error, out Guid id))
        {
            outError = error.ToString();
            return null;
        }

        Instance? instance = document.Session.Project!.SourceDb.GetInstance(id);
        if (instance == null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"no asset with guid {guidText} in the open project");
            return null;
        }

        if (instance.TypeName != document.WantedType)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"'{instance.Name}' is a {instance.TypeName}, not a {document.WantedType} - use {document.Sibling} instead");
            return null;
        }

        return instance;
    }

    private static bool Read(Document document, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        Instance? instance = ResolveDocument(document, McpTools.ArgString(arguments, "guid"),
            out outError);
        if (instance == null)
        {
            return false;
        }

        if (!McpTools.ReadSceneStream(instance, out string xml))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"'{instance.Name}' has no scene stream (never saved?)");
            return false;
        }

        outResult.Set("name", JsonValue.MakeString(instance.Name));
        outResult.Set("xml", JsonValue.MakeString(xml));
        return true;
    }

    [RequiresUnreferencedCode("The scene parse walks every manager by reflection.")]
    private static bool Validate(ProjectSession session, BehaviorClassCatalog classes,
        JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        string xml = McpTools.ArgString(arguments, "xml");
        string guidText = McpTools.ArgString(arguments, "guid");
        if ((xml.Length == 0) == (guidText.Length == 0))
        {
            outError =
                "pass exactly one of `xml` (text to validate) or `guid` (stored stream to validate)";
            return false;
        }

        if (guidText.Length > 0)
        {
            if (!session.IsOpen)
            {
                outError = McpTools.NoProject;
                return false;
            }

            StringBuilder error = new StringBuilder();
            if (!McpTools.ParseGuid(guidText, error, out Guid id))
            {
                outError = error.ToString();
                return false;
            }

            Instance? instance = session.Project!.SourceDb.GetInstance(id);
            if (instance == null)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"no asset with guid {guidText} in the open project");
                return false;
            }

            if (!McpTools.ReadSceneStream(instance, out xml))
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"'{instance.Name}' has no scene stream to validate");
                return false;
            }
        }

        SceneParseReport report = new SceneParseReport();
        SceneValidation.Parse(xml, report, out _);
        CheckPrefabs(session, report);
        report.CheckBehaviorClasses(classes);
        CopyInto(report.ToJson(), outResult);
        return true;
    }

    /// A prefab instance whose prefab is not a prefab of the open project is skipped at load, its
    /// entities never appearing: a warning, as an unknown component type is.
    private static void CheckPrefabs(ProjectSession session, SceneParseReport report)
    {
        if (!session.IsOpen)
        {
            return;
        }

        for (int i = 0; i < report.PrefabIds.Count; i++)
        {
            Guid id = report.PrefabIds[i];
            Instance? instance = session.Project!.SourceDb.GetInstance(id);
            if ((instance == null) || !McpTools.IsPrefabDocument(instance))
            {
                report.Warnings.Add(string.Create(CultureInfo.InvariantCulture,
                    $"prefab instance {i}: {id} is not a prefab in this project (asset_list: type PrefabDocument) - it would be skipped at load"));
            }
        }
    }

    [RequiresUnreferencedCode("The scene parse walks every manager by reflection.")]
    private static bool Write(Document document, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        ProjectSession session = document.Session;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return false;
        }

        string xml = McpTools.ArgString(arguments, "xml");
        if (xml.Length == 0)
        {
            outError = "`xml` is required and was empty";
            return false;
        }

        // What is stored is the scene as the editor saves it, however the caller laid it out or
        // wrote its numbers (indented, 1.0 for 1), so the file reads like one the editor saved and a
        // later save rewrites nothing.
        SceneParseReport report = new SceneParseReport();
        SceneValidation.Parse(xml, report, out string stored, true,
            document.WantedType == McpTools.SceneDocument);
        CheckPrefabs(session, report);
        if (document.Classes != null)
        {
            report.CheckBehaviorClasses(document.Classes);
        }

        if (!report.Valid)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"refused - the XML did not validate: {report.Error}. Full report: {report.ToJson()}");
            return false;
        }

        if (document.SingleRoot && (report.RootCount != 1))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"refused - a prefab must have exactly ONE root entity (found {report.RootCount}); re-parent the extra roots under one root first");
            return false;
        }

        string guidText = McpTools.ArgString(arguments, "guid");
        Instance? instance;
        if (guidText.Length > 0)
        {
            instance = ResolveDocument(document, guidText, out outError);
            if (instance == null)
            {
                return false;
            }
        }
        else
        {
            string name = McpTools.ArgString(arguments, "name");
            if (name.Length == 0)
            {
                outError = "pass `guid` (overwrite existing) or `name` (create new)";
                return false;
            }

            Group group = McpTools.ResolveGroupPath(session.Project!.SourceDb.RootGroup,
                McpTools.ArgString(arguments, "group"));

            // CreateInstance hands back an existing same named instance, which a NEW asset must
            // never silently overwrite: overwriting is what `guid` is for. The refusal names what
            // holds the name, as writing into another type's asset would make it this one.
            Instance? taken = group.GetInstance(name);
            if (taken != null)
            {
                string takenGuid = taken.Id.ToString("D", CultureInfo.InvariantCulture);
                outError = (taken.TypeName == document.WantedType)
                    ? string.Create(CultureInfo.InvariantCulture,
                        $"refused - '{name}' is already a {document.Kind} in that group ({takenGuid}): pass `guid` to overwrite it, or another `name`. Nothing was written.")
                    : string.Create(CultureInfo.InvariantCulture,
                        $"refused - '{name}' is taken in that group by a {taken.TypeName} ({takenGuid}); pass another `name`. Nothing was written.");
                return false;
            }

            instance = group.CreateInstance(name, document.WantedType);
            if (instance == null)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"could not create '{name}'");
                return false;
            }
        }

        // The primary document, for name discovery, then the scene stream.
        string documentName = (report.SceneName.Length == 0) ? instance.Name : report.SceneName;
        Result wroteObject = (document.WantedType == McpTools.SceneDocument)
            ? instance.WriteObject(new SceneDocument { Name = documentName })
            : instance.WriteObject(new PrefabDocument { Name = documentName });
        if (wroteObject.IsError)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"failed writing the {document.Kind} document envelope");
            return false;
        }

        if (instance.WriteData(SceneStorage.StreamName, Encoding.UTF8.GetBytes(stored),
            StreamEncoding.Text).IsError)
        {
            outError = "failed writing the scene stream to disk";
            return false;
        }

        CopyInto(report.ToJson(), outResult);
        outResult.Set("guid", McpTools.GuidToJson(instance.Id));
        outResult.Set("name", JsonValue.MakeString(instance.Name));
        outResult.Set("written", JsonValue.MakeBool(true));
        session.OnAssetWritten?.Invoke(instance.Id);
        return true;
    }

    /// Every key of `from` into `into`, each value cloned: what the Beef's walk over its Keys did.
    private static void CopyInto(JsonValue from, JsonValue into)
    {
        foreach (string key in from.Keys)
        {
            into.Set(key, from.Get(key)?.Clone());
        }
    }

    /// One read/write pair's identity.
    private sealed class Document
    {
        public Document(ProjectSession session, string wantedType, string sibling, string kind,
            bool singleRoot)
        {
            Session = session;
            WantedType = wantedType;
            Sibling = sibling;
            Kind = kind;
            SingleRoot = singleRoot;
        }

        public ProjectSession Session { get; }

        /// A write's: the classes its behaviours are checked against; null for a read.
        public BehaviorClassCatalog? Classes { get; init; }

        public string WantedType { get; }

        public string Sibling { get; }

        public string Kind { get; }

        public bool SingleRoot { get; }
    }
}
