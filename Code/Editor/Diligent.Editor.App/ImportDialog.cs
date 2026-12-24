using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Pipeline.Importer;
using Diligent.Runtime.Client;

using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.App;

// The import window, over its markup (Data/Editor/Import.xml): one window for one file or many,
// where the old editor had a single-file and a batch dialog, in three panes. The files, grouped by
// the importer each resolves to and headed by that importer's Label, each kept or not, with its
// asset type's icon, its size, its state while it needs attention (reading, failed), one chosen. The
// chosen file's preview, a line of facts under it. Its settings: its importer (a choice when several
// take it), its options (a check box per toggle), and what it would create by kind, each kind closed
// to its count and opening to its items, each kept or not and named, a kind's box keeping or leaving
// all of it. Under the panes, where they go, in a field that opens the group picker. A file still
// being read says so and shows its settings when it is ready. Nothing here names a file type: each
// part comes from the file's importer. The line under the panes says what Import does, or why it
// waits, Import waiting with it. A name another asset holds is said on the file
// (AssetImport.ClashOf): one of another type waits for a rename; another file's of its type offers
// Replace or Keep both, Import waiting for the choice. It is the view of an AssetImport session,
// which does the work. Run is the editor's one import (a drop, Import...): at once when nothing
// needs review, else here.

/// What a preview that renders (a model's live view) implements beside IImportPreview: the editor's
/// frame hooks, which the window passes on while it is open, as the editor drives a page's.
public interface IImportPreviewFrames
{
    /// Each frame, after the GUI laid out.
    void OnUpdate(IApplicationHost host, float dt);

    /// Each frame, inside the scene renderer's bracket, before the GUI draws.
    void OnRenderWindow(IApplicationHost host, ref FrameContext frame);
}

[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "The GUI tree owns the windows, menus and grids this holds: the Beef kept a " +
        "reference beside the tree's own, and what this type does as it goes is close them, " +
        "which its own teardown already does.")]
public sealed class ImportWindow
{
    /// Its markup, under the data root.
    public const string MarkupPath = "Editor/Import.xml";

    private const float Width = 1100.0f;

    private const float Height = 680.0f;

    /// BORROWED: the application's, which outlives the window.
    private readonly AssetImport m_import;

    /// BORROWED: the editor's one picker, which outlives the window; null: the group field picks
    /// nothing.
    private readonly Picker? m_picker;

    private readonly Node? m_body;

    private readonly Window? m_window;

    /// The kinds open in the tree, by file.
    private readonly List<OpenKind> m_openKinds = [];

    // The body's: the tree holds them.
    private readonly Button? m_groupField;

    private readonly Node? m_filesScroll;

    private readonly Node? m_files;

    private readonly Node? m_previewView;

    private readonly Node? m_facts;

    private readonly Node? m_detail;

    private readonly Label? m_why;

    private readonly Button? m_run;

    /// BORROWED: what it opened over (the group picker opens there too).
    private SceneRoot? m_root;

    /// The import it shows while it is open, null closed.
    private AssetImport.Session? m_session;

    /// The file whose preview and settings show.
    private int m_selected;

    /// The selected part, an entry of the selected file's plan; -1: the file itself.
    private int m_part = -1;

    /// The chosen file's settings, a set each (the importer's, then each added beside them), which
    /// their grids show; the grids beside them.
    private readonly List<FieldPropertySource> m_settings = [];

    private readonly List<PropertyGrid> m_settingsGrids = [];

    /// The selected part's own settings, which its grid shows.
    private FieldPropertySource? m_partSettings;

    private PropertyGrid? m_partGrid;

    /// The chosen file's preview, kept while its path and listed type stay; null: its type has
    /// none.
    private IImportPreview? m_preview;

    private string m_previewPath = string.Empty;

    private string m_previewType = string.Empty;

    /// The options the preview was made with (the file's, which it borrows): new ones (another
    /// importer chosen) make it again.
    private ImportOptions? m_previewOptions;

    /// Whether the picker is open for this: it answers here, so it closes when this goes.
    private bool m_picking;

    /// The window over `body` (the markup's controls by id), showing sessions of `import`, its group
    /// field opening `picker` (both borrowed: they outlive it; a null picker picks nothing). Null
    /// `body` makes a window that never opens.
    [RequiresUnreferencedCode("Reaches ImportWindow.Import, which reflects; see open question 6.")]
    public ImportWindow(AssetImport import, Picker? picker, Node? body)
    {
        ArgumentNullException.ThrowIfNull(import);
        m_import = import;
        m_picker = picker;
        m_body = body;
        if (m_body == null)
        {
            return;
        }

        m_window = new Window
        {
            Title = "Import",
            Size = new Float2(Width, Height),
        };
        m_window.AddClass("import-window");
        m_window.Content.AddChild(m_body);
        m_groupField = Find<Button>("import-group");
        m_filesScroll = Find<Node>("import-files-scroll");
        m_files = Find<Node>("import-files");
        m_previewView = Find<Node>("import-preview-view");
        m_facts = Find<Node>("import-facts");
        m_detail = Find<Node>("import-detail");
        m_why = Find<Label>("import-why");
        m_run = Find<Button>("import-run");
        m_groupField?.SetOnClick(PickGroup);
        m_run?.SetOnClick(() => Import());
        Find<Button>("import-cancel")?.SetOnClick(Close);

        // However it closes, the session lets go of it: a read that arrives after is dropped.
        m_window.SetOnClose(Release);
    }

    /// The asset types' icons, as the Assets panel shows them. BORROWED: the application's, which
    /// outlives the window; null: the generic one.
    public EditorIcons? Icons { get; set; }

    /// The domains' previews by asset type, and what reads their files. BORROWED: the context's;
    /// null: none, each file shows its icon.
    public ImportPreviewRegistry? Previews { get; set; }

    /// The pool the previews read their files on; null: no previews. Borrowed.
    public TaskPool? Tasks { get; set; }

    /// Asks for a name (the name prompt), taking the request; null: the group picker offers no New
    /// Group....
    public System.Action<NameRequest>? AskName { get; set; }

    /// Makes the group New Group... names; borrowed; null: no New Group....
    public AssetOperations? Operations { get; set; }

    public bool IsOpen => (m_window != null) && m_window.IsOpen;

    /// The selected part's index in the selected file's plan; -1 when the file itself is selected.
    public int SelectedPart => m_part;

    public AssetImport.Session? Session => m_session;

    /// Its window.
    public Window? Window => m_window;

    public int Selected => m_selected;

    public string Why => (m_why != null) ? m_why.Text : string.Empty;

    public Label? WhyLine => m_why;

    public Button? ImportButton => m_run;

    public Button? GroupField => m_groupField;

    /// The files' list, by importer, and what holds it.
    public Node? Files => m_files;

    public Node? FilesScroll => m_filesScroll;

    /// The chosen file's preview, and the facts under it.
    public Node? PreviewView => m_previewView;

    /// The chosen file's registered preview; null when its type has none.
    public IImportPreview? Preview => m_preview;

    public Node? Facts => m_facts;

    /// The chosen file's settings.
    public Node? Detail => m_detail;

    /// One import of `paths` into `group`, as the editor runs one (files dropped, Import...): at
    /// once when nothing needs review; else in the window `window` gives (made only when one is
    /// needed) over `root`, `context` told when one is open already. Nothing to review in with no
    /// root.
    [RequiresUnreferencedCode("Reaches AssetImport.NeedsNoReview, which reflects; see open question 6.")]
    public static void Run(AssetImport import, EditorContext context, IReadOnlyList<string> paths,
        Group group, SceneRoot? root, Func<ImportWindow?> window)
    {
        ArgumentNullException.ThrowIfNull(import);
        ArgumentNullException.ThrowIfNull(window);
        AssetImport.Session? session = import.Begin(paths, group);
        if (session == null)
        {
            return;
        }

        if (AssetImport.NeedsNoReview(session))
        {
            _ = import.Commit(session);
            return;
        }

        Review(context, session, root, window);
    }

    /// Opens the window made by `window` over `root` on `session` (a drop's, or a reimport's),
    /// which says so when one is open already.
    [RequiresUnreferencedCode("Reaches ImportWindow.Open, which reflects; see open question 6.")]
    public static void Review(EditorContext context, AssetImport.Session session, SceneRoot? root,
        Func<ImportWindow?> window)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(window);
        if (root == null)
        {
            return;
        }

        ImportWindow? shown = window();
        if ((shown == null) || !shown.Open(root, session))
        {
            context.Notify(NoticeKind.Info, "An import is open already: finish it first.");
        }
    }

    /// Where files dropped on the editor go: the group the Assets panel shows (`assets`, null: no
    /// panel), else the top of `sources`.
    public static Group DropGroup(AssetsView? assets, ContentDatabase sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        return ((assets != null) && (assets.CurrentGroup != null))
            ? assets.CurrentGroup
            : sources.RootGroup;
    }

    /// Opens it over `root` for `session`, its first file chosen; false with no markup, no session
    /// or one open.
    [RequiresUnreferencedCode("Reaches ImportWindow.ShowPreview and ImportWindow.ShowDetail, which reflect; see open question 6.")]
    public bool Open(SceneRoot root, AssetImport.Session session)
    {
        if ((m_window == null) || (session == null) || m_window.IsOpen)
        {
            return false;
        }

        // A session left by a modal open refused.
        Release();
        m_session = session;
        m_root = root;
        m_selected = 0;
        m_openKinds.Clear();
        m_session.OnChanged = file =>
        {
            ShowFiles();
            if (file == m_selected)
            {
                // One waiting for the importer's read is made now.
                ShowPreview();
                ShowDetail();
            }

            ShowWhy();
        };
        ShowAll();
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

    /// The editor's frame, passed to the chosen file's preview while the window is open.
    public void OnUpdate(IApplicationHost host, float dt)
    {
        if (!IsOpen)
        {
            return;
        }

        (m_preview as IImportPreviewFrames)?.OnUpdate(host, dt);
    }

    public void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        if (!IsOpen)
        {
            return;
        }

        (m_preview as IImportPreviewFrames)?.OnRenderWindow(host, ref frame);
    }

    /// Imports what is kept and closes; false (it stays, saying why) when it cannot yet.
    [RequiresUnreferencedCode("Reaches ImportWindow.ShowPreview, which reflects; see open question 6.")]
    public bool Import()
    {
        if (m_session == null)
        {
            return false;
        }

        // Before the import changes what the importer read.
        m_preview?.StopReading();
        if (!m_import.Commit(m_session))
        {
            // The window stays, saying why: its preview is made again rather than stay stopped.
            m_previewPath = string.Empty;
            ShowPreview();
            return false;
        }

        Close();
        return true;
    }

    /// Setting `name` of file `index`'s options was changed (in the grid, or by a kind row's box):
    /// the settings that follow from it (its importer's to say: a texture's colour space with its
    /// usage), what the file makes described again, shown in the tree and the details, and in the
    /// preview at once (a sound's trim shaded on its waveform).
    [RequiresUnreferencedCode("Reaches ImportOptions.FindSettingNamed, which reflects; see open question 6.")]
    public void SettingChanged(int index, string name)
    {
        if ((m_session == null) || (index < 0) || (index >= m_session.Files.Count))
        {
            return;
        }

        AssetImport.File changed = m_session.Files[index];
        if ((changed.Importer != null) && (changed.Options != null)
            && changed.Options.FindSettingNamed(name, out ImportSetting setting))
        {
            changed.Importer.SettingChanged(changed.Options, setting.Field);

            // Not inside the grid's own edit.
            Later(() =>
            {
                if ((m_session == null) || (index >= m_session.Files.Count))
                {
                    return;
                }

                // The part selected, found again in the new plan by what it is (its place may move,
                // or it may be gone: the file is selected then).
                AssetImport.File file = m_session.Files[index];
                bool hadPart = (index == m_selected) && (m_part >= 0)
                    && (m_part < file.Plan.Entries.Count);
                ImportResourceKind kind = ImportResourceKind.Asset;
                string sourceName = string.Empty;
                if (hadPart)
                {
                    kind = file.Plan.Entries[m_part].Kind;
                    sourceName = file.Plan.Entries[m_part].SourceName;
                }

                m_import.RefreshPlan(m_session, index);
                PlanChanged(index);
                if (hadPart)
                {
                    m_part = -1;
                    for (int e = 0; e < file.Plan.Entries.Count; e++)
                    {
                        if ((file.Plan.Entries[e].Kind == kind)
                            && (file.Plan.Entries[e].SourceName == sourceName))
                        {
                            m_part = e;
                        }
                    }
                }

                // The tree: what it makes now.
                ShowFiles();
                if (index == m_selected)
                {
                    ShowDetail();
                }

                ShowWhy();
            });
        }

        m_preview?.OnSettingsChanged();
    }

    /// Shows file `index`'s preview and settings.
    [RequiresUnreferencedCode("Reaches ImportWindow.ShowPreview and ImportWindow.ShowDetail, which reflect; see open question 6.")]
    public void Select(int index)
    {
        if ((m_session == null) || (index < 0) || (index >= m_session.Files.Count))
        {
            return;
        }

        m_selected = index;
        m_part = -1;
        ShowFiles();
        ShowPreview();
        ShowDetail();
    }

    /// Shows part `entry` of file `index` (an entry of its plan): its preview and its details.
    [RequiresUnreferencedCode("Reaches ImportWindow.ShowPreview and ImportWindow.ShowDetail, which reflect; see open question 6.")]
    public void SelectPart(int index, int entry)
    {
        if ((m_session == null) || (index < 0) || (index >= m_session.Files.Count) || (entry < 0)
            || (entry >= m_session.Files[index].Plan.Entries.Count))
        {
            return;
        }

        m_selected = index;
        m_part = entry;
        ShowFiles();
        ShowPreview();
        ShowDetail();
    }

    /// A kind row's box: keeps or leaves every part of `kind` in file `index`. Where its importer
    /// has a setting for the kind, the box is that setting: unticked leaves them out as the importer
    /// does (a model's materials then name no textures), ticked imports them again; ticked while the
    /// setting is on but every part was left, it keeps them all again.
    [RequiresUnreferencedCode("Reaches ImportWindow.KindFlag, ImportWindow.SettingChanged and ImportWindow.ShowDetail, which reflect; see open question 6.")]
    public void SetKindKept(int index, ImportResourceKind kind, bool on)
    {
        if ((m_session == null) || (index < 0) || (index >= m_session.Files.Count))
        {
            return;
        }

        AssetImport.File file = m_session.Files[index];
        ImportSetting? setting = KindFlag(file, kind);
        if ((setting != null) && (setting.Value.GetValue() is bool was) && (was != on))
        {
            setting.Value.SetValue(on);
            SettingChanged(index, file.Importer!.KindSetting(kind));
            return;
        }

        foreach (ImportPlanEntry entry in file.Plan.Entries)
        {
            if (entry.Kind == kind)
            {
                entry.Enabled = on;
            }
        }

        PlanChanged(index);
        Later(() =>
        {
            ShowFiles();
            ShowDetail();
            ShowWhy();
        });
    }

    /// Opens or closes a kind of what file `index` would create, in the tree under it (its items
    /// listed or not).
    [RequiresUnreferencedCode("Reaches ImportWindow.ShowFiles, which reflects; see open question 6.")]
    public void SetKindOpen(int index, ImportResourceKind kind, bool open)
    {
        OpenKind key = new OpenKind(index, kind);
        if (open)
        {
            if (!m_openKinds.Contains(key))
            {
                m_openKinds.Add(key);
            }
        }
        else
        {
            _ = m_openKinds.Remove(key);
        }

        ShowFiles();
    }

    /// SetKindOpen for the chosen file.
    [RequiresUnreferencedCode("Reaches ImportWindow.SetKindOpen, which reflects; see open question 6.")]
    public void SetKindOpen(ImportResourceKind kind, bool open) =>
        SetKindOpen(m_selected, kind, open);

    public bool IsKindOpen(int index, ImportResourceKind kind) =>
        m_openKinds.Contains(new OpenKind(index, kind));

    public bool IsKindOpen(ImportResourceKind kind) => IsKindOpen(m_selected, kind);

    /// Gives file `index`'s settings to the session's other files of its importer (its "Apply to
    /// all ... in this import"); how many took them.
    [RequiresUnreferencedCode("Reaches ImportOptions.CopySettingsFrom, which reflects; see open question 6.")]
    public int ShareSettings(int index)
    {
        if ((m_session == null) || (index < 0) || (index >= m_session.Files.Count)
            || (m_session.Files[index].Options == null))
        {
            return 0;
        }

        AssetImport.File from = m_session.Files[index];
        int shared = 0;
        for (int i = 0; i < m_session.Files.Count; i++)
        {
            AssetImport.File to = m_session.Files[i];
            if ((i != index) && (to.Importer == from.Importer) && (to.Options != null)
                && to.Options.CopySettingsFrom(from.Options))
            {
                shared++;
            }
        }

        return shared;
    }

    /// Gives the other parts of part `e`'s kind in file `index` its own settings (the "Apply to
    /// all" in a part's details); how many it gave them to.
    [RequiresUnreferencedCode("Reaches ImportWindow.CopyScalars, which reflects; see open question 6.")]
    public int SharePartSettings(int index, int e)
    {
        if ((m_session == null) || (index < 0) || (index >= m_session.Files.Count) || (e < 0)
            || (e >= m_session.Files[index].Plan.Entries.Count))
        {
            return 0;
        }

        AssetImport.File file = m_session.Files[index];
        ImportPlanEntry given = file.Plan.Entries[e];
        if ((given.Settings == null) || (file.Importer == null))
        {
            return 0;
        }

        int count = 0;
        for (int i = 0; i < file.Plan.Entries.Count; i++)
        {
            ImportPlanEntry other = file.Plan.Entries[i];
            if ((i == e) || (other.Kind != given.Kind))
            {
                continue;
            }

            if (other.Settings == null)
            {
                MakePartSettings(file, other);
            }

            if ((other.Settings != null)
                && (other.Settings.GetType() == given.Settings.GetType()))
            {
                CopyScalars(given.Settings, other.Settings);
                count++;
            }
        }

        return count;
    }

    /// What the Beef's destructor did: open as it goes, the group picker would answer into nothing,
    /// so it closes, and so does this, letting go of its session.
    public void Detach()
    {
        if (m_picking && (m_picker != null) && m_picker.IsOpen)
        {
            m_picker.Close();
        }

        Close();
        Release();
        DropSettings();
        m_window?.SetOnClose(null);
    }

    /// Copies `source`'s shown settings that are values (a flag, a number, a choice) into `target`,
    /// an object of the same type; one held by reference is left alone.
    [RequiresUnreferencedCode("Reaches Type.GetFields, which reflects; see open question 6.")]
    private static void CopyScalars(object source, object target)
    {
        for (Type? t = source.GetType(); (t != null) && (t != typeof(object)); t = t.BaseType)
        {
            foreach (FieldInfo field in t.GetFields(BindingFlags.Public | BindingFlags.Instance
                | BindingFlags.DeclaredOnly))
            {
                if (field.IsStatic || (field.GetCustomAttribute<HiddenAttribute>() != null)
                    || !field.FieldType.IsValueType)
                {
                    continue;
                }

                field.SetValue(target, field.GetValue(source));
            }
        }
    }

    /// The importer's setting that leaves `kind` out of `file`'s import, or null when it has none.
    [RequiresUnreferencedCode("Reaches ImportOptions.FindBoolSetting, which reflects; see open question 6.")]
    private static ImportSetting? KindFlag(AssetImport.File file, ImportResourceKind kind)
    {
        IFileImporter? importer = file.Importer;
        if ((importer == null) || (file.Options == null))
        {
            return null;
        }

        string name = importer.KindSetting(kind);
        return (name.Length == 0) ? null : file.Options.FindBoolSetting(name);
    }

    /// Every kind a plan may hold, in the order they show (ImportResourceKinds.InOrder); a kind
    /// with nothing planned is left out.
    private static List<ImportResourceKind> KindsInOrder()
    {
        List<ImportResourceKind> kinds = [];
        ImportResourceKinds.InOrder(kinds);
        return kinds;
    }

    /// Whether a kind is left out by its importer's setting.
    [RequiresUnreferencedCode("Reaches ImportWindow.KindFlag, which reflects; see open question 6.")]
    private static bool KindLeftOut(AssetImport.File file, ImportResourceKind kind)
    {
        ImportSetting? setting = KindFlag(file, kind);
        return (setting != null) && (setting.Value.GetValue() is bool on) && !on;
    }

    /// Whether a file's plan makes a tree under it: more than the one asset a single-file importer
    /// makes.
    [RequiresUnreferencedCode("Reaches ImportWindow.KindLeftOut, which reflects; see open question 6.")]
    private static bool HasTree(AssetImport.File file)
    {
        if ((file.Plan.Entries.Count > 1)
            || ((file.Plan.Entries.Count == 1)
                && (file.Plan.Entries[0].Kind != ImportResourceKind.Asset)))
        {
            return true;
        }

        // A kind left out still has its row, to tick it back.
        foreach (ImportResourceKind kind in KindsInOrder())
        {
            if (KindLeftOut(file, kind))
            {
                return true;
            }
        }

        return false;
    }

    /// What heads the file's group: its importer's label.
    private static string LabelOf(AssetImport.File file) => file.Importer?.Label ?? "Other";

    /// The file's size on disk; empty when it cannot be read.
    private static string SizeOf(AssetImport.File file) =>
        FileSystem.TryStat(file.Path, out long size, out _)
            ? string.Create(CultureInfo.InvariantCulture, $"{new ByteSize((ulong)size)}")
            : string.Empty;

    /// A label of `text` with the sheet's `classes`.
    private static Label Text(string text, string classes)
    {
        Label label = new Label();
        label.AddClasses(classes);
        label.Text = text;
        return label;
    }

    /// A row of the sheet's class `cls`.
    private static Panel Row(string cls)
    {
        Panel row = new Panel();
        row.AddClass(cls);
        return row;
    }

    private T? Find<T>(string id)
        where T : Node => m_body?.FindElement(id) as T;

    // The session lets go of it: told no more, a read that arrives after dropped.
    private void Release()
    {
        if (m_session == null)
        {
            return;
        }

        // First: it may read the session's files' settings (its view stays in the pane until the
        // next one shows).
        m_preview = null;
        m_previewOptions = null;
        m_session.OnChanged = null;
        m_session.Closed = true;
        m_session = null;

        // Its grid's source reads the session's options.
        DropSettings();
        m_previewPath = string.Empty;
        m_previewType = string.Empty;
    }

    [RequiresUnreferencedCode("Reaches ImportWindow.ShowPreview and ImportWindow.ShowDetail, which reflect; see open question 6.")]
    private void ShowAll()
    {
        if ((m_groupField != null) && (m_session != null))
        {
            m_groupField.Text = AssetImport.ShownGroup(m_session);
        }

        ShowFiles();
        ShowPreview();
        ShowDetail();
        ShowWhy();
    }

    // The group picker below the group field, the import's group checked.
    [RequiresUnreferencedCode("Reaches ImportWindow.PickedGroup, which reflects; see open question 6.")]
    private void PickGroup()
    {
        ContentDatabase? sources = m_import.Sources;
        if ((m_session == null) || (m_picker == null) || (m_root == null) || (sources == null))
        {
            return;
        }

        PickerRequest request = GroupPicker.Request(sources, m_import.GroupOf(m_session));
        request.OnPicked = PickedGroup;
        request.OnContextMenu = GroupMenu;
        m_picking = m_picker.Open(m_root, request);
    }

    // Right-click a group (or the space under them, for the top one): New Group..., its name asked;
    // the picker stays open with the new group lit to pick. Each step finds its group again by key.
    private void GroupMenu(Menu menu, string key)
    {
        ContentDatabase? sources = m_import.Sources;
        if ((sources == null) || (AskName == null) || (Operations == null))
        {
            return;
        }

        Group? parent = (key.Length == 0) ? sources.RootGroup : GroupPicker.Find(sources, key);
        if (parent == null)
        {
            return;
        }

        string parentKey = GroupPicker.KeyOf(parent);
        _ = menu.AddItem("New Group...", () => AskNewGroup(parentKey));
    }

    private void AskNewGroup(string parentKey)
    {
        ContentDatabase? sources = m_import.Sources;
        Group? parent = (sources != null) ? GroupPicker.Find(sources, parentKey) : null;
        if ((parent == null) || (AskName == null))
        {
            return;
        }

        NameRequest request = new NameRequest
        {
            Title = string.Create(CultureInfo.InvariantCulture,
                $"New Group in {GroupPicker.ShownName(parent)}"),
            Suggested = parent.UniqueGroupName("Group"),
            Accept = "Create",
        };
        request.Refusal = (name, outWhy) =>
        {
            Group? found = GroupFor(parentKey);
            if (found != null)
            {
                AssetNames.GroupRefusal(found, name, outWhy);
            }
        };
        request.Describe = (name, outText) =>
        {
            Group? found = GroupFor(parentKey);
            if (found != null)
            {
                _ = outText.Append(CultureInfo.InvariantCulture,
                    $"Makes the group {name} in {GroupPicker.ShownName(found)}.");
            }
        };
        request.Accepted = name => NewGroupNamed(parentKey, name);
        AskName(request);
    }

    /// The group `key` names in the project's sources; null when it has gone.
    private Group? GroupFor(string key)
    {
        ContentDatabase? sources = m_import.Sources;
        return (sources != null) ? GroupPicker.Find(sources, key) : null;
    }

    // The group made in the one `parentKey` names, and the open picker refilled with it lit.
    private void NewGroupNamed(string parentKey, string name)
    {
        Group? parent = GroupFor(parentKey);
        if ((parent == null) || (Operations == null))
        {
            return;
        }

        Group? made = Operations.CreateGroup(parent, name);
        if ((made == null) || (m_picker == null) || !m_picker.IsOpen)
        {
            return;
        }

        PickerRequest fresh = GroupPicker.Request(m_import.Sources!, null);
        m_picker.Refill(fresh.Items, GroupPicker.KeyOf(made));
    }

    [RequiresUnreferencedCode("Reaches ImportWindow.ShowAll, which reflects; see open question 6.")]
    private void PickedGroup(string key)
    {
        m_picking = false;
        ContentDatabase? sources = m_import.Sources;
        if ((m_session == null) || (sources == null))
        {
            return;
        }

        Group? picked = GroupPicker.Find(sources, key);
        if (picked != null)
        {
            m_import.SetGroup(m_session, picked);
            ShowAll();
        }
    }

    /// The icon of the asset type the file's importer makes, as the Assets panel shows that type.
    [RequiresUnreferencedCode("Reaches EditorIcons.ForTypeName, which reflects; see open question 6.")]
    private string IconOf(AssetImport.File file)
    {
        string typeName = file.Importer?.ListedTypeName(file.Path) ?? string.Empty;
        return (Icons == null)
            ? "Editor/Icons/Types/Asset.svg"
            : Icons.ForTypeName(typeName, "Asset").Source;
    }

    // The files, grouped by the importer each resolves to, in the order those first come, each
    // group headed by its label and count: each file kept or not (a failed one's box off), its
    // icon, its size, its state while it needs attention, the chosen one marked.
    [RequiresUnreferencedCode("Reaches ImportWindow.FileRow and ImportWindow.AddPartRows, which reflect; see open question 6.")]
    private void ShowFiles()
    {
        if ((m_files == null) || (m_session == null))
        {
            return;
        }

        m_files.RemoveAllChildren();
        List<string> labels = [];
        foreach (AssetImport.File file in m_session.Files)
        {
            string label = LabelOf(file);
            if (!labels.Contains(label))
            {
                labels.Add(label);
            }
        }

        foreach (string label in labels)
        {
            int count = 0;
            foreach (AssetImport.File file in m_session.Files)
            {
                if (LabelOf(file) == label)
                {
                    count++;
                }
            }

            m_files.AddChild(Text(string.Create(CultureInfo.InvariantCulture,
                $"{label} · {count}"), "import-section"));
            for (int i = 0; i < m_session.Files.Count; i++)
            {
                if (LabelOf(m_session.Files[i]) == label)
                {
                    m_files.AddChild(FileRow(i));
                    AddPartRows(i);
                }
            }
        }
    }

    /// File `i`'s row.
    [RequiresUnreferencedCode("Reaches ImportWindow.IconOf, which reflects; see open question 6.")]
    private Panel FileRow(int i)
    {
        AssetImport.File file = m_session!.Files[i];
        Panel row = new Panel();
        row.AddClass("import-file");
        if ((i == m_selected) && (m_part < 0))
        {
            row.AddClass("selected");
        }

        CheckBox kept = new CheckBox
        {
            Checked = file.Kept,
            Enabled = file.State != AssetImport.FileState.Failed,
            Tooltip = "Import this file",
        };
        kept.SetOnToggled(keep =>
        {
            if ((m_session != null) && (i < m_session.Files.Count))
            {
                m_session.Files[i].Kept = keep;
            }

            ShowWhy();
        });
        Button name = new Button
        {
            Text = file.Name,
            Tooltip = file.Path,
        };
        name.AddClass("import-file-name");

        // The rows are made again: not under the click.
        name.SetOnClick(() => Later(() => Select(i)));
        GUI.Image icon = new GUI.Image
        {
            Source = IconOf(file),
            HitTestVisible = false,
        };
        icon.AddClass("import-file-icon");
        row.AddChild(kept);
        row.AddChild(icon);
        row.AddChild(name);

        // Its state only while it needs attention; a ready file shows its size.
        switch (file.State)
        {
            case AssetImport.FileState.Ready:
                row.AddChild(Text(SizeOf(file), "import-file-size"));
                break;

            case AssetImport.FileState.Failed:
                row.AddChild(Text("Failed", "badge danger"));
                break;

            default:
                row.AddChild(Text("Reading", "badge warning"));
                break;
        }

        return row;
    }

    // The chosen file's preview, its facts under it: the preview a domain registers for the type
    // its importer lists it by, made again only when the file or that type changes (choosing a file
    // again reads it once); with none, its type's icon and its name. A preview reads its file off
    // the main thread, and its facts show again when the read comes back.
    [RequiresUnreferencedCode("Reaches ImportPreviewRegistry.FindByName, which reflects; see open question 6.")]
    private void ShowPreview()
    {
        if ((m_previewView == null) || (m_facts == null) || (m_session == null)
            || (m_selected >= m_session.Files.Count))
        {
            return;
        }

        AssetImport.File file = m_session.Files[m_selected];
        IFileImporter? importer = file.Importer;
        string typeName = importer?.ListedTypeName(file.Path) ?? string.Empty;
        if ((file.Path != m_previewPath) || (typeName != m_previewType)
            || !ReferenceEquals(file.Options, m_previewOptions))
        {
            m_previewView.RemoveAllChildren();
            m_preview = null;
            IImportPreviewFactory? factory = null;
            if ((Previews != null) && (Tasks != null))
            {
                factory = Previews.FindByName(typeName);
            }

            // While the importer reads the file, its preview waits to show that read rather than
            // read it again (made when the read arrives, see Open).
            bool waits = (factory != null) && (file.State == AssetImport.FileState.Reading);
            if (waits)
            {
                m_previewPath = string.Empty;
                m_previewType = string.Empty;
                m_previewOptions = null;
            }
            else
            {
                m_previewPath = file.Path;
                m_previewType = typeName;
                m_previewOptions = file.Options;
            }

            if ((factory != null) && !waits)
            {
                // The preview draws the plan as it stands.
                file.Options?.Selection.CopyFrom(file.Plan);
                m_preview = factory.Create(
                    new ImportPreviewSource(file.Path, file.Options, file.Prepared), Tasks!);
            }

            if (m_preview != null)
            {
                m_preview.SetOnChanged(() =>
                {
                    ShowFacts();
                    if (m_part >= 0)
                    {
                        // A part's view, now its preview has it.
                        Later(ShowDetail);
                    }
                });

                // The preview keeps its own reference.
                m_previewView.AddChild(m_preview.View);
            }
            else
            {
                GUI.Image icon = new GUI.Image
                {
                    Source = IconOf(file),
                };
                icon.AddClass("import-preview-icon");
                m_previewView.AddChild(icon);
                m_previewView.AddChild(Text(waits
                    ? string.Create(CultureInfo.InvariantCulture, $"Reading {file.Name}...")
                    : file.Name, "import-preview-name"));
            }
        }

        // The whole file, or the part selected in the tree.
        ShowSelectedPart();
        ShowFacts();
    }

    // Asks the preview to show the part selected in the tree, or the whole file when none is (or
    // when it cannot show that part): a preview that implements IImportPartPreview.
    private void ShowSelectedPart()
    {
        if ((m_preview == null) || (m_session == null) || (m_selected >= m_session.Files.Count))
        {
            return;
        }

        if (m_preview is not IImportPartPreview parts)
        {
            return;
        }

        ImportPlan plan = m_session.Files[m_selected].Plan;
        if ((m_part >= 0) && (m_part < plan.Entries.Count)
            && parts.ShowPart(plan.Entries[m_part]))
        {
            return;
        }

        parts.ShowWhole();
    }

    // The chosen file's facts: its preview's (its importer's label without one), then its size.
    private void ShowFacts()
    {
        if ((m_facts == null) || (m_session == null) || (m_selected >= m_session.Files.Count))
        {
            return;
        }

        AssetImport.File file = m_session.Files[m_selected];
        m_facts.RemoveAllChildren();
        if (m_preview != null)
        {
            foreach (string fact in m_preview.Facts)
            {
                m_facts.AddChild(Text(fact, "import-fact"));
            }
        }
        else
        {
            m_facts.AddChild(Text(LabelOf(file), "import-fact"));
        }

        string size = SizeOf(file);
        if (size.Length > 0)
        {
            m_facts.AddChild(Text(size, "import-fact"));
        }
    }

    // The chosen file: its importer, its options, what it would create by kind.
    [RequiresUnreferencedCode("Reaches ImportOptions.HasSettings, which reflects; see open question 6.")]
    private void ShowDetail()
    {
        if ((m_detail == null) || (m_session == null) || (m_selected >= m_session.Files.Count))
        {
            return;
        }

        // First: a part's grid reads its settings.
        DropSettings();
        m_detail.RemoveAllChildren();
        AssetImport.File file = m_session.Files[m_selected];
        int index = m_selected;
        if ((m_part >= 0) && (m_part < file.Plan.Entries.Count))
        {
            ShowPart(index, m_part);
            return;
        }

        m_detail.AddChild(Text(file.Name, "import-title"));
        if (file.Importers.Count > 1)
        {
            Panel line = Row("import-importer");
            line.AddChild(Text("Import as", "form-label"));
            ComboBox choice = new ComboBox();
            foreach (IFileImporter importer in file.Importers)
            {
                choice.AddItem(importer.Label);
            }

            // Before its callback: no change told.
            choice.SelectedIndex = file.ImporterIndex;
            choice.SetOnSelectionChanged(picked =>
            {
                if ((m_session == null) || (picked < 0))
                {
                    return;
                }

                // Another importer frees what this one read.
                m_preview?.StopReading();
                m_import.SetImporter(m_session, index, picked);

                // Not under the combo's own event.
                Later(ShowAll);
            });
            line.AddChild(choice);
            m_detail.AddChild(line);
        }

        if (file.State == AssetImport.FileState.Reading)
        {
            m_detail.AddChild(Text(string.Create(CultureInfo.InvariantCulture,
                $"Reading {file.Name}..."), "form-help"));
            m_detail.AddChild(new ProgressBar
            {
                Indeterminate = true,
            });
            return;
        }

        if (file.State == AssetImport.FileState.Failed)
        {
            m_detail.AddChild(Text("It could not be read; the Console says why.",
                "form-help refused"));
            return;
        }

        // Its settings, as its importer declares them, drawn by the inspector's property editors,
        // written straight through: the importer's own, then each set added beside them (a
        // plugin's part of a model import), a grid each.
        if ((file.Options != null) && file.Options.HasSettings())
        {
            List<object> targets = [file.Options];
            foreach (ImportOptions.AddedSettings added in file.Options.AllAdded)
            {
                if (added.Settings != null)
                {
                    targets.Add(added.Settings);
                }
            }

            foreach (object target in targets)
            {
                FieldPropertySource source = new FieldPropertySource(target.GetType(), 1,
                    slot => target, apply => apply(0, target));

                // A change brings the settings that follow from it (its importer's to say: a
                // texture's colour space with its usage), and shows in the preview at once (a
                // sound's trim shaded on its waveform).
                source.SetOnCommitted(path => SettingChanged(index, path));

                // Each setting beside what its importer says it does to this file, or disabled
                // with why it cannot apply.
                source.SetOnDescribe((path, info) => DescribeSetting(index, path, info));
                PropertyGrid grid = new PropertyGrid();
                grid.AddClass("import-settings");

                // As tall as its settings: what the file makes follows right under them.
                grid.FitsRows = true;
                grid.Source = source;
                m_detail.AddChild(grid);
                m_settings.Add(source);
                m_settingsGrids.Add(grid);
            }

            // The same settings for the drop's other files of this importer, in one click.
            int others = 0;
            for (int i = 0; i < m_session.Files.Count; i++)
            {
                if ((i != index) && (m_session.Files[i].Importer == file.Importer)
                    && (m_session.Files[i].Options != null))
                {
                    others++;
                }
            }

            if (others > 0)
            {
                Button share = new Button
                {
                    Text = string.Create(CultureInfo.InvariantCulture,
                        $"Apply to all {LabelOf(file)} in this import"),
                    Tooltip = string.Create(CultureInfo.InvariantCulture,
                        $"Gives the {others} other {LabelOf(file)} files these settings"),
                };
                share.AddClass("import-share");
                share.SetOnClick(() => ShareSettings(index));
                m_detail.AddChild(share);
            }
        }

        ShowClash(file, index);
        if (file.Plan.IsEmpty)
        {
            m_detail.AddChild(Text("It makes one asset, named after the file.", "form-help"));
            return;
        }

        if (HasTree(file))
        {
            m_detail.AddChild(Text(
                "What it makes is in the tree under it: open a kind, and select an item to see it.",
                "form-help"));
        }
    }

    // One of the file's settings described: what its importer says it does, or why it cannot apply;
    // a per-part setting and a kind's switch are shown elsewhere.
    [RequiresUnreferencedCode("Reaches ImportOptions.FindSettingNamed, which reflects; see open question 6.")]
    private void DescribeSetting(int index, string path, PropertyInfo info)
    {
        if ((m_session == null) || (index >= m_session.Files.Count))
        {
            return;
        }

        AssetImport.File described = m_session.Files[index];
        IFileImporter? importer = described.Importer;
        if ((importer == null) || (described.Options == null))
        {
            return;
        }

        // Only each part's default (each part carries its own): shown on the parts.
        if (importer.SettingIsPerPart(path))
        {
            info.Visible = false;
            return;
        }

        // A setting a kind row in the tree stands for is that row, not a second switch here.
        foreach (ImportResourceKind kind in KindsInOrder())
        {
            string flag = importer.KindSetting(kind);
            if ((flag.Length > 0) && (flag == path))
            {
                info.Visible = false;
                return;
            }
        }

        if (!described.Options.FindSettingNamed(path, out ImportSetting setting))
        {
            return;
        }

        importer.DescribeSetting(described.Path, described.Options, described.Prepared,
            setting.Field, out string effect, out string reason);
        if (reason.Length > 0)
        {
            info.ReadOnly = true;
            info.Note = reason;
        }
        else
        {
            info.Note = effect;
        }
    }

    /// File `index`'s plan changed (a part kept or dropped, the file described again): its settings
    /// carry the plan as the review stands, what the import will make part by part, and its preview
    /// draws that (a material dropped draws the default).
    private void PlanChanged(int index)
    {
        if ((m_session == null) || (index < 0) || (index >= m_session.Files.Count))
        {
            return;
        }

        AssetImport.File file = m_session.Files[index];
        file.Options?.Selection.CopyFrom(file.Plan);
        if ((index == m_selected) && (m_preview != null))
        {
            m_preview.OnSettingsChanged();
        }
    }

    // `entry`'s own settings as its importer makes them, kept by the plan for the import; none when
    // parts of its kind have none.
    private void MakePartSettings(AssetImport.File file, ImportPlanEntry entry)
    {
        if (file.Importer == null)
        {
            return;
        }

        Group? group = m_session?.FindGroup?.Invoke();
        entry.SetSettings(file.Importer.PartSettings(file.Path, file.Options, entry, group));
    }

    // The tree under file `index`: each kind it makes, its box keeping or leaving all of it (mixed
    // while some are kept), its chevron and its count; an open kind lists its items, each with its
    // box and its name, selected to show it.
    [RequiresUnreferencedCode("Reaches ImportWindow.KindFlag and ImportWindow.ShowDetail, which reflect; see open question 6.")]
    private void AddPartRows(int index)
    {
        AssetImport.File file = m_session!.Files[index];
        if ((file.State != AssetImport.FileState.Ready) || !HasTree(file))
        {
            return;
        }

        foreach (ImportResourceKind kind in KindsInOrder())
        {
            int count = 0;
            int kept = 0;
            foreach (ImportPlanEntry entry in file.Plan.Entries)
            {
                if (entry.Kind != kind)
                {
                    continue;
                }

                count++;
                if (entry.Enabled)
                {
                    kept++;
                }
            }

            // A kind its importer's setting has left out keeps its row, unticked, so it is turned
            // back on where it was turned off.
            ImportSetting? setting = KindFlag(file, kind);
            bool off = KindLeftOut(file, kind);
            if ((count == 0) && !off)
            {
                continue;
            }

            // The kind: open or close it, keep or leave all of it, and how many are kept.
            bool open = IsKindOpen(index, kind);
            Panel head = Row("import-kind");
            CheckBox all = new CheckBox
            {
                Tooltip = (setting != null)
                    ? "Import them, or leave them all out"
                    : "Keep or leave all of them",
                Checked = !off && (kept == count),
            };

            // After Checked, which settles it.
            all.Indeterminate = !off && (kept > 0) && (kept < count);
            all.SetOnToggled(on => SetKindKept(index, kind, on));
            Button toggle = new Button
            {
                Icon = open
                    ? "Editor/Icons/chevron-down.svg"
                    : "Editor/Icons/chevron-right.svg",
                Text = kind.Label(),
                Tooltip = off
                    ? "Left out: tick to import them"
                    : (open ? "Hide them" : "Show them"),
                Enabled = !off,
            };
            toggle.AddClass("import-kind-toggle");
            toggle.AddClass("with-icon");
            toggle.SetOnClick(() => Later(() => SetKindOpen(index, kind, !open)));
            head.AddChild(all);
            head.AddChild(toggle);
            head.AddChild(off
                ? Text("Left out", "import-kind-count")
                : Text(string.Create(CultureInfo.InvariantCulture, $"{kept} of {count}"),
                    "import-kind-count"));
            m_files!.AddChild(head);
            if (!open || off)
            {
                continue;
            }

            for (int e = 0; e < file.Plan.Entries.Count; e++)
            {
                ImportPlanEntry entry = file.Plan.Entries[e];
                if (entry.Kind != kind)
                {
                    continue;
                }

                Panel line = Row("import-part");
                if ((index == m_selected) && (m_part == e))
                {
                    line.AddClass("selected");
                }

                int planIndex = e;
                CheckBox keep = new CheckBox
                {
                    Checked = entry.Enabled,
                    Tooltip = "Import it",
                };
                keep.SetOnToggled(on =>
                {
                    ImportPlanEntry? planned = Planned(index, planIndex);
                    if (planned != null)
                    {
                        planned.Enabled = on;
                    }

                    PlanChanged(index);
                    Later(() =>
                    {
                        // Its kind's box follows.
                        ShowFiles();
                        ShowDetail();
                        ShowWhy();
                    });
                });
                Button name = new Button
                {
                    Text = (entry.TargetName.Length == 0) ? entry.SourceName : entry.TargetName,
                };
                name.AddClass("import-part-name");

                // The rows are made again: not under the click.
                name.SetOnClick(() => Later(() => SelectPart(index, planIndex)));
                line.AddChild(keep);
                line.AddChild(name);
                m_files.AddChild(line);
            }
        }
    }

    // The selected part's details: what it is, its name to give it (with the file's own name when
    // it differs), and its box.
    [RequiresUnreferencedCode("Reaches ImportWindow.ShowPartSettings and ImportWindow.ShowFiles, which reflect; see open question 6.")]
    private void ShowPart(int index, int e)
    {
        ImportPlanEntry entry = m_session!.Files[index].Plan.Entries[e];
        m_detail!.AddChild(Text(entry.Kind.ItemName(), "import-part-kind"));
        Panel line = Row("import-part-name-line");
        line.AddChild(Text("Name", "form-label"));
        TextField name = new TextField
        {
            Text = entry.TargetName,

            // Emptied, it keeps the importer's name.
            Placeholder = entry.SourceName,
        };
        name.SetOnTextChanging(text =>
        {
            ImportPlanEntry? planned = Planned(index, e);
            if (planned != null)
            {
                planned.TargetName = new string(text);
            }

            // A rename may free the name, or take one.
            ShowWhy();
        });

        // Committed (Enter, or leaving it): the tree shows the new name.
        name.SetOnTextChanged(text => Later(ShowFiles));
        line.AddChild(name);
        m_detail.AddChild(line);
        if ((entry.TargetName.Length > 0) && (entry.TargetName != entry.SourceName))
        {
            m_detail.AddChild(Text(string.Create(CultureInfo.InvariantCulture,
                $"In the file it is {entry.SourceName}."), "form-help"));
        }

        CheckBox keep = new CheckBox
        {
            Text = "Import it",
            Checked = entry.Enabled,
        };
        keep.SetOnToggled(on =>
        {
            ImportPlanEntry? planned = Planned(index, e);
            if (planned != null)
            {
                planned.Enabled = on;
            }

            PlanChanged(index);
            Later(() =>
            {
                ShowFiles();
                ShowWhy();
            });
        });
        m_detail.AddChild(keep);

        // What the part holds, as the file has it: read only, from the importer's read.
        AssetImport.File file = m_session.Files[index];
        IFileImporter? importer = file.Importer;
        if (importer == null)
        {
            return;
        }

        List<ImportPartFact> facts = [];
        importer.DescribePart(file.Path, file.Options, file.Prepared, entry, facts);
        if (facts.Count > 0)
        {
            m_detail.AddChild(Text("As the file has it", "import-part-kind"));
            foreach (ImportPartFact fact in facts)
            {
                Panel row = Row("import-part-fact");
                row.AddChild(Text(fact.Label, "form-label"));
                row.AddChild(Text(fact.Value, "import-part-fact-value"));
                m_detail.AddChild(row);
            }
        }

        ShowPartSettings(index, e);

        // What the preview shows of the part in its details (a skeleton's bones).
        if ((m_preview != null) && (index == m_selected)
            && (m_preview is IImportPartPreview parts))
        {
            Node? view = parts.PartView(m_session.Files[index].Plan.Entries[e]);
            if (view != null)
            {
                m_detail.AddChild(view);
            }
        }
    }

    // The part's own settings (a clip's root motion), as its importer makes them, in a grid; the
    // plan keeps them for the import. With others of its kind in the file, a button gives them all
    // the same.
    [RequiresUnreferencedCode("Reaches FieldPropertySource.FieldPropertySource and ImportWindow.SharePartSettings, which reflect; see open question 6.")]
    private void ShowPartSettings(int index, int e)
    {
        AssetImport.File file = m_session!.Files[index];
        ImportPlanEntry entry = file.Plan.Entries[e];
        if (entry.Settings == null)
        {
            MakePartSettings(file, entry);
        }

        object? settings = entry.Settings;
        if (settings == null)
        {
            return;
        }

        m_detail!.AddChild(Text("Its own settings", "import-part-kind"));
        m_partSettings = new FieldPropertySource(settings.GetType(), 1,
            slot => settings, apply => apply(0, settings));
        m_partGrid = new PropertyGrid();
        m_partGrid.AddClass("import-settings");
        m_partGrid.FitsRows = true;
        m_partGrid.Source = m_partSettings;
        m_detail.AddChild(m_partGrid);
        int others = 0;
        for (int i = 0; i < file.Plan.Entries.Count; i++)
        {
            others += ((i != e) && (file.Plan.Entries[i].Kind == entry.Kind)) ? 1 : 0;
        }

        if (others == 0)
        {
            return;
        }

        Button share = new Button
        {
            Text = string.Create(CultureInfo.InvariantCulture,
                $"Apply to all {entry.Kind.Label()} in this file"),
            Tooltip = "Gives every part of this kind in the file these settings",
        };
        share.AddClass("import-share");
        share.SetOnClick(() => SharePartSettings(index, e));
        m_detail.AddChild(share);
    }

    /// The settings' grids let go of their sources, then both go: the grids out of the detail.
    private void DropSettings()
    {
        foreach (PropertyGrid grid in m_settingsGrids)
        {
            grid.Source = null;
            grid.RemoveFromParent();
        }

        m_settingsGrids.Clear();
        m_settings.Clear();
        if (m_partGrid != null)
        {
            m_partGrid.Source = null;
            m_partGrid.RemoveFromParent();
            m_partGrid = null;
        }

        m_partSettings = null;
    }

    // What the file's name meets (AssetImport.ClashOf): nothing said when it is free or the file's
    // own earlier import; another type's asset said, to rename; another file's of its type said,
    // with Replace and Keep both.
    [RequiresUnreferencedCode("Reaches ImportWindow.AddChoice, which reflects; see open question 6.")]
    private void ShowClash(AssetImport.File file, int index)
    {
        ImportClash clash = new ImportClash();
        AssetImport.ClashOf(m_session!, file, clash);
        if ((clash.Kind == ImportClashKind.None) || (clash.Kind == ImportClashKind.Reimport))
        {
            return;
        }

        bool chosen = ImportPaths.ImportClashAllows(clash, file.OnConflict);
        m_detail!.AddChild(Text(ImportPaths.DescribeImportClash(clash),
            chosen ? "form-help" : "form-help refused"));
        if (clash.Kind != ImportClashKind.SameType)
        {
            return;
        }

        Panel choices = Row("segmented");
        AddChoice(choices, file, index, "Replace",
            "The asset there takes this file; what refers to it keeps working",
            ImportConflictChoice.Replace);
        AddChoice(choices, file, index, "Keep both", "This one under the next free name",
            ImportConflictChoice.KeepBoth);
        m_detail.AddChild(choices);
    }

    [RequiresUnreferencedCode("Reaches ImportWindow.ShowDetail, which reflects; see open question 6.")]
    private void AddChoice(Node into, AssetImport.File file, int index, string text, string tip,
        ImportConflictChoice choice)
    {
        Button segment = new Button
        {
            Text = text,
            Tooltip = tip,
            IsToggle = true,
            Checked = file.OnConflict == choice,
        };
        segment.AddClass("segment");
        segment.SetOnClick(() =>
        {
            if ((m_session != null) && (index < m_session.Files.Count))
            {
                m_session.Files[index].OnConflict = choice;
            }

            Later(() =>
            {
                ShowDetail();
                ShowWhy();
            });
        });
        into.AddChild(segment);
    }

    // File `index`'s plan entry `entry`, while the session still has it.
    private ImportPlanEntry? Planned(int index, int entry)
    {
        if ((m_session == null) || (index >= m_session.Files.Count))
        {
            return null;
        }

        List<ImportPlanEntry> entries = m_session.Files[index].Plan.Entries;
        return (entry < entries.Count) ? entries[entry] : null;
    }

    // What Import does, or why it waits; Import with it.
    private void ShowWhy()
    {
        if (m_session == null)
        {
            return;
        }

        StringBuilder why = new StringBuilder();
        bool can = AssetImport.CanImport(m_session, why);
        if (m_why != null)
        {
            m_why.Text = why.ToString();
            if (can)
            {
                m_why.RemoveClass("refused");
            }
            else
            {
                m_why.AddClass("refused");
            }
        }

        if (m_run != null)
        {
            m_run.Enabled = can;
            int kept = 0;
            foreach (AssetImport.File file in m_session.Files)
            {
                if (file.Kept)
                {
                    kept++;
                }
            }

            m_run.Text = (kept > 1)
                ? string.Create(CultureInfo.InvariantCulture, $"Import {kept} Files")
                : "Import";
        }
    }

    /// `work` after the event that asked (a control's own callback rebuilding the controls), at the
    /// GUI's next drain; at once out of one.
    private void Later(System.Action work)
    {
        MutationQueue? queue = m_body?.MutationQueue;
        if (queue == null)
        {
            work();
            return;
        }

        queue.Enqueue(work);
    }

    /// A kind open in the tree under a file.
    private readonly struct OpenKind : IEquatable<OpenKind>
    {
        public OpenKind(int file, ImportResourceKind kind)
        {
            File = file;
            Kind = kind;
        }

        public int File { get; }

        public ImportResourceKind Kind { get; }

        public bool Equals(OpenKind other) => (File == other.File) && (Kind == other.Kind);

        public override bool Equals(object? obj) => (obj is OpenKind other) && Equals(other);

        public override int GetHashCode() => HashCode.Combine(File, Kind);
    }
}
