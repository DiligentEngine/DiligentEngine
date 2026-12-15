using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.RHI;

using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App;

// EditorPreferencesDialog: the user's own editor settings (the settings store at
// <user-data>/editor.settings.xml), distinct from Project Settings, which edits the project. A
// modal window of the editor's markup (Data/Editor/Preferences.xml), a tab per category. Appearance
// holds the look's inputs: the scheme, the accent (one of the editor's or any #rrggbb), the
// density, less motion and the UI scale, and whether axis views are orthographic; each change of
// the look shows at once. Export holds the templates' folder, Code the editor code opens in
// (built-in, a preset such as VS Code, or a command), Agent access the MCP host (on, its port, its
// token), Game preview the sizes the Game tab offers. Shortcuts lists every action with its chord:
// a click captures the next keys, Reset goes back to the declaration's. Then a tab per category
// other parts of the editor contribute, its checks applied as they change. Save writes everything
// into the store (a chord another action holds refused, a port out of range kept as it was, each
// said in a warning) and persists it; Cancel, its close button or Escape put the look back as it
// was and forget the rest.

/// What an EditorPreferencesDialog works over. The store is borrowed; the delegates are its own.
public sealed class EditorPreferencesServices
{
    /// The user's store; null: the defaults show and Save keeps nothing.
    public SettingsStore? User;

    /// The actions the Shortcuts tab lists and Save rebinds; null: the tab is empty. Borrowed.
    public EditorActionRegistry? Actions;

    /// Says a warning to the user (a chord another action holds, a port out of range); unset: said
    /// nowhere.
    public System.Action<string>? Warn;

    /// The settings other parts of the editor contribute, a tab per category; null: none. Borrowed
    /// (the context's): registered at boot, before the dialog is made, and kept until the editor
    /// goes.
    public List<EditorSettingsContribution>? Contributions;

    /// The export section was saved, so the Android SDK and JDK it names apply; unset: nothing
    /// follows.
    public System.Action? ExportChanged;

    /// The MCP section was saved: the host follows it over the open project; unset: nothing
    /// follows.
    public System.Action? McpChanged;

    /// The code editor section was saved: the Code folder's files follow it; unset: nothing
    /// follows.
    public System.Action? CodeEditorChanged;

    /// Asks for a folder with the system's dialog, starting at `from`; `chosen` is called with the
    /// folder, or not at all when the user cancels; unset: no Browse.
    public System.Action<string, System.Action<string>>? PickFolder;

    /// Shows a look (the window's SetLook); unset: shown nowhere.
    public System.Action<EditorLook>? ShowLook;

    /// Persists the user's store, false when it could not be written; unset: nothing to write.
    public Func<bool>? Persist;
}

[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "The GUI tree owns the windows, menus and grids this holds: the Beef kept a " +
        "reference beside the tree's own, and what this type does as it goes is close them, " +
        "which its own teardown already does.")]
public sealed class EditorPreferencesDialog
{
    /// Its markup, under the data root.
    public const string MarkupPath = "Editor/Preferences.xml";

    private const float Width = 560.0f;

    private const float Height = 440.0f;

    private readonly EditorPreferencesServices m_services;

    private readonly Node? m_body;

    private readonly Window? m_window;

    /// A segment per accent, in EditorLook.Accents' order.
    private readonly List<Button> m_accents = [];

    /// As it was when it opened.
    private readonly EditorLook m_original = new EditorLook();

    /// As the controls have it.
    private readonly EditorLook m_look = new EditorLook();

    /// A row per preview resolution, in the list's order, made again at each open.
    private readonly List<PreviewRow> m_previews = [];

    /// A check per contributed field, made once (the contributions come before the dialog).
    private readonly List<Contributed> m_contributed = [];

    /// A segment per code editor (Built-in, each preset, Command).
    private readonly List<CodeEditorSegment> m_codeEditors = [];

    /// The accents' segments' group.
    private ButtonGroup? m_accentGroup;

    /// The Shortcuts tab's edits, staged; applied and persisted on Save, forgotten at the next
    /// open.
    private ShortcutEdits m_shortcutEdits = new ShortcutEdits();

    /// The Code tab's segments' group.
    private ButtonGroup? m_codeEditorGroup;

    /// The Code tab's choice.
    private string m_codeEditor = EditorCodeEditorSettings.BuiltIn;

    /// The user's own commands, kept while a preset is shown.
    private string m_codeFileCommand = string.Empty;

    private string m_codeFolderCommand = string.Empty;

    private bool m_saved;

    /// The dialog over `services`, its body `body` (the markup's controls by id); null makes a
    /// dialog that never opens.
    public EditorPreferencesDialog(EditorPreferencesServices services, Node? body)
    {
        ArgumentNullException.ThrowIfNull(services);
        m_services = services;
        m_body = body;
        if (m_body == null)
        {
            return;
        }

        m_window = new Window
        {
            Title = "Preferences",
            Size = new Float2(Width, Height),
        };
        m_window.AddClass("preferences-window");
        m_window.Content.AddChild(m_body);
        Bind();
    }

    public bool IsOpen => (m_window != null) && m_window.IsOpen;

    /// The look as the controls have it now. The dialog's.
    public EditorLook Look => m_look;

    /// The window (its controls by id, for a test); null with no markup. The dialog's.
    public Window? Window => m_window;

    /// Opens it over `root` as a modal window, its controls as the store has the look; false with
    /// no markup, or when it is open already.
    public bool Open(Node root)
    {
        if ((m_window == null) || m_window.IsOpen)
        {
            return false;
        }

        m_original.ReadFrom(m_services.User?.Find<EditorUiSettings>());
        m_look.Set(m_original);
        m_saved = false;
        m_shortcutEdits = new ShortcutEdits();
        ShowControls();
        ShowSettings();
        ShowShortcuts();
        m_window.OpenModal(root);
        return m_window.IsOpen;
    }

    /// Keeps the look, the other tabs and the shortcuts' edits: into the store, persisted, the
    /// window closed. A chord another action holds is refused, that action keeping it, and named in
    /// a warning; a port out of range is kept as it was, and said. False when the store could not
    /// be written (the rest is kept all the same).
    public bool Save()
    {
        if (m_services.User != null)
        {
            EditorUiSettings ui = m_services.User.Section<EditorUiSettings>();
            m_look.StoreInto(ui);

            // The section marked once, the axis views' check with the look.
            CheckBox? ortho = Find<CheckBox>("pref-auto-ortho");
            if (ortho != null)
            {
                ui.AutoOrthographic = ortho.Checked;
            }

            m_services.User.MarkChanged<EditorUiSettings>();
            SaveSettings();
            if (!m_shortcutEdits.IsEmpty && (m_services.Actions != null))
            {
                List<string> collisions = [];
                _ = m_shortcutEdits.Apply(m_services.Actions,
                    m_services.User.Section<EditorShortcutSettings>(), collisions);
                m_services.User.MarkChanged<EditorShortcutSettings>();
                if (m_services.Warn != null)
                {
                    foreach (string collision in collisions)
                    {
                        m_services.Warn(string.Create(CultureInfo.InvariantCulture,
                            $"Shortcut kept: {collision}"));
                    }
                }
            }
        }

        bool persisted = (m_services.Persist == null) || m_services.Persist();
        m_saved = true;
        if (IsOpen)
        {
            m_window!.Close();
        }

        return persisted;
    }

    /// Puts the look back as it was and closes (its close puts it back).
    public void Cancel()
    {
        if (IsOpen)
        {
            m_window!.Close();
        }
    }

    /// Browse beside a folder field: the system's folder dialog, from the folder the field names
    /// (else what its placeholder says it stands for, unless that is a variable), into the field.
    /// Save keeps it.
    public void BrowseFolder(string fieldId)
    {
        TextField? field = Find<TextField>(fieldId);
        if ((field == null) || (m_services.PickFolder == null))
        {
            return;
        }

        string from = (field.Text.Length > 0) ? field.Text : field.Placeholder;
        m_services.PickFolder(from.StartsWith('$') ? string.Empty : from, chosen =>
        {
            if (chosen.Length > 0)
            {
                field.Text = chosen;
            }
        });
    }

    /// What the Beef's destructor did: open as it goes, it closes as Cancel does (the look goes
    /// back), and the window (which may outlive this, its exit playing) reaches this no more.
    public void Detach()
    {
        if ((m_window != null) && m_window.IsOpen)
        {
            m_window.Close();
        }

        m_window?.SetOnClose(null);
    }

    /// A whole number of pixels, 1 to 16384.
    private static NumberField SizeField(uint value)
    {
        NumberField field = new NumberField
        {
            IsInteger = true,
            Min = 1.0,
            Max = 16384.0,
            Step = 1.0,
        };

        // After the range, which would clamp it.
        field.Value = value;
        return field;
    }

    private T? Find<T>(string id)
        where T : Node => m_body?.FindElement(id) as T;

    // The controls, once: each change of the user's shows the look at once. A state set from code
    // reports nothing, so ShowControls sets them without coming back here.
    private void Bind()
    {
        Find<Button>("pref-dark")?.SetOnToggled(on =>
        {
            if (on)
            {
                m_look.Dark = true;
                Changed();
            }
        });
        Find<Button>("pref-light")?.SetOnToggled(on =>
        {
            if (on)
            {
                m_look.Dark = false;
                Changed();
            }
        });
        Node? accents = m_body!.FindElement("pref-accents");
        if (accents != null)
        {
            m_accentGroup = new ButtonGroup();
            foreach (EditorAccent accent in EditorLook.Accents)
            {
                Button segment = new Button
                {
                    Text = accent.Name,
                    IsToggle = true,
                    Group = m_accentGroup,
                };
                segment.AddClass("segment");
                string fill = accent.Fill;
                segment.SetOnToggled(on =>
                {
                    if (on)
                    {
                        m_look.Accent = fill;
                        Changed();
                    }
                });
                accents.AddChild(segment);
                m_accents.Add(segment);
            }
        }

        // Any #rrggbb typed takes; what is not one yet changes nothing.
        Find<TextField>("pref-accent")?.SetOnTextChanging(text =>
        {
            string typed = new string(text);
            if (EditorLook.IsHexColor(typed))
            {
                m_look.Accent = typed;
                Changed();
            }
        });
        foreach (string density in EditorLook.Densities)
        {
            string chosen = density;
            Find<Button>(string.Create(CultureInfo.InvariantCulture,
                $"pref-density-{density}"))?.SetOnToggled(on =>
                {
                    if (on)
                    {
                        m_look.Density = chosen;
                        Changed();
                    }
                });
        }

        Find<CheckBox>("pref-motion")?.SetOnToggled(on =>
        {
            m_look.ReduceMotion = on;
            Changed();
        });
        foreach (NamedPresentMode entry in PresentModes.Named)
        {
            PresentMode mode = entry.Mode;
            Find<Button>(string.Create(CultureInfo.InvariantCulture,
                $"pref-present-{entry.Name}"))?.SetOnToggled(on =>
                {
                    if (on)
                    {
                        m_look.PresentMode = mode;
                        Changed();
                    }
                });
        }

        // A committed change (a drag let go, a key): the whole editor relayouts at a new scale, so
        // not under every step of a drag.
        Slider? scale = Find<Slider>("pref-scale");
        if (scale != null)
        {
            scale.SetOnValueChanged(chosen =>
            {
                m_look.UiScale = (float)chosen;
                Changed();
            });

            // The percentage follows a drag as it goes; the scale itself applies on release, since
            // rescaling the editor mid-drag would move the slider from under the pointer.
            scale.SetOnValueChanging(moving => ShowScaleValue((float)moving));
        }

        Find<Button>("pref-preview-add")?.SetOnClick(() => AddPreview("Custom", 1920, 1080));

        // The Export tab's folders: Browse fills its field with the folder picked.
        foreach (string field in (string[])["pref-templates-root", "pref-android-sdk",
            "pref-java-home"])
        {
            string id = field;
            Find<Button>(string.Create(CultureInfo.InvariantCulture,
                $"{field}-browse"))?.SetOnClick(() => BrowseFolder(id));
        }

        // The Code tab: Built-in, each preset, then Command, whose fields are the user's.
        Node? editors = m_body.FindElement("pref-code-editors");
        if (editors != null)
        {
            m_codeEditorGroup = new ButtonGroup();
            AddCodeEditor(editors, EditorCodeEditorSettings.BuiltIn, "Built-in");
            foreach (CodeEditorPreset preset in CodeEditorCommands.Presets)
            {
                AddCodeEditor(editors, preset.Id, preset.Label);
            }

            AddCodeEditor(editors, EditorCodeEditorSettings.Command, "Command");
        }

        AddContributions();
        Find<Button>("pref-save")?.SetOnClick(() => Save());
        Find<Button>("pref-cancel")?.SetOnClick(Cancel);

        // However it closes (Cancel, its close button, Escape), unsaved, the look goes back.
        m_window!.SetOnClose(() =>
        {
            if (!m_saved && (m_services.ShowLook != null))
            {
                m_services.ShowLook(m_original);
            }
        });
    }

    private void AddCodeEditor(Node editors, string id, string label)
    {
        Button segment = new Button
        {
            Text = label,
            IsToggle = true,
            Group = m_codeEditorGroup,
        };
        segment.AddClass("segment");
        CodeEditorSegment entry = new CodeEditorSegment(id, segment);
        segment.SetOnToggled(on =>
        {
            if (on)
            {
                ChooseCodeEditor(entry.Id);
            }
        });
        editors.AddChild(segment);
        m_codeEditors.Add(entry);
    }

    /// Shows the Code tab for `id`: a preset's commands for reading, the user's own to edit under
    /// Command, nothing under Built-in.
    private void ChooseCodeEditor(string id)
    {
        TextField? file = Find<TextField>("pref-code-file");
        TextField? folder = Find<TextField>("pref-code-folder");

        // Leaving Command keeps what was typed there, for coming back to it.
        if ((m_codeEditor == EditorCodeEditorSettings.Command)
            && (id != EditorCodeEditorSettings.Command) && (file != null) && (folder != null))
        {
            m_codeFileCommand = file.Text;
            m_codeFolderCommand = folder.Text;
        }

        m_codeEditor = id;
        foreach (CodeEditorSegment segment in m_codeEditors)
        {
            segment.Button.Checked = segment.Id == id;
        }

        if ((file == null) || (folder == null))
        {
            return;
        }

        bool own = id == EditorCodeEditorSettings.Command;
        EditorCodeEditorSettings shown = new EditorCodeEditorSettings
        {
            Editor = id,
        };
        _ = CodeEditorCommands.Of(shown, out string fileCommand, out string folderCommand);
        file.Text = own ? m_codeFileCommand : fileCommand;
        folder.Text = own ? m_codeFolderCommand : folderCommand;
        file.Enabled = own;
        folder.Enabled = own;
    }

    private void Changed()
    {
        m_look.UiScale = System.Math.Clamp(m_look.UiScale, EditorUiSettings.MinUiScale,
            EditorUiSettings.MaxUiScale);
        ShowControls();
        m_services.ShowLook?.Invoke(m_look);
    }

    // The tabs beside the look and the keys, as the store has them.
    private void ShowSettings()
    {
        SettingsStore? user = m_services.User;
        CheckBox? ortho = Find<CheckBox>("pref-auto-ortho");
        if (ortho != null)
        {
            ortho.Checked = EditorUiSettings.AutoOrthographicViews(user);
        }

        EditorExportSettings? exportSettings = user?.Find<EditorExportSettings>();
        TextField? root = Find<TextField>("pref-templates-root");
        if (root != null)
        {
            root.Text = (exportSettings != null) ? exportSettings.TemplatesRoot : string.Empty;

            // Empty, the default is what it takes, so the default is what it shows.
            root.Placeholder = ExportTemplates.DefaultRoot();
        }

        TextField? sdk = Find<TextField>("pref-android-sdk");
        if (sdk != null)
        {
            sdk.Text = (exportSettings != null) ? exportSettings.AndroidSdk : string.Empty;
            sdk.Placeholder = "$ANDROID_HOME";
        }

        TextField? jdk = Find<TextField>("pref-java-home");
        if (jdk != null)
        {
            jdk.Text = (exportSettings != null) ? exportSettings.JavaHome : string.Empty;
            jdk.Placeholder = "$JAVA_HOME, else java on the PATH";
        }

        EditorMcpSettings? mcp = user?.Find<EditorMcpSettings>();
        CheckBox? enabled = Find<CheckBox>("pref-mcp-enabled");
        if (enabled != null)
        {
            enabled.Checked = (mcp != null) && mcp.Enabled;
        }

        TextField? port = Find<TextField>("pref-mcp-port");
        if (port != null)
        {
            uint shown = (mcp != null) ? mcp.Port : EditorMcpSettings.DefaultPort;
            port.Text = string.Create(CultureInfo.InvariantCulture, $"{shown}");
        }

        TextField? token = Find<TextField>("pref-mcp-token");
        if (token != null)
        {
            token.Text = (mcp != null) ? mcp.Token : string.Empty;
        }

        EditorCodeEditorSettings? code = user?.Find<EditorCodeEditorSettings>();
        m_codeEditor = EditorCodeEditorSettings.BuiltIn;
        m_codeFileCommand = (code != null) ? code.FileCommand : string.Empty;
        m_codeFolderCommand = (code != null) ? code.FolderCommand : string.Empty;
        ChooseCodeEditor((code != null) ? code.Editor : EditorCodeEditorSettings.BuiltIn);
        CheckBox? reload = Find<CheckBox>("pref-code-reload");
        if (reload != null)
        {
            reload.Checked = EditorCodeEditorSettings.ReloadsOnSave(user);
        }

        ShowPreviews();
        foreach (Contributed check in m_contributed)
        {
            check.Box.Checked = check.Field.Get != null && check.Field.Get();
        }
    }

    // Into the store: the templates' folder, the MCP host (the host then follows it), the preview
    // resolutions. The axis views' check goes with the look.
    private void SaveSettings()
    {
        SettingsStore user = m_services.User!;

        // The export section: the templates' folder and the Android SDK and JDK an export runs,
        // marked changed once.
        TextField? root = Find<TextField>("pref-templates-root");
        TextField? sdk = Find<TextField>("pref-android-sdk");
        TextField? jdk = Find<TextField>("pref-java-home");
        if ((root != null) || ((sdk != null) && (jdk != null)))
        {
            EditorExportSettings exportSettings = user.Section<EditorExportSettings>();
            if (root != null)
            {
                exportSettings.TemplatesRoot = root.Text;
            }

            if ((sdk != null) && (jdk != null))
            {
                exportSettings.AndroidSdk = sdk.Text.Trim();
                exportSettings.JavaHome = jdk.Text.Trim();
            }

            user.MarkChanged<EditorExportSettings>();
            m_services.ExportChanged?.Invoke();
        }

        CheckBox? enabled = Find<CheckBox>("pref-mcp-enabled");
        TextField? port = Find<TextField>("pref-mcp-port");
        TextField? token = Find<TextField>("pref-mcp-token");
        if ((enabled != null) && (port != null) && (token != null))
        {
            if (!user.Section<EditorMcpSettings>().ApplyFromPreferences(enabled.Checked,
                port.Text, token.Text) && (m_services.Warn != null))
            {
                m_services.Warn(
                    "The MCP port must be a number from 1024 to 65535; the old one is kept.");
            }

            user.MarkChanged<EditorMcpSettings>();
            m_services.McpChanged?.Invoke();
        }

        if (m_codeEditors.Count > 0)
        {
            EditorCodeEditorSettings code = user.Section<EditorCodeEditorSettings>();
            code.Editor = m_codeEditor;

            // Only Command's fields are the user's; a preset's are shown, not kept.
            if (m_codeEditor == EditorCodeEditorSettings.Command)
            {
                TextField? file = Find<TextField>("pref-code-file");
                if (file != null)
                {
                    code.FileCommand = file.Text.Trim();
                }

                TextField? folder = Find<TextField>("pref-code-folder");
                if (folder != null)
                {
                    code.FolderCommand = folder.Text.Trim();
                }
            }

            CheckBox? reload = Find<CheckBox>("pref-code-reload");
            if (reload != null)
            {
                code.ReloadOnSave = reload.Checked;
            }

            user.MarkChanged<EditorCodeEditorSettings>();
            m_services.CodeEditorChanged?.Invoke();
        }

        GamePreviewSettings? previews = GamePreviewSettings.From(user);
        if (previews != null)
        {
            previews.Presets.Clear();
            foreach (PreviewRow row in m_previews)
            {
                if (row.Removed || (row.Name!.Text.Length == 0))
                {
                    continue;
                }

                previews.Presets.Add(new GamePreviewResolution(row.Name.Text,
                    (uint)row.Width!.Value, (uint)row.Height!.Value));
            }

            user.MarkChanged<GamePreviewSettings>();
        }
    }

    // Game preview: a row per resolution (its name, width and height, Remove), Add after them.
    private void ShowPreviews()
    {
        Node? list = Find<Node>("pref-previews");
        if (list == null)
        {
            return;
        }

        list.RemoveAllChildren();
        m_previews.Clear();
        GamePreviewSettings? previews = GamePreviewSettings.From(m_services.User);
        if (previews != null)
        {
            foreach (GamePreviewResolution preview in previews.Presets)
            {
                AddPreview(preview.Name, preview.Width, preview.Height);
            }
        }
    }

    private void AddPreview(string name, uint width, uint height)
    {
        Node? list = Find<Node>("pref-previews");
        if (list == null)
        {
            return;
        }

        PreviewRow entry = new PreviewRow
        {
            Row = new Panel(),
            Name = new TextField
            {
                Text = name,
            },
            Width = SizeField(width),
            Height = SizeField(height),
        };
        entry.Row.AddClass("pref-preview");
        Label by = new Label
        {
            Text = "x",
        };
        Button remove = new Button
        {
            Text = "Remove",
        };
        remove.AddClass("ghost");
        int index = m_previews.Count;

        // Hidden and skipped on Save rather than taken out from under its own click. The rows are
        // made again only at an open, when this one has left the tree.
        remove.SetOnClick(() =>
        {
            PreviewRow removed = m_previews[index];
            removed.Removed = true;
            removed.Row!.Displayed = false;
        });
        entry.Row.AddChild(entry.Name);
        entry.Row.AddChild(entry.Width);
        entry.Row.AddChild(by);
        entry.Row.AddChild(entry.Height);
        entry.Row.AddChild(remove);
        list.AddChild(entry.Row);
        m_previews.Add(entry);
    }

    // A tab per category other parts of the editor contribute (contributions naming one category
    // share it), its checks applied as they change, not on Save.
    private void AddContributions()
    {
        TabView? tabs = Find<TabView>("pref-tabs");
        if ((tabs == null) || (m_services.Contributions == null))
        {
            return;
        }

        List<string> categories = [];
        List<Node> columns = [];
        foreach (EditorSettingsContribution contribution in m_services.Contributions)
        {
            Node? column = null;
            for (int i = 0; i < categories.Count; i++)
            {
                if (categories[i] == contribution.Category)
                {
                    column = columns[i];
                }
            }

            if (column == null)
            {
                TabPage page = tabs.AddPage(contribution.Category);
                Panel body = new Panel();
                body.AddClass("dialog-body");
                body.AddClass("pref-contributed");
                page.AddChild(body);
                column = body;
                categories.Add(contribution.Category);
                columns.Add(column);
            }

            foreach (EditorSettingsBoolField field in contribution.Bools)
            {
                CheckBox checkBox = new CheckBox
                {
                    Text = field.Label,
                };
                if (field.Description.Length > 0)
                {
                    checkBox.Tooltip = field.Description;
                }

                // The field is the context's, kept from boot: registrations come before the dialog.
                checkBox.SetOnToggled(on => field.Set?.Invoke(on));
                column.AddChild(checkBox);
                m_contributed.Add(new Contributed(field, checkBox));
            }
        }
    }

    // The Shortcuts tab: a row per action (its name, where it is in the menus, its chord as a
    // capture button, Reset), the chord as the registry has it now. A chosen chord or a reset is
    // staged.
    private void ShowShortcuts()
    {
        Node? list = Find<Node>("pref-shortcuts");
        if ((list == null) || (m_services.Actions == null))
        {
            return;
        }

        list.RemoveAllChildren();
        EditorActionRegistry actions = m_services.Actions;
        foreach (EditorActionDeclaration action in actions.Actions)
        {
            Panel row = new Panel();
            row.AddClass("pref-shortcut");
            Label name = new Label
            {
                Text = action.Label,
            };
            name.AddClass("row-name");
            Label where = new Label
            {
                Text = action.MenuPath,
            };
            where.AddClass("pref-where");
            ShortcutCaptureButton capture = new ShortcutCaptureButton();
            capture.SetChord(actions.Shortcut(action.Id));
            Button reset = new Button
            {
                Text = "Reset",
                Enabled = actions.HasOverride(action.Id),
            };
            reset.AddClass("ghost");

            // The row's: its own buttons reach each other, and the declaration outlives the
            // dialog's rows (the registry keeps it until the editor goes).
            capture.SetOnChordChosen(chord =>
            {
                m_shortcutEdits.Set(action.Id, chord);
                reset.Enabled = true;
            });
            reset.SetOnClick(() =>
            {
                m_shortcutEdits.Reset(action.Id);

                // The default, shown at once.
                capture.SetChord(action.Shortcut);
                reset.Enabled = false;
            });
            row.AddChild(name);
            row.AddChild(where);
            row.AddChild(capture);
            row.AddChild(reset);
            list.AddChild(row);
        }
    }

    // The controls as m_look has it.
    private void ShowControls()
    {
        Button? dark = Find<Button>("pref-dark");
        if (dark != null)
        {
            dark.Checked = m_look.Dark;
        }

        Button? light = Find<Button>("pref-light");
        if (light != null)
        {
            light.Checked = !m_look.Dark;
        }

        for (int i = 0; i < m_accents.Count; i++)
        {
            m_accents[i].Checked = m_look.Accent == EditorLook.Accents[i].Fill;
        }

        TextField? field = Find<TextField>("pref-accent");
        if (field != null)
        {
            // The same text keeps the caret where it is.
            field.Text = m_look.Accent;
        }

        foreach (string density in EditorLook.Densities)
        {
            Button? segment = Find<Button>(string.Create(CultureInfo.InvariantCulture,
                $"pref-density-{density}"));
            if (segment != null)
            {
                segment.Checked = density == m_look.Density;
            }
        }

        CheckBox? motion = Find<CheckBox>("pref-motion");
        if (motion != null)
        {
            motion.Checked = m_look.ReduceMotion;
        }

        foreach (NamedPresentMode entry in PresentModes.Named)
        {
            Button? segment = Find<Button>(string.Create(CultureInfo.InvariantCulture,
                $"pref-present-{entry.Name}"));
            if (segment != null)
            {
                segment.Checked = m_look.PresentMode == entry.Mode;
            }
        }

        Slider? scale = Find<Slider>("pref-scale");
        if (scale != null)
        {
            scale.Value = m_look.UiScale;
        }

        ShowScaleValue(m_look.UiScale);
    }

    /// The UI scale's percentage beside its slider.
    private void ShowScaleValue(float scale)
    {
        Label? shown = Find<Label>("pref-scale-value");
        if (shown != null)
        {
            shown.Text = string.Create(CultureInfo.InvariantCulture,
                $"{(int)((scale * 100.0f) + 0.5f)}%");
        }
    }

    /// One preview resolution's row; its views are the tree's.
    private sealed class PreviewRow
    {
        public Panel? Row;

        public TextField? Name;

        public NumberField? Width;

        public NumberField? Height;

        public bool Removed;
    }

    /// A contributed field and its check, the tree's.
    private readonly struct Contributed
    {
        public Contributed(EditorSettingsBoolField field, CheckBox box)
        {
            Field = field;
            Box = box;
        }

        public EditorSettingsBoolField Field { get; }

        public CheckBox Box { get; }
    }

    /// A code editor's segment: the stored Editor value, and its button.
    private sealed class CodeEditorSegment
    {
        public CodeEditorSegment(string id, Button button)
        {
            Id = id;
            Button = button;
        }

        public string Id { get; }

        public Button Button { get; }
    }
}
