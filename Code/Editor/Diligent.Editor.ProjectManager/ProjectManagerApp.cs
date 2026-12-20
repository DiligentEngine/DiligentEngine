using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.GUI;
using Diligent.Http.Client;
using Diligent.Shell;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App;

/// What a ProjectManagerApp works over, and what its host does for it. The registry is borrowed;
/// the delegates are its own.
public sealed class ProjectManagerAppServices
{
    /// The program the manager's header names beside the engine's version.
    public string Program = "Editor";

    /// The user's recent projects: what the manager lists, and the open gate.
    public ProjectManagerController? Projects;

    /// The GUI root (dialogs over it, the deferred work through its queue); null with no
    /// interface, and the manager then never shows.
    public Func<SceneRoot?>? Root;

    /// The shell's dialogs; null: none.
    public Func<IDialogService?>? Dialogs;

    /// Shows a screen over the window; null takes it away.
    public System.Action<Node?>? ShowScreen;

    /// A markup by its path under the data root.
    public Func<string, Node?>? LoadMarkup;

    /// The recent list or its layout changed: its store is saved.
    public System.Action? StoreChanged;

    /// The Samples tab's client, made on first use and outliving the manager; null: none.
    public Func<IHttpClient?>? Http;

    /// Where a file of this release is fetched from; null: the release's own URL.
    public Func<string, string>? ReleaseFile;

    /// The script languages New Project offers.
    public List<ScriptLanguageChoice> Languages { get; } = [];

    /// The manager opens on its Samples tab.
    public bool OpenOnSamples;

    /// The editors the Editors tab shows, BORROWED; null: no Editors tab (the editor's own manager).
    public EditorManager? Editors;

    /// The checks the Setup tab shows, BORROWED; null: no Setup tab (the editor's own manager).
    public SetupChecks? Setup;

    /// Told each time the manager shows.
    public System.Action? Shown;

    /// Opens the project in the directory, stamping it with this engine when the flag says so (an
    /// older engine's project the user chose to open); false when it did not open. The host's: the
    /// editor opens it in its session, the launcher starts the project's editor.
    public Func<string, bool, bool>? Open;

    /// Makes a new project in the directory with the name and the script languages (their plugin
    /// ids), its location already made, and opens it; false when it could not be made.
    public Func<string, string, IReadOnlyList<string>, bool>? Create;
}

/// The project manager's behaviour, apart from what opens a project: the manager over the window
/// (made the first time, its list probed again after) and what its actions start. Opening a project
/// another engine saved asks first: a newer engine's Open Anyway; an older engine's Back Up and
/// Open, or Open Without Backup, either stamping the project with this engine at once. New Project
/// refuses a folder that holds a project, makes the project's location, and hands the rest to the
/// host; so does Open.
///
/// What a click asks for runs at the GUI's next drain, never inside the click (the screen it swaps
/// takes away the button that was clicked); at once with no GUI.
public sealed class ProjectManagerApp
{
    private readonly ProjectManagerAppServices m_services;

    private ProjectManagerView? m_view;

    /// The other engine's question, while it is the last one asked.
    private MessageBox? m_asking;

    public ProjectManagerApp(ProjectManagerAppServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        m_services = services;
    }

    /// The manager; null until it first shows.
    public ProjectManagerView? View => m_view;

    private SceneRoot? Root => m_services.Root?.Invoke();

    /// The manager over the whole window: made the first time, its projects probed again after, its
    /// status line cleared. Nothing with no interface.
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
                Program = m_services.Program,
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
                Editors = m_services.Editors,
                Setup = m_services.Setup,
            };
            services.Languages.AddRange(m_services.Languages);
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
        m_services.ShowScreen?.Invoke(m_view.Content);
        m_view.Shown();
        m_services.Shown?.Invoke();
    }

    /// Once a frame: the Samples tab's fetches and downloads, which go on while a project is open.
    public void Tick() => m_view?.Tick();

    /// Opens the project in `directory` from the manager: one saved by another engine version asks
    /// first (the controller decides and words it; a backup of its manifest is offered for an older
    /// one).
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

    /// New Project from the manager: a folder that holds a project already is refused; else its
    /// location is made when that is new, and the host makes the project there and opens it,
    /// enabling the script `languages` (their plugin ids).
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
        if ((m_services.Create == null) || !m_services.Create(directory, name, languages))
        {
            Enter();
            SetStatus("The project could not be made there (is the folder writable?).");
        }
    }

    /// The project opened by the host, as it is; on failure the manager again, saying so.
    public bool OpenProject(string directory) => OpenProject(directory, false);

    /// What the Beef's destructor did: an open question would answer into a gone part, so it goes
    /// unanswered.
    public void Detach()
    {
        if ((m_asking != null) && m_asking.IsOpen)
        {
            m_asking.Close();
        }
    }

    private bool OpenProject(string directory, bool restamp)
    {
        if ((m_services.Open != null) && m_services.Open(directory, restamp))
        {
            return true;
        }

        Enter();
        SetStatus(string.Create(CultureInfo.InvariantCulture,
            $"The project in {directory} did not open (see the log)."));
        return false;
    }

    private Node? LoadMarkup(string path) => m_services.LoadMarkup?.Invoke(path);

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

            _ = OpenProject(directory, restamp);
        });
    }
}
