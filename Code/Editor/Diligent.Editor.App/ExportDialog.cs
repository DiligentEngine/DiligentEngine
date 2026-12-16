using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.GUI;

using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.App;

// Export: Project > Export, a window over its markup (Data/Editor/Export.xml). The project's export
// presets on the left (add, duplicate, remove after asking), each by its platform's icon, warned of
// when this machine cannot export it; the selected one on the right under a card saying how its
// player is made (published for the export, the game compiled in; for an Android app, the template
// it copies) or why it cannot be, its settings on the property grid as Project Settings' are: a
// section per category (General: its name, platform, config, an Android app's template, player and
// output folder; Content: the extra files as a list, symbols, pruning, shader source; Display: its
// own render size, window and orientation, each shown only when the preset overrides it). An
// Android template picked by name decides the config. Edits apply as they are made and are saved
// when the selection moves, an export starts or it closes. Export runs the selected preset, Export
// All every one. What it needs from outside comes through ExportDialogSeams, so a test drives it
// without a window system.

/// A preset field that names a file: its path, typed or picked with Browse. The dialog decides how
/// Browse picks (the editor's picker for a file of the project's, the system's dialog for one kept
/// outside it), given the row's path.
public sealed class ExportPathEditor : PropertyEditor
{
    public const string Hint = "exportPath";

    private readonly System.Action<string>? m_browse;

    private readonly TextField m_field;

    private readonly Button m_button;

    /// Takes `browse`, told the row's path when Browse is pressed.
    public ExportPathEditor(System.Action<string>? browse)
    {
        m_browse = browse;
        AddClass("export-path");
        EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Row;
            s.AlignItems = Align.Center;
            s.ColumnGap = 6.0f;
        });
        m_field = new TextField();
        m_field.EditLayoutStyle(s =>
        {
            s.Grow = 1.0f;
            s.Shrink = 1.0f;
            s.MinWidth = LayoutLength.Px(0.0f);
        });
        m_field.SetOnTextChanged(text =>
            ApplyEdit(new PropertyWrite(new Variant(new string(text)))));
        AddChild(m_field);
        m_button = new Button
        {
            Text = "Browse...",
        };
        m_button.SetOnClick(() => m_browse?.Invoke(Path));
        AddChild(m_button);
    }

    public override bool IsTyping => m_field.IsFocused;

    public TextField Field => m_field;

    public Button BrowseButton => m_button;

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        m_field.Text = value.Value.AsString;
        m_field.IsReadOnly = IsReadOnly;
        m_button.Enabled = !IsReadOnly;
    }

    protected override void OnTextStyleChange()
    {
        ShareTextStyle(m_field);
        ShareTextStyle(m_button);
    }
}

/// What the export dialog asks of the application.
public sealed class ExportDialogSeams
{
    /// Appends the project's quality levels, in its order: the ones a preset may start at.
    public System.Action<List<ProjectQualityLevel>>? QualityLevels;

    /// Fills the registry with the templates this host sees (an Android app's).
    public System.Action<TemplateRegistry>? Refresh;

    /// Persists the presets (the controller the dialog edits) to the project.
    public System.Action? Save;

    /// Runs the export of one preset by name, or of every preset (`all`).
    public System.Action<string, bool>? RunExport;

    /// Asks for files anywhere on the machine (the system's dialog); `chosen` is called exactly
    /// once: with the files, or none when the user cancels.
    public System.Action<System.Action<IReadOnlyList<string>>>? PickFiles;

    /// Opens the editor's picker for `request` (a project file, through PathPicker).
    public System.Action<PickerRequest>? Pick;

    /// Tells the user something the dialog refused ("is outside the project").
    public System.Action<string>? Notify;

    /// The project's folder, absolute: the files a preset ships are under it, named relative to it.
    public string ProjectRoot = string.Empty;

    /// The host's platform, a new preset's.
    public string HostPlatform = string.Empty;

    /// Where exports are written, said under the presets.
    public string OutputRoot = string.Empty;
}

[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "The GUI tree owns the windows, menus and grids this holds: the Beef kept a " +
        "reference beside the tree's own, and what this type does as it goes is close them, " +
        "which its own teardown already does.")]
public sealed class ExportDialog
{
    /// Its markup, under the data root.
    public const string MarkupPath = "Editor/Export.xml";

    private const float Width = 820.0f;

    private const float Height = 540.0f;

    private const string Dot = " · ";

    private const string General = "General";

    private const string Content = "Content";

    private const string Display = "Display";

    private const string Android = "Android";

    /// Borrowed: the application's (EditorExport's), which outlives the dialog.
    private readonly ExportPresetsController m_presets;

    private readonly ExportDialogSeams m_seams;

    private readonly Node? m_body;

    private readonly Window? m_window;

    private readonly TemplateRegistry m_registry = new TemplateRegistry();

    /// One drawable each, by template id and folder, or by platform.
    private readonly Dictionary<string, Drawable?> m_icons = [];

    /// The platform row's choices, by index, and the config row's.
    private readonly List<string> m_platforms = [];

    /// The quality row's levels, by its index less one.
    private readonly List<ProjectQualityLevel> m_qualityLevels = [];

    private readonly List<string> m_configs = [];

    private readonly Model m_model;

    // The body's: the tree holds them.
    private readonly ListView? m_list;

    private readonly PropertyGrid? m_grid;

    private readonly Button? m_export;

    private readonly Button? m_duplicate;

    private readonly Button? m_remove;

    /// BORROWED: what it opened over (its confirms open there too).
    private Node? m_root;

    /// The selected preset's rows, the grid's source; null with none.
    private PropertyBag? m_bag;

    /// The question Remove asks, while it is asked.
    private MessageBox? m_asking;

    /// Edited since the last save.
    private bool m_dirty;

    /// The dialog over `body` (the markup's controls by id), editing `presets` (borrowed: it
    /// outlives the dialog). Null `body` makes a dialog that never opens.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public ExportDialog(ExportPresetsController presets, ExportDialogSeams seams, Node? body)
    {
        ArgumentNullException.ThrowIfNull(presets);
        ArgumentNullException.ThrowIfNull(seams);
        m_presets = presets;
        m_seams = seams;
        m_body = body;
        m_model = new Model(this);
        if (m_body == null)
        {
            return;
        }

        m_window = new Window
        {
            Title = "Export",
            Size = new Float2(Width, Height),
        };
        m_window.AddClass("export-window");
        m_window.Content.AddChild(m_body);
        m_list = Find<ListView>("export-list");
        if (m_list != null)
        {
            RowFactory rows = new RowFactory
            {
                Create = type => new PresetRow(),
                Bind = (row, index) => BindRow(row, index.Row),
            };
            m_list.SetRowFactory(rows);
            m_list.Model = m_model;
            m_list.SetOnSelectionChanged(index =>
            {
                // The one left is kept.
                Save();
                Load();
            });
        }

        m_grid = Find<PropertyGrid>("export-grid");

        // A file a preset names (the Android app's icon and keystore): typed, or picked with
        // Browse.
        m_grid?.Editors.RegisterHint(ExportPathEditor.Hint,
            () => new ExportPathEditor(Browse));
        m_export = Find<Button>("export-run");
        m_duplicate = Find<Button>("export-duplicate");
        m_remove = Find<Button>("export-remove");
        OnClick("export-add", AddPreset);
        OnClick("export-duplicate", DuplicateSelected);
        OnClick("export-remove", () => RemoveSelected());
        OnClick("export-run", ExportSelected);
        OnClick("export-all", ExportAll);
        OnClick("export-close", Close);
        OnClick("export-add-files", AddFiles);
        OnClick("export-add-disk", AddFilesFromDisk);
        Label? outputNote = Find<Label>("export-where");
        if (outputNote != null)
        {
            outputNote.Text = string.Create(CultureInfo.InvariantCulture,
                $"Exports go to {m_seams.OutputRoot}");
        }

        // However it closes, what was edited is kept.
        m_window.SetOnClose(Save);
    }

    public bool IsOpen => (m_window != null) && m_window.IsOpen;

    /// The presets' count.
    public int PresetCount => m_presets.Count;

    public int SelectedIndex
    {
        get
        {
            int index = (m_list != null) ? m_list.SelectedItem : -1;
            return ((index >= 0) && (index < m_presets.Count)) ? index : -1;
        }
    }

    /// The Android template the selected preset resolves to here, or null (any other platform's
    /// player is published, with no template). Borrowed.
    public ExportTemplate? Resolved
    {
        get
        {
            int index = SelectedIndex;
            return (index >= 0) ? TemplateOf(m_presets.At(index)) : null;
        }
    }

    /// Whether this machine can export the selected preset.
    public bool CanExportSelected
    {
        get
        {
            int index = SelectedIndex;
            return (index >= 0) && CanExport(m_presets.At(index));
        }
    }

    /// The card's title: how the player is made, or why it cannot be here.
    public string ResolveText => Find<Label>("export-card-title")?.Text ?? string.Empty;

    /// The card's detail line under it.
    public string ResolveDetail => Find<Label>("export-card-detail")?.Text ?? string.Empty;

    /// The rows (the selected preset's, the grid's source; null with none).
    public PropertyBag? Rows => m_bag;

    public PropertyGrid? Grid => m_grid;

    public Window? Window => m_window;

    public ListView? List => m_list;

    public Button? ExportButton => m_export;

    /// Opens it over `root`, the templates read again and the first preset selected; false with no
    /// markup or one open.
    [RequiresUnreferencedCode("Reads the preset's fields by reflection.")]
    public bool Open(Node root)
    {
        if ((m_window == null) || m_window.IsOpen)
        {
            return false;
        }

        m_root = root;
        m_seams.Refresh?.Invoke(m_registry);
        m_icons.Clear();
        m_model.Reset();
        Select(0);
        m_window.OpenModal(root);
        return true;
    }

    public void Close()
    {
        if (IsOpen)
        {
            m_window!.Close();
        }
    }

    [RequiresUnreferencedCode("Reads the preset's fields by reflection.")]
    public void Select(int index)
    {
        // The one left is kept.
        Save();
        if (m_list != null)
        {
            if ((index >= 0) && (index < m_presets.Count))
            {
                m_list.SelectedItem = index;
            }
            else
            {
                m_list.ClearSelection();
            }
        }

        Load();
    }

    /// Adds a preset for the host's platform and selects it.
    [RequiresUnreferencedCode("Reads the preset's fields by reflection.")]
    public void AddPreset()
    {
        ExportPreset fresh = new ExportPreset
        {
            Name = "New Preset",
            Platform = m_seams.HostPlatform,
        };
        int index = m_presets.Add(fresh);
        m_dirty = true;
        Save();
        m_model.Reset();
        Select(index);
    }

    [RequiresUnreferencedCode("Reads the preset's fields by reflection.")]
    public void DuplicateSelected()
    {
        int index = SelectedIndex;
        if (index < 0)
        {
            return;
        }

        int copy = m_presets.Duplicate(index);
        m_dirty = true;
        Save();
        m_model.Reset();
        Select(copy);
    }

    /// Removes the selected preset once the user confirms (`confirmed` skips the question).
    [RequiresUnreferencedCode("Reads the preset's fields by reflection.")]
    public void RemoveSelected(bool confirmed = false)
    {
        int index = SelectedIndex;
        if (index < 0)
        {
            return;
        }

        if (!confirmed)
        {
            if ((m_root == null) || ((m_asking != null) && m_asking.IsOpen))
            {
                // Nothing to ask over, or asking already.
                return;
            }

            MessageBox question = new MessageBox();
            m_asking = question;
            string name = m_presets.At(index).Name;
            question.Configure("Remove Preset", string.Create(CultureInfo.InvariantCulture,
                $"Remove the preset '{name}'? Its settings go; what it exported stays."),
                MessageBox.Buttons.Ok);
            question.ClearButtons();
            _ = question.AddButton("Cancel", "cancel", DialogRole.Cancel);
            _ = question.AddButton("Remove", "remove", DialogRole.Destructive);
            _ = question.AddEventListener(EventType.Changed, e =>
            {
                // The one asked about, still the selected one.
                if ((question.ResultName == "remove") && (SelectedIndex == index)
                    && (m_presets.At(index).Name == name))
                {
                    RemoveSelected(true);
                }
            });
            question.OpenModal(m_root);
            return;
        }

        m_presets.Remove(index);
        m_dirty = true;
        Save();
        m_model.Reset();
        Select((m_presets.Count > 0)
            ? System.Math.Min(index, m_presets.Count - 1)
            : m_presets.Count);
    }

    /// Saves what is pending, closes and runs the selected preset's export; nothing when this
    /// machine cannot export it.
    public void ExportSelected()
    {
        int index = SelectedIndex;
        if ((index < 0) || (m_seams.RunExport == null) || !CanExportSelected)
        {
            return;
        }

        Save();
        string name = m_presets.At(index).Name;
        Close();
        m_seams.RunExport(name, false);
    }

    public void ExportAll()
    {
        if ((m_seams.RunExport == null) || (m_presets.Count == 0))
        {
            return;
        }

        Save();
        Close();
        m_seams.RunExport(string.Empty, true);
    }

    /// Add Files: the editor's picker over the project's own files (not the folders the editor, a
    /// cook or an export writes); the one picked joins the extra files, named relative to the
    /// project, so the preset travels with it.
    [RequiresUnreferencedCode("Reads the preset's fields by reflection.")]
    public void AddFiles()
    {
        int index = SelectedIndex;
        if ((m_seams.Pick == null) || (m_seams.ProjectRoot.Length == 0) || (index < 0))
        {
            return;
        }

        PickerRequest request = PathPicker.Request(m_seams.ProjectRoot, [], string.Empty,
            folder => ProjectLayout.IsOutputFolder(folder));
        request.Placeholder = "Search the project's files";
        request.OnPicked = path => AddExtraFiles(index, [path]);
        m_seams.Pick(request);
    }

    /// From Disk: the system's dialog, for a file the editor's picker does not list. One inside the
    /// project joins as Add Files' do; one outside it is refused, since a preset names what travels
    /// with the project.
    [RequiresUnreferencedCode("Reads the preset's fields by reflection.")]
    public void AddFilesFromDisk()
    {
        int index = SelectedIndex;
        if ((m_seams.PickFiles == null) || (index < 0))
        {
            return;
        }

        m_seams.PickFiles(paths =>
        {
            List<string> inside = [];
            foreach (string path in paths)
            {
                string relative = ProjectRelative(path);
                if (relative.Length > 0)
                {
                    inside.Add(relative);
                }
                else
                {
                    m_seams.Notify?.Invoke(string.Create(CultureInfo.InvariantCulture,
                        $"{path} is outside the project: put it in the project to ship it with the game."));
                }
            }

            AddExtraFiles(index, inside);
        });
    }

    /// Browse for the file a path row names: the app icon from the project's PNGs with the editor's
    /// picker (not those of the folders the editor, a cook or an export writes), since the icon
    /// ships from the project; the keystore with the system's dialog, since a release keystore is
    /// kept outside the project as a rule, named relative to the project when it is inside it.
    [RequiresUnreferencedCode("Reads the preset's fields by reflection.")]
    public void Browse(string row)
    {
        int index = SelectedIndex;
        if (index < 0)
        {
            return;
        }

        if (row == "androidIcon")
        {
            if ((m_seams.Pick == null) || (m_seams.ProjectRoot.Length == 0))
            {
                return;
            }

            PickerRequest request = PathPicker.Request(m_seams.ProjectRoot, [".png"],
                m_presets.At(index).AndroidIcon, folder => ProjectLayout.IsOutputFolder(folder));
            request.Placeholder = "Search the project's PNGs";
            request.OnPicked = picked => SetPath(index, row, picked);
            m_seams.Pick(request);
            return;
        }

        if (m_seams.PickFiles == null)
        {
            return;
        }

        m_seams.PickFiles(paths =>
        {
            if (paths.Count == 0)
            {
                return;
            }

            string relative = ProjectRelative(paths[0]);
            SetPath(index, row, (relative.Length == 0) ? paths[0] : relative);
        });
    }

    /// `path` relative to the project's folder; empty when it is not under it.
    public string ProjectRelative(string path)
    {
        string root = m_seams.ProjectRoot;
        if ((root.Length == 0) || (path.Length <= root.Length + 1)
            || !path.StartsWith(root, StringComparison.Ordinal) || (path[root.Length] != '/'))
        {
            return string.Empty;
        }

        return path[(root.Length + 1)..];
    }

    /// What the Beef's destructor did: the body may outlive this, so what of it calls back here
    /// goes first.
    public void Detach()
    {
        if ((m_asking != null) && m_asking.IsOpen)
        {
            m_asking.Close();
        }

        Close();

        // The grid may outlive this (the window's exit playing): it lets go of the bag first.
        if (m_grid != null)
        {
            m_grid.Source = null;
        }

        if (m_list != null)
        {
            m_list.Model = null;
            m_list.SetRowFactory(null);
        }
    }

    private static long IndexOf(List<string> values, string value)
    {
        for (int i = 0; i < values.Count; i++)
        {
            if (values[i] == value)
            {
                return i;
            }
        }

        return 0;
    }

    private T? Find<T>(string id)
        where T : Node => m_body?.FindElement(id) as T;

    /// `run` given to the button `id` (dropped when the markup has none).
    private void OnClick(string id, System.Action run) => Find<Button>(id)?.SetOnClick(run);

    /// An Android preset's template here, or null; every other platform's player is published.
    private ExportTemplate? TemplateOf(ExportPreset preset) =>
        ExportAndroid.IsAndroidPlatform(preset.Platform) ? m_registry.Resolve(preset) : null;

    /// Whether this machine can export `preset`: an Android app with a template here, any other
    /// platform's when this machine publishes its player.
    private bool CanExport(ExportPreset preset) =>
        ExportAndroid.IsAndroidPlatform(preset.Platform)
            ? (m_registry.Resolve(preset) != null)
            : PlayerProject.Publishes(preset.Platform, m_seams.HostPlatform);

    /// Why this machine cannot export `preset`; empty when it can.
    private string WhyNot(ExportPreset preset)
    {
        if (CanExport(preset))
        {
            return string.Empty;
        }

        return ExportAndroid.IsAndroidPlatform(preset.Platform)
            ? "No Android template here"
            : string.Create(CultureInfo.InvariantCulture,
                $"Exports from {((preset.Platform.Length == 0) ? "?" : preset.Platform)}");
    }

    /// The icon a preset is shown by: its Android template's, else its platform's, made once per
    /// template and folder or per platform. Borrowed: the cache holds it.
    private Drawable? IconFor(ExportPreset preset)
    {
        ExportTemplate? template = TemplateOf(preset);
        string key = (template != null)
            ? string.Create(CultureInfo.InvariantCulture, $"{template.Id}|{template.Directory}")
            : string.Create(CultureInfo.InvariantCulture, $"platform|{preset.Platform}");
        if (m_icons.TryGetValue(key, out Drawable? known))
        {
            return known;
        }

        Drawable? icon = SvgDrawable.FromText((template != null)
            ? TemplateIcons.SvgFor(template)
            : TemplateIcons.BuiltInSvg(TemplateIcons.DefaultName(preset.Platform)));
        m_icons[key] = icon;
        return icon;
    }

    private void BindRow(Node node, int row)
    {
        if ((node is not PresetRow shown) || (row < 0) || (row >= m_presets.Count))
        {
            return;
        }

        ExportPreset preset = m_presets.At(row);
        string summary = string.Create(CultureInfo.InvariantCulture,
            $"{((preset.Platform.Length == 0) ? "?" : preset.Platform)}{Dot}{preset.EffectiveConfig}");
        string why = WhyNot(preset);
        shown.Show((why.Length == 0) ? IconFor(preset) : null, preset.Name, summary, why);
    }

    // The values a choice offers: the preset's own, the fallback (the host's platform, Release),
    // then the templates' here and, for the platform, every one a game exports to; a platform with
    // no template stays choosable.
    private void FillChoices(PropertyInfo row, List<string> values, string current,
        string fallback, bool platforms)
    {
        values.Clear();
        void Add(string value)
        {
            if (value.Length == 0)
            {
                return;
            }

            foreach (string known in values)
            {
                if (known == value)
                {
                    return;
                }
            }

            values.Add(value);
        }

        Add(current);
        Add(fallback);
        for (int i = 0; i < m_registry.Count; i++)
        {
            Add(platforms ? m_registry.At(i).Platform : m_registry.At(i).EffectiveConfig);
        }

        if (platforms)
        {
            foreach (ExportPlatform known in ExportPlatform.All)
            {
                Add(known.Tag);
            }
        }

        for (int i = 0; i < values.Count; i++)
        {
            row.AddChoice(values[i], i);
        }
    }

    private PropertyInfo Row(string path, PropertyKind kind, Variant value, string label,
        string category, string description = "")
    {
        PropertyInfo row = m_bag!.Add(path, kind, value);
        row.DisplayName = label;
        row.Category = category;
        row.Description = description;
        return row;
    }

    /// An enum's row, its choices the cases by name.
    private PropertyInfo EnumRow(string path, Type type, long value, string label, string category)
    {
        PropertyInfo row = Row(path, PropertyKind.Enum, new Variant(value), label, category);
        string[] names = Enum.GetNames(type);
        Array values = Enum.GetValuesAsUnderlyingType(type);
        for (int i = 0; i < names.Length; i++)
        {
            row.AddChoice(names[i],
                Convert.ToInt64(values.GetValue(i), CultureInfo.InvariantCulture));
        }

        return row;
    }

    private PropertyInfo SizeRow(string path, uint value, string label, double least)
    {
        PropertyInfo row = Row(path, PropertyKind.Integer, new Variant((long)value), label,
            Display);
        row.HasRange = true;
        row.Min = least;
        row.Max = 16384.0;
        row.Step = 1.0;
        return row;
    }

    // The selected preset's rows, the card and the buttons.
    [RequiresUnreferencedCode("Reads the preset's fields by reflection.")]
    private void Load()
    {
        if (m_grid != null)
        {
            m_grid.Source = null;
        }

        m_bag = null;
        int index = SelectedIndex;
        if (m_export != null)
        {
            m_export.Enabled = CanExportSelected;
        }

        if (m_duplicate != null)
        {
            m_duplicate.Enabled = index >= 0;
        }

        if (m_remove != null)
        {
            m_remove.Enabled = index >= 0;
        }

        ShowCard();
        if (index < 0)
        {
            return;
        }

        ExportPreset preset = m_presets.At(index);
        m_bag = new PropertyBag();
        _ = Row("name", PropertyKind.String, new Variant(preset.Name), "Name", General);
        long chosen = 0;
        for (int i = 0; i < m_registry.Count; i++)
        {
            if ((preset.TemplateId.Length > 0) && (m_registry.At(i).Id == preset.TemplateId))
            {
                chosen = i + 1;
            }
        }

        _ = Row("platform", PropertyKind.Enum, new Variant(0L), "Platform", General);

        // An Android app's template; every other platform's player is published for the export.
        PropertyInfo template = Row("template", PropertyKind.Enum, new Variant(chosen),
            "Template", General,
            "The Android app's template: one picked by name decides the config; Any takes the best installed for it.");
        template.AddChoice("Any for its config", 0);
        for (int i = 0; i < m_registry.Count; i++)
        {
            ExportTemplate t = m_registry.At(i);
            if (ExportAndroid.IsAndroidPlatform(t.Platform))
            {
                template.AddChoice(t.Name, i + 1);
            }
        }

        _ = Row("config", PropertyKind.Enum, new Variant(0L), "Config", General);
        ShowChoices(preset, (chosen != 0) && ExportAndroid.IsAndroidPlatform(preset.Platform));
        _ = Row("playerName", PropertyKind.String, new Variant(preset.PlayerName),
            "Player name", General, "Empty: the stock player's name.");
        _ = Row("outputSubdir", PropertyKind.String, new Variant(preset.OutputSubdir),
            "Output folder", General, "Empty: the preset's name.");

        PropertyInfo files = m_bag.AddList("additionalFiles", PropertyKind.String,
            new Variant(string.Empty), preset.AdditionalFiles.Count);
        files.DisplayName = "Extra files";
        files.Category = Content;
        files.Description =
            "Files of the project's, copied beside the player as they are (a licence, a readme).";
        for (int i = 0; i < preset.AdditionalFiles.Count; i++)
        {
            m_bag.SetValue(string.Create(CultureInfo.InvariantCulture, $"additionalFiles.{i}"), 0,
                new Variant(preset.AdditionalFiles[i]));
        }

        _ = Row("stageSymbols", PropertyKind.Bool, new Variant(preset.StageSymbols),
            "Ship debug symbols", Content,
            "Stage the player's debug symbols into the export.");
        _ = Row("pruneToReachable", PropertyKind.Bool, new Variant(preset.PruneToReachable),
            "Only what is reached", Content,
            "Pack the closure of the default scene, the startup script and the other settings' assets, not every cooked asset.");
        _ = Row("includeShaderSource", PropertyKind.Bool,
            new Variant(preset.IncludeShaderSource), "Shader source", Content,
            "Ship the project's shaders as HLSL too, beside the cooked bytecode (for modders to read).");

        _ = Row("overridesRender", PropertyKind.Bool, new Variant(preset.OverridesRender),
            "Own render size", Display,
            "This platform draws at its own resolution rather than the project's.");
        _ = SizeRow("renderWidth", preset.RenderWidth, "Render width", 0.0);
        _ = SizeRow("renderHeight", preset.RenderHeight, "Render height", 0.0);
        _ = EnumRow("renderFit", typeof(FitMode), (long)preset.RenderFit, "Render fit", Display);
        _ = Row("overridesWindow", PropertyKind.Bool, new Variant(preset.OverridesWindow),
            "Own window", Display,
            "This platform's window differs from the project's (fullscreen on a device).");
        _ = SizeRow("windowWidth", preset.WindowWidth, "Window width", 1.0);
        _ = SizeRow("windowHeight", preset.WindowHeight, "Window height", 1.0);
        _ = EnumRow("windowMode", typeof(WindowMode), (long)preset.WindowMode, "Window mode",
            Display);
        _ = Row("windowResizable", PropertyKind.Bool, new Variant(preset.WindowResizable),
            "Resizable", Display);
        _ = EnumRow("presentMode", typeof(WindowPresentMode), (long)preset.PresentMode,
            "Present mode", Display);
        _ = Row("overridesOrientation", PropertyKind.Bool,
            new Variant(preset.OverridesOrientation), "Own orientation", Display,
            "This platform is held its own way.");
        _ = EnumRow("orientation", typeof(ScreenOrientation), (long)preset.Orientation,
            "Orientation", Display);

        // The quality level the platform starts at: the project's default, or one of its levels (a
        // preset may start at those alone).
        m_qualityLevels.Clear();
        m_seams.QualityLevels?.Invoke(m_qualityLevels);
        long level = 0;
        for (int i = 0; i < m_qualityLevels.Count; i++)
        {
            if (m_qualityLevels[i].Id == preset.QualityLevelId)
            {
                level = i + 1;
            }
        }

        PropertyInfo quality = Row("qualityLevel", PropertyKind.Enum, new Variant(level),
            "Quality level", Display,
            "The quality level this platform starts at; one of the project's (Project Settings, Quality).");
        quality.AddChoice("The project's default", 0);
        for (int i = 0; i < m_qualityLevels.Count; i++)
        {
            quality.AddChoice(m_qualityLevels[i].Name, i + 1);
        }

        _ = Row("androidApplicationId", PropertyKind.String,
            new Variant(preset.AndroidApplicationId), "Application id", Android,
            "The app's own name on the phone and in a store, as com.studio.game.");
        PropertyInfo code = Row("androidVersionCode", PropertyKind.Integer,
            new Variant((long)preset.AndroidVersionCode), "Version code", Android,
            "The version a phone and a store compare: raise it for each release.");
        code.HasRange = true;
        code.Min = 1.0;
        code.Max = 2100000000.0;
        code.Step = 1.0;
        _ = Row("androidVersionName", PropertyKind.String,
            new Variant(preset.AndroidVersionName), "Version name", Android,
            "The version a person reads.");
        _ = Row("androidLabel", PropertyKind.String, new Variant(preset.AndroidLabel),
            "App name", Android, "The name under its icon. Empty: the project's.");
        Row("androidIcon", PropertyKind.String, new Variant(preset.AndroidIcon), "App icon",
            Android,
            "A square PNG in the project, 512 pixels or more. Empty: the platform's.").Hint =
            ExportPathEditor.Hint;
        _ = EnumRow("androidPackage", typeof(AndroidPackageKind), (long)preset.AndroidPackaging,
            "Package", Android);
        Row("androidKeystore", PropertyKind.String, new Variant(preset.AndroidKeystore),
            "Keystore", Android,
            "The release keystore, relative to the project. Empty: the debug key, for testing. Its password is asked for at export, or read from ANDROID_KEYSTORE_PASSWORD.").Hint =
            ExportPathEditor.Hint;
        _ = Row("androidKeyAlias", PropertyKind.String, new Variant(preset.AndroidKeyAlias),
            "Key alias", Android, "The key in the keystore that signs.");
        ShowOverrides(preset);
        m_bag.SetOnCommit(commit => Store());

        // An extra file added or removed on the grid is a list edit, not a commit: it applies as
        // made too.
        m_bag.SetOnListEdited((listPath, edit) => Store());
        if (m_grid != null)
        {
            m_grid.Source = m_bag;
        }
    }

    // The platform and config rows as the preset has them: their choices, the preset's, and read
    // only while an Android template picked by name decides them. In place: this runs inside the rows' own
    // commit.
    private void ShowChoices(ExportPreset preset, bool byTemplate)
    {
        PropertyInfo? platform = m_bag!.FindInfo("platform");
        PropertyInfo? config = m_bag.FindInfo("config");
        if ((platform == null) || (config == null))
        {
            return;
        }

        platform.Choices.Clear();
        config.Choices.Clear();
        FillChoices(platform, m_platforms, preset.Platform, m_seams.HostPlatform, true);
        FillChoices(config, m_configs, preset.Config, "Release", false);
        platform.ReadOnly = byTemplate;
        config.ReadOnly = byTemplate;
        m_bag.SetValue("platform", 0, new Variant(IndexOf(m_platforms,
            (preset.Platform.Length == 0) ? m_seams.HostPlatform : preset.Platform)));
        m_bag.SetValue("config", 0, new Variant(IndexOf(m_configs, preset.EffectiveConfig)));
        m_bag.PropertiesChanged();
    }

    // A display override's rows show only while the preset overrides it.
    [RequiresUnreferencedCode("Reads the preset's fields by reflection.")]
    private void ShowOverrides(ExportPreset preset)
    {
        void Show(string path, bool shown)
        {
            PropertyInfo? info = m_bag!.FindInfo(path);
            if (info != null)
            {
                info.Visible = shown;
            }
        }

        Show("renderWidth", preset.OverridesRender);
        Show("renderHeight", preset.OverridesRender);
        Show("renderFit", preset.OverridesRender);
        Show("windowWidth", preset.OverridesWindow);
        Show("windowHeight", preset.OverridesWindow);
        Show("windowMode", preset.OverridesWindow);
        Show("windowResizable", preset.OverridesWindow);
        Show("presentMode", preset.OverridesWindow);
        Show("orientation", preset.OverridesOrientation);
        Show("template", ExportAndroid.IsAndroidPlatform(preset.Platform));

        // A field of one platform's (the Android app's) shows for a preset of that platform.
        List<FieldInfo> fields = [];
        SettingFields.Of(typeof(ExportPreset), fields);
        foreach (FieldInfo field in fields)
        {
            PresetPlatformAttribute? only = field.GetCustomAttribute<PresetPlatformAttribute>();
            if (only != null)
            {
                Show(SettingFields.Key(field), only.Platform == preset.Platform);
            }
        }

        m_bag!.PropertiesChanged();
    }

    private string TextAt(string path) => m_bag!.GetValue(path, 0).AsString;

    private bool FlagAt(string path) => m_bag!.GetValue(path, 0).AsBool;

    private long ChoiceAt(string path) => m_bag!.GetValue(path, 0).AsInt;

    /// A size row's value, never below none.
    private uint NumberAt(string path) => (uint)System.Math.Max(0L, ChoiceAt(path));

    // The rows into the selected preset, then what shows it.
    [RequiresUnreferencedCode("Reads the preset's fields by reflection.")]
    private void Store()
    {
        int index = SelectedIndex;
        if ((index < 0) || (m_bag == null))
        {
            return;
        }

        ExportPreset preset = new ExportPreset();
        m_presets.At(index).CopyTo(preset);
        preset.Name = TextAt("name");
        long chosen = ChoiceAt("template");
        ExportTemplate? template = ((chosen > 0) && (chosen <= m_registry.Count)
            && ExportAndroid.IsAndroidPlatform(preset.Platform))
            ? m_registry.At((int)chosen - 1)
            : null;
        if (template != null)
        {
            // An Android template by name: its platform and config.
            preset.TemplateId = template.Id;
            preset.Platform = template.Platform;
            preset.Config = template.EffectiveConfig;
        }
        else
        {
            preset.TemplateId = string.Empty;
            long platform = ChoiceAt("platform");
            long config = ChoiceAt("config");
            preset.Platform = ((platform >= 0) && (platform < m_platforms.Count))
                ? m_platforms[(int)platform]
                : string.Empty;
            preset.Config = ((config >= 0) && (config < m_configs.Count))
                ? m_configs[(int)config]
                : string.Empty;
        }

        preset.PlayerName = TextAt("playerName");
        preset.OutputSubdir = TextAt("outputSubdir");
        preset.AdditionalFiles.Clear();
        for (int i = 0; i < m_bag.ElementCount("additionalFiles", 0); i++)
        {
            string file = TextAt(string.Create(CultureInfo.InvariantCulture,
                $"additionalFiles.{i}")).Trim();

            // A row added and never filled is dropped.
            if (file.Length > 0)
            {
                preset.AdditionalFiles.Add(file);
            }
        }

        preset.StageSymbols = FlagAt("stageSymbols");
        preset.PruneToReachable = FlagAt("pruneToReachable");
        preset.IncludeShaderSource = FlagAt("includeShaderSource");
        preset.OverridesRender = FlagAt("overridesRender");
        preset.RenderWidth = NumberAt("renderWidth");
        preset.RenderHeight = NumberAt("renderHeight");
        preset.RenderFit = (FitMode)ChoiceAt("renderFit");
        preset.OverridesWindow = FlagAt("overridesWindow");
        preset.WindowWidth = NumberAt("windowWidth");
        preset.WindowHeight = NumberAt("windowHeight");
        preset.WindowMode = (WindowMode)ChoiceAt("windowMode");
        preset.WindowResizable = FlagAt("windowResizable");
        preset.PresentMode = (WindowPresentMode)ChoiceAt("presentMode");
        preset.OverridesOrientation = FlagAt("overridesOrientation");
        preset.Orientation = (ScreenOrientation)ChoiceAt("orientation");
        preset.AndroidApplicationId = TextAt("androidApplicationId");
        preset.AndroidVersionCode = System.Math.Max(1U, NumberAt("androidVersionCode"));
        preset.AndroidVersionName = TextAt("androidVersionName");
        preset.AndroidLabel = TextAt("androidLabel");
        preset.AndroidIcon = TextAt("androidIcon");
        preset.AndroidPackaging = (AndroidPackageKind)ChoiceAt("androidPackage");
        preset.AndroidKeystore = TextAt("androidKeystore");
        preset.AndroidKeyAlias = TextAt("androidKeyAlias");
        long level = ChoiceAt("qualityLevel");
        preset.QualityLevelId = ((level > 0) && (level <= m_qualityLevels.Count))
            ? m_qualityLevels[(int)level - 1].Id
            : Guid.Empty;
        m_presets.Update(index, preset);
        m_dirty = true;
        m_model.Changed(index);
        ExportPreset stored = m_presets.At(index);

        // The platform and config follow an Android template picked by name.
        ShowChoices(stored, template != null);
        ShowOverrides(stored);
        ShowCard();
        if (m_export != null)
        {
            m_export.Enabled = CanExportSelected;
        }
    }

    private void ShowCard()
    {
        GUI.Image? icon = Find<GUI.Image>("export-card-icon");
        Label? title = Find<Label>("export-card-title");
        Label? detail = Find<Label>("export-card-detail");
        if ((icon == null) || (title == null) || (detail == null))
        {
            return;
        }

        int index = SelectedIndex;
        detail.RemoveClass("warning");
        if (index < 0)
        {
            icon.SetDrawable(null);
            title.Text = "No presets yet";
            detail.Text = "Add one with + for this platform.";
            return;
        }

        ExportPreset preset = m_presets.At(index);
        string why = WhyNot(preset);
        if (why.Length > 0)
        {
            icon.SetDrawable(null);
            icon.Source = "Editor/Icons/warning.svg";
            bool android = ExportAndroid.IsAndroidPlatform(preset.Platform);
            title.Text = (android && (preset.TemplateId.Length > 0)
                && (m_registry.FindById(preset.TemplateId) == null))
                ? string.Create(CultureInfo.InvariantCulture,
                    $"Template '{preset.TemplateId}' is not installed here")
                : (android
                    ? string.Create(CultureInfo.InvariantCulture,
                        $"No Android template for {preset.EffectiveConfig} here")
                    : string.Create(CultureInfo.InvariantCulture,
                        $"A {preset.Platform} player is published on {preset.Platform}"));
            detail.Text = android
                ? "Put one in the templates folder (Preferences > Export), or pick another platform."
                : string.Create(CultureInfo.InvariantCulture,
                    $"This editor is on {m_seams.HostPlatform}: export it there, or pick another platform.");
            detail.AddClass("warning");
            return;
        }

        ExportTemplate? template = TemplateOf(preset);
        if (template == null)
        {
            icon.SetDrawable(IconFor(preset));
            title.Text = string.Create(CultureInfo.InvariantCulture,
                $"Publishes a {preset.Platform} player");
            detail.Text = string.Create(CultureInfo.InvariantCulture,
                $"{preset.Platform}{Dot}{preset.EffectiveConfig}{Dot}the game compiled in");
            return;
        }

        icon.SetDrawable(IconFor(preset));
        title.Text = string.Create(CultureInfo.InvariantCulture,
            $"Exports with {template.Name}");
        StringBuilder text = new StringBuilder();
        _ = text.Append(template.Platform);
        _ = text.Append(Dot);
        _ = text.Append(template.EffectiveConfig);
        if (template.EngineVersion.Length > 0)
        {
            _ = text.Append(Dot);
            _ = text.Append(template.EngineVersion);
        }

        _ = text.Append(Dot);
        _ = text.Append("installed");
        if (!ExportTemplates.EngineMatches(template))
        {
            _ = text.Append(". Built for another engine version; the export still runs.");
            detail.AddClass("warning");
        }

        detail.Text = text.ToString();
    }

    /// Adds `files` the selected preset's extra files do not list yet, if it is still preset
    /// `index`.
    [RequiresUnreferencedCode("Reads the preset's fields by reflection.")]
    private void AddExtraFiles(int index, List<string> files)
    {
        if ((SelectedIndex != index) || (files.Count == 0))
        {
            // Cancelled, or another preset by now.
            return;
        }

        ExportPreset preset = new ExportPreset();
        m_presets.At(index).CopyTo(preset);
        foreach (string file in files)
        {
            bool listed = false;
            foreach (string known in preset.AdditionalFiles)
            {
                listed |= known == file;
            }

            if (!listed)
            {
                preset.AdditionalFiles.Add(file);
            }
        }

        m_presets.Update(index, preset);
        m_dirty = true;
        Load();
    }

    /// Sets preset `index`'s path row `row` to `value`, if it is still the one selected.
    [RequiresUnreferencedCode("Reads the preset's fields by reflection.")]
    private void SetPath(int index, string row, string value)
    {
        if ((SelectedIndex != index) || (m_bag == null))
        {
            // Another preset by now.
            return;
        }

        m_bag.SetValue(row, 0, new Variant(value));
        Store();
        m_bag.PropertiesChanged();
    }

    private void Save()
    {
        if (m_dirty)
        {
            m_seams.Save?.Invoke();
        }

        m_dirty = false;
    }

    /// The presets as the list's model.
    private sealed class Model : IModel
    {
        private readonly ExportDialog m_dialog;

        public Model(ExportDialog dialog) => m_dialog = dialog;

        public override int RowCount(ModelIndex parent) =>
            parent.IsValid ? 0 : m_dialog.m_presets.Count;

        public override int ColumnCount() => 1;

        public override Variant Data(ModelIndex index, ModelRole role = ModelRole.Display) =>
            ((role != ModelRole.Display) || (index.Row < 0)
                || (index.Row >= m_dialog.m_presets.Count))
                ? default
                : new Variant(m_dialog.m_presets.At(index.Row).Name);

        public void Reset() => NotifyReset();

        public void Changed(int row) => NotifyRowsChanged(new ModelIndex(), row, 1);
    }
}
