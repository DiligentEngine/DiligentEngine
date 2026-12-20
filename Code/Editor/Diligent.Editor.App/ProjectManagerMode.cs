using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Http.Client;
using Diligent.Runtime;
using Diligent.Shell;

namespace Diligent.Editor.App;

/// What a ProjectManagerMode works over. The registry, the session and the pages are borrowed; the
/// delegates are its own.
public sealed class ProjectManagerModeServices
{
    /// The user's recent projects: what the manager lists, and the open gate.
    public ProjectManagerController? Projects;

    /// The project the editor has open: opened, made and closed here.
    public EditorSession? Session;

    /// The pages, asked about their unsaved changes before the project closes.
    public EditorPages? Pages;

    /// The window's GUI root (dialogs over it, the deferred work through its queue); null with no
    /// interface, and the manager then never shows.
    public Func<SceneRoot?>? Root;

    /// The shell's dialogs; null: none.
    public Func<IDialogService?>? Dialogs;

    /// Shows a screen over the window in place of the frame; null puts the frame back.
    public System.Action<Node?>? ShowScreen;

    /// A frame's markup by its path.
    public Func<string, Node?>? LoadMarkup;

    /// The recent list or its layout changed: the user's settings are saved.
    public System.Action? StoreChanged;

    /// The Samples tab's client, made on first use and outliving the manager; null: none.
    public Func<IHttpClient?>? Http;

    /// Where a file of this editor's release is fetched from; null: the release's own URL.
    public Func<string, string>? ReleaseFile;

    /// The manager opens on its Samples tab (a run pointed at release files is there to try it).
    public bool OpenOnSamples;

    /// Told each time the manager shows (the editor's MCP host serves it then).
    public System.Action? Shown;
}

/// The project manager's part of the application: the manager (ProjectManagerApp) over the window
/// while no project is open, opening and making projects through the editor's session. New Project
/// makes the project with the starter content, then opens it. Close Project asks about the unsaved
/// pages, then closes the project and shows the manager again.
///
/// It is a part of its own, out of the application, as the session and the pages are, so a headless
/// test drives it over a GUI of its own.
public sealed class ProjectManagerMode
{
    private readonly ProjectManagerModeServices m_services;

    /// Made on first use: its host's actions are the session's.
    private ProjectManagerApp? m_app;

    public ProjectManagerMode(ProjectManagerModeServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        m_services = services;
    }

    /// The manager; null until it first shows.
    public ProjectManagerView? View => m_app?.View;

    private SceneRoot? Root => m_services.Root?.Invoke();

    /// The manager over the whole window (ProjectManagerApp.Enter). Nothing with no interface.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void Enter() => App().Enter();

    /// Once a frame: the Samples tab's fetches and downloads, which go on while a project is open.
    public void Tick() => m_app?.Tick();

    /// Opens the project in `directory` from the manager, asking first about one another engine
    /// version saved (ProjectManagerApp.OpenFrom).
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void OpenFrom(string directory) => App().OpenFrom(directory);

    /// New Project from the manager (ProjectManagerApp.CreateFrom), made and opened by the session
    /// with the starter content, enabling the script `languages` (their plugin ids).
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void CreateFrom(string directory, string name, IReadOnlyList<string> languages) =>
        App().CreateFrom(directory, name, languages);

    /// The frame back and the project open; on failure the manager again, saying so.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public bool OpenProject(string directory) => App().OpenProject(directory);

    /// File > Close Project: the unsaved pages asked about, then the project closed and the manager
    /// shown. Nothing with no project open.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void CloseProject()
    {
        if (m_services.Session!.Project == null)
        {
            return;
        }

        _ = m_services.Pages!.ConfirmUnsavedThen("Save All and Close", "Close Without Saving",
            () => Later(() =>
            {
                m_services.Session.Close();
                Enter();
            }));
    }

    /// An open question goes unanswered (ProjectManagerApp.Detach).
    public void Detach() => m_app?.Detach();

    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private ProjectManagerApp App()
    {
        if (m_app != null)
        {
            return m_app;
        }

        ProjectManagerAppServices services = new ProjectManagerAppServices
        {
            Projects = m_services.Projects,
            Root = m_services.Root,
            Dialogs = m_services.Dialogs,
            ShowScreen = m_services.ShowScreen,
            LoadMarkup = m_services.LoadMarkup,
            StoreChanged = m_services.StoreChanged,
            Http = m_services.Http,
            ReleaseFile = m_services.ReleaseFile,
            OpenOnSamples = m_services.OpenOnSamples,
            Shown = m_services.Shown,
            Open = OpenInSession,
            Create = CreateInSession,
        };
        EditorProject.LinkedScriptLanguages(PluginRegistry.Parts, services.Languages);
        m_app = new ProjectManagerApp(services);
        return m_app;
    }

    /// The frame back and the project open in the session, stamped with this engine when asked.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private bool OpenInSession(string directory, bool restamp)
    {
        m_services.ShowScreen?.Invoke(null);
        if (!m_services.Session!.Open(directory))
        {
            return false;
        }

        if (restamp && (m_services.Session.Project != null))
        {
            // Stamped with this engine at once.
            _ = m_services.Session.Project.SaveSettings();
        }

        return true;
    }

    /// The frame back and the project made by the session with the starter content, then open.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private bool CreateInSession(string directory, string name, IReadOnlyList<string> languages)
    {
        EditorSessionOpenOptions options = new EditorSessionOpenOptions
        {
            Scaffold = true,
            ScaffoldName = name,
            ScaffoldLanguages = languages,
            Seed = true,
        };
        m_services.ShowScreen?.Invoke(null);
        return m_services.Session!.Open(directory, options);
    }

    /// `work` at the GUI's next drain; at once with no GUI.
    private void Later(System.Action work)
    {
        MutationQueue? queue = Root?.MutationQueue;
        if (queue == null)
        {
            work();
            return;
        }

        queue.Enqueue(work);
    }
}
