using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Runtime;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Mcp;

/// The open project's plugins over MCP: plugin_list reports each entry of the project's list as the
/// process's plugin host left it (loaded, not enabled here, refused, missing) with its settings,
/// plugin_enable adds an entry or changes its path and platforms, plugin_disable turns one off (the
/// project keeping its settings), plugin_settings_set changes a loaded plugin's settings, and
/// plugin_scaffold makes the game's own package or adds parts to it (what the editor's Add Native
/// Code does). A plugin's settings are its own reflected type, labelled as the project's settings
/// are ([Setting]), so both read and check them through ReflectedFields. An entry whose plugin is
/// not loaded keeps its settings as written: nothing here can read them, so nothing here changes
/// them.
public static class PluginTools
{
    /// How many tools Register registers (part of EngineTools.EngineToolCount).
    public const int ToolCount = 5;

    [RequiresUnreferencedCode("A plugin's settings are read by reflection.")]
    public static void Register(McpServer server, ProjectSession session,
        BuilderRegistry? builders = null)
    {
        ArgumentNullException.ThrowIfNull(server);
        server.RegisterTool("plugin_list",
            "The plugins the open project enables, in its order: each entry's id, path (a project-local package; empty for the engine's), platforms (empty is every platform its manifest supports), and its state in this host on `platform`: loaded, notEnabled (not enabled on this platform), refused, missing, or pending (enabled after the project opened: it loads when the project next opens), with the reason when it is not loaded. unsupportedPlatforms lists platforms the entry names that its manifest does not support. A loaded plugin with settings reports them (`settings`, as project_info reports the project's), and settingsEditable says whether plugin_settings_set may change them; any other entry's settings are kept as written. `available` lists what the project could enable: each package in its Plugins folder no entry names and each plugin this host links that no entry enables (path empty), with name, version, parts and platforms; `offered` false with a `problem` when it cannot be enabled (its manifest does not read or suit this engine, or its id is taken). Enable one with plugin_enable (its id, and its path for a package).",
            new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                if (!session.IsOpen)
                {
                    outError = McpTools.NoProject;
                    return ToolOutcome.Failed;
                }

                ListJson(session, outResult);
                return ToolOutcome.Answered;
            });

        SchemaBuilder enableSchema = new SchemaBuilder();
        _ = enableSchema.Str("id", "the plugin's manifest id", true);
        _ = enableSchema.Str("path",
            "a project-local package, relative to the project (\"\" for the engine's)");
        _ = enableSchema.Arr("platforms", "string",
            "the platforms it is enabled on; [] for all it supports");
        server.RegisterTool("plugin_enable",
            string.Create(CultureInfo.InvariantCulture,
                $"Enable a plugin in the open project, or change an enabled one's `path` or `platforms`; its settings are kept. `id` is the plugin's manifest id. `path` locates a project-local package (a folder with its Plugin.xml, relative to the project; \"\" for the engine's). `platforms` lists the platforms it is enabled on ({ExportPlatform.List()}), [] for every one its manifest supports. Refused when the id is not a plugin id, when the package at `path` is not this plugin's, or when a platform named is one its manifest does not support. A host enables the project's plugins when it opens the project, so the change takes effect there. Returns the list as plugin_list does."),
            enableSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Enable(session, arguments, outResult, out outError)));

        SchemaBuilder disableSchema = new SchemaBuilder();
        _ = disableSchema.Str("id", "the plugin's id, as plugin_list names it", true);
        server.RegisterTool("plugin_disable",
            "Disable a plugin in the open project: its entry leaves the list, and the project keeps its settings, which a plugin_enable of it later brings back. The plugin stays enabled in a host until it next opens the project. Returns the list as plugin_list does.",
            disableSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                if (!session.IsOpen)
                {
                    outError = McpTools.NoProject;
                    return ToolOutcome.Failed;
                }

                string id = McpTools.ArgString(arguments, "id");
                if (session.Project!.Settings.DisablePlugin(id))
                {
                    return ToolOutcomes.From(SaveList(session, outResult, out outError));
                }

                outError = string.Create(CultureInfo.InvariantCulture,
                    $"the project enables no plugin '{id}' (plugin_list names them)");
                return ToolOutcome.Failed;
            });

        SchemaBuilder settingsSchema = new SchemaBuilder();
        _ = settingsSchema.Str("id", "the plugin's id, as plugin_list names it", true);
        _ = settingsSchema.Map("settings", "the settings to change, by name", true);
        server.RegisterTool("plugin_settings_set",
            "Change a loaded plugin's settings: `id` names it, `settings` holds the settings to change by name (only what is given changes), each taking what its kind takes in project_settings_set. Checked in full before anything changes, then written into the project's entry and saved to the manifest; the plugin sees the new values at once. Refused for a plugin that is not loaded here, has no settings, or whose saved settings did not read (those are kept as written). Returns the entry as plugin_list reports it.",
            settingsSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(SetSettings(session, arguments, outResult, builders,
                    out outError)));

        SchemaBuilder scaffoldSchema = new SchemaBuilder();
        _ = scaffoldSchema.Arr("parts", "string",
            "the parts to make: Engine, Pipeline, Tooling, Editor (default Engine)");
        server.RegisterTool("plugin_scaffold",
            "Scaffold the game's native code, as the editor's Add Native Code does: the game's plugin package, where the project's entry for it says or Code/<Game> for a new one (its name from the project's), with the `parts` asked for (Engine, Pipeline, Tooling, Editor; default Engine), each <Game>.<Kind>/ with its project file and a source whose Load finds the service its host hands that kind. A package already there gains the parts it lacks. Lists them in its Plugin.xml, enables the package in the project and saves. Refused when every part asked for is there, or that folder is there without the package; it never overwrites code. The editor's Project > Build and Reload Code (the action project.reloadCode) builds it and loads it into the editor; an export compiles it into the game's player. Returns the package's id, path and parts.",
            scaffoldSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Scaffold(session, arguments, outResult, out outError)));
    }

    /// plugin_scaffold: the game's package, or the parts it lacks, as Add Native Code makes them.
    private static bool Scaffold(ProjectSession session, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return false;
        }

        List<PluginPartKind> parts = [];
        JsonValue? given = arguments.Get("parts");
        if (given != null)
        {
            for (int i = 0; i < given.Count; i++)
            {
                JsonValue? name = given.At(i);
                PluginPartKind kind;
                bool known = false;
                if ((name != null) && name.IsString
                    && PluginPartKinds.Parse(name.AsString()).TryGetValue(out PluginPartKind parsed))
                {
                    kind = parsed;
                    known = true;
                }
                else
                {
                    kind = PluginPartKind.Engine;
                }

                if (!known)
                {
                    outError =
                        "`parts` takes part kinds: Engine, Pipeline, Tooling or Editor";
                    return false;
                }

                if (!parts.Contains(kind))
                {
                    parts.Add(kind);
                }
            }
        }

        if (parts.Count == 0)
        {
            parts.Add(PluginPartKind.Engine);
        }

        Result scaffolded = GamePackage.Scaffold(session.Project!, parts.ToArray());
        if (scaffolded.IsError)
        {
            outError = (scaffolded.Error == ErrorCode.AlreadyExists)
                ? "every part asked for is there already, or Plugins/ holds another folder of the game package's name; nothing was touched"
                : "the scaffold failed (log_read says why)";
            return false;
        }

        session.OnSettingsChanged?.Invoke();
        GamePackageInfo package = new GamePackageInfo();
        _ = GamePackage.Find(session.Project!, package);
        outResult.Set("id", JsonValue.MakeString(package.Id));
        outResult.Set("path", JsonValue.MakeString(package.Path));
        JsonValue kinds = JsonValue.MakeArray();
        foreach (PluginPartKind kind in package.Parts)
        {
            kinds.Add(JsonValue.MakeString(kind.ToString()));
        }

        outResult.Set("parts", kinds);
        return true;
    }

    /// The settings object an enabled plugin's parts read, or null.
    private static object? LoadedSettings(ProjectSession session, string id) =>
        session.Plugins?.Settings(id);

    /// A settings object's [Setting] fields; its type is known only at run time, which is why this
    /// carries the trimming annotation rather than naming a type.
    [RequiresUnreferencedCode("A plugin's settings type is read by reflection.")]
    private static List<FieldAccessor> FieldsOf(object settings)
    {
        List<FieldAccessor> fields = [];
        SettingFields.Of(settings.GetType(), fields);
        return fields;
    }

    /// One entry as plugin_list reports it, into `outEntry`.
    [RequiresUnreferencedCode("A plugin's settings are read by reflection.")]
    private static void EntryJson(ProjectSession session, EnabledPlugin entry, JsonValue outEntry)
    {
        PluginStatus status = new PluginStatus();
        PluginStatus.Of(entry, session.Plugins, status);
        outEntry.Set("id", JsonValue.MakeString(entry.Id));
        outEntry.Set("path", JsonValue.MakeString(entry.Path));
        JsonValue platforms = JsonValue.MakeArray();
        foreach (string platform in entry.Platforms)
        {
            platforms.Add(JsonValue.MakeString(platform));
        }

        outEntry.Set("platforms", platforms);
        outEntry.Set("state", JsonValue.MakeString(status.StateName));
        if (status.Reason.Length > 0)
        {
            outEntry.Set("reason", JsonValue.MakeString(status.Reason));
        }

        JsonValue unsupported = JsonValue.MakeArray();
        foreach (string platform in status.UnsupportedPlatforms)
        {
            unsupported.Add(JsonValue.MakeString(platform));
        }

        outEntry.Set("unsupportedPlatforms", unsupported);
        PluginManifest? manifest = session.Plugins?.Manifest(entry.Id);
        if (manifest != null)
        {
            outEntry.Set("name", JsonValue.MakeString(manifest.Name));
            outEntry.Set("version", JsonValue.MakeString(manifest.Version));
        }

        object? settings = LoadedSettings(session, entry.Id);
        if (settings != null)
        {
            outEntry.Set("settings", ReflectedFields.ToJson(settings, FieldsOf(settings),
                session.Project!.SourceDb));
        }
        else
        {
            outEntry.Set("settings", JsonValue.MakeNull());
        }

        outEntry.Set("settingsEditable", JsonValue.MakeBool((settings != null)
            && session.Plugins!.SettingsRead(entry.Id)));
    }

    /// The list, into `outResult`.
    [RequiresUnreferencedCode("A plugin's settings are read by reflection.")]
    private static void ListJson(ProjectSession session, JsonValue outResult)
    {
        JsonValue plugins = JsonValue.MakeArray();
        foreach (EnabledPlugin entry in session.Project!.Settings.Plugins)
        {
            JsonValue json = JsonValue.MakeObject();
            EntryJson(session, entry, json);
            plugins.Add(json);
        }

        outResult.Set("platform", JsonValue.MakeString((session.Plugins != null)
            ? session.Plugins.Platform
            : PluginHost.HostPlatform));
        outResult.Set("plugins", plugins);

        // What the project could enable: its Plugins folder's packages and this host's linked
        // plugins that no entry names, each with why it is not offered when it is not.
        List<AvailablePlugin> found = [];
        ReadOnlySpan<PluginPart> parts = (session.PluginParts != null)
            ? System.Runtime.InteropServices.CollectionsMarshal.AsSpan(
                session.PluginParts as List<PluginPart>)
            : PluginRegistry.Parts;
        PluginDiscovery.Discover(session.Project.Directory, session.Project.Settings, parts, found);
        JsonValue available = JsonValue.MakeArray();
        foreach (AvailablePlugin plugin in found)
        {
            JsonValue item = JsonValue.MakeObject();
            item.Set("id", JsonValue.MakeString(plugin.Id));
            item.Set("path", JsonValue.MakeString(plugin.Path));
            item.Set("name", JsonValue.MakeString(plugin.Name));
            item.Set("version", JsonValue.MakeString(plugin.Version));
            JsonValue kinds = JsonValue.MakeArray();
            foreach (string part in plugin.Parts)
            {
                kinds.Add(JsonValue.MakeString(part));
            }

            item.Set("parts", kinds);
            JsonValue platforms = JsonValue.MakeArray();
            foreach (string platform in plugin.Platforms)
            {
                platforms.Add(JsonValue.MakeString(platform));
            }

            item.Set("platforms", platforms);
            item.Set("offered", JsonValue.MakeBool(plugin.Problem.Length == 0));
            if (plugin.Problem.Length > 0)
            {
                item.Set("problem", JsonValue.MakeString(plugin.Problem));
            }

            available.Add(item);
        }

        outResult.Set("available", available);
    }

    /// Saves the manifest after a change to the list and tells the host; the list, or why not.
    [RequiresUnreferencedCode("A plugin's settings are read by reflection.")]
    private static bool SaveList(ProjectSession session, JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        if (session.Project!.SaveSettings().IsError)
        {
            outError =
                "the plugins changed but the manifest did not save (log_read says why)";
            return false;
        }

        session.OnSettingsChanged?.Invoke();

        // An enabled plugin's content comes into the project's database, and a disabled one's
        // goes.
        session.Project.RelinkPluginContent(new ContentChanges());
        ListJson(session, outResult);
        return true;
    }

    [RequiresUnreferencedCode("A plugin's settings are read by reflection.")]
    private static bool Enable(ProjectSession session, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return false;
        }

        EditorProject project = session.Project!;
        string id = McpTools.ArgString(arguments, "id");
        if (!PluginManifest.IsValidId(id))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"'{id}' is not a plugin id (lower case letters, digits and underscores, starting with a letter)");
            return false;
        }

        EnabledPlugin? existing = project.Settings.FindPlugin(id);
        string path = existing?.Path ?? string.Empty;
        List<string> platforms = [];
        if (existing != null)
        {
            platforms.AddRange(existing.Platforms);
        }

        JsonValue? givenPath = arguments.Get("path");
        if (givenPath != null)
        {
            path = givenPath.AsString();

            // Relative to the project and inside it: a package is the project's own.
            if ((path.Length > 0) && !CorePath.StaysInside(path))
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"'{path}' is not a path inside the project");
                return false;
            }
        }

        JsonValue? givenPlatforms = arguments.Get("platforms");
        if (givenPlatforms != null)
        {
            platforms.Clear();
            for (int i = 0; i < givenPlatforms.Count; i++)
            {
                JsonValue? platform = givenPlatforms.At(i);
                if ((platform == null) || !platform.IsString)
                {
                    outError = string.Create(CultureInfo.InvariantCulture,
                        $"`platforms` takes platform names ({ExportPlatform.List()})");
                    return false;
                }

                if (!platforms.Contains(platform.AsString()))
                {
                    platforms.Add(platform.AsString());
                }
            }
        }

        // The manifest to check the platforms against: the package's own, else the host's.
        PluginManifest package = new PluginManifest();
        PluginManifest? manifest = session.Plugins?.Manifest(id);
        if (path.Length > 0)
        {
            string directory = CorePath.Join(project.Directory, path);
            if (PluginManifest.Load(directory, package).IsError)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"'{path}' holds no plugin manifest (Plugin.xml) that reads");
                return false;
            }

            if (package.Id != id)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"the package at '{path}' is plugin '{package.Id}', not '{id}'");
                return false;
            }

            manifest = package;
        }

        if (manifest != null)
        {
            foreach (string platform in platforms)
            {
                if (manifest.FindPlatform(platform) != null)
                {
                    continue;
                }

                StringBuilder names = new StringBuilder();
                foreach (PluginPlatform supported in manifest.Platforms)
                {
                    if (names.Length > 0)
                    {
                        _ = names.Append(", ");
                    }

                    _ = names.Append(supported.Platform);
                }

                outError = string.Create(CultureInfo.InvariantCulture,
                    $"plugin '{id}' does not support {platform} (it supports: {((names.Length == 0) ? "none" : names.ToString())})");
                return false;
            }
        }

        if (existing == null)
        {
            string refusal = project.PluginEnableRefusal(id, path);
            if (refusal.Length != 0)
            {
                outError = refusal;
                return false;
            }
        }

        // An entry turned off before comes back with its settings.
        EnabledPlugin entry = existing ?? project.Settings.EnablePlugin(id);
        entry.Path = path;
        entry.Platforms.Clear();
        entry.Platforms.AddRange(platforms);
        return SaveList(session, outResult, out outError);
    }

    [RequiresUnreferencedCode("A plugin's settings are read by reflection.")]
    private static bool SetSettings(ProjectSession session, JsonValue arguments,
        JsonValue outResult, BuilderRegistry? builders, out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return false;
        }

        EditorProject project = session.Project!;
        string id = McpTools.ArgString(arguments, "id");
        EnabledPlugin? entry = project.Settings.FindPlugin(id);
        if (entry == null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"the project enables no plugin '{id}' (plugin_list names them)");
            return false;
        }

        object? settings = LoadedSettings(session, id);
        if (settings == null)
        {
            PluginStatus status = new PluginStatus();
            PluginStatus.Of(entry, session.Plugins, status);
            outError = (status.State == PluginState.Loaded)
                ? string.Create(CultureInfo.InvariantCulture, $"plugin '{id}' has no settings")
                : string.Create(CultureInfo.InvariantCulture,
                    $"{status.Reason}; its settings are kept as written");
            return false;
        }

        if (!session.Plugins!.SettingsRead(id))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"plugin '{id}': its saved settings did not read as its settings type, so they are kept as written (log_read says why)");
            return false;
        }

        List<FieldAccessor> fields = FieldsOf(settings);
        JsonValue? given = arguments.Get("settings");
        for (int i = 0; (given != null) && (i < given.Count); i++)
        {
            string name = new string(given.KeyAt(i));
            bool known = false;
            foreach (FieldAccessor field in fields)
            {
                known |= SettingFields.Key(field) == name;
            }

            if (known)
            {
                continue;
            }

            StringBuilder names = new StringBuilder();
            foreach (FieldAccessor field in fields)
            {
                if (names.Length > 0)
                {
                    _ = names.Append(", ");
                }

                _ = names.Append(SettingFields.Key(field));
            }

            outError = string.Create(CultureInfo.InvariantCulture,
                $"plugin '{id}' has no setting '{name}' (its settings: {((names.Length == 0) ? "none" : names.ToString())})");
            return false;
        }

        // Everything is checked before anything changes: a refusal leaves the settings as they
        // were.
        List<ReflectedFields.Change> changes = [];
        StringBuilder error = new StringBuilder();
        if (!ReflectedFields.Check(given ?? JsonValue.MakeObject(), fields, project.SourceDb,
            changes, error, builders))
        {
            outError = error.ToString();
            return false;
        }

        ReflectedFields.Apply(settings, changes);
        if (EnabledPlugin.WriteSettings((ISerializable)settings, entry.Settings).IsError
            || project.SaveSettings().IsError)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"plugin '{id}': the settings changed but the manifest did not save (log_read says why)");
            return false;
        }

        session.OnSettingsChanged?.Invoke();
        EntryJson(session, entry, outResult);
        return true;
    }
}
