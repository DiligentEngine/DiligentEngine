using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.Project;
using Diligent.Http;
using Diligent.Http.Client;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App;

/// How a listed editor came to be listed, which says what Remove does with it.
public enum EditorKind
{
    /// The launcher installed it into its own folder: Remove deletes the folder.
    Installed,

    /// A folder the user listed (an editor unpacked by hand): Remove only unlists it.
    Folder,

    /// A source checkout (no editor.json): Remove only unlists it.
    Checkout,
}

/// An editor the registry lists, as the Editors page shows it.
public sealed class InstalledEditor
{
    /// Its root, absolute.
    public string Root = string.Empty;

    /// What it says of itself; null when it is missing (its folder gone, or no longer an editor).
    public EditorInfo? Info;

    public EditorKind Kind;

    /// The projects of the recent list that open with it (EditorRegistry.Pick for their stamp), by
    /// name, and their folders in the same order.
    public List<string> Projects { get; } = [];

    public List<string> ProjectPaths { get; } = [];

    public bool Missing => Info == null;

    /// How the page names it: "Editor 0.2.0-beta", or its folder's name when it is missing.
    public string Name =>
        (Info != null)
            ? "Editor " + Info.Display
            : new string(CorePath.Filename(Root));

    /// The word for `kind`, as the page says it.
    public static string KindName(EditorKind kind) => kind switch
    {
        EditorKind.Installed => "installed",
        EditorKind.Folder => "folder",
        _ => "checkout",
    };
}

/// What an EditorManager works over; an empty folder is the user's own (ResolveUserPaths).
public sealed class EditorManagerConfig
{
    /// The client releases are fetched with, made on first use; null: none, and nothing is
    /// fetched.
    public Func<IHttpClient?>? Http;

    /// Where the list of releases is read; empty: GitHub's list of the engine repository's.
    public string ReleasesUrl = string.Empty;

    /// Where the file (tag, file) of a release is fetched from, given the URL the releases list
    /// published for it (empty when it gave none); null: that URL, else the release's download URL.
    public Func<string, string, string, string>? AssetUrl;

    /// Where editors are installed, each in a folder named for its display
    /// (EditorRegistry.ManagedDirectory).
    public string EditorsDirectory = string.Empty;

    public void ResolveUserPaths()
    {
        if (EditorsDirectory.Length == 0)
        {
            EditorsDirectory = EditorRegistry.ManagedDirectory();
        }
    }
}

/// The editors side by side, for the launcher's Editors page:
/// - the editors the registry lists (ReadInstalled), each with how it was listed and the projects
///   that open with it;
/// - the editors the releases offer for this platform (FetchAvailable: the releases list, then
///   each release's index), fetched when asked, never on a timer, the last answer kept;
/// - Install, the editor's zip downloaded, checked against the index's SHA-256 and unpacked with
///   its files' modes into the managed folder, then listed; a failed, refused or cancelled install
///   keeps nothing;
/// - Add Folder (a checkout, or an editor unpacked by hand) and Remove (an installed editor's
///   folder deleted, any other only unlisted).
/// Downloads run inside the HTTP client's Pump, which the caller drives; Tick settles the ones that
/// ended. What it has to say goes to Message, counted by MessageSerial; a change the page shows
/// counts ChangeSerial.
public sealed class EditorManager : IDisposable
{
    private readonly EditorManagerConfig m_config;

    /// BORROWED, both.
    private readonly EditorRegistry m_registry;

    private readonly ProjectManagerController? m_projects;

    private readonly List<InstalledEditor> m_installed = [];

    private readonly List<AvailableEditor> m_available = [];

    private readonly List<EngineRelease> m_releases = [];

    private readonly List<ulong> m_indexRequests = [];

    /// Each holds its download's callbacks.
    private readonly List<EditorInstall> m_installs = [];

    /// BORROWED, made on first use through the config.
    private IHttpClient? m_client;

    private ulong m_listRequest;

    private int m_pendingIndexes;

    /// `config`'s empty folder becomes the user's; `registry` and `projects` (the recent list, for
    /// the projects that open with each editor; null: none) are borrowed.
    public EditorManager(EditorManagerConfig config, EditorRegistry registry,
        ProjectManagerController? projects)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(registry);
        m_config = config;
        m_config.ResolveUserPaths();
        m_registry = registry;
        m_projects = projects;
    }

    /// Where a list stands.
    public enum ListState
    {
        NotFetched,
        Fetching,
        Loaded,

        /// The releases were not reached, or answered with nothing readable: AvailableError says
        /// why.
        Failed,
    }

    /// The listed editors as ReadInstalled last read them, in the list's order.
    public List<InstalledEditor> Installed => m_installed;

    /// The editors the releases offer, newest first, as FetchAvailable last found them.
    public List<AvailableEditor> Available => m_available;

    public ListState AvailableState { get; private set; } = ListState.NotFetched;

    public string AvailableError { get; private set; } = string.Empty;

    public string EditorsDirectory => m_config.EditorsDirectory;

    public EditorRegistry Registry => m_registry;

    /// What it said last, whether that is a problem, and how many times it has spoken.
    public string Message { get; private set; } = string.Empty;

    public bool MessageIsProblem { get; private set; }

    public int MessageSerial { get; private set; }

    /// Counts each change of what the page shows.
    public int ChangeSerial { get; private set; }

    /// The listed editor at `root`, as ReadInstalled last read it; null when none is.
    public InstalledEditor? Find(string root)
    {
        string key = ProjectRegistry.RegistryKeyOf(EditorInfo.Absolute(root));
        foreach (InstalledEditor editor in m_installed)
        {
            if (ProjectRegistry.RegistryKeyOf(editor.Root) == key)
            {
                return editor;
            }
        }

        return null;
    }

    /// The registry read again into Installed: each editor with how it was listed and the
    /// projects that open with it.
    public void ReadInstalled()
    {
        m_installed.Clear();
        ChangeSerial++;
        List<ListedEditor> listed = [];
        if (!m_registry.ReadListed(listed))
        {
            Say(string.Create(CultureInfo.InvariantCulture,
                $"The list of editors, {m_registry.Path}, does not read: it is left as it is."),
                true);
            return;
        }

        foreach (ListedEditor entry in listed)
        {
            InstalledEditor editor = new InstalledEditor
            {
                Root = entry.Root,
                Info = entry.Info,
            };
            if ((editor.Info != null) && editor.Info.IsCheckout)
            {
                editor.Kind = EditorKind.Checkout;
            }
            else
            {
                editor.Kind = (entry.Managed
                    && CorePath.IsInside(editor.Root, m_config.EditorsDirectory))
                    ? EditorKind.Installed
                    : EditorKind.Folder;
            }

            m_installed.Add(editor);
        }

        FindProjects(listed);
    }

    /// Whether an editor of `editor`'s display and platform is listed (installed, or an unpacked
    /// one listed as a folder).
    public bool IsInstalled(AvailableEditor editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        foreach (InstalledEditor installed in m_installed)
        {
            if ((installed.Info != null) && !installed.Info.IsCheckout
                && (installed.Info.Display == editor.Display)
                && (installed.Info.Platform == editor.Platform))
            {
                return true;
            }
        }

        return false;
    }

    /// The editor at `folder` (a checkout, or an editor unpacked by hand) listed, as it was
    /// listed already when it is. False, with why in `why`, when it is no editor.
    public bool AddFolder(string folder, out string why)
    {
        why = string.Empty;
        string root = EditorInfo.Absolute(folder);
        EditorInfo info = new EditorInfo();
        if (EditorInfo.Read(root, info).IsError)
        {
            why = string.Create(CultureInfo.InvariantCulture,
                $"{root} is not an editor: an editor's folder holds {EditorInfo.InfoFile} beside the editor, or is a checkout of the engine.");
            return false;
        }

        InstalledEditor? listed = Find(root);
        Diligent.Core.Result registered = m_registry.Register(root,
            (listed != null) && (listed.Kind == EditorKind.Installed));
        if (registered.IsError)
        {
            why = string.Create(CultureInfo.InvariantCulture,
                $"The editor could not be listed in {m_registry.Path} ({registered.Error}).");
            return false;
        }

        Say(string.Create(CultureInfo.InvariantCulture,
            $"Editor {info.Display} at {root} is listed."), false);
        ReadInstalled();
        return true;
    }

    /// What Remove asks before it removes the editor at `root`: what happens to its folder, and
    /// the projects that open with it by name. False when it is not listed.
    public bool RemovalQuestion(string root, out string title, out string body)
    {
        title = string.Empty;
        body = string.Empty;
        InstalledEditor? editor = Find(root);
        if (editor == null)
        {
            return false;
        }

        title = string.Create(CultureInfo.InvariantCulture, $"Remove {editor.Name}?");
        StringBuilder text = new StringBuilder();
        _ = (editor.Kind == EditorKind.Installed)
            ? text.Append(CultureInfo.InvariantCulture, $"Its folder, {editor.Root}, is deleted.")
            : text.Append(CultureInfo.InvariantCulture,
                $"{editor.Root} is taken off the list; its files are not touched.");
        if (editor.Projects.Count == 0)
        {
            _ = text.Append(" No project you have listed opens with it.");
        }
        else
        {
            bool one = editor.Projects.Count == 1;
            _ = text.Append(one ? " This project opens with it: " : " These projects open with it: ");
            _ = text.AppendJoin(", ", editor.Projects);
            _ = text.Append(one
                ? ". It will open with another editor of its version, or ask for one."
                : ". They will open with another editor of their version, or ask for one.");
        }

        body = text.ToString();
        return true;
    }

    /// Removes the listed editor at `root`: an installed one's folder deleted, any other only
    /// unlisted. False, with why in `why`, when it is not listed, it is being installed, or its
    /// folder cannot be deleted (it then stays listed).
    public bool Remove(string root, out string why)
    {
        why = string.Empty;
        ReadInstalled();
        InstalledEditor? editor = Find(root);
        if (editor == null)
        {
            why = "That editor is not listed.";
            return false;
        }

        string name = editor.Name;
        string folder = editor.Root;
        foreach (EditorInstall install in m_installs)
        {
            if (ProjectRegistry.RegistryKeyOf(install.Download.Target)
                == ProjectRegistry.RegistryKeyOf(folder))
            {
                why = string.Create(CultureInfo.InvariantCulture,
                    $"{name} is being installed: cancel it instead.");
                return false;
            }
        }

        bool installed = editor.Kind == EditorKind.Installed;
        if (installed)
        {
            _ = FileSystem.RemoveDirectoryRecursive(folder);
            if (FileSystem.DirectoryExists(folder))
            {
                why = string.Create(CultureInfo.InvariantCulture,
                    $"{name}'s folder, {folder}, could not be deleted (is a file in it open?): it stays listed.");
                return false;
            }
        }

        Diligent.Core.Result<bool> unlisted = m_registry.Unregister(folder);
        if (unlisted.IsError)
        {
            why = string.Create(CultureInfo.InvariantCulture,
                $"{name} could not be taken off the list in {m_registry.Path} ({unlisted.Error}).");
            ReadInstalled();
            return false;
        }

        Say(installed
            ? string.Create(CultureInfo.InvariantCulture,
                $"{name} was removed, and its folder deleted.")
            : string.Create(CultureInfo.InvariantCulture,
                $"{name} was taken off the list; its files are untouched."), false);
        ReadInstalled();
        return true;
    }

    /// The releases list fetched, then each release's index for this platform: Available once all
    /// have answered (a release whose index does not read is passed by, and logged).
    public void FetchAvailable()
    {
        IHttpClient? client = Client();
        CancelFetches();
        m_available.Clear();
        m_releases.Clear();
        AvailableError = string.Empty;
        ChangeSerial++;
        if (client == null)
        {
            AvailableState = ListState.Failed;
            AvailableError = "this launcher has no network client";
            return;
        }

        AvailableState = ListState.Fetching;
        string url = (m_config.ReleasesUrl.Length > 0)
            ? m_config.ReleasesUrl
            : EditorReleases.DefaultReleasesUrl;
        HttpClientRequest request = HttpClientRequest.Get(url);
        request.Headers.Add(new HttpHeader("Accept", "application/vnd.github+json"));
        request.MaxResponseBytes = 8 * 1024 * 1024;
        m_listRequest = client.Send(request, OnReleases);
    }

    /// The download of editor `display`'s install under way; null for none.
    public ReleaseDownload? InstallOf(string display)
    {
        foreach (EditorInstall install in m_installs)
        {
            if (install.Editor.Display == display)
            {
                return install.Download;
            }
        }

        return null;
    }

    /// Installs `editor` into &lt;EditorsDirectory&gt;/&lt;display&gt;: its zip downloaded, checked and
    /// unpacked, then the editor read (it must say the index's version) and listed as installed.
    /// Tick settles it. False, with why in `why`, when it cannot start: no client, one under way
    /// already, or something at that folder already.
    public bool Install(AvailableEditor editor, out string why)
    {
        ArgumentNullException.ThrowIfNull(editor);
        why = string.Empty;
        IHttpClient? client = Client();
        if (client == null)
        {
            why = "This launcher has no network client.";
            return false;
        }

        if (InstallOf(editor.Display) != null)
        {
            why = string.Create(CultureInfo.InvariantCulture,
                $"Editor {editor.Display} is being installed already.");
            return false;
        }

        string target = CorePath.Join(m_config.EditorsDirectory, editor.Display);
        if (Occupied(target))
        {
            why = string.Create(CultureInfo.InvariantCulture,
                $"{target} is there already: remove it first, or list it with Add Folder.");
            return false;
        }

        if (!FileSystem.CreateDirectory(m_config.EditorsDirectory))
        {
            why = string.Create(CultureInfo.InvariantCulture,
                $"{m_config.EditorsDirectory} could not be made.");
            return false;
        }

        EditorInstall install = new EditorInstall(new ReleaseDownload(client, editor.ArchiveUrl,
            editor.Sha256, editor.Size, target));
        install.Editor.CopyFrom(editor);
        m_installs.Add(install);
        install.Download.Start();
        Say(string.Create(CultureInfo.InvariantCulture,
            $"Installing editor {editor.Display}..."), false);
        ChangeSerial++;
        return true;
    }

    /// Stops the install of editor `display`: nothing it wrote is kept (Tick says so).
    public void CancelInstall(string display) => InstallOf(display)?.Cancel();

    /// Once a frame, after the client's Pump: the installs that ended settled (listed, or why not
    /// said, with nothing kept).
    public void Tick()
    {
        for (int i = m_installs.Count - 1; i >= 0; i--)
        {
            EditorInstall install = m_installs[i];
            if (install.Download.State == ReleaseDownload.DownloadState.Downloading)
            {
                continue;
            }

            m_installs.RemoveAt(i);
            Settle(install);
        }
    }

    /// The requests that would answer into this are dropped; the downloads cancel, each deleting
    /// what it wrote.
    public void Dispose()
    {
        CancelFetches();
        foreach (EditorInstall install in m_installs)
        {
            install.Download.Cancel();
        }

        m_installs.Clear();
    }

    /// Whether `folder` holds anything: a file there, or a folder with something in it.
    private static bool Occupied(string folder)
    {
        if (FileSystem.FileExists(folder))
        {
            return true;
        }

        bool any = false;
        _ = FileSystem.DirectoryExists(folder)
            && FileSystem.ListDirectory(folder, (name, isDirectory) => any = true);
        return any;
    }

    private IHttpClient? Client()
    {
        if ((m_client == null) && (m_config.Http != null))
        {
            m_client = m_config.Http();
        }

        return m_client;
    }

    /// Where `file` of the release tagged `tag` is fetched from, `published` being the URL the
    /// releases list gave for it (empty: none).
    private string AssetUrl(string tag, string file, string published)
    {
        if (m_config.AssetUrl != null)
        {
            return m_config.AssetUrl(tag, file, published);
        }

        return (published.Length > 0) ? published : EditorReleases.DownloadUrl(tag, file);
    }

    private void Say(string text, bool problem)
    {
        Message = text;
        MessageIsProblem = problem;
        MessageSerial++;
        GlobalLogger.Log(problem ? LogLevel.Warning : LogLevel.Information, $"Editors: {text}");
    }

    /// The list's and the indexes' requests under way dropped.
    private void CancelFetches()
    {
        if (m_client == null)
        {
            return;
        }

        if (m_listRequest != 0)
        {
            m_client.Cancel(m_listRequest);
        }

        m_listRequest = 0;
        foreach (ulong id in m_indexRequests)
        {
            m_client.Cancel(id);
        }

        m_indexRequests.Clear();
        m_pendingIndexes = 0;
    }

    private void OnReleases(HttpClientResponse response)
    {
        m_listRequest = 0;
        ChangeSerial++;
        if (!response.Ok || (response.Status != 200))
        {
            AvailableState = ListState.Failed;
            AvailableError = response.Ok
                ? string.Create(CultureInfo.InvariantCulture,
                    $"the releases answered {response.Status}")
                : response.Error;
            return;
        }

        if (!EditorReleases.ParseReleases(response.BodyText, m_releases, out string error))
        {
            AvailableState = ListState.Failed;
            AvailableError = error;
            return;
        }

        string index = EditorReleases.IndexFile;
        for (int i = 0; i < m_releases.Count; i++)
        {
            ReleaseAsset? asset = m_releases[i].Find(index);
            if (asset == null)
            {
                // No editor for this platform in it.
                continue;
            }

            HttpClientRequest request =
                HttpClientRequest.Get(AssetUrl(m_releases[i].Tag, index, asset.Url));
            request.MaxResponseBytes = 1024 * 1024;
            int release = i;
            m_pendingIndexes++;
            m_indexRequests.Add(m_client!.Send(request, answer => OnIndex(release, answer)));
        }

        if (m_pendingIndexes == 0)
        {
            AvailableState = ListState.Loaded;
        }
    }

    private void OnIndex(int release, HttpClientResponse response)
    {
        m_pendingIndexes--;
        if (release < m_releases.Count)
        {
            string tag = m_releases[release].Tag;
            AvailableEditor editor = new AvailableEditor();
            string error = string.Empty;
            if (!response.Ok)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"it was not reached: {response.Error}");
            }
            else if (response.Status != 200)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"it answered {response.Status}");
            }
            else if (EditorReleases.ParseIndex(response.BodyText, editor, out error))
            {
                editor.Tag = tag;
                ReleaseAsset? archive = m_releases[release].Find(editor.Archive);
                editor.ArchiveUrl = AssetUrl(tag, editor.Archive, archive?.Url ?? string.Empty);
                m_available.Add(editor);
            }

            if (error.Length > 0)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Editors: release {tag}'s editor index is passed by: {error}");
            }
        }

        if (m_pendingIndexes > 0)
        {
            return;
        }

        m_indexRequests.Clear();
        m_available.Sort((a, b) =>
            EditorReleases.Newer(a, b) ? -1 : (EditorReleases.Newer(b, a) ? 1 : 0));
        AvailableState = ListState.Loaded;
        ChangeSerial++;
    }

    /// An editor's install that ended: checked and listed, or why not said, with nothing kept.
    private void Settle(EditorInstall install)
    {
        AvailableEditor editor = install.Editor;
        ReleaseDownload download = install.Download;
        string target = download.Target;
        if (download.State == ReleaseDownload.DownloadState.Done)
        {
            EditorInfo info = new EditorInfo();
            if (EditorInfo.Read(target, info).IsError || (info.Version != editor.Version))
            {
                _ = FileSystem.RemoveDirectoryRecursive(target);
                Say(string.Create(CultureInfo.InvariantCulture,
                    $"Editor {editor.Display}'s download holds no editor of that version: nothing was kept."),
                    true);
            }
            else
            {
                Diligent.Core.Result registered = m_registry.Register(target, true);
                if (registered.IsError)
                {
                    _ = FileSystem.RemoveDirectoryRecursive(target);
                    Say(string.Create(CultureInfo.InvariantCulture,
                        $"Editor {editor.Display} could not be listed in {m_registry.Path} ({registered.Error}): nothing was kept."),
                        true);
                }
                else
                {
                    Say(string.Create(CultureInfo.InvariantCulture,
                        $"Editor {editor.Display} is installed, in {target}."), false);
                }
            }
        }
        else if (download.State == ReleaseDownload.DownloadState.Failed)
        {
            Say(string.Create(CultureInfo.InvariantCulture,
                $"Editor {editor.Display} did not install: {download.Error}."), true);
        }
        else
        {
            Say(string.Create(CultureInfo.InvariantCulture,
                $"Editor {editor.Display}'s install was cancelled; nothing was kept."), false);
        }

        ReadInstalled();
    }

    /// The projects of the recent list that open with each listed editor: the one the registry
    /// gives the project's stamp (EditorRegistry.PickFrom over `listed`).
    private void FindProjects(List<ListedEditor> listed)
    {
        if (m_projects == null)
        {
            return;
        }

        foreach (RecentProjectEntry entry in m_projects.Entries.Entries)
        {
            EditorInfo? picked = EditorRegistry.PickFrom(listed, entry.EngineVersion);
            InstalledEditor? editor = (picked != null) ? Find(picked.Root) : null;
            if (editor != null)
            {
                editor.Projects.Add(entry.Name);
                editor.ProjectPaths.Add(entry.Path);
            }
        }
    }

    /// An editor's install under way.
    private sealed class EditorInstall
    {
        public EditorInstall(ReleaseDownload download)
        {
            Download = download;
        }

        public AvailableEditor Editor { get; } = new AvailableEditor();

        /// Cancelled, it deletes what it wrote.
        public ReleaseDownload Download { get; }
    }
}
