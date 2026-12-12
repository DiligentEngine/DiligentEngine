using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.GUI;
using Diligent.Http.Client;
using Diligent.Runtime;
using Diligent.Shell;

using CorePath = Diligent.Core.IO.Path;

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

/// The project manager's part of the application: the manager over the window while no project is
/// open (made the first time, its list probed again after), and what its actions start. Opening a
/// project another engine saved asks first, as before: a newer engine's Open Anyway; an older
/// engine's Back Up and Open, or Open Without Backup, either stamping the project with this engine
/// at once. New Project makes the project in the folder chosen with the starter content, then opens
/// it. Close Project asks about the unsaved pages, then closes the project and shows the manager
/// again.
///
/// It is a part of its own, out of the application, as the session and the pages are, so a headless
/// test drives it over a GUI of its own. What a click asks for runs at the GUI's next drain, never
/// inside the click (the screen it swaps takes away the button that was clicked); at once with no
/// GUI.
public sealed class ProjectManagerMode
{
    private readonly ProjectManagerModeServices m_services;

    private ProjectManagerView? m_view;

    /// The other engine's question, while it is the last one asked.
    private MessageBox? m_asking;

    public ProjectManagerMode(ProjectManagerModeServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        m_services = services;
    }

    /// The manager; null until it first shows.
    public ProjectManagerView? View => m_view;

    private SceneRoot? Root => m_services.Root?.Invoke();

    /// The manager over the whole window: made the first time, its projects probed again after, its
    /// status line cleared. Nothing with no interface.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void Enter()
    {
        if (Root == null)
        {
            return;
        }

        if (m_view == null)
        {
            ProjectManagerServices services = new ProjectManagerServices
            {
                Controller = m_services.Projects,
                Dialogs = m_services.Dialogs?.Invoke(),
                Open = directory => Later(() => OpenFrom(directory)),
                Create = (directory, name, languages) =>
                {
                    List<string> chosen = [.. languages];
                    Later(() => CreateFrom(directory, name, chosen));
                },
                StoreChanged = () => m_services.StoreChanged?.Invoke(),
                LoadMarkup = LoadMarkup,
                Http = m_services.Http?.Invoke(),
            };
            EditorProject.LinkedScriptLanguages(PluginRegistry.Parts, services.Languages);
            if (m_services.ReleaseFile != null)
            {
                services.ReleaseFile = file => m_services.ReleaseFile(file);
            }

            m_view = new ProjectManagerView(services,
                LoadMarkup(ProjectManagerView.MarkupPath));
            if (m_services.OpenOnSamples)
            {
                m_view.ShowSamples(true);
            }
        }
        else
        {
            // Back from a project: probed again.
            m_view.Rebuild();
        }

        m_view.SetStatus(string.Empty);
        ShowScreen(m_view.Content);
        m_view.Shown();
        m_services.Shown?.Invoke();
    }

    /// Once a frame: the Samples tab's fetches and downloads, which go on while a project is open.
    public void Tick() => m_view?.Tick();

    /// Opens the project in `directory` from the manager: one saved by another engine version asks
    /// first (the controller decides and words it; a backup of its manifest is offered for an older
    /// one).
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void OpenFrom(string directory)
    {
        ProjectOpenDecision decision = new ProjectOpenDecision();
        ProjectManagerController.DecideOpen(directory, decision);
        if (decision.Gate == ProjectOpenGate.NotAProject)
        {
            SetStatus("Not a project (no Project.xml there).");
            return;
        }

        if (decision.Gate == ProjectOpenGate.OpenDirectly)
        {
            _ = OpenProject(directory);
            return;
        }

        SceneRoot? root = Root;
        if ((root == null) || ((m_asking != null) && m_asking.IsOpen))
        {
            return;
        }

        MessageBox question = new MessageBox();
        m_asking = question;
        question.Configure(decision.PromptTitle, decision.PromptBody, MessageBox.Buttons.Ok);
        question.ClearButtons();
        _ = question.AddButton("Cancel", "cancel", DialogRole.Cancel);
        if (decision.Gate == ProjectOpenGate.PromptNewerEngine)
        {
            _ = question.AddButton("Open Anyway", "open", DialogRole.Normal);
        }
        else
        {
            // An older engine's: its manifest backed up first, or not.
            _ = question.AddButton("Open Without Backup", "open", DialogRole.Normal);

            // "and", not "&": a button's & marks its access key.
            _ = question.AddButton("Back Up and Open", "backup", DialogRole.Primary);
        }

        ProjectOpenGate gate = decision.Gate;
        _ = question.AddEventListener(EventType.Changed,
            e => Answered(gate, question.ResultName, directory));
        question.OpenModal(root);
    }

    /// New Project from the manager: a folder that holds a project already is refused; else the
    /// project is made there (its location too, when that is new) with the starter content and
    /// opened, enabling the script `languages` (their plugin ids).
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void CreateFrom(string directory, string name, IReadOnlyList<string> languages)
    {
        ProjectSettings probed = new ProjectSettings();
        if (ProjectRegistry.ProbeProject(directory, probed).IsOk)
        {
            SetStatus("That folder is a project already: Open Folder opens it.");
            return;
        }

        // New Project's check said a location that does not exist yet is made: the project's own
        // folder's parent first (CreateDirectory makes the folders on the way).
        _ = FileSystem.CreateDirectory(new string(CorePath.Parent(directory)));
        EditorSessionOpenOptions options = new EditorSessionOpenOptions
        {
            Scaffold = true,
            ScaffoldName = name,
            ScaffoldLanguages = languages,
            Seed = true,
        };
        ShowScreen(null);
        if (!m_services.Session!.Open(directory, options))
        {
            Enter();
            SetStatus("The project could not be made there (is the folder writable?).");
        }
    }

    /// The frame back and the project open; on failure the manager again, saying so.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public bool OpenProject(string directory)
    {
        ShowScreen(null);
        if (m_services.Session!.Open(directory))
        {
            return true;
        }

        Enter();
        SetStatus(string.Create(CultureInfo.InvariantCulture,
            $"The project in {directory} did not open (see the log)."));
        return false;
    }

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

    /// What the Beef's destructor did: an open question would answer into a gone part, so it goes
    /// unanswered.
    public void Detach()
    {
        if ((m_asking != null) && m_asking.IsOpen)
        {
            m_asking.Close();
        }
    }

    private Node? LoadMarkup(string path) => m_services.LoadMarkup?.Invoke(path);

    private void ShowScreen(Node? screen) => m_services.ShowScreen?.Invoke(screen);

    private void SetStatus(string text) => m_view?.SetStatus(text);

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

    /// The other engine's question answered: Cancel (or a close) stays; the others open at the next
    /// drain, Back Up and Open backing the manifest up first (not opening when that fails). An older
    /// engine's project is stamped with this engine at once; a newer engine's keeps its stamp.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private void Answered(ProjectOpenGate gate, string answer, string directory)
    {
        if ((answer != "open") && (answer != "backup"))
        {
            return;
        }

        bool backup = answer == "backup";
        bool restamp = ProjectManagerController.RestampsOnOpen(gate);
        Later(() =>
        {
            if (backup && ProjectManagerController.BackupManifest(directory, out _).IsError)
            {
                SetStatus("The backup FAILED: not opening.");
                return;
            }

            if (OpenProject(directory) && restamp && (m_services.Session!.Project != null))
            {
                // Stamped with this engine at once.
                _ = m_services.Session.Project.SaveSettings();
            }
        });
    }
}
