namespace Diligent.Editor.App;

using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.GUI;
using Diligent.Http.Client;
using Diligent.Image.IO;
using Diligent.Shell;
using CorePath = Diligent.Core.IO.Path;

// ProjectManagerView: the project manager, the window's whole screen at startup with no project
// given, and after File > Close Project. Its frame is markup (Data/Editor/ProjectManager.xml): a
// header with the Projects and Samples tabs, and Editors and Setup when the host gives an editor
// manager and the setup checks (the launcher); on Projects a toolbar (New Project, Open Folder, a search, the sort, list or grid) over
// the projects as rows or as tiles, and under them the missing ones, each with Locate... and Remove
// from list; on Samples the sample games of this editor's release, each with its Download...; on
// Editors the EditorsPage; on Setup the SetupPage; a footer with the status and the keys. With no projects at
// all, a welcome stands in for the lists.
//
// There is no selection: an action is one click on the project it is for. A focus ring that Up and
// Down move marks the project Enter opens and Del takes off the list. Each project is probed when
// the list is rebuilt; a search or a sort only arranges what was probed.
//
// Everything with consequences for the project goes through the services the application binds:
// opening (the application runs the version check), creating, and saving the list after a change.
// A change to the list it shows is made again at the GUI's next drain, never inside the click that
// asked (the clicked button is in what goes).

/// What a ProjectManagerView works over. The controller and the dialogs are borrowed; the delegates
/// are its own.
public sealed class ProjectManagerServices
{
    /// The program the header names beside the engine's version.
    public string Program = "Editor";

    /// The user's recent projects and the list's layout; null: nothing to show.
    public ProjectManagerController? Controller;

    /// The shell's dialogs; null: no folder or file dialogs, and Show in Folder does nothing.
    public IDialogService? Dialogs;

    /// Opens the project in this folder (the application checks its engine first).
    public System.Action<string>? Open;

    /// Makes a project named `name` in `directory` from the template of the editor at the root
    /// given (empty: the newest listed), then opens it there.
    public System.Action<string, string, string>? Create;

    /// The recent list or its layout changed: the store is saved.
    public System.Action? StoreChanged;

    /// A dialog's markup by its path (New Project's).
    public Func<string, Node?>? LoadMarkup;

    /// The Samples tab's client, BORROWED (null: the tab says the samples could not be fetched). It
    /// must outlive the view, which pumps it in Tick.
    public IHttpClient? Http;

    /// Where a file of this editor's release is fetched from (null: the release's own URL,
    /// EngineVersion.ReleaseDownloadUrl); tests point it at a loopback server.
    public Func<string, string>? ReleaseFile;

    /// The editors the Editors tab shows, BORROWED (null: the tab is not shown). The view ticks it
    /// after pumping the client it fetches with, which is Http.
    public EditorManager? Editors;

    /// The checks the Setup tab shows, BORROWED (null: the tab is not shown). The view ticks it.
    public SetupChecks? Setup;
}

[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "The GUI tree owns the windows, menus and grids this holds: the Beef kept a " +
        "reference beside the tree's own, and what this type does as it goes is close them, " +
        "which its own teardown already does.")]
public sealed class ProjectManagerView
{
    /// Its frames, under the data root.
    public const string MarkupPath = "Editor/ProjectManager.xml";

    public const string NewProjectPath = "Editor/NewProject.xml";

    public const string DownloadSamplePath = "Editor/DownloadSample.xml";

    private const float DialogWidth = 600.0f;

    /// The heights the dialogs open at; their content's height replaces them at the first layout.
    private const float DialogHeight = 250.0f;

    private const float DownloadDialogHeight = 200.0f;

    /// The buttons that make a project and open a folder: the toolbar's and the welcome's.
    private static readonly string[] NewButtons = ["manager-new", "manager-welcome-new"];

    private static readonly string[] OpenButtons = ["manager-open", "manager-welcome-open"];

    /// New Project's Editor row, hidden with no editor listed.
    private static readonly string[] EditorRow =
        ["new-project-editor-label", "new-project-editor-field"];

    private readonly ProjectManagerServices m_services;

    /// What the pictures show: kept while the view lives.
    private readonly List<Diligent.Image.Image> m_pictures = [];

    /// Each sample's picture, by the catalog's order; null until it arrives.
    private readonly List<Diligent.Image.Image?> m_samplePictures = [];

    private readonly Node? m_content;

    /// Every listed project, as the last rebuild found it.
    private readonly List<Probe> m_probes = [];

    /// The projects on the page, in the ring's order.
    private readonly List<Listed> m_shown = [];

    /// Their rows or tiles, in the same order: the tree's.
    private readonly List<Node> m_rows = [];

    /// Shown as ~ in a folder.
    private readonly string m_home;

    private readonly SampleCatalog m_catalog = new SampleCatalog();

    private readonly List<ulong> m_pictureRequests = [];

    /// Under way; each holds its callbacks.
    private readonly List<SampleFetch> m_downloads = [];

    private readonly List<SampleCard> m_sampleCards = [];

    /// The sample the download dialog is for, while it is open.
    private readonly SampleInfo m_dialogSample = new SampleInfo();

    /// New Project, while it is the last one made.
    private Window? m_dialog;

    /// A project's menu, while it is the last one made.
    private Menu? m_menu;

    private string m_query = string.Empty;

    private string m_status = string.Empty;

    private string m_focusPath = string.Empty;

    private int m_focus;

    private bool m_problem;

    private ManagerTab m_tab = ManagerTab.Projects;

    /// The page's keys, on the content.
    private readonly uint m_keyListener;

    /// The Editors tab's page, with an editor manager alone.
    private readonly EditorsPage? m_editorsPage;

    /// The Setup tab's page, with setup checks alone.
    private readonly SetupPage? m_setupPage;

    private CatalogState m_catalogState = CatalogState.NotFetched;

    private string m_catalogError = string.Empty;

    private ulong m_catalogRequest;

    /// Where it goes, once Download is pressed.
    private string m_dialogTarget = string.Empty;

    /// The manager over `services`, its frame `content` (the markup's: its parts by id); null shows
    /// nothing.
    public ProjectManagerView(ProjectManagerServices services, Node? content)
    {
        ArgumentNullException.ThrowIfNull(services);
        m_services = services;
        m_content = content;
        m_home = SystemPaths.HomeDirectory;
        if (m_content == null)
        {
            return;
        }

        foreach (string id in NewButtons)
        {
            Find<Button>(id)?.SetOnClick(ShowCreateDialog);
        }

        foreach (string id in OpenButtons)
        {
            Find<Button>(id)?.SetOnClick(BrowseAndOpen);
        }

        Find<Button>("manager-list")?.SetOnClick(() => SetGridView(false));
        Find<Button>("manager-grid")?.SetOnClick(() => SetGridView(true));
        Find<Button>("manager-tab-projects")?.SetOnClick(() => ShowSamples(false));
        Find<Button>("manager-tab-samples")?.SetOnClick(() => ShowSamples(true));
        Find<Button>("manager-tab-editors")?.SetOnClick(ShowEditors);
        if (m_services.Editors != null)
        {
            m_editorsPage = new EditorsPage(m_content, m_services.Editors, m_services.Dialogs,
                SetStatus);
        }

        Find<Button>("manager-tab-setup")?.SetOnClick(ShowSetup);
        if (m_services.Setup != null)
        {
            m_setupPage = new SetupPage(m_content, m_services.Setup, m_services.Dialogs, SetStatus);
        }
        Find<Button>("manager-remove-missing")?.SetOnClick(RemoveMissing);
        Find<Button>("manager-samples-retry")?.SetOnClick(FetchCatalog);
        Label? intro = Find<Label>("manager-samples-intro");
        if (intro != null)
        {
            intro.Text = string.Create(CultureInfo.InvariantCulture,
                $"Sample games made with this engine, for engine {EngineVersion.Display}. A sample you download becomes one of your projects.");
        }

        Find<TextField>("manager-search")?.SetOnTextChanging(text => SetQuery(new string(text)));
        ComboBox? sort = Find<ComboBox>("manager-sort");
        if (sort != null)
        {
            if (m_services.Controller != null)
            {
                sort.SelectedIndex = m_services.Controller.SortByName ? 1 : 0;
            }

            sort.SetOnSelectionChanged(index => SetSortByName(index == 1));
        }

        Label? engine = Find<Label>("manager-engine");
        if (engine != null)
        {
            engine.Text = string.Create(CultureInfo.InvariantCulture,
                $"{m_services.Program} {EngineVersion.Display}");
        }

        // The scroller takes the focus when the page is clicked, so the keys reach the page.
        Node? scroll = Find<Node>("manager-scroll");
        if (scroll != null)
        {
            scroll.TabFocusable = true;
        }

        // Capture: the page's keys come before the search field's (Up, Down and Enter move and
        // open, as in a palette).
        m_keyListener = m_content.AddEventListener(EventType.KeyDown, e =>
        {
            KeyEvent key = (KeyEvent)e;
            if (HandleKey(key.KeyCode, key.Modifiers))
            {
                e.Handled = true;
            }
        }, true);
        Rebuild();
    }

    /// Where the Samples tab's list of samples stands.
    public enum CatalogState : byte
    {
        NotFetched,
        Fetching,
        Loaded,

        /// The release has no samples.json (a build between releases).
        NotPublished,

        /// The release was not reached, or answered with nothing readable.
        Failed,
    }

    /// The manager's tabs.
    private enum ManagerTab : byte
    {
        Projects,
        Samples,
        Editors,
        Setup,
    }

    /// Where the download dialog is: choosing where, downloading, or how it ended.
    private enum DialogStage : byte
    {
        Choosing,
        Downloading,
        Done,
        Failed,
        Cancelled,
    }

    /// Its frame.
    public Node? Content => m_content;

    public string Status => m_status;

    /// The list's layout: a grid of the pictures, else rows (kept in the store).
    public bool IsGridView => (m_services.Controller != null) && m_services.Controller.GridView;

    public CatalogState SampleCatalogState => m_catalogState;

    public SampleCatalog Samples => m_catalog;

    public bool IsShowingSamples => m_tab == ManagerTab.Samples;

    public bool IsShowingEditors => m_tab == ManagerTab.Editors;

    /// The Editors tab's page; null when the host gave no editor manager.
    public EditorsPage? Editors => m_editorsPage;

    public bool IsShowingSetup => m_tab == ManagerTab.Setup;

    /// The Setup tab's page; null when the host gave no setup checks.
    public SetupPage? Setup => m_setupPage;

    /// Whether the first run's welcome stands in for the lists (no projects at all).
    public bool IsWelcome => (m_tab == ManagerTab.Projects) && (m_probes.Count == 0);

    /// The projects shown (missing ones too).
    public int ShownCount => m_shown.Count;

    /// How many show their thumbnail (a test's).
    public int ThumbnailCount => m_pictures.Count;

    /// A project's menu while it is open (a test's); null with none.
    public Menu? OpenMenu => ((m_menu != null) && m_menu.IsOpen) ? m_menu : null;

    /// The folder of the project the focus ring is on (empty with none).
    public string FocusedPath =>
        (m_focus < m_shown.Count) ? m_shown[m_focus].Path : string.Empty;

    /// New Project's window while it is open (a test's); null with none.
    public Window? CreateDialog => ((m_dialog != null) && m_dialog.IsOpen) ? m_dialog : null;

    /// The download dialog's window while it is open (a test's); null with none.
    public Window? DownloadDialog => CreateDialog;

    /// What a project's menu offers, appended.
    public static void MenuItemsFor(string path, List<string> outItems)
    {
        ArgumentNullException.ThrowIfNull(outItems);
        bool missing = !FileSystem.FileExists(CorePath.Join(path, ProjectLayout.ManifestFile));
        if (!missing)
        {
            outItems.Add("Open");
        }

        outItems.Add("Show in Folder");
        outItems.Add("Copy Path");
        if (!missing)
        {
            outItems.Add("Choose Thumbnail Image...");
            if (FileSystem.FileExists(ProjectScaffold.ThumbnailPath(path)))
            {
                outItems.Add("Clear Thumbnail");
            }
        }

        outItems.Add("Remove from List");
    }

    /// Called once the page is on screen: the list takes the keys.
    public void Shown()
    {
        Node? scroll = Find<Node>("manager-scroll");
        if ((scroll != null) && scroll.IsTreeVisible)
        {
            scroll.RequestFocus();
        }
    }

    /// The status line to a problem, in the warning colour (empty shows the idle hint).
    public void SetStatus(string text) => ShowStatus(text, true);

    /// The status line to what just happened, in the text colour.
    public void SetNote(string text) => ShowStatus(text, false);

    /// Probes every listed project, then lays the list out again.
    public void Rebuild()
    {
        m_probes.Clear();
        if (m_services.Controller != null)
        {
            foreach (RecentProjectEntry entry in m_services.Controller.Entries.Entries)
            {
                Probe probe = new Probe
                {
                    Path = entry.Path,
                };
                ProjectSettings probed = new ProjectSettings();
                if (ProjectRegistry.ProbeProject(entry.Path, probed).IsOk)
                {
                    probe.Found = true;
                    probe.Name = probed.Name;
                    probe.EngineVersion = probed.EngineVersion;
                }

                m_probes.Add(probe);
            }
        }

        Populate();
    }

    public void SetGridView(bool grid)
    {
        if ((m_services.Controller == null) || (grid == m_services.Controller.GridView))
        {
            return;
        }

        m_services.Controller.SetGridView(grid);
        m_services.StoreChanged?.Invoke();
        Later(false);
    }

    /// The order: by name, else by when each was last opened (kept in the store).
    public void SetSortByName(bool byName)
    {
        if ((m_services.Controller == null) || (byName == m_services.Controller.SortByName))
        {
            return;
        }

        m_services.Controller.SetSortByName(byName);
        m_services.StoreChanged?.Invoke();
        Later(false);
    }

    /// Shows only the projects whose name or folder holds `query` (any case).
    public void SetQuery(string query)
    {
        m_query = query;
        Populate();
    }

    /// Pins a project to the top, or unpins it.
    public void SetFavourite(string path, bool favourite)
    {
        if ((m_services.Controller == null)
            || !m_services.Controller.SetFavourite(path, favourite))
        {
            return;
        }

        m_services.StoreChanged?.Invoke();

        // The ring follows the project to its new place.
        m_focusPath = path;
        Later(false);
    }

    /// The Samples tab, else the Projects tab. The first visit fetches the release's samples.
    public void ShowSamples(bool samples)
    {
        m_tab = samples ? ManagerTab.Samples : ManagerTab.Projects;
        if (samples && (m_catalogState == CatalogState.NotFetched))
        {
            FetchCatalog();
        }

        Populate();
    }

    /// The Editors tab, when the host gave an editor manager: the listed editors read again, and
    /// the first visit asks the releases what they offer.
    public void ShowEditors()
    {
        if (m_editorsPage == null)
        {
            return;
        }

        m_tab = ManagerTab.Editors;
        m_editorsPage.Shown();
        Populate();
    }

    /// The Setup tab, when the host gave setup checks: the first visit checks this machine.
    public void ShowSetup()
    {
        if (m_setupPage == null)
        {
            return;
        }

        m_tab = ManagerTab.Setup;
        m_setupPage.Shown();
        Populate();
    }

    /// Once a frame: the HTTP client's answers, the editors' installs that ended, then the
    /// downloads under way (their bars, and what each that ended leaves: a project in the list, or
    /// a word in the status line).
    public void Tick()
    {
        m_services.Http?.Pump();
        m_services.Editors?.Tick();
        if (m_tab == ManagerTab.Editors)
        {
            m_editorsPage?.Tick();
        }

        m_services.Setup?.Tick();
        if (m_tab == ManagerTab.Setup)
        {
            m_setupPage?.Tick();
        }

        bool ended = false;
        for (int i = m_downloads.Count - 1; i >= 0; i--)
        {
            SampleFetch d = m_downloads[i];
            if (d.Download.State == ReleaseDownload.DownloadState.Downloading)
            {
                continue;
            }

            Finished(d);
            m_downloads.RemoveAt(i);
            ended = true;
        }

        if (ended)
        {
            Later(true);
        }
        else
        {
            ShowProgress();
        }
    }

    /// The download of the sample in `folder`, while one is under way (null else).
    public ReleaseDownload? DownloadOf(string folder)
    {
        foreach (SampleFetch d in m_downloads)
        {
            if (d.Sample.Folder == folder)
            {
                return d.Download;
            }
        }

        return null;
    }

    /// Whether a sample is already one of the user's projects (a listed project of its name).
    public bool InProjects(SampleInfo sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        foreach (Probe probe in m_probes)
        {
            if (probe.Found && (probe.Name == sample.Name))
            {
                return true;
            }
        }

        return false;
    }

    /// Fetches the release's samples.json, then each sample's picture.
    public void FetchCatalog()
    {
        if (m_services.Http == null)
        {
            m_catalogState = CatalogState.Failed;
            m_catalogError = "this editor has no network client";
            Populate();
            return;
        }

        if (m_catalogRequest != 0)
        {
            m_services.Http.Cancel(m_catalogRequest);
        }

        m_catalogState = CatalogState.Fetching;
        HttpClientRequest request = HttpClientRequest.Get(ReleaseFile("samples.json"));
        request.MaxResponseBytes = 1024 * 1024;
        m_catalogRequest = m_services.Http.Send(request, OnCatalog);
        Populate();
    }

    /// A sample's download, in one window from start to end: where it goes (starting where the last
    /// project went, and whether it gets a folder of its name there; Download waits while the check
    /// line is red), its progress with Cancel, and how it ended, with Open for the new project or
    /// Try again. Closing it mid-way leaves the download going, its card showing it.
    public void ShowDownloadDialog(SampleInfo sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        if ((m_content?.RootNode is not SceneRoot root)
            || ((m_dialog != null) && m_dialog.IsOpen))
        {
            return;
        }

        Node? body = m_services.LoadMarkup?.Invoke(DownloadSamplePath);
        if (body == null)
        {
            return;
        }

        CheckBox? ownFolder = body.FindElement("download-sample-own-folder") as CheckBox;
        UIWidget? line = body.FindElement("download-sample-check") as UIWidget;
        GUI.Image? icon = body.FindElement("download-sample-check-icon") as GUI.Image;
        Label? checkText = body.FindElement("download-sample-where") as Label;
        Button? browse = body.FindElement("download-sample-browse") as Button;
        Button? cancel = body.FindElement("download-sample-cancel") as Button;
        Button? close = body.FindElement("download-sample-close") as Button;
        Button? retry = body.FindElement("download-sample-retry") as Button;
        Button? open = body.FindElement("download-sample-open") as Button;
        if ((body.FindElement("download-sample-parent") is not TextField parent)
            || (body.FindElement("download-sample-go") is not Button go))
        {
            return;
        }

        if (!ReferenceEquals(sample, m_dialogSample))
        {
            m_dialogSample.CopyFrom(sample);
        }

        m_dialogTarget = string.Empty;
        Window dialog = new Window
        {
            Title = string.Create(CultureInfo.InvariantCulture, $"Download {sample.Name}"),
            Size = new Float2(DialogWidth, DownloadDialogHeight),

            // Each stage, and a check line that wraps.
            FitsHeightToContent = true,
        };
        m_dialog = dialog;
        dialog.Content.AddChild(body);
        if (ownFolder != null)
        {
            ownFolder.Text = string.Create(CultureInfo.InvariantCulture,
                $"Create a folder named {sample.Folder} in it");
            ownFolder.Checked = true;
        }

        if (body.FindElement("download-sample-size") is Label size)
        {
            size.Text = string.Create(CultureInfo.InvariantCulture,
                $"{new ByteSize(sample.Size)} download");
        }

        string last = (m_services.Controller != null)
            ? m_services.Controller.LastLocation
            : string.Empty;
        parent.Text = (last.Length == 0) ? m_home : last;
        parent.SetOnTextChanging(text =>
            RefreshDownload(parent, ownFolder, line, icon, checkText, go));
        ownFolder?.SetOnToggled(on =>
            RefreshDownload(parent, ownFolder, line, icon, checkText, go));
        go.SetOnClick(() =>
        {
            NewProjectCheck result = new NewProjectCheck();
            CheckDownload(parent, ownFolder, result);
            if (result.Level == NewProjectCheckLevel.Error)
            {
                return;
            }

            if (m_services.Controller != null)
            {
                m_services.Controller.SetLastLocation(parent.Text);
                m_services.StoreChanged?.Invoke();
            }

            m_dialogTarget = result.Target;
            StartDownload(m_dialogSample, result.Target);
            ShowDialogStage(DialogStage.Downloading);
        });
        browse?.SetOnClick(() =>
        {
            if (m_services.Dialogs == null)
            {
                return;
            }

            m_services.Dialogs.ShowOpenFolder(paths =>
            {
                if (paths.Length == 0)
                {
                    // Cancelled.
                    return;
                }

                // Set from code: no edit reported, so refreshed here.
                parent.Text = paths[0];
                RefreshDownload(parent, ownFolder, line, icon, checkText, go);
            }, parent.Text, false, 0);
        });
        cancel?.SetOnClick(() =>
        {
            // Choosing: the dialog goes. Downloading: the download stops, and the dialog says so
            // when Tick hears it.
            ReleaseDownload? d = DownloadOf(m_dialogSample.Folder);
            if (d != null)
            {
                d.Cancel();
            }
            else
            {
                dialog.Close();
            }
        });
        close?.SetOnClick(dialog.Close);
        retry?.SetOnClick(() =>
        {
            ShowDialogStage(DialogStage.Choosing);
            RefreshDownload(parent, ownFolder, line, icon, checkText, go);
        });
        open?.SetOnClick(() =>
        {
            string target = m_dialogTarget;
            dialog.Close();
            Open(target);
        });
        RefreshDownload(parent, ownFolder, line, icon, checkText, go);
        dialog.OpenModal(root);

        // Once open: a closed window's stages are left alone.
        ShowDialogStage(DialogStage.Choosing);
    }

    /// Starts `sample`'s download into `target` (the dialog's second half).
    public void StartDownload(SampleInfo sample, string target)
    {
        ArgumentNullException.ThrowIfNull(sample);
        if ((m_services.Http == null) || (DownloadOf(sample.Folder) != null))
        {
            return;
        }

        ReleaseDownload download = new ReleaseDownload(m_services.Http,
            ReleaseFile(sample.Archive), sample.Sha256, sample.Size, target);
        SampleFetch fetch = new SampleFetch(download);
        fetch.Sample.CopyFrom(sample);
        m_downloads.Add(fetch);
        download.Start();
        SetNote(string.Create(CultureInfo.InvariantCulture, $"Downloading {sample.Name}..."));
        Later(false);
    }

    /// The page's keys: Ctrl+F searches, Ctrl+N is New Project, Ctrl+O is Open Folder; Up and Down
    /// move the focus ring, Enter opens its project (Locate... for a missing one), Del takes it off
    /// the list. A key the focused widget needs for itself (Enter on a button, Del in the search,
    /// the arrows in an open list) stays with it. True when it took the key.
    public bool HandleKey(uint keyCode, uint modifiers)
    {
        GUI.KeyCode code = (GUI.KeyCode)keyCode;
        if (modifiers == Events.KeyModCtrl)
        {
            if ((code == GUI.KeyCode.F) && (m_tab == ManagerTab.Projects))
            {
                TextField? search = Find<TextField>("manager-search");
                if ((search != null) && search.IsTreeVisible)
                {
                    search.RequestFocus();
                }

                return true;
            }

            if (code == GUI.KeyCode.N)
            {
                ShowCreateDialog();
                return true;
            }

            if (code == GUI.KeyCode.O)
            {
                BrowseAndOpen();
                return true;
            }

            return false;
        }

        if ((modifiers != 0) || (m_tab != ManagerTab.Projects) || (m_shown.Count == 0))
        {
            return false;
        }

        Node? focus = m_content?.EventDispatcher?.FocusNode;
        if ((code == GUI.KeyCode.Down) || (code == GUI.KeyCode.Up))
        {
            if (focus is ComboBox)
            {
                return false;
            }

            MoveFocus((code == GUI.KeyCode.Down) ? 1 : -1);
            return true;
        }

        if ((code == GUI.KeyCode.Return) || (code == GUI.KeyCode.KeypadEnter))
        {
            if ((focus is ButtonBase) || (focus is ComboBox))
            {
                return false;
            }

            Listed shown = m_shown[System.Math.Min(m_focus, m_shown.Count - 1)];
            if (shown.Missing)
            {
                BrowseAndLocate(shown.Path);
            }
            else
            {
                Open(shown.Path);
            }

            return true;
        }

        if (code == GUI.KeyCode.Delete)
        {
            if (focus is TextField)
            {
                return false;
            }

            Run(m_shown[System.Math.Min(m_focus, m_shown.Count - 1)].Path, "Remove from List");
            return true;
        }

        return false;
    }

    /// Moves the focus ring by `step` projects, stopping at the ends.
    public void MoveFocus(int step)
    {
        if (m_shown.Count == 0)
        {
            return;
        }

        SetFocusIndex(System.Math.Clamp(System.Math.Min(m_focus, m_shown.Count - 1) + step, 0,
            m_shown.Count - 1));
    }

    /// A folder dropped on the window: opens the project in it, or says it holds none. False when
    /// nothing was dropped.
    public bool OpenDropped(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (paths.Count == 0)
        {
            return false;
        }

        ProjectSettings probed = new ProjectSettings();
        if (ProjectRegistry.ProbeProject(paths[0], probed).IsError)
        {
            string folder = new string(CorePath.Filename(paths[0]));
            SetStatus(string.Create(CultureInfo.InvariantCulture,
                $"{folder} holds no Project.xml, so it is not a project. New Project makes one."));
            return true;
        }

        Open(paths[0]);
        return true;
    }

    /// Points a missing project at the folder it is in now (Locate...'s second half), and says so;
    /// a folder that holds no project is refused.
    public bool Locate(string from, string to)
    {
        if (m_services.Controller == null)
        {
            return false;
        }

        if (!m_services.Controller.Relocate(from, to))
        {
            SetStatus("That folder holds no Project.xml, or is listed already.");
            return false;
        }

        m_services.StoreChanged?.Invoke();
        m_focusPath = to;
        StringBuilder shown = new StringBuilder();
        RecentProjects.ShortenHomePath(to, m_home, shown);
        SetNote(string.Create(CultureInfo.InvariantCulture,
            $"Found it: the project is listed at {shown} now."));
        Later(true);
        return true;
    }

    /// Takes every missing project off the list. No files are touched.
    public void RemoveMissing()
    {
        if (m_services.Controller == null)
        {
            return;
        }

        int removed = m_services.Controller.RemoveMissing();
        if (removed == 0)
        {
            return;
        }

        m_services.StoreChanged?.Invoke();
        SetNote((removed == 1)
            ? "The missing project was taken off the list; no files were touched."
            : string.Create(CultureInfo.InvariantCulture,
                $"{removed} missing projects were taken off the list; no files were touched."));
        Later(true);
    }

    /// Runs one of a project's menu items.
    public void Run(string path, string item)
    {
        if (item == "Open")
        {
            Open(path);
        }
        else if (item == "Show in Folder")
        {
            m_services.Dialogs?.OpenPath(path);
        }
        else if (item == "Copy Path")
        {
            EventDispatcher? dispatcher = m_content?.EventDispatcher;
            if (dispatcher?.Clipboard != null)
            {
                dispatcher.Clipboard.SetText(path);
                SetNote("Copied the project's path.");
            }
        }
        else if (item == "Choose Thumbnail Image...")
        {
            if (m_services.Dialogs == null)
            {
                return;
            }

            FileFilter images = new FileFilter("Images", "png;jpg;jpeg;bmp;tga");
            m_services.Dialogs.ShowOpenFile(paths =>
            {
                if (paths.Length > 0)
                {
                    // None: cancelled.
                    _ = SetThumbnailFromImage(path, paths[0]);
                }
            }, [images], string.Empty, false, 0);
        }
        else if (item == "Clear Thumbnail")
        {
            _ = FileSystem.DeleteFile(ProjectScaffold.ThumbnailPath(path));
            Later(false);
        }
        else if (item == "Remove from List")
        {
            string name = NameOf(path);
            if ((m_services.Controller == null) || !m_services.Controller.Remove(path))
            {
                return;
            }

            m_services.StoreChanged?.Invoke();
            SetNote(string.Create(CultureInfo.InvariantCulture,
                $"{name} was taken off the list; its files are untouched."));
            Later(true);
        }
    }

    /// `image` (any picture the editor reads) as the project's thumbnail, saved as a PNG in its
    /// editor folder. False, said in the status line, when it does not read or save.
    public bool SetThumbnailFromImage(string projectPath, string image)
    {
        Diligent.Image.Image picture = new Diligent.Image.Image();
        if (ImageIO.LoadImage(image, picture).IsError)
        {
            SetStatus("That image could not be read.");
            return false;
        }

        string target = ProjectScaffold.ThumbnailPath(projectPath);
        _ = FileSystem.CreateDirectory(new string(CorePath.Parent(target)));
        if (ImageIO.SaveImage(picture, target, ImageFileFormat.PNG).IsError)
        {
            SetStatus("The thumbnail could not be saved (an 8-bit image is needed).");
            return false;
        }

        Later(false);
        return true;
    }

    /// The listed editors that run, the newest first (a higher version, then the preferred of
    /// one version): New Project's choices. None with no editors given.
    private List<EditorInfo> CreatableEditors()
    {
        List<EditorInfo> editors = [];
        List<ListedEditor> listed = [];
        if ((m_services.Editors == null) || !m_services.Editors.Registry.ReadListed(listed))
        {
            return editors;
        }

        while (EditorRegistry.NewestFrom(listed) is EditorInfo newest)
        {
            editors.Add(newest);
            _ = listed.RemoveAll(entry => entry.Info == newest);
        }

        return editors;
    }

    /// New Project: a name, the folder it is made in (starting where the last project went),
    /// whether it gets a folder of its name there, and the editor it is made for (the newest
    /// listed first): its template, and the editor it opens in. The check
    /// line under them says what Create would do, and Create waits while it is red. Nothing with no
    /// GUI, no markup, or with it open already.
    public void ShowCreateDialog()
    {
        if ((m_content?.RootNode is not SceneRoot root)
            || ((m_dialog != null) && m_dialog.IsOpen))
        {
            return;
        }

        Node? body = m_services.LoadMarkup?.Invoke(NewProjectPath);
        if (body == null)
        {
            return;
        }

        CheckBox? ownFolder = body.FindElement("new-project-own-folder") as CheckBox;
        UIWidget? line = body.FindElement("new-project-check") as UIWidget;
        GUI.Image? icon = body.FindElement("new-project-check-icon") as GUI.Image;
        Label? target = body.FindElement("new-project-where") as Label;
        Button? browse = body.FindElement("new-project-browse") as Button;
        Button? cancel = body.FindElement("new-project-cancel") as Button;
        if ((body.FindElement("new-project-name") is not TextField name)
            || (body.FindElement("new-project-parent") is not TextField parent)
            || (body.FindElement("new-project-create") is not Button create))
        {
            return;
        }

        Window dialog = new Window
        {
            Title = "New Project",
            Size = new Float2(DialogWidth, DialogHeight),

            // A check line that wraps grows it.
            FitsHeightToContent = true,
        };
        m_dialog = dialog;
        dialog.Content.AddChild(body);
        if (ownFolder != null)
        {
            ownFolder.Checked = true;
        }

        // The editors that run, the newest first; the row hides with none.
        List<EditorInfo> editors = CreatableEditors();
        ComboBox? editorChoice = body.FindElement("new-project-editor") as ComboBox;
        if (editorChoice != null)
        {
            foreach (EditorInfo editor in editors)
            {
                editorChoice.AddItem(editor.IsCheckout
                    ? string.Create(CultureInfo.InvariantCulture,
                        $"{editor.Display} (checkout, {editor.Root})")
                    : editor.Display);
            }

            if (editors.Count > 0)
            {
                editorChoice.SelectedIndex = 0;
            }
        }

        foreach (string id in EditorRow)
        {
            if (body.FindElement(id) is UIWidget row)
            {
                row.Displayed = editors.Count > 0;
            }
        }

        string last = (m_services.Controller != null)
            ? m_services.Controller.LastLocation
            : string.Empty;
        parent.Text = (last.Length == 0) ? m_home : last;

        // The check line, kept current: what Create would make, coloured by what it says.
        name.SetOnTextChanging(text =>
            RefreshCreate(name, parent, ownFolder, line, icon, target, create));
        parent.SetOnTextChanging(text =>
            RefreshCreate(name, parent, ownFolder, line, icon, target, create));
        ownFolder?.SetOnToggled(on =>
            RefreshCreate(name, parent, ownFolder, line, icon, target, create));
        create.SetOnClick(() =>
        {
            NewProjectCheck result = new NewProjectCheck();
            CheckCreate(name, parent, ownFolder, result);
            if (result.Level == NewProjectCheckLevel.Error)
            {
                return;
            }

            if (m_services.Controller != null)
            {
                m_services.Controller.SetLastLocation(parent.Text);
                m_services.StoreChanged?.Invoke();
            }

            int picked = (editorChoice != null) ? editorChoice.SelectedIndex : -1;
            string editorRoot = ((picked >= 0) && (picked < editors.Count))
                ? editors[picked].Root
                : string.Empty;
            dialog.Close();
            m_services.Create?.Invoke(result.Target, result.Name, editorRoot);
        });
        browse?.SetOnClick(() =>
        {
            if (m_services.Dialogs == null)
            {
                return;
            }

            m_services.Dialogs.ShowOpenFolder(paths =>
            {
                if (paths.Length == 0)
                {
                    // Cancelled.
                    return;
                }

                // Set from code: no edit reported, so refreshed here.
                parent.Text = paths[0];
                RefreshCreate(name, parent, ownFolder, line, icon, target, create);
            }, parent.Text, false, 0);
        });
        cancel?.SetOnClick(dialog.Close);
        RefreshCreate(name, parent, ownFolder, line, icon, target, create);
        dialog.OpenModal(root);
        _ = name.FocusElement();
    }

    /// What the Beef's destructor did: the content may outlive this, so what of it calls back here
    /// goes first, an open dialog or menu closes, the fetches are cancelled and the downloads stop.
    public void Detach()
    {
        // Open as it goes, New Project would make into nothing and the menu run on nothing.
        if ((m_dialog != null) && m_dialog.IsOpen)
        {
            m_dialog.Close();
        }

        if ((m_menu != null) && m_menu.IsOpen)
        {
            m_menu.Close();
        }

        if (m_content != null)
        {
            _ = m_content.RemoveEventListener(m_keyListener);
            Clear(Find<Node>("manager-projects"));
            Clear(Find<Node>("manager-missing-list"));
            Clear(Find<Node>("manager-samples"));
        }

        if (m_services.Http != null)
        {
            if (m_catalogRequest != 0)
            {
                m_services.Http.Cancel(m_catalogRequest);
            }

            foreach (ulong id in m_pictureRequests)
            {
                m_services.Http.Cancel(id);
            }
        }

        // Each cancels itself and deletes what it wrote.
        foreach (SampleFetch d in m_downloads)
        {
            d.Download.Cancel();
        }

        m_downloads.Clear();
    }

    private static void ShowPart(Node body, string id, bool shown)
    {
        Node? part = body.FindElement(id);
        if (part != null)
        {
            part.Displayed = shown;
        }
    }

    /// A check line (New Project's, a download's): its words, its colour, its icon, and whether the
    /// dialog's button may go ahead.
    private static void ShowCheck(NewProjectCheck result, UIWidget? line, GUI.Image? icon,
        Label? checkText, Button go)
    {
        go.Enabled = result.Level != NewProjectCheckLevel.Error;
        if (checkText != null)
        {
            checkText.Text = result.Message;
        }

        SetClass(line, "warning", result.Level == NewProjectCheckLevel.Warning);
        SetClass(line, "error", result.Level == NewProjectCheckLevel.Error);
        if (icon != null)
        {
            icon.Source = (result.Level == NewProjectCheckLevel.Ok)
                ? "Editor/Icons/check.svg"
                : ((result.Level == NewProjectCheckLevel.Warning)
                    ? "Editor/Icons/warning.svg"
                    : "Editor/Icons/error.svg");
        }
    }

    private static void SetClass(Node? node, string name, bool on)
    {
        if (node is UIWidget widget)
        {
            if (on)
            {
                widget.AddClass(name);
            }
            else
            {
                widget.RemoveClass(name);
            }
        }
    }

    /// Its children gone.
    private static void Clear(Node? node) => node?.RemoveAllChildren();

    /// A label of `text` with the sheet's `classes`.
    private static Label Text(string text, string classes)
    {
        Label label = new Label();
        if (classes.Length > 0)
        {
            label.AddClasses(classes);
        }

        label.Text = text;
        return label;
    }

    private static bool IsInTree(Node node, Node ancestor)
    {
        for (Node? n = node; n != null; n = n.Parent)
        {
            if (n == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    /// The version's class: none when it is this editor's, else newer or older.
    private static string VersionClass(EngineVersionRelation relation) => relation switch
    {
        EngineVersionRelation.ProjectNewer => "newer",
        EngineVersionRelation.ProjectOlder or EngineVersionRelation.Unstamped => "older",
        _ => string.Empty,
    };

    private static string VersionText(Card card) =>
        (card.EngineVersion.Length == 0) ? "unknown" : card.EngineVersion;

    /// The frame's part with this id, as a T; null when it has none.
    private T? Find<T>(string id)
        where T : Node => m_content?.FindElement(id) as T;

    /// What Create would make of the fields as they stand
    /// (ProjectManagerController.CheckNewProject).
    private void CheckCreate(TextField name, TextField parent, CheckBox? ownFolder,
        NewProjectCheck outCheck) =>
        ProjectManagerController.CheckNewProject(name.Text, parent.Text,
            (ownFolder == null) || ownFolder.Checked, m_home, outCheck);

    /// The check line again: its words, its colour and icon, and Create waiting while it is red.
    private void RefreshCreate(TextField name, TextField parent, CheckBox? ownFolder,
        UIWidget? line, GUI.Image? icon, Label? target, Button create)
    {
        NewProjectCheck result = new NewProjectCheck();
        CheckCreate(name, parent, ownFolder, result);
        ShowCheck(result, line, icon, target, create);
    }

    /// What Download would do with the fields as they stand: New Project's check, worded as a
    /// download.
    private void CheckDownload(TextField parent, CheckBox? ownFolder, NewProjectCheck outCheck) =>
        ProjectManagerController.CheckNewProject(m_dialogSample.Folder, parent.Text,
            (ownFolder == null) || ownFolder.Checked, m_home, outCheck,
            NewProjectAction.Download);

    /// The download dialog's check line again.
    private void RefreshDownload(TextField parent, CheckBox? ownFolder, UIWidget? line,
        GUI.Image? icon, Label? checkText, Button go)
    {
        NewProjectCheck result = new NewProjectCheck();
        CheckDownload(parent, ownFolder, result);
        ShowCheck(result, line, icon, checkText, go);
    }

    /// Shows one stage of the download dialog: its panel and the buttons it offers. Nothing unless
    /// the download dialog is the one open.
    private void ShowDialogStage(DialogStage stage, string words = "")
    {
        if ((m_dialog == null) || !m_dialog.IsOpen)
        {
            return;
        }

        Node body = m_dialog.Content;
        if (body.FindElement("download-sample-choose") == null)
        {
            // New Project's.
            return;
        }

        bool ended = (stage == DialogStage.Done) || (stage == DialogStage.Failed)
            || (stage == DialogStage.Cancelled);
        ShowPart(body, "download-sample-choose", stage == DialogStage.Choosing);
        ShowPart(body, "download-sample-progress", stage == DialogStage.Downloading);
        ShowPart(body, "download-sample-result", ended);
        ShowPart(body, "download-sample-go", stage == DialogStage.Choosing);
        ShowPart(body, "download-sample-cancel",
            (stage == DialogStage.Choosing) || (stage == DialogStage.Downloading));
        ShowPart(body, "download-sample-close", ended);
        ShowPart(body, "download-sample-retry", stage == DialogStage.Failed);
        ShowPart(body, "download-sample-open", stage == DialogStage.Done);
        if (ended)
        {
            Node? line = body.FindElement("download-sample-result");
            SetClass(line, "error", stage == DialogStage.Failed);
            SetClass(line, "warning", stage == DialogStage.Cancelled);
            if (body.FindElement("download-sample-result-text") is Label text)
            {
                text.Text = words;
            }

            if (body.FindElement("download-sample-result-icon") is GUI.Image icon)
            {
                icon.Source = (stage == DialogStage.Done)
                    ? "Editor/Icons/check.svg"
                    : ((stage == DialogStage.Failed)
                        ? "Editor/Icons/error.svg"
                        : "Editor/Icons/warning.svg");
            }
        }

        if (stage == DialogStage.Downloading)
        {
            ShowProgress();
        }
    }

    /// Where `file` of this editor's release is fetched from.
    private string ReleaseFile(string file) =>
        (m_services.ReleaseFile != null)
            ? m_services.ReleaseFile(file)
            : EngineVersion.ReleaseDownloadUrl(file);

    private void OnCatalog(HttpClientResponse response)
    {
        m_catalogRequest = 0;
        if (response.Ok && (response.Status == 404))
        {
            m_catalogState = CatalogState.NotPublished;
        }
        else if (!response.Ok || (response.Status != 200))
        {
            m_catalogState = CatalogState.Failed;
            m_catalogError = response.Ok
                ? string.Create(CultureInfo.InvariantCulture,
                    $"the release answered {response.Status}")
                : response.Error;
        }
        else if (!SampleCatalog.Parse(response.BodyText, m_catalog, out m_catalogError))
        {
            m_catalogState = CatalogState.Failed;
        }
        else
        {
            m_catalogState = CatalogState.Loaded;
            FetchPictures();
        }

        Later(false);
    }

    /// Each sample's picture, shown on its card as it arrives.
    private void FetchPictures()
    {
        // The cards before the pictures they show.
        Clear(Find<Node>("manager-samples"));
        m_sampleCards.Clear();
        m_samplePictures.Clear();
        m_pictureRequests.Clear();
        for (int i = 0; i < m_catalog.Samples.Count; i++)
        {
            m_samplePictures.Add(null);
            if (m_catalog.Samples[i].Picture.Length == 0)
            {
                continue;
            }

            HttpClientRequest request =
                HttpClientRequest.Get(ReleaseFile(m_catalog.Samples[i].Picture));
            int index = i;
            m_pictureRequests.Add(m_services.Http!.Send(request, response =>
            {
                if (!response.Ok || (response.Status != 200)
                    || (index >= m_samplePictures.Count))
                {
                    return;
                }

                Diligent.Image.Image image = new Diligent.Image.Image();
                if (ImageIO.LoadImageFromMemory(
                    System.Runtime.InteropServices.CollectionsMarshal.AsSpan(response.Body),
                    image).IsError)
                {
                    return;
                }

                m_samplePictures[index] = image;
                Later(false);
            }));
        }
    }

    /// What a finished download leaves: a project in the list, or why it did not.
    private void Finished(SampleFetch fetch)
    {
        ReleaseDownload d = fetch.Download;
        string name = fetch.Sample.Name;

        // The dialog that started it, if it is still open, says how it ended too.
        bool told = (m_dialog != null) && m_dialog.IsOpen
            && (m_dialogSample.Folder == fetch.Sample.Folder);
        string words;
        DialogStage stage = DialogStage.Failed;
        if (d.State == ReleaseDownload.DownloadState.Done)
        {
            ProjectSettings probed = new ProjectSettings();
            if ((m_services.Controller != null)
                && ProjectRegistry.ProbeProject(d.Target, probed).IsOk)
            {
                m_services.Controller.NoteOpened(d.Target, probed.Name, probed.EngineVersion);
                m_services.StoreChanged?.Invoke();
                StringBuilder shown = new StringBuilder();
                RecentProjects.ShortenHomePath(d.Target, m_home, shown);
                words = string.Create(CultureInfo.InvariantCulture,
                    $"{name} is in your projects, in {shown}.");
                stage = DialogStage.Done;
                SetNote(words);
            }
            else
            {
                words = string.Create(CultureInfo.InvariantCulture,
                    $"{name} downloaded, but holds no Project.xml.");
                SetStatus(words);
            }
        }
        else if (d.State == ReleaseDownload.DownloadState.Failed)
        {
            words = string.Create(CultureInfo.InvariantCulture,
                $"{name} did not download: {d.Error}.");
            SetStatus(words);
        }
        else
        {
            words = string.Create(CultureInfo.InvariantCulture,
                $"{name}'s download was cancelled; nothing was kept.");
            stage = DialogStage.Cancelled;
            SetNote(words);
        }

        if (told)
        {
            ShowDialogStage(stage, words);
        }
    }

    /// The bars and words of the downloads under way, without laying the page out again.
    private void ShowProgress()
    {
        if ((m_dialog != null) && m_dialog.IsOpen)
        {
            ReleaseDownload? d = DownloadOf(m_dialogSample.Folder);
            if (d != null)
            {
                if (m_dialog.Content.FindElement("download-sample-bar") is ProgressBar bar)
                {
                    bar.Min = 0.0;
                    bar.Max = 1.0;
                    bar.Value = d.Progress;
                }

                if (m_dialog.Content.FindElement("download-sample-stage") is Label words)
                {
                    words.Text = string.Create(CultureInfo.InvariantCulture,
                        $"Downloading {new ByteSize(d.Received)} of {new ByteSize(d.Total)}");
                }
            }
        }

        foreach (SampleCard card in m_sampleCards)
        {
            ReleaseDownload? d = DownloadOf(card.Folder);
            if ((d == null) || (card.Bar == null))
            {
                continue;
            }

            card.Bar.Value = d.Progress;
            if (card.Stage != null)
            {
                card.Stage.Text = string.Create(CultureInfo.InvariantCulture,
                    $"Downloading {new ByteSize(d.Received)} of {new ByteSize(d.Total)}");
            }
        }
    }

    /// The Samples tab: the cards, or where the list stands.
    private void PopulateSamples()
    {
        Node? grid = Find<Node>("manager-samples");
        Clear(grid);
        m_sampleCards.Clear();
        bool loaded = (m_catalogState == CatalogState.Loaded) && (m_catalog.Samples.Count > 0);
        Node? scroll = Find<Node>("manager-samples-scroll");
        if (scroll != null)
        {
            scroll.Displayed = loaded;
        }

        Node? state = Find<Node>("manager-samples-state");
        if (state != null)
        {
            state.Displayed = !loaded;
        }

        if (!loaded)
        {
            string title = "Fetching the samples...";
            string text = string.Empty;
            if (m_catalogState == CatalogState.Failed)
            {
                title = "The samples could not be fetched";
                text = string.Create(CultureInfo.InvariantCulture,
                    $"The release was not reached: {m_catalogError}.");
            }
            else if ((m_catalogState == CatalogState.NotPublished)
                || (m_catalogState == CatalogState.Loaded))
            {
                title = "No samples for this version yet";
                text = string.Create(CultureInfo.InvariantCulture,
                    $"Release {EngineVersion.Display} has no samples published: they come with each release of the editor.");
            }

            Label? titleLabel = Find<Label>("manager-samples-state-title");
            if (titleLabel != null)
            {
                titleLabel.Text = title;
            }

            Label? textLabel = Find<Label>("manager-samples-state-text");
            if (textLabel != null)
            {
                textLabel.Text = text;
            }

            Node? retry = Find<Node>("manager-samples-retry");
            if (retry != null)
            {
                retry.Displayed = m_catalogState == CatalogState.Failed;
            }

            return;
        }

        if (grid != null)
        {
            for (int i = 0; i < m_catalog.Samples.Count; i++)
            {
                grid.AddChild(SampleCardFor(i));
            }
        }

        ShowProgress();
    }

    /// A sample's card: its picture, its name and size, its line, then Download... (with "In your
    /// projects" once it is one) or, while it downloads, the bar and Cancel.
    private Panel SampleCardFor(int index)
    {
        SampleInfo sample = m_catalog.Samples[index];
        Panel card = new Panel();
        card.AddClass("manager-sample");
        Diligent.Image.Image? image = (index < m_samplePictures.Count)
            ? m_samplePictures[index]
            : null;
        if (image != null)
        {
            GUI.Image picture = new GUI.Image
            {
                Fit = ObjectFit.Cover,
            };
            picture.AddClass("manager-sample-picture");
            picture.SetDrawable(new ImageDrawable(image));
            card.AddChild(picture);
        }
        else
        {
            Panel blank = new Panel();
            blank.AddClass("manager-sample-picture");
            card.AddChild(blank);
        }

        Panel body = new Panel();
        body.AddClass("manager-sample-body");
        Panel title = new Panel();
        title.AddClass("manager-sample-title");
        title.AddChild(Text(sample.Name, "manager-sample-name"));
        title.AddChild(Text(string.Create(CultureInfo.InvariantCulture,
            $"{new ByteSize(sample.Size)}"), "manager-count"));
        body.AddChild(title);
        body.AddChild(Text(sample.Description, "manager-sample-text"));
        SampleCard entry = new SampleCard
        {
            Folder = sample.Folder,
        };
        if (DownloadOf(sample.Folder) != null)
        {
            Panel progress = new Panel();
            progress.AddClass("manager-sample-progress");
            ProgressBar bar = new ProgressBar
            {
                Min = 0.0,
                Max = 1.0,
            };
            progress.AddChild(bar);
            Panel stage = new Panel();
            stage.AddClass("manager-sample-stage");
            Label words = Text("Downloading", string.Empty);
            stage.AddChild(words);
            Button cancel = new Button
            {
                Text = "Cancel",
            };
            cancel.AddClass("ghost");
            string folder = sample.Folder;
            cancel.SetOnClick(() =>
            {
                // Tick takes it off and says so.
                DownloadOf(folder)?.Cancel();
            });
            stage.AddChild(cancel);
            progress.AddChild(stage);
            body.AddChild(progress);
            entry.Bar = bar;
            entry.Stage = words;
        }
        else
        {
            Panel actions = new Panel();
            actions.AddClass("manager-sample-actions");
            Button download = new Button
            {
                Text = "Download...",
                Enabled = m_services.Http != null,
            };
            download.AddClasses("primary");
            download.SetOnClick(() =>
            {
                if (index < m_catalog.Samples.Count)
                {
                    ShowDownloadDialog(m_catalog.Samples[index]);
                }
            });
            actions.AddChild(download);
            if (InProjects(sample))
            {
                actions.AddChild(Text("In your projects", "manager-sample-have"));
            }

            body.AddChild(actions);
        }

        card.AddChild(body);
        m_sampleCards.Add(entry);
        return card;
    }

    /// At the GUI's next drain (the clicked button is in what a rebuild takes away), the projects
    /// probed again (`probe`) or only laid out again; at once in no GUI.
    private void Later(bool probe)
    {
        MutationQueue? queue = m_content?.MutationQueue;
        if (queue == null)
        {
            if (probe)
            {
                Rebuild();
            }
            else
            {
                Populate();
            }

            return;
        }

        queue.Enqueue(() =>
        {
            if (probe)
            {
                Rebuild();
            }
            else
            {
                Populate();
            }
        });
    }

    private void ShowStatus(string text, bool problem)
    {
        m_status = text;
        m_problem = problem;
        Label? status = Find<Label>("manager-status");
        if (status == null)
        {
            return;
        }

        // Nothing to say: how to open a project, while there are some; the Samples tab says nothing
        // until something happens (its intro already names the engine the samples are for).
        bool idle = text.Length == 0;
        if (!idle)
        {
            status.Text = text;
        }
        else if ((m_tab == ManagerTab.Projects) && (m_shown.Count > 0))
        {
            status.Text = "Double-click a project or press Enter to open it.";
        }
        else
        {
            status.Text = string.Empty;
        }

        SetClass(status, "warning", problem && !idle);
    }

    private Probe? ProbeOf(string path)
    {
        foreach (Probe probe in m_probes)
        {
            if (probe.Path == path)
            {
                return probe;
            }
        }

        return null;
    }

    /// The listed name of the project at `path`, else its folder's name.
    private string NameOf(string path)
    {
        RecentProjectEntry? entry = m_services.Controller?.Entries.Find(path);
        return (entry != null) ? entry.Name : new string(CorePath.Filename(path));
    }

    /// Lays the page out from the last probe: the tab, the welcome or the lists in their order, the
    /// counts, the focus ring.
    private void Populate()
    {
        if ((m_content == null) || (m_services.Controller == null))
        {
            return;
        }

        Button? projects = Find<Button>("manager-tab-projects");
        if (projects != null)
        {
            projects.Checked = m_tab == ManagerTab.Projects;
        }

        Button? samplesTab = Find<Button>("manager-tab-samples");
        if (samplesTab != null)
        {
            samplesTab.Checked = m_tab == ManagerTab.Samples;
        }

        Button? editorsTab = Find<Button>("manager-tab-editors");
        if (editorsTab != null)
        {
            editorsTab.Checked = m_tab == ManagerTab.Editors;
            editorsTab.Displayed = m_editorsPage != null;
        }

        Button? setupTab = Find<Button>("manager-tab-setup");
        if (setupTab != null)
        {
            setupTab.Checked = m_tab == ManagerTab.Setup;
            setupTab.Displayed = m_setupPage != null;
        }

        bool welcome = IsWelcome;
        Node? projectsPage = Find<Node>("manager-projects-page");
        if (projectsPage != null)
        {
            projectsPage.Displayed = (m_tab == ManagerTab.Projects) && !welcome;
        }

        Node? samplesPage = Find<Node>("manager-samples-page");
        if (samplesPage != null)
        {
            samplesPage.Displayed = m_tab == ManagerTab.Samples;
        }

        Node? editorsPage = Find<Node>("manager-editors-page");
        if (editorsPage != null)
        {
            editorsPage.Displayed = m_tab == ManagerTab.Editors;
        }

        Node? setupPage = Find<Node>("manager-setup-page");
        if (setupPage != null)
        {
            setupPage.Displayed = m_tab == ManagerTab.Setup;
        }

        if (m_tab == ManagerTab.Samples)
        {
            PopulateSamples();
        }
        else if (m_tab == ManagerTab.Editors)
        {
            m_editorsPage?.Populate();
        }
        else if (m_tab == ManagerTab.Setup)
        {
            m_setupPage?.Populate();
        }

        Node? welcomePage = Find<Node>("manager-welcome");
        if (welcomePage != null)
        {
            welcomePage.Displayed = welcome;
        }

        Node? logo = Find<Node>("manager-logo");
        if (logo != null)
        {
            // The welcome shows it large.
            logo.Displayed = !welcome;
        }

        bool grid = m_services.Controller.GridView;
        Button? asList = Find<Button>("manager-list");
        if (asList != null)
        {
            asList.Checked = !grid;
        }

        Button? asGrid = Find<Button>("manager-grid");
        if (asGrid != null)
        {
            asGrid.Checked = grid;
        }

        Node? list = Find<Node>("manager-projects");
        Node? missingList = Find<Node>("manager-missing-list");

        // The pictures they showed go before their images.
        Clear(list);
        Clear(missingList);
        m_pictures.Clear();
        m_shown.Clear();
        m_rows.Clear();
        SetClass(list, "grid", grid);

        long now = WallClock.UnixTime;
        long offset = WallClock.GetLocalTimeOffset(now);
        List<RecentProjectEntry> arranged = [];
        RecentProjects.Arrange(m_services.Controller.Entries, m_query,
            m_services.Controller.SortByName, arranged);
        int present = 0;
        foreach (Probe probe in m_probes)
        {
            if (probe.Found)
            {
                present++;
            }
        }

        // Each project's version against the editor it opens in, the editors read once; with no
        // editors given (the manager alone, in its tests), against this engine.
        List<ListedEditor>? listed = null;
        if (m_services.Editors != null)
        {
            listed = [];
            if (!m_services.Editors.Registry.ReadListed(listed))
            {
                listed.Clear();
            }
        }

        List<RecentProjectEntry> missing = [];
        foreach (RecentProjectEntry entry in arranged)
        {
            Probe? probe = ProbeOf(entry.Path);
            if ((probe == null) || !probe.Found)
            {
                missing.Add(entry);
                continue;
            }

            StringBuilder opened = new StringBuilder();
            StringBuilder openedAt = new StringBuilder();
            RecentProjects.DescribeLastOpened(entry.LastOpened, now, offset, opened);
            RecentProjects.DescribeTime(entry.LastOpened, offset, openedAt);
            Card card = new Card
            {
                Path = entry.Path,
                Name = (probe.Name.Length == 0) ? entry.Name : probe.Name,
                EngineVersion = probe.EngineVersion,
                Relation = (listed != null)
                    ? EditorRegistry.RelationFrom(listed, probe.EngineVersion)
                    : ProjectRegistry.CompareProjectEngineVersion(probe.EngineVersion),
                Opened = opened.ToString(),
                OpenedAt = openedAt.ToString(),
                Favourite = entry.Favourite,
            };
            list?.AddChild(grid ? Tile(card) : Row(card));
            AddShown(card.Path, false);
        }

        int matched = m_shown.Count;
        foreach (RecentProjectEntry entry in missing)
        {
            missingList?.AddChild(MissingRow(entry));
            AddShown(entry.Path, true);
        }

        Label? count = Find<Label>("manager-count");
        if (count != null)
        {
            count.Text = (matched == present)
                ? string.Create(CultureInfo.InvariantCulture,
                    $"{present} project{((present == 1) ? string.Empty : "s")}")
                : string.Create(CultureInfo.InvariantCulture, $"{matched} of {present}");
        }

        Label? noMatch = Find<Label>("manager-no-match");
        if (noMatch != null)
        {
            noMatch.Displayed = (m_query.Length > 0) && (matched == 0);
            noMatch.Text = string.Create(CultureInfo.InvariantCulture,
                $"No project matches \"{m_query}\". Search looks at names and folders.");
        }

        Node? section = Find<Node>("manager-missing");
        if (section != null)
        {
            section.Displayed = missing.Count > 0;
        }

        Label? missingCount = Find<Label>("manager-missing-count");
        if (missingCount != null)
        {
            // Right for any count.
            missingCount.Text = string.Create(CultureInfo.InvariantCulture,
                $"{missing.Count} · not found at the last known location");
        }

        Node? keys = Find<Node>("manager-keys");
        if (keys != null)
        {
            keys.Displayed = (m_tab == ManagerTab.Projects) && !welcome;
        }

        // The ring stays on its project when that is still shown, else on the same place.
        int focus = System.Math.Min(m_focus, (m_shown.Count == 0) ? 0 : (m_shown.Count - 1));
        for (int i = 0; i < m_shown.Count; i++)
        {
            if (m_shown[i].Path == m_focusPath)
            {
                focus = i;
            }
        }

        SetFocusIndex(focus);
        ShowStatus(m_status, m_problem);

        // A rebuild removed the focused button: the list takes the keys again.
        EventDispatcher? dispatcher = m_content.EventDispatcher;
        if ((dispatcher != null) && (dispatcher.FocusNode == null))
        {
            Shown();
        }
    }

    private void AddShown(string path, bool missing) =>
        m_shown.Add(new Listed
        {
            Path = path,
            Missing = missing,
        });

    private void SetFocusIndex(int index)
    {
        m_focus = index;
        m_focusPath = (index < m_shown.Count) ? m_shown[index].Path : string.Empty;
        for (int i = 0; i < m_rows.Count; i++)
        {
            SetClass(m_rows[i], "focused", i == index);
        }

        if (index < m_rows.Count)
        {
            Node? scroll = Find<Node>("manager-scroll");
            if ((scroll != null) && IsInTree(m_rows[index], scroll))
            {
                scroll.ScrollIntoView(m_rows[index]);
            }
        }
    }

    private void Open(string path) => m_services.Open?.Invoke(path);

    private void BrowseAndOpen()
    {
        if (m_services.Dialogs == null)
        {
            return;
        }

        m_services.Dialogs.ShowOpenFolder(paths =>
        {
            if (paths.Length == 0)
            {
                // Cancelled.
                return;
            }

            ProjectSettings probed = new ProjectSettings();
            if (ProjectRegistry.ProbeProject(paths[0], probed).IsError)
            {
                SetStatus("Not a project (no Project.xml there). New Project makes one.");
                return;
            }

            Open(paths[0]);
        }, string.Empty, false, 0);
    }

    /// Locate...: asks for the folder a missing project is in now.
    private void BrowseAndLocate(string from)
    {
        if (m_services.Dialogs == null)
        {
            return;
        }

        m_services.Dialogs.ShowOpenFolder(paths =>
        {
            if (paths.Length > 0)
            {
                // None: cancelled.
                _ = Locate(from, paths[0]);
            }
        }, string.Empty, false, 0);
    }

    /// The menu of the project at `path`, under `anchor`.
    private void ShowMenu(string path, Node anchor)
    {
        if ((m_menu != null) && m_menu.IsOpen)
        {
            m_menu.Close();
        }

        m_menu = new Menu();
        List<string> items = [];
        MenuItemsFor(path, items);
        foreach (string item in items)
        {
            if (item == "Remove from List")
            {
                m_menu.AddSeparator();
            }

            string which = item;
            _ = m_menu.AddItem(item, () => Run(path, which));
        }

        m_menu.OpenBelow(anchor, anchor);
    }

    /// The "more" button: the project's menu.
    private Button MoreButton(string path)
    {
        Button more = new Button
        {
            Icon = "Editor/Icons/more.svg",
            Tooltip = "More",
        };
        more.AddClass("slot-button");
        more.SetOnClick(() => ShowMenu(path, more));
        return more;
    }

    /// The pin: on, it unpins; off, it pins to the top.
    private Button StarButton(Card card)
    {
        Button star = new Button
        {
            Icon = card.Favourite ? "Editor/Icons/star-filled.svg" : "Editor/Icons/star.svg",
            Tooltip = card.Favourite ? "Unpin" : "Pin to the top",
        };
        star.AddClass("manager-star");
        if (card.Favourite)
        {
            star.AddClass("on");
        }

        string path = card.Path;
        bool pin = !card.Favourite;
        star.SetOnClick(() => SetFavourite(path, pin));
        return star;
    }

    /// A click on `button` opens the project at `path`.
    private void OnClickOpens(Button button, string path) => button.SetOnClick(() => Open(path));

    /// A project's row or tile: a press puts the ring on it, a double-click opens it, its context
    /// menu is the project's.
    private void Listen(Node node, int index, string path)
    {
        _ = node.AddEventListener(EventType.MouseClick, e =>
        {
            MouseEvent click = (MouseEvent)e;
            if (index < m_rows.Count)
            {
                SetFocusIndex(index);
            }

            if ((click.ClickCount == 2) && !e.Handled)
            {
                Open(path);
            }
        });
        _ = node.AddEventListener(EventType.ContextMenu, e =>
        {
            ShowMenu(path, node);
            e.Handled = true;
        });
    }

    /// A row: the picture, the name (with a badge when its engine is not this one's) over the
    /// folder, when it was opened, the engine, the pin, Open, the menu.
    private Panel Row(Card card)
    {
        Panel row = new Panel();
        row.AddClass("manager-row");
        string version = VersionClass(card.Relation);
        if (version.Length > 0)
        {
            row.AddClass(version);
        }

        row.AddChild(ProjectPicture.Make(card.Path, card.Name, "manager-row-picture",
            m_pictures));
        Panel text = new Panel();
        text.AddClass("manager-text");
        Panel title = new Panel();
        title.AddClass("manager-title");
        title.AddChild(Text(card.Name, "manager-name"));
        if (card.Relation == EngineVersionRelation.ProjectNewer)
        {
            title.AddChild(Text("Made with a newer engine", "badge warning"));
        }
        else if (version.Length > 0)
        {
            title.AddChild(Text("Upgrades when opened", "badge info"));
        }

        text.AddChild(title);
        StringBuilder shortened = new StringBuilder();
        RecentProjects.ShortenHomePath(card.Path, m_home, shortened);
        Label path = Text(shortened.ToString(), "manager-path");
        path.Tooltip = card.Path;
        text.AddChild(path);
        row.AddChild(text);
        Label opened = Text(card.Opened, "manager-opened");
        opened.Tooltip = card.OpenedAt;
        row.AddChild(opened);
        Label stamp = Text(VersionText(card), "manager-version");
        if (version.Length > 0)
        {
            stamp.AddClass(version);
        }

        row.AddChild(stamp);
        row.AddChild(StarButton(card));
        Button open = new Button
        {
            Text = "Open",
        };
        OnClickOpens(open, card.Path);
        row.AddChild(open);
        row.AddChild(MoreButton(card.Path));
        Listen(row, m_rows.Count, card.Path);
        m_rows.Add(row);
        return row;
    }

    /// A tile: the picture (a click opens it), then the name over when it was opened and the engine,
    /// with the pin and the menu.
    private Panel Tile(Card card)
    {
        Panel tile = new Panel();
        tile.AddClass("manager-tile");
        string version = VersionClass(card.Relation);

        // The picture opens it: a flat button holding it.
        Button picture = new Button
        {
            Tooltip = card.Path,
        };
        picture.AddClass("manager-tile-open");
        picture.AddChild(ProjectPicture.Make(card.Path, card.Name, "manager-tile-picture",
            m_pictures));
        OnClickOpens(picture, card.Path);
        tile.AddChild(picture);
        Panel foot = new Panel();
        foot.AddClass("manager-tile-foot");
        Panel text = new Panel();
        text.AddClass("manager-text");
        text.AddChild(Text(card.Name, "manager-name"));
        Panel meta = new Panel();
        meta.AddClass("manager-tile-meta");
        if (card.Opened.Length > 0)
        {
            Label opened = Text(card.Opened, "manager-tile-opened");
            opened.Tooltip = card.OpenedAt;
            meta.AddChild(opened);
            meta.AddChild(Text("·", "manager-tile-dot"));
        }

        Label stamp = Text(VersionText(card), "manager-tile-version");
        if (version.Length > 0)
        {
            stamp.AddClass(version);
            stamp.Tooltip = (card.Relation == EngineVersionRelation.ProjectNewer)
                ? "Made with a newer engine"
                : "Upgrades when opened";
        }

        meta.AddChild(stamp);
        text.AddChild(meta);
        foot.AddChild(text);
        foot.AddChild(StarButton(card));
        foot.AddChild(MoreButton(card.Path));
        tile.AddChild(foot);
        Listen(tile, m_rows.Count, card.Path);
        m_rows.Add(tile);
        return tile;
    }

    /// A missing project: its folder marked broken, its name and old folder, Locate... and Remove
    /// from list.
    private Panel MissingRow(RecentProjectEntry entry)
    {
        Panel row = new Panel();
        row.AddClass("manager-row");
        row.AddClass("missing");
        Panel icon = new Panel();
        icon.AddClass("manager-missing-icon");
        icon.AddChild(new GUI.Image
        {
            Source = "Editor/Icons/folder-missing.svg",
        });
        row.AddChild(icon);
        Panel text = new Panel();
        text.AddClass("manager-text");
        text.AddChild(Text(entry.Name, "manager-name"));
        StringBuilder shortened = new StringBuilder();
        RecentProjects.ShortenHomePath(entry.Path, m_home, shortened);
        Label path = Text(shortened.ToString(), "manager-path");
        path.Tooltip = entry.Path;
        text.AddChild(path);
        row.AddChild(text);
        Button locate = new Button
        {
            Text = "Locate...",
            Tooltip = "Choose the folder the project is in now",
        };
        string locatePath = entry.Path;
        locate.SetOnClick(() => BrowseAndLocate(locatePath));
        row.AddChild(locate);
        Button remove = new Button
        {
            Text = "Remove from list",
        };
        remove.AddClass("ghost");
        string removePath = entry.Path;
        remove.SetOnClick(() => Run(removePath, "Remove from List"));
        row.AddChild(remove);

        // Its place in the ring's walk.
        int index = m_shown.Count;
        _ = row.AddEventListener(EventType.MouseClick, e => SetFocusIndex(index));
        m_rows.Add(row);
        return row;
    }

    /// A listed project as the last probe found it.
    private sealed class Probe
    {
        public string Path = string.Empty;

        /// From its manifest, when found.
        public string Name = string.Empty;

        public string EngineVersion = string.Empty;

        public bool Found;
    }

    /// A project on the page, in the order the focus ring walks: the projects, then the missing.
    private sealed class Listed
    {
        public string Path = string.Empty;

        public bool Missing;
    }

    /// What a row or a tile shows.
    private sealed class Card
    {
        public string Path = string.Empty;

        public string Name = string.Empty;

        public string EngineVersion = string.Empty;

        /// "2 hours ago".
        public string Opened = string.Empty;

        /// Its exact time, for the tooltip.
        public string OpenedAt = string.Empty;

        public EngineVersionRelation Relation = EngineVersionRelation.Same;

        public bool Favourite;
    }

    /// A sample's download, with the sample it is of.
    private sealed class SampleFetch
    {
        public SampleFetch(ReleaseDownload download)
        {
            Download = download;
        }

        public SampleInfo Sample { get; } = new SampleInfo();

        /// Cancelled, it deletes what it wrote.
        public ReleaseDownload Download { get; }
    }

    /// A sample's card on the Samples tab, while it shows.
    private sealed class SampleCard
    {
        public string Folder = string.Empty;

        /// While it downloads; the tree's.
        public ProgressBar? Bar;

        public Label? Stage;
    }
}
