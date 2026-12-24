using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Importer;

namespace Diligent.Editor.Mcp;

/// asset_import / asset_cook: the WRITE side. Routing (which importer, by extension and hint),
/// refusals and the result shapes are here, shared by every host; the work runs through the host's
/// IProjectOperations: inline on the stdio host, the editor's cook and task services otherwise, the
/// tool re-entered each pump until they finish. The importer registry is the host's (the same set
/// the editor's drag and drop routes through) and outlives the server.
///
/// Import resolves the extension with FindAllFor, the interactive path's call, not the singular
/// FindFor whose first claimant always won: `.png` is claimed by the texture, the image and the
/// heightfield importers. Without a hint the first claimant keeps the default and the result names
/// the alternatives, so an agent re-imports with `importer` set.
///
/// A SETTING IS READ AND WRITTEN THROUGH ITS `FieldInfo` on the object that holds it (the options,
/// or settings added beside them), where the Beef took that object's address and added the field's
/// offset; GetValue and SetValue reach the same field.
public static class AssetWriteTools
{
    [RequiresUnreferencedCode("Reads an importer's settings by reflection.")]
    public static void Register(McpServer server, ProjectSession session,
        ImporterRegistry importers, IProjectOperations operations)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(importers);
        McpPathPolicy paths = server.Paths;

        SchemaBuilder importSchema = new SchemaBuilder();
        _ = importSchema.Str("source",
            "absolute path to the file to import (in the project, the temp or user-data folder, or a folder the user allowed)",
            true);
        _ = importSchema.Str("group",
            "source-DB group path to place it in (slash-joined; default root)");
        _ = importSchema.Str("importer",
            "which importer to use when several claim the extension, by label (the result of an unhinted import lists them)");
        _ = importSchema.Map("options",
            "the importer's settings, as the import window shows them: {\"<setting>\": value}, a flag true or false, a number, or a choice by its value's name (a model's \"Up axis\": \"Z\"), the setting named by its label, case and spaces ignored (a model's: Scale, Up axis, Textures, Materials, Animations, Generate prefab, Generate scene, Generate collision, Convex collision, Generate LODs, Root motion); an unknown one is refused with the importer's list, unnamed settings keep their defaults, and the result lists every setting's value");
        _ = importSchema.Map("parts",
            "each part's own settings, as the import window's part details show them: {\"<part>\": {\"<setting>\": value}}, the part by its name in the file, its settings by label as `options` takes them (a model's clips: Loop, Root travel, Root height, Root turn); a part not named imports as it would, its earlier import's settings or the file's defaults (a clip new to the project does not loop), and the result lists each named part's settings");
        _ = importSchema.Str("name",
            "the asset's name (a single-asset importer's; default: the file's stem)");
        _ = importSchema.Str("onConflict",
            "when another file's asset of this type has the name: refuse (default), replace, or keepBoth");
        server.RegisterTool("asset_import",
            "Import an OS file into the open project: copy it under Sources/, in its group's folder (a code file or project file into the project's Code/ folder instead, its fileName starting Code/), and create the typed asset in the source database, routed by extension. When several importers claim the extension the first is used and the result names the alternatives; pass `importer` to choose. A name held by an asset of another type is refused; one held by another file's asset of its type is refused unless `onConflict` says `replace` (that asset takes the new file, its guid and references kept) or `keepBoth` (the next free name); re-importing the same file replaces its asset. Does not cook - call asset_cook next.",
            importSchema.Build(), ToolAnnotations.Creates.OpenWorld,
            (ToolCall call, JsonValue arguments, JsonValue outResult, out string outError) =>
                Import(session, importers, operations, paths, call, arguments, outResult,
                    out outError));

        SchemaBuilder cookSchema = new SchemaBuilder();
        _ = cookSchema.Boolean("force", "re-cook every buildable asset regardless of cleanliness");
        server.RegisterTool("asset_cook",
            "Run the incremental cook over the open project: plan the dirty set and build it into the cooked database. Returns the cook stats (planned/cooked/failed/orphans; unbuildable, a source of a type nothing builds, scenes and prefabs aside since they ship as they are; unreadable, a source that did not read and never cooks: the Console names it).",
            cookSchema.Build(), ToolAnnotations.Rebuilds,
            (ToolCall call, JsonValue arguments, JsonValue outResult, out string outError) =>
                Cook(session, operations, call, arguments, outResult, out outError));
    }

    [RequiresUnreferencedCode("Reads an importer's settings by reflection.")]
    private static ToolOutcome Import(ProjectSession session, ImporterRegistry importers,
        IProjectOperations operations, McpPathPolicy paths, ToolCall call, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return ToolOutcome.Failed;
        }

        if (!paths.Check(McpTools.ArgString(arguments, "source"), out string source,
            out outError))
        {
            return ToolOutcome.Failed;
        }

        string hint = McpTools.ArgString(arguments, "importer");
        string suffix = ImportPaths.ExtensionLower(source);

        List<IFileImporter> claimants = [];
        importers.FindAllFor(suffix, claimants);
        if (claimants.Count == 0)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"no importer registered for '.{suffix}' files");
            return ToolOutcome.Failed;
        }

        IFileImporter? importer = null;
        if (hint.Length == 0)
        {
            importer = claimants[0];
        }
        else
        {
            foreach (IFileImporter candidate in claimants)
            {
                if (candidate.Label == hint)
                {
                    importer = candidate;
                }
            }

            if (importer == null)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"no importer '{hint}' claims '.{suffix}'; the claimants are: {Labels(claimants, null)}");
                return ToolOutcome.Failed;
            }
        }

        // The options: the importer's defaults, then the call's settings by label.
        ImportOptions? options = importer.CreateOptions();
        if (options != null)
        {
            // As the window would start them.
            importer.InitializeOptions(source, options);
        }

        List<ImportSetting> settings = [];
        options?.GetSettings(settings);
        JsonValue? asked = arguments.Get("options");
        if (asked != null)
        {
            if (!asked.IsObject)
            {
                outError =
                    "`options` takes an object of settings: {\"Generate collision\": true}";
                return ToolOutcome.Failed;
            }

            // Twice: the first pass sets each and lets the importer change what follows from it (a
            // texture's colour space with its usage); the second sets each again, so a setting asked
            // for explicitly keeps its value whatever followed.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < asked.Count; i++)
                {
                    string key = new string(asked.KeyAt(i));
                    JsonValue? value = asked.Get(key);
                    if ((options == null) || !options.FindSetting(key, out ImportSetting found))
                    {
                        outError = string.Create(CultureInfo.InvariantCulture,
                            $"the {importer.Label} importer has no option '{key}'; its options are: {SettingLabels(settings)}");
                        return ToolOutcome.Failed;
                    }

                    if (!SetFromJson(found, key, value, out outError))
                    {
                        return ToolOutcome.Failed;
                    }

                    if (pass == 0)
                    {
                        importer.SettingChanged(options, found.Field);
                    }
                }
            }
        }

        ImportRequest request = new ImportRequest
        {
            Source = source,
            GroupPath = McpTools.ArgString(arguments, "group"),
            Importer = importer,
        };

        // The name asked for, and what to do when another file's asset holds it.
        string conflict = McpTools.ArgString(arguments, "onConflict");
        switch (conflict)
        {
            case "":
            case "refuse":
                request.OnConflict = ImportConflictChoice.Refuse;
                break;
            case "replace":
                request.OnConflict = ImportConflictChoice.Replace;
                break;
            case "keepBoth":
                request.OnConflict = ImportConflictChoice.KeepBoth;
                break;
            default:
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"onConflict is refuse, replace or keepBoth, not '{conflict}'");
                return ToolOutcome.Failed;
        }

        ImportOptions? named = options;
        string wanted = McpTools.ArgString(arguments, "name");
        if (wanted.Length > 0)
        {
            named ??= new ImportOptions();
            named.Selection.Entries.Clear();
            ImportPaths.SingleAssetPlan(source, named.Selection);
            named.Selection.Entries[0].TargetName = wanted;
        }

        // Each part's own settings (a clip's Loop), as the import window's part details set them.
        JsonValue partsApplied = JsonValue.MakeObject();
        JsonValue? askedParts = arguments.Get("parts");
        if (askedParts != null)
        {
            if (!askedParts.IsObject)
            {
                outError = "`parts` takes an object of parts, each an object of settings: "
                    + "{\"Attack\": {\"Loop\": false}}";
                return ToolOutcome.Failed;
            }

            named ??= new ImportOptions();
            Group partGroup = McpTools.ResolveGroupPath(session.Project!.SourceDb.RootGroup,
                request.GroupPath);
            if (!SetPartSettings(importer, source, named, partGroup, askedParts, partsApplied,
                out outError))
            {
                return ToolOutcome.Failed;
            }
        }

        request.Options = named;

        // The clash, refused here with what holds the name (the importer refuses too).
        {
            EditorProject project = session.Project!;
            Group into = McpTools.ResolveGroupPath(project.SourceDb.RootGroup, request.GroupPath);
            string ledger = ImportPaths.ImportLedgerPath(project.CacheRoot());
            ImportClash clash = new ImportClash();
            importer.FindClash(into, source, named?.Selection, ledger, clash);
            if (!ImportPaths.ImportClashAllows(clash, request.OnConflict))
            {
                outError = ImportPaths.DescribeImportClash(clash)
                    + ((clash.Kind == ImportClashKind.OtherType)
                        ? " Pass `name`."
                        : " Pass `onConflict`: replace or keepBoth (or `name`).");
                return ToolOutcome.Failed;
            }
        }

        ImportOutcome done = new ImportOutcome();
        StringBuilder error = new StringBuilder();
        switch (operations.Import(call, request, done, error))
        {
            case OperationStep.Failed:
                outError = error.ToString();
                return ToolOutcome.Failed;

            // The host's import is still running.
            case OperationStep.NotYet:
                return ToolOutcome.NotFinished;
            default:
                break;
        }

        outResult.Set("guid", McpTools.GuidToJson(done.Id));
        outResult.Set("name", JsonValue.MakeString(done.Name));
        outResult.Set("type", JsonValue.MakeString(done.Type));
        outResult.Set("typeNamespace", JsonValue.MakeString(done.TypeNamespace));
        outResult.Set("deferredWrites", JsonValue.MakeNumber(done.DeferredWrites));
        outResult.Set("prepareMs", JsonValue.MakeNumber(done.PrepareMs));
        outResult.Set("mainMs", JsonValue.MakeNumber(done.MainMs));
        outResult.Set("flushMs", JsonValue.MakeNumber(done.FlushMs));
        outResult.Set("importer", JsonValue.MakeString(importer.Label));
        if (settings.Count > 0)
        {
            outResult.Set("options", SettingsJson(settings));
        }

        if (partsApplied.Count > 0)
        {
            outResult.Set("parts", partsApplied);
        }

        if (claimants.Count > 1)
        {
            JsonValue alternatives = JsonValue.MakeArray();
            foreach (IFileImporter candidate in claimants)
            {
                if (candidate != importer)
                {
                    alternatives.Add(JsonValue.MakeString(candidate.Label));
                }
            }

            outResult.Set("alsoClaimableBy", alternatives);
        }

        return ToolOutcome.Answered;
    }

    /// Sets `found` from its JSON value: a flag true or false, a number, or a choice by its case's
    /// name. False, with why, for a value of the wrong kind or a setting of another type.
    [RequiresUnreferencedCode("Writes an importer's settings by reflection.")]
    private static bool SetFromJson(ImportSetting found, string key, JsonValue? value,
        out string outError)
    {
        outError = string.Empty;
        Type type = found.Field.FieldType;
        if (type == typeof(bool))
        {
            if ((value == null) || !value.IsBool)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"option '{key}' takes true or false");
                return false;
            }

            found.SetValue(value.AsBool());
        }
        else if (type == typeof(float))
        {
            if ((value == null) || !value.IsNumber)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"option '{key}' takes a number");
                return false;
            }

            found.SetValue((float)value.AsNumber());
        }
        else if (type.IsEnum)
        {
            // By a case's name only (an Enum.Parse would take a number too).
            if (!FieldJson.EnumValueOf(type, value, out long data)
                || ((value != null) && !value.IsString))
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"option '{key}' takes {SettingFields.ChoiceNames(type)}");
                return false;
            }

            found.Field.SetValue(found.Owner, Enum.ToObject(found.Field.FieldType, data));
        }
        else
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"option '{key}' is not one asset_import sets");
            return false;
        }


        return true;
    }

    /// The settings and their values, each under its label.
    [RequiresUnreferencedCode("Reads an importer's settings by reflection.")]
    private static JsonValue SettingsJson(List<ImportSetting> settings)
    {
        JsonValue applied = JsonValue.MakeObject();
        foreach (ImportSetting setting in settings)
        {
            string label = ImportOptions.SettingLabel(setting.Field);
            object? value = setting.GetValue();
            Type type = setting.Field.FieldType;
            if (type == typeof(bool))
            {
                applied.Set(label, JsonValue.MakeBool((value is bool flag) && flag));
            }
            else if (type == typeof(float))
            {
                applied.Set(label, JsonValue.MakeNumber((value is float number) ? number : 0.0f));
            }
            else if (type.IsEnum)
            {
                applied.Set(label, JsonValue.MakeString(value?.ToString() ?? string.Empty));
            }
        }

        return applied;
    }

    /// Puts each part `asked` names, by its name in the file, on the options' selection with its
    /// own settings: as the part would import (its earlier import's, else the file's defaults),
    /// then the call's by label. The parts and their settings go into `outApplied`.
    [RequiresUnreferencedCode("Writes a part's settings by reflection.")]
    private static bool SetPartSettings(IFileImporter importer, string source,
        ImportOptions options, Group group, JsonValue asked, JsonValue outApplied,
        out string outError)
    {
        outError = string.Empty;
        ImportPlan plan = new ImportPlan();
        importer.DescribeImport(source, options, null, plan);

        // The parts that have settings of their own, for the answer to a name it does not know.
        List<string> named = [];
        foreach (ImportPlanEntry entry in plan.Entries)
        {
            if (importer.PartSettings(source, options, entry, group) != null)
            {
                named.Add(entry.SourceName);
            }
        }

        for (int i = 0; i < asked.Count; i++)
        {
            string name = new string(asked.KeyAt(i));
            JsonValue? values = asked.Get(name);
            ImportPlanEntry? part = null;
            object? own = null;
            foreach (ImportPlanEntry entry in plan.Entries)
            {
                if (entry.SourceName == name)
                {
                    own = importer.PartSettings(source, options, entry, group);
                    if (own != null)
                    {
                        part = entry;
                        break;
                    }
                }
            }

            if ((part == null) || (own == null))
            {
                outError = (named.Count == 0)
                    ? string.Create(CultureInfo.InvariantCulture,
                        $"no part of this file has settings of its own, so there is no '{name}'")
                    : string.Create(CultureInfo.InvariantCulture,
                        $"this file has no part '{name}' with settings; its parts that have them are: {string.Join(", ", named)}");
                return false;
            }

            if ((values == null) || !values.IsObject)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"part '{name}' takes an object of settings: {{\"Loop\": false}}");
                return false;
            }

            List<ImportSetting> settings = [];
            ImportOptions.SettingsOf(own, settings);
            for (int k = 0; k < values.Count; k++)
            {
                string key = new string(values.KeyAt(k));
                if (!ImportOptions.FindLabelled(settings, key, out ImportSetting found))
                {
                    outError = string.Create(CultureInfo.InvariantCulture,
                        $"part '{name}' has no setting '{key}'; its settings are: {SettingLabels(settings)}");
                    return false;
                }

                if (!SetFromJson(found, key, values.Get(key), out outError))
                {
                    return false;
                }
            }

            ImportPlanEntry chosen = new ImportPlanEntry(part.Kind, part.SourceName,
                part.TargetName);
            chosen.SetSettings(own);
            options.Selection.Add(chosen);
            outApplied.Set(name, SettingsJson(settings));
        }

        return true;
    }

    private static string Labels(List<IFileImporter> importers, IFileImporter? except)
    {
        StringBuilder text = new StringBuilder();
        foreach (IFileImporter importer in importers)
        {
            if (importer == except)
            {
                continue;
            }

            if (text.Length > 0)
            {
                _ = text.Append(", ");
            }

            _ = text.Append(importer.Label);
        }

        return text.ToString();
    }

    [RequiresUnreferencedCode("Reads an importer's settings by reflection.")]
    private static string SettingLabels(List<ImportSetting> settings)
    {
        if (settings.Count == 0)
        {
            return "none";
        }

        StringBuilder text = new StringBuilder();
        for (int i = 0; i < settings.Count; i++)
        {
            if (i > 0)
            {
                _ = text.Append(", ");
            }

            _ = text.Append(ImportOptions.SettingLabel(settings[i].Field));
        }

        return text.ToString();
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A cook reads and writes assets through the serializable registry.")]
    private static ToolOutcome Cook(ProjectSession session, IProjectOperations operations,
        ToolCall call, JsonValue arguments, JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return ToolOutcome.Failed;
        }

        CookOutcome done = default;
        StringBuilder error = new StringBuilder();
        switch (operations.Cook(call, McpTools.ArgBool(arguments, "force"), ref done, error))
        {
            case OperationStep.Failed:
                outError = error.ToString();
                return ToolOutcome.Failed;

            // The host's cook is still running.
            case OperationStep.NotYet:
                return ToolOutcome.NotFinished;
            default:
                break;
        }

        outResult.Set("planned", JsonValue.MakeNumber(done.Planned));
        outResult.Set("cooked", JsonValue.MakeNumber(done.Cooked));
        outResult.Set("failed", JsonValue.MakeNumber(done.Failed));
        outResult.Set("skipped", JsonValue.MakeNumber(done.Skipped));
        outResult.Set("orphansSwept", JsonValue.MakeNumber(done.OrphansSwept));
        outResult.Set("upToDate", JsonValue.MakeNumber(done.UpToDate));
        outResult.Set("unbuildable", JsonValue.MakeNumber(done.Unbuildable));
        outResult.Set("unreadable", JsonValue.MakeNumber(done.Unreadable));
        return ToolOutcome.Answered;
    }
}
