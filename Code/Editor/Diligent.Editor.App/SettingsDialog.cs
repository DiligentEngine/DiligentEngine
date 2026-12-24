using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Engine.Project;
using Diligent.GUI;
using Diligent.Runtime;
using PropertyInfo = Diligent.GUI.PropertyInfo;
using Diligent.Editor.Project;
using Diligent.Settings;

namespace Diligent.Editor.App;

// Project Settings: the project's manifest (Project.xml) on the property grid, a window over its
// markup (Data/Editor/ProjectSettings.xml). The rows are a bag made from ProjectSettings'
// reflection (SettingFields), a section per category the settings name, each by its label: text, a
// number within its range, a check box, an enum's choices by name, and each asset setting an asset
// reference to the source type it names (a list of them for a list setting), so the slot picks,
// drops and clears as an inspector's does. The engine version the project was last saved with
// shows, read only. The project's plugins follow in their own section, a group per entry in its
// order under "In this project": an Enabled box, its state in the process's plugin host, and for a
// loaded plugin its settings, rows made the same way from its settings type; an entry whose plugin
// is not loaded keeps its settings as written. After them, under "Available", what the project
// could enable (PluginDiscovery, read from its Plugins folder each time the dialog opens): each
// package no entry names and each linked plugin no entry enables, unchecked, or with why it cannot
// be enabled. Save writes the rows back (a list's empty and repeated entries dropped), keeps the
// path mirrors beside the guids, writes each loaded plugin's settings into its entry, removes the
// entries left unchecked (a package's folder stays) and adds the plugins checked (on every platform
// their manifests support), persists the manifest and tells the editor (the context's
// settings-changed hook, which the session's settings-derived state follows); a changed plugin list
// takes effect when the project opens again. Cancel or closing leaves the manifest as it was.
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "The GUI tree owns the windows, menus and grids this holds: the Beef kept a " +
        "reference beside the tree's own, and what this type does as it goes is close them, " +
        "which its own teardown already does.")]
public sealed class ProjectSettingsDialog
{
    /// Its markup, under the data root.
    public const string MarkupPath = "Editor/ProjectSettings.xml";

    /// The path of the read-only row showing the engine version the project was saved with.
    public const string EngineVersionRow = "engineVersion";

    /// The section the project's plugins show in; plugin `id`'s group is `plugins.&lt;id&gt;`, its
    /// state `plugins.&lt;id&gt;.state` and each setting `plugins.&lt;id&gt;.&lt;name&gt;`.
    public const string PluginsCategory = "Plugins";

    /// The row the entries' groups sit under (`plugins.&lt;id&gt;`), and the one the plugins the
    /// project could enable sit under (`available.&lt;n&gt;`): the grid reaches a row through its
    /// parent's.
    public const string PluginEntriesGroup = "plugins";

    public const string AvailablePluginsGroup = "available";

    private const float Width = 620.0f;

    private const float Height = 480.0f;

    /// Borrowed.
    private readonly EditorContext m_context;

    private readonly Node? m_body;

    private readonly Window? m_window;

    /// Borrowed: the body's.
    private readonly PropertyGrid? m_grid;

    /// The source asset types the settings name, by the name they give, resolved once each (a walk
    /// of the loaded assemblies); null for a name no type has.
    private readonly Dictionary<string, Type?> m_sourceTypes = [];

    /// The loaded plugins whose settings the rows show: their ids, and the objects the rows write
    /// into (the plugin host's, alive while the plugin is enabled).
    private readonly List<string> m_pluginIds = [];

    private readonly List<object> m_pluginSettings = [];

    /// What the project could enable, read at each open.
    private readonly List<AvailablePlugin> m_available = [];

    /// The rows, made again at each open from the manifest as it is then.
    private PropertyBag? m_bag;

    /// The dialog over `context`'s project, its body `body` (the markup's controls by id). `refs`
    /// (what the asset slots ask of the editor) outlives it. Null `body` makes a dialog that never
    /// opens.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public ProjectSettingsDialog(EditorContext context, ResourceRefServices refs, Node? body)
    {
        ArgumentNullException.ThrowIfNull(context);
        m_context = context;
        m_body = body;
        if (m_body == null)
        {
            return;
        }

        m_grid = Find<PropertyGrid>("settings-grid");
        if (m_grid != null)
        {
            ResourceRefEditor.Register(m_grid.Editors, refs);

            // The run behaviour, picked from the game's classes.
            BehaviorClassEditor.Register(m_grid.Editors, () => context.Behaviors);

            // The rows' pools again, with the slot among them.
            m_grid.Refresh();
        }

        m_window = new Window
        {
            Title = "Project Settings",
            Size = new Float2(Width, Height),
        };
        m_window.AddClass("project-settings-window");
        m_window.Content.AddChild(m_body);
        Find<Button>("settings-save")?.SetOnClick(() => Save());
        Find<Button>("settings-cancel")?.SetOnClick(Close);
    }

    /// The plugin parts the editor links, which the project may enable; null is the parts that
    /// registered in this binary (PluginRegistry). BORROWED.
    public List<PluginPart>? LinkedParts { get; set; }

    public bool IsOpen => (m_window != null) && m_window.IsOpen;

    /// The rows (the bag the grid shows); null before the first open.
    public PropertyBag? Rows => m_bag;

    /// The grid the rows show in; null with no markup. The body's.
    public PropertyGrid? Grid => m_grid;

    /// The window (its controls by id, for a test); null with no markup.
    public Window? Window => m_window;

    /// Opens it over `root` as a modal window, the rows the manifest as it is; false with no markup,
    /// no project, or when it is open already.
    [RequiresUnreferencedCode("Reads the settings types' fields by reflection.")]
    public bool Open(Node root)
    {
        if ((m_window == null) || m_window.IsOpen || (m_context.Project == null))
        {
            return false;
        }

        if (m_grid != null)
        {
            // The rows are made again, from the manifest as it is.
            m_grid.Source = null;
        }

        Fill(m_context.Project.Settings);
        if (m_grid != null)
        {
            m_grid.Source = m_bag;
        }

        OpenPluginGroups();
        m_window.OpenModal(root);
        return m_window.IsOpen;
    }

    /// Closes it, the manifest as it was: nothing is written until Save.
    public void Close()
    {
        if (IsOpen)
        {
            m_window!.Close();
        }
    }

    /// Writes the rows into the manifest, keeps the path mirrors, persists it, tells the editor and
    /// closes; false when there is no project (it closes) or the manifest could not be written (it
    /// stays open, the editor told).
    [RequiresUnreferencedCode("Writes the settings types' fields by reflection.")]
    public bool Save()
    {
        EditorProject? project = m_context.Project;
        if (project == null)
        {
            Close();
            return false;
        }

        ProjectSettings settings = project.Settings;
        WriteBack(settings);
        bool pluginsChanged = ApplyPluginChanges(settings);

        // The source-database path mirrors, for display and the older manifest fallback.
        settings.RefreshPathMirrors(id =>
        {
            Instance? instance = project.SourceDb.GetInstance(id);
            return (instance != null) ? instance.GetPath() : string.Empty;
        });
        if (project.SaveSettings().IsError)
        {
            m_context.Notify(NoticeKind.Error, "Project settings save FAILED (see console).");
            return false;
        }

        m_context.SetStatus(pluginsChanged
            ? "Project settings saved. The plugins changed: they load when the project opens again (a package of the project's also with Project > Build and Reload Code)."
            : "Project settings saved.");

        // Settings-derived session state (the default UI font and theme binds) re-applies now;
        // without this a changed default font kept the old bind until reopen.
        m_context.NotifyProjectSettingsChanged();
        string defaultScene = (settings.DefaultScene.Length == 0)
            ? "(none)"
            : settings.DefaultScene;
        GlobalLogger.Log(LogLevel.Information,
            $"Project: settings saved (default scene: {defaultScene})");
        Close();
        return true;
    }

    /// What the Beef's destructor did: it closes, and the grid (which may outlive this, the window's
    /// exit playing) lets go of the bag first.
    public void Detach()
    {
        Close();
        if (m_grid != null)
        {
            m_grid.Source = null;
        }
    }

    /// A guid as a reference row holds it: its text, empty for none.
    private static string GuidText(Guid id) =>
        (id == Guid.Empty) ? string.Empty : id.ToString("D", CultureInfo.InvariantCulture);

    /// What a reference row's text names: empty for none, or text that is no guid.
    private static Guid ParseGuid(string text)
    {
        string trimmed = text.Trim();
        return ((trimmed.Length > 0) && Guid.TryParse(trimmed, out Guid id))
            ? id
            : Guid.Empty;
    }

    private T? Find<T>(string id)
        where T : Node => m_body?.FindElement(id) as T;

    /// The source asset type a setting names, by its full or its short name (the settings give the
    /// short one, "SceneDocument"); null when no type has it.
    [RequiresUnreferencedCode("Finds an asset type by the name a setting carries.")]
    private Type? SourceTypeNamed(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (m_sourceTypes.TryGetValue(name, out Type? known))
        {
            return known;
        }

        Type? found = null;
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            foreach (Type type in assembly.GetTypes())
            {
                // As the page registry's walk: what is no plain named type cannot be an asset type.
                if (type.IsPointer || type.IsArray || type.IsGenericParameter
                    || (type.FullName == null))
                {
                    continue;
                }

                if (AssetTypeNames.Matches(type.FullName, name))
                {
                    found = type;
                    break;
                }
            }

            if (found != null)
            {
                break;
            }
        }

        m_sourceTypes[name] = found;
        return found;
    }

    /// A row per labelled setting, in its category, from the manifest's values; then the engine
    /// version, read only, under the first category.
    [RequiresUnreferencedCode("Reads the settings types' fields by reflection.")]
    private void Fill(ProjectSettings settings)
    {
        m_bag = new PropertyBag();
        List<FieldAccessor> fields = [];
        SettingFields.Of(typeof(ProjectSettings), fields);
        foreach (FieldAccessor field in fields)
        {
            SettingAttribute setting = SettingFields.Setting(field)!;
            if (setting.Label == null)
            {
                continue;
            }

            PropertyInfo? row = AddRow(settings, field, SettingFields.Key(field));
            if (row == null)
            {
                continue;
            }

            row.DisplayName = setting.Label;
            row.Category = SettingFields.Category(field);
        }

        // What last saved it; a save stamps the running engine.
        PropertyInfo version = m_bag.Add(EngineVersionRow, PropertyKind.String,
            new Variant(settings.EngineVersion));
        version.DisplayName = "Engine version";
        version.Category = SettingFields.DefaultCategory;
        version.Description =
            "The engine this project was last saved with; a save stamps the running one.";
        version.ReadOnly = true;
        FillPlugins(settings);
    }

    /// A group per plugin entry: whether it stays enabled, its state, and a loaded plugin's
    /// settings; then a group per plugin the project could enable.
    [RequiresUnreferencedCode("Reads the settings types' fields by reflection.")]
    private void FillPlugins(ProjectSettings settings)
    {
        m_pluginIds.Clear();
        m_pluginSettings.Clear();
        PluginHost? host = m_context.Plugins;
        if (settings.Plugins.Count > 0)
        {
            PropertyInfo entries = m_bag!.Add(PluginEntriesGroup, PropertyKind.Group);
            entries.DisplayName = "In this project";
            entries.Category = PluginsCategory;
        }

        foreach (EnabledPlugin entry in settings.Plugins)
        {
            string group = string.Create(CultureInfo.InvariantCulture,
                $"{PluginEntriesGroup}.{entry.Id}");
            PluginManifest? manifest = host?.Manifest(entry.Id);
            PropertyInfo header = m_bag!.Add(group, PropertyKind.Group);
            header.DisplayName = ((manifest != null) && (manifest.Name.Length > 0))
                ? manifest.Name
                : entry.Id;
            header.Category = PluginsCategory;
            PropertyInfo enabled = m_bag.Add(string.Create(CultureInfo.InvariantCulture,
                $"{group}.enabled"), PropertyKind.Bool, new Variant(true));
            enabled.DisplayName = "Enabled";
            enabled.Category = PluginsCategory;
            enabled.Description =
                "Unchecked, Save turns it off; the project keeps its settings for when it is enabled again, and a package's folder stays.";
            PluginStatus status = new PluginStatus();
            PluginStatus.Of(entry, host, status);
            StringBuilder state = new StringBuilder(status.StateName);
            if (status.Reason.Length > 0)
            {
                _ = state.Append(CultureInfo.InvariantCulture, $": {status.Reason}");
            }

            foreach (string platform in status.UnsupportedPlatforms)
            {
                _ = state.Append(CultureInfo.InvariantCulture,
                    $"; {platform} is not a platform it supports");
            }

            PropertyInfo stateRow = m_bag.Add(string.Create(CultureInfo.InvariantCulture,
                $"{group}.state"), PropertyKind.String, new Variant(state.ToString()));
            stateRow.DisplayName = "State";
            stateRow.Category = PluginsCategory;
            stateRow.ReadOnly = true;
            object? settingsObject = host?.Settings(entry.Id);
            if ((settingsObject == null) || !host!.SettingsRead(entry.Id))
            {
                // Kept as written.
                continue;
            }

            m_pluginIds.Add(entry.Id);
            m_pluginSettings.Add(settingsObject);
            List<FieldAccessor> fields = [];
            SettingFields.Of(settingsObject.GetType(), fields);
            foreach (FieldAccessor field in fields)
            {
                SettingAttribute setting = SettingFields.Setting(field)!;
                if (setting.Label == null)
                {
                    continue;
                }

                PropertyInfo? row = AddRow(settingsObject, field,
                    string.Create(CultureInfo.InvariantCulture,
                        $"{group}.{SettingFields.Key(field)}"));
                if (row == null)
                {
                    continue;
                }

                row.DisplayName = setting.Label;
                row.Category = PluginsCategory;
            }
        }

        FillAvailablePlugins(settings);
    }

    /// Opens the plugins' groups (groups start folded), so each one's Enabled box shows.
    private void OpenPluginGroups()
    {
        if ((m_grid == null) || (m_context.Project == null))
        {
            return;
        }

        m_grid.SetOpen(PluginEntriesGroup, true);
        m_grid.SetOpen(AvailablePluginsGroup, true);
        foreach (EnabledPlugin entry in m_context.Project.Settings.Plugins)
        {
            m_grid.SetOpen(string.Create(CultureInfo.InvariantCulture,
                $"{PluginEntriesGroup}.{entry.Id}"), true);
        }

        for (int i = 0; i < m_available.Count; i++)
        {
            m_grid.SetOpen(string.Create(CultureInfo.InvariantCulture,
                $"{AvailablePluginsGroup}.{i}"), true);
        }
    }

    /// A group per plugin the project could enable (`available.&lt;n&gt;`, PluginDiscovery):
    /// unchecked, with what it is, or with why it cannot be enabled.
    private void FillAvailablePlugins(ProjectSettings settings)
    {
        m_available.Clear();
        EditorProject? project = m_context.Project;
        if (project == null)
        {
            return;
        }

        ReadOnlySpan<PluginPart> linked = (LinkedParts != null)
            ? System.Runtime.InteropServices.CollectionsMarshal.AsSpan(LinkedParts)
            : PluginRegistry.Parts;
        PluginDiscovery.Discover(project.Directory, settings, linked, m_available);
        if (m_available.Count > 0)
        {
            PropertyInfo available = m_bag!.Add(AvailablePluginsGroup, PropertyKind.Group);
            available.DisplayName = "Available";
            available.Category = PluginsCategory;
        }

        for (int i = 0; i < m_available.Count; i++)
        {
            AvailablePlugin plugin = m_available[i];
            string group = string.Create(CultureInfo.InvariantCulture,
                $"{AvailablePluginsGroup}.{i}");
            PropertyInfo header = m_bag!.Add(group, PropertyKind.Group);

            // Its name and version, then where it is: its folder, or linked; a package whose
            // manifest does not read is only its folder.
            if (plugin.Id.Length == 0)
            {
                header.DisplayName = plugin.Path;
            }
            else
            {
                StringBuilder name = new StringBuilder((plugin.Name.Length > 0)
                    ? plugin.Name
                    : plugin.Id);
                if (plugin.Version.Length > 0)
                {
                    _ = name.Append(CultureInfo.InvariantCulture, $" {plugin.Version}");
                }

                _ = (plugin.Path.Length == 0)
                    ? name.Append(" (linked)")
                    : name.Append(CultureInfo.InvariantCulture, $" ({plugin.Path})");
                header.DisplayName = name.ToString();
            }

            header.Category = PluginsCategory;
            StringBuilder state = new StringBuilder();
            if (plugin.Problem.Length == 0)
            {
                PropertyInfo enabled = m_bag.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{group}.enabled"), PropertyKind.Bool, new Variant(false));
                enabled.DisplayName = "Enabled";
                enabled.Category = PluginsCategory;
                enabled.Description =
                    "Checked, Save enables it in the project; it loads when the project opens again (a package of the project's also with Project > Build and Reload Code).";
                _ = state.Append("available:");
                for (int k = 0; k < plugin.Parts.Count; k++)
                {
                    _ = state.Append(CultureInfo.InvariantCulture,
                        $"{((k == 0) ? " " : ", ")}{plugin.Parts[k]}");
                }

                _ = state.Append((plugin.Parts.Count == 1) ? " part on" : " parts on");
                for (int k = 0; k < plugin.Platforms.Count; k++)
                {
                    _ = state.Append(CultureInfo.InvariantCulture,
                        $"{((k == 0) ? " " : ", ")}{plugin.Platforms[k]}");
                }
            }
            else
            {
                _ = state.Append(CultureInfo.InvariantCulture,
                    $"not offered: {plugin.Problem}");
            }

            PropertyInfo stateRow = m_bag.Add(string.Create(CultureInfo.InvariantCulture,
                $"{group}.state"), PropertyKind.String, new Variant(state.ToString()));
            stateRow.DisplayName = "State";
            stateRow.Category = PluginsCategory;
            stateRow.ReadOnly = true;
        }
    }

    /// The entries left unchecked turn off, the project keeping their settings (a package's folder
    /// stays); the plugins checked join (with the settings they had, if they were on before), on
    /// every platform their manifests support. Whether anything changed.
    private bool ApplyPluginChanges(ProjectSettings settings)
    {
        bool changed = false;
        for (int i = settings.Plugins.Count - 1; i >= 0; i--)
        {
            string path = string.Create(CultureInfo.InvariantCulture,
                $"{PluginEntriesGroup}.{settings.Plugins[i].Id}.enabled");
            if (m_bag!.FindInfo(path) == null)
            {
                continue;
            }

            if (m_bag.GetValue(path, 0).AsBool)
            {
                continue;
            }

            _ = settings.DisablePlugin(settings.Plugins[i].Id);
            changed = true;
        }

        for (int i = 0; i < m_available.Count; i++)
        {
            AvailablePlugin plugin = m_available[i];
            string path = string.Create(CultureInfo.InvariantCulture,
                $"{AvailablePluginsGroup}.{i}.enabled");
            if ((plugin.Problem.Length > 0) || (m_bag!.FindInfo(path) == null)
                || (settings.FindPlugin(plugin.Id) != null))
            {
                continue;
            }

            if (!m_bag.GetValue(path, 0).AsBool)
            {
                continue;
            }

            if (m_context.Project is EditorProject project)
            {
                string refusal = project.PluginEnableRefusal(plugin.Id, plugin.Path);
                if (refusal.Length != 0)
                {
                    m_context.Notify(NoticeKind.Error, refusal);
                    continue;
                }
            }

            settings.EnablePlugin(plugin.Id).Path = plugin.Path;
            changed = true;
        }

        return changed;
    }

    /// The row a setting is, or null for a kind no row shows.
    [RequiresUnreferencedCode("Reads a settings type's fields by reflection.")]
    private PropertyInfo? AddRow(object settings, FieldAccessor field, string name)
    {
        _ = SettingFields.KindOf(field, out SettingKind kind);
        SettingAttribute setting = SettingFields.Setting(field)!;
        switch (kind)
        {
            case SettingKind.Asset:
            {
                Guid id = (field.GetBoxed(settings) is Guid value) ? value : Guid.Empty;
                PropertyInfo row = m_bag!.Add(name, PropertyKind.Reference,
                    new Variant(GuidText(id)));
                row.ReferenceType = SourceTypeNamed(setting.AssetType);
                if (setting.EmptyText != null)
                {
                    row.Description = string.Create(CultureInfo.InvariantCulture,
                        $"None is {setting.EmptyText}");
                }

                return row;
            }

            case SettingKind.AssetList:
            {
                List<Guid> ids = (List<Guid>)field.GetBoxed(settings)!;
                PropertyInfo row = m_bag!.AddList(name, PropertyKind.Reference,
                    new Variant(string.Empty), ids.Count);
                for (int i = 0; i < ids.Count; i++)
                {
                    m_bag.SetValue(string.Create(CultureInfo.InvariantCulture, $"{name}.{i}"), 0,
                        new Variant(GuidText(ids[i])));
                }

                PropertyInfo? element = m_bag.FindElementInfo(name);
                if (element != null)
                {
                    element.ReferenceType = SourceTypeNamed(setting.AssetType);
                }

                return row;
            }

            case SettingKind.TextList:
            {
                List<string> texts = (List<string>)field.GetBoxed(settings)!;
                PropertyInfo row = m_bag!.AddList(name, PropertyKind.String,
                    new Variant(string.Empty), texts.Count);
                for (int i = 0; i < texts.Count; i++)
                {
                    m_bag.SetValue(string.Create(CultureInfo.InvariantCulture, $"{name}.{i}"), 0,
                        new Variant(texts[i]));
                }

                return row;
            }

            case SettingKind.Count:
            {
                uint value = (field.GetBoxed(settings) is uint number) ? number : 0;
                PropertyInfo row = m_bag!.Add(name, PropertyKind.Integer, new Variant((long)value));
                RangeAttribute? range = field.Get<RangeAttribute>();
                if (range != null)
                {
                    row.HasRange = true;
                    row.Min = range.Min;
                    row.Max = range.Max;
                    row.Step = range.Step;
                }

                return row;
            }

            case SettingKind.Choice:
            {
                PropertyInfo row = m_bag!.Add(name, PropertyKind.Enum,
                    new Variant(SettingFields.ReadChoice(settings, field)));
                string[] names = Enum.GetNames(field.FieldType);
                Array values = Enum.GetValuesAsUnderlyingType(field.FieldType);
                for (int i = 0; i < names.Length; i++)
                {
                    row.AddChoice(names[i],
                        Convert.ToInt64(values.GetValue(i), CultureInfo.InvariantCulture));
                }

                return row;
            }

            case SettingKind.Flag:
                return m_bag!.Add(name, PropertyKind.Bool,
                    new Variant(field.GetBoxed(settings) is true));

            case SettingKind.Text:
                return m_bag!.Add(name, PropertyKind.String,
                    new Variant((field.GetBoxed(settings) as string) ?? string.Empty));

            default:
                return null;
        }
    }

    /// The rows into `settings`, and each loaded plugin's into its object and its entry.
    [RequiresUnreferencedCode("Writes the settings types' fields by reflection.")]
    private void WriteBack(ProjectSettings settings)
    {
        if (m_bag == null)
        {
            return;
        }

        WriteRows(settings, string.Empty);
        for (int i = 0; i < m_pluginIds.Count; i++)
        {
            EnabledPlugin? entry = settings.FindPlugin(m_pluginIds[i]);
            if (entry == null)
            {
                continue;
            }

            WriteRows(m_pluginSettings[i], string.Create(CultureInfo.InvariantCulture,
                $"plugins.{m_pluginIds[i]}"));
            if (EnabledPlugin.WriteSettings((ISerializable)m_pluginSettings[i],
                entry.Settings).IsError)
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Editor: plugin '{m_pluginIds[i]}': its settings did not write into the project");
            }
        }
    }

    /// The rows under `group` (top level when empty) into `settings`: each setting a row shows and
    /// may edit.
    [RequiresUnreferencedCode("Writes a settings type's fields by reflection.")]
    private void WriteRows(object settings, string group)
    {
        List<FieldAccessor> fields = [];
        SettingFields.Of(settings.GetType(), fields);
        foreach (FieldAccessor field in fields)
        {
            string key = (group.Length == 0)
                ? SettingFields.Key(field)
                : string.Create(CultureInfo.InvariantCulture,
                    $"{group}.{SettingFields.Key(field)}");
            PropertyInfo? info = m_bag!.FindInfo(key);
            if ((info == null) || info.ReadOnly)
            {
                continue;
            }

            _ = SettingFields.KindOf(field, out SettingKind kind);
            Variant value = m_bag.GetValue(key, 0);
            switch (kind)
            {
                case SettingKind.Asset:
                    // Empty: none.
                    _ = field.SetBoxed(settings, ParseGuid(value.AsString));
                    break;

                case SettingKind.AssetList:
                {
                    List<Guid> ids = (List<Guid>)field.GetBoxed(settings)!;
                    ids.Clear();
                    for (int i = 0; i < m_bag.ElementCount(key, 0); i++)
                    {
                        Guid id = ParseGuid(m_bag.GetValue(
                            string.Create(CultureInfo.InvariantCulture, $"{key}.{i}"), 0)
                            .AsString);

                        // A slot never picked is dropped, and an asset listed twice is listed once.
                        if ((id != Guid.Empty) && !ids.Contains(id))
                        {
                            ids.Add(id);
                        }
                    }

                    break;
                }

                case SettingKind.TextList:
                {
                    List<string> texts = (List<string>)field.GetBoxed(settings)!;
                    texts.Clear();
                    for (int i = 0; i < m_bag.ElementCount(key, 0); i++)
                    {
                        string text = m_bag.GetValue(
                            string.Create(CultureInfo.InvariantCulture, $"{key}.{i}"), 0)
                            .AsString;

                        // An entry left empty is dropped.
                        if (text.Length > 0)
                        {
                            texts.Add(text);
                        }
                    }

                    break;
                }

                case SettingKind.Count:
                    // Held within its range: the bag keeps whatever it is given.
                    SettingFields.CountRange(field, out uint least, out uint most);
                    _ = field.SetBoxed(settings, (uint)System.Math.Max(least,
                        System.Math.Min(value.AsInt, most)));
                    break;

                case SettingKind.Choice:
                    SettingFields.WriteChoice(settings, field, value.AsInt);
                    break;

                case SettingKind.Flag:
                    _ = field.SetBoxed(settings, value.AsBool);
                    break;

                case SettingKind.Text:
                    _ = field.SetBoxed(settings, value.AsString);
                    break;

                default:
                    break;
            }
        }
    }
}
