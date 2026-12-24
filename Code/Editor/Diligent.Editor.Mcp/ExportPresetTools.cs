using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Diligent.Core.Reflection;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.VFS;

namespace Diligent.Editor.Mcp;

/// export_presets and export_preset_set: the project's export targets (export_presets.xml), what
/// the editor's Export Presets dialog edits, and the templates this machine can export them with.
/// project_export runs one. A preset's fields are ExportPreset's reflection (its [Setting] fields),
/// through ReflectedFields; the tools' own rules are the preset's name (its identity), removal, and
/// a platform the engine targets and a config it builds.
public static class ExportPresetTools
{
    /// How many tools Register registers (part of EngineTools.EngineToolCount).
    public const int ToolCount = 2;

    private static readonly string[] Configs = ["Debug", "Release", "Test"];

    [RequiresUnreferencedCode("A preset's fields are read by reflection.")]
    public static void Register(McpServer server, ProjectSession session,
        BuilderRegistry? builders = null)
    {
        ArgumentNullException.ThrowIfNull(server);
        server.RegisterTool("export_presets",
            "The open project's export presets. Each preset: its fields as export_preset_set takes them (name, platform, playerName, outputSubdir, additionalFiles, config - \"\" is Release - stageSymbols, pruneToReachable, includeShaderSource (ship custom shaders' HLSL too; off by default), and the display overrides: overridesRender with renderWidth/renderHeight/renderFit, overridesWindow with windowWidth/windowHeight/windowMode/windowResizable/presentMode, overridesOrientation with orientation; an Android64 preset also has its app's: androidApplicationId (as com.studio.game), androidVersionCode, androidVersionName, androidLabel (\"\": the project's name), androidIcon (a square PNG in the project), androidPackage (Apk, Bundle or Both), androidKeystore (\"\": the debug key) and androidKeyAlias; the keystore's password is never a field: the export reads ANDROID_KEYSTORE_PASSWORD), qualityLevelId (the quality level the platform starts at, one of the project's qualityLevelIds; \"\" is the project's default). Every export publishes its platform's player with the game compiled in (an Android64 player on a Linux host). A project without export_presets.xml has one synthesized preset for the host (`synthesized`: true). export_preset_set changes them; project_export runs one.",
            new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(List(session, outResult, out outError)));

        List<FieldAccessor> fields = [];
        SettingFields.Of(typeof(ExportPreset), fields);
        SchemaBuilder schema = new SchemaBuilder();
        ReflectedFields.AddToSchema(schema, fields, builders);
        _ = schema.Boolean("remove",
            "delete the preset instead; nothing but `name` may be given");
        server.RegisterTool("export_preset_set",
            string.Create(CultureInfo.InvariantCulture,
                $"Create, change or remove one export preset of the open project, by `name` (required): only what is given changes, a field name that is no preset field is refused with the list, and a new preset starts as the host's platform, Release. `platform` takes one of {ExportPlatform.List()} and `config` Debug, Release, Test or \"\" (Release); a choice takes one of its values by name (renderFit, windowMode, orientation); qualityLevelId must be one of the project's qualityLevelIds, \"\" for the project's default. The android* fields are an Android64 preset's alone, and an application id is checked as Android takes it. Checked in full before anything changes, then saved to export_presets.xml (a project with none starts from its synthesized host preset, which stays). Returns the presets as export_presets does."),
            schema.Build(), ToolAnnotations.Overwrites,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Set(session, arguments, outResult, builders, out outError)));
    }

    /// The presets on disk, else the synthesized default. True when they came from the file.
    private static bool LoadPresets(EditorProject project, ExportPresetSet outPresets)
    {
        NativeFileSystem projectFs = new NativeFileSystem(project.Directory);
        if (ExportPresetsFile.Load(projectFs, outPresets).IsOk)
        {
            return true;
        }

        ExportPresetsFile.Defaults(outPresets);
        return false;
    }

    [RequiresUnreferencedCode("A preset's fields are read by reflection.")]
    private static bool List(ProjectSession session, JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return false;
        }

        ExportPresetSet presets = new ExportPresetSet();
        bool fromFile = LoadPresets(session.Project!, presets);
        Describe(session.Project!, presets, fromFile, outResult);
        return true;
    }

    /// The presets as JSON; an asset field (the quality level) names its path in the project.
    [RequiresUnreferencedCode("A preset's fields are read by reflection.")]
    private static void Describe(EditorProject project, ExportPresetSet presets, bool fromFile,
        JsonValue outResult)
    {
        JsonValue list = JsonValue.MakeArray();
        List<FieldAccessor> fields = [];
        SettingFields.Of(typeof(ExportPreset), fields);
        foreach (ExportPreset preset in presets.Presets)
        {
            List<FieldAccessor> own = [];
            FieldsFor(fields, preset.Platform, own);
            list.Add(ReflectedFields.ToJson(preset, own, project.SourceDb));
        }

        outResult.Set("presets", list);
        outResult.Set("synthesized", JsonValue.MakeBool(!fromFile));
    }

    /// The platform `field` belongs to alone (the Android app's fields are an Android64 preset's),
    /// or empty when it is every platform's.
    private static string FieldPlatform(FieldAccessor field) =>
        field.Get<PresetPlatformAttribute>()?.Platform ?? string.Empty;

    /// The fields a preset of `platform` has: every platform's and its own.
    private static void FieldsFor(List<FieldAccessor> fields, string platform,
        List<FieldAccessor> outFields)
    {
        foreach (FieldAccessor field in fields)
        {
            string only = FieldPlatform(field);
            if ((only.Length == 0) || (only == platform))
            {
                outFields.Add(field);
            }
        }
    }

    [RequiresUnreferencedCode("A preset's fields are read by reflection.")]
    private static bool Set(ProjectSession session, JsonValue arguments, JsonValue outResult,
        BuilderRegistry? builders, out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return false;
        }

        EditorProject project = session.Project!;
        string name = McpTools.ArgString(arguments, "name");
        if (name.Length == 0)
        {
            outError = "`name` names the preset to create, change or remove";
            return false;
        }

        List<FieldAccessor> fields = [];
        SettingFields.Of(typeof(ExportPreset), fields);

        // A field that is no preset field never gets here: the server refuses an argument the
        // schema does not declare, naming the ones it does.
        ExportPresetSet presets = new ExportPresetSet();
        _ = LoadPresets(project, presets);
        ExportPreset? existing = presets.Find(name);

        JsonValue? remove = arguments.Get("remove");
        if ((remove != null) && remove.AsBool())
        {
            if (arguments.Count > 2)
            {
                outError = "`remove` takes only `name`";
                return false;
            }

            if (existing == null)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"no preset named '{name}'");
                return false;
            }

            _ = presets.Presets.Remove(existing);
            return Save(project, presets, outResult, out outError);
        }

        // Everything is checked before anything changes: a refusal leaves the file as it was.
        List<ReflectedFields.Change> changes = [];
        StringBuilder error = new StringBuilder();
        if (!ReflectedFields.Check(arguments, fields, project.SourceDb, changes, error, builders))
        {
            outError = error.ToString();
            return false;
        }

        // The platform the engine targets and a config it builds.
        JsonValue? givenPlatform = arguments.Get("platform");
        if ((givenPlatform != null) && !ExportPlatform.IsKnown(givenPlatform.AsString()))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"`platform` takes one of {ExportPlatform.List()}");
            return false;
        }

        // A platform's own fields go on a preset of that platform alone: the one it has after this.
        string platform = (givenPlatform != null)
            ? givenPlatform.AsString()
            : (existing?.Platform ?? BuildLayout.HostPlatformName);
        foreach (FieldAccessor field in fields)
        {
            string only = FieldPlatform(field);
            string key = SettingFields.Key(field);
            if ((only.Length > 0) && (arguments.Get(key) != null) && (only != platform))
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"`{key}` is an {only} preset's alone; '{name}' is {platform}");
                return false;
            }
        }

        JsonValue? applicationId = arguments.Get("androidApplicationId");
        if ((applicationId != null)
            && !ExportPreset.CheckAndroidApplicationId(applicationId.AsString(), out string why))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"`androidApplicationId`: {why}");
            return false;
        }

        JsonValue? config = arguments.Get("config");
        if ((config != null) && (config.AsString().Length > 0)
            && (Array.IndexOf(Configs, config.AsString()) < 0))
        {
            outError = "`config` takes Debug, Release, Test or \"\" (Release)";
            return false;
        }

        // A preset starts at one of the project's quality levels, or its export would ship a level
        // the game's options menu does not know. Checked on a copy, so a refusal changes nothing.
        if (arguments.Get("qualityLevelId") != null)
        {
            ExportPreset candidate = new ExportPreset();
            if (existing != null)
            {
                existing.CopyTo(candidate);
            }
            else
            {
                candidate.Name = name;
            }

            ReflectedFields.Apply(candidate, changes);
            ExportDriver.PresetQualityRefusal(project.Settings, candidate, out string refusal);
            if (refusal.Length > 0)
            {
                outError = refusal;
                return false;
            }
        }

        ExportPreset preset = existing ?? new ExportPreset
        {
            Name = name,
            Platform = BuildLayout.HostPlatformName,
        };
        if (existing == null)
        {
            presets.Presets.Add(preset);
        }

        ReflectedFields.Apply(preset, changes);
        return Save(project, presets, outResult, out outError);
    }

    [RequiresUnreferencedCode("A preset's fields are read by reflection.")]
    private static bool Save(EditorProject project, ExportPresetSet presets, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        NativeFileSystem projectFs = new NativeFileSystem(project.Directory);
        if (ExportPresetsFile.Save(projectFs, presets).IsError)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"{ExportPresetsFile.FileName} did not save");
            return false;
        }

        Describe(project, presets, true, outResult);
        return true;
    }
}
