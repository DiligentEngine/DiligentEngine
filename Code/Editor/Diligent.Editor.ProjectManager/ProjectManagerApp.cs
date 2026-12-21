using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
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

    /// The manager opens on its Samples tab.
    public bool OpenOnSamples;

    /// The editors the Editors tab shows, BORROWED; null: no Editors tab (the editor's own manager).
    public EditorManager? Editors;

    /// The checks the Setup tab shows, BORROWED; null: no Setup tab (the editor's own manager).
    public SetupChecks? Setup;

    /// Told each time the manager shows.
    public System.Action? Shown;

    /// The editors this user has, BORROWED: a project opens in the one of its version. Null:
    /// nothing opens.
    public EditorRegistry? Registry;

    /// Opens the project in the directory in the editor given, which stamps it with its own
    /// engine as it opens when the flag says so (an older engine's project the user chose to move
    /// on); false when it did not open.
    public Func<string, EditorInfo, bool, bool>? Open;

    /// Opens the project the game template just made in the directory in the editor given, which
    /// fills it with the starter content as it opens; false when it does not start.
    public Func<string, EditorInfo, bool>? Create;
}

/// The project manager's behaviour, apart from what opens a project: the manager over the window
/// (made the first time, its list probed again after) and what its actions start. A project opens
/// in the editor of its version (EditorRegistry.PickFrom); with none of that version listed, it
/// asks whether to install one (the Editors tab) or to open the project in the newest listed,
/// which then asks as an editor of another version must: a newer engine's project Open Anyway; an
/// older one's Back Up and Open, or Open Without Backup, either stamping the project with that
/// editor's engine as it opens. New Project refuses a folder that holds a project, makes the
/// project from the game template of the editor chosen, and hands it to the host to open there.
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

    /// The question it is asking, while one is open; null otherwise.
    public MessageBox? Asking => ((m_asking != null) && m_asking.IsOpen) ? m_asking : null;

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
                Create = (directory, name, editorRoot) =>
                    Later(() => CreateFrom(directory, name, editorRoot)),
                StoreChanged = () => m_services.StoreChanged?.Invoke(),
                LoadMarkup = LoadMarkup,
                Http = m_services.Http?.Invoke(),
                Editors = m_services.Editors,
                Setup = m_services.Setup,
            };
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

    /// Opens the project in `directory` from the manager, in the editor of its version; with none
    /// listed, asks first (see the class).
    public void OpenFrom(string directory)
    {
        ProjectSettings probed = new ProjectSettings();
        if (ProjectRegistry.ProbeProject(directory, probed).IsError)
        {
            SetStatus("Not a project (no Project.xml there).");
            return;
        }

        List<ListedEditor> listed = [];
        if ((m_services.Registry == null) || !m_services.Registry.ReadListed(listed))
        {
            SetStatus("The list of editors does not read, so no editor can be picked.");
            return;
        }

        EditorInfo? editor = EditorRegistry.PickFrom(listed, probed.EngineVersion);
        if (editor != null)
        {
            _ = OpenProject(directory, editor, false);
            return;
        }

        EditorInfo? newest = EditorRegistry.NewestFrom(listed);
        if (newest == null)
        {
            SetStatus("No editor is listed: install one on the Editors tab.");
            m_view?.ShowEditors();
            return;
        }

        SceneRoot? root = Root;
        if ((root == null) || ((m_asking != null) && m_asking.IsOpen))
        {
            return;
        }

        string stamp = probed.EngineVersion;
        MessageBox question = new MessageBox();
        m_asking = question;
        string title = (stamp.Length == 0)
            ? "No engine version is named"
            : string.Create(CultureInfo.InvariantCulture, $"Engine {stamp} is not installed");
        string body = (stamp.Length == 0)
            ? string.Create(CultureInfo.InvariantCulture,
                $"This project names no engine version. Open it in {newest.Display}, the newest editor listed?")
            : string.Create(CultureInfo.InvariantCulture,
                $"No editor of engine {stamp} is listed. Install one on the Editors tab, or open the project in {newest.Display}, the newest listed.");
        question.Configure(title, body, MessageBox.Buttons.Ok);
        question.ClearButtons();
        _ = question.AddButton("Cancel", "cancel", DialogRole.Cancel);
        _ = question.AddButton("Show Editors", "editors", DialogRole.Normal);
        _ = question.AddButton(string.Create(CultureInfo.InvariantCulture,
            $"Open in {newest.Display}"), "open", DialogRole.Primary);
        _ = question.AddEventListener(EventType.Changed, e =>
        {
            string answer = question.ResultName;
            if (answer == "editors")
            {
                Later(() => m_view?.ShowEditors());
            }
            else if (answer == "open")
            {
                Later(() => OpenIn(directory, newest));
            }
        });
        question.OpenModal(root);
    }

    /// Opens the project in `directory` in `editor`, of another version than the project's: a
    /// newer engine's project, or an older one's, asks first (the controller decides and words it;
    /// a backup of its manifest is offered for an older one).
    public void OpenIn(string directory, EditorInfo editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ProjectOpenDecision decision = new ProjectOpenDecision();
        ProjectManagerController.DecideOpen(directory, decision, editor.Version);
        if (decision.Gate == ProjectOpenGate.NotAProject)
        {
            SetStatus("Not a project (no Project.xml there).");
            return;
        }

        if (decision.Gate == ProjectOpenGate.OpenDirectly)
        {
            _ = OpenProject(directory, editor, false);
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
            e => Answered(gate, question.ResultName, directory, editor));
        question.OpenModal(root);
    }

    /// New Project from the manager: a folder that holds a project already is refused; else the
    /// project is made there from the game template of the editor at `editorRoot` (empty, or not
    /// listed: the newest listed), its location made when that is new, and the host opens it in
    /// that editor. Each refusal is said on the status line.
    public void CreateFrom(string directory, string name, string editorRoot)
    {
        ArgumentNullException.ThrowIfNull(editorRoot);
        ProjectSettings probed = new ProjectSettings();
        if (ProjectRegistry.ProbeProject(directory, probed).IsOk)
        {
            SetStatus("That folder is a project already: Open Folder opens it.");
            return;
        }

        EditorInfo? editor = ChosenEditor(editorRoot);
        if (editor == null)
        {
            SetStatus("No editor is listed: install one on the Editors tab.");
            m_view?.ShowEditors();
            return;
        }

        // New Project's check said a location that does not exist yet is made: the project's own
        // folder's parent first (CreateDirectory makes the folders on the way).
        _ = FileSystem.CreateDirectory(new string(CorePath.Parent(directory)));
        Result made = ProjectTemplate.Apply(ProjectTemplate.GameTemplateIn(editor.Root), directory,
            name, editor.Version, editor.PackageVersion);
        if (made.IsError)
        {
            SetStatus(made.Error switch
            {
                ErrorCode.NotFound => string.Create(CultureInfo.InvariantCulture,
                    $"Editor {editor.Display} carries no game template ({ProjectTemplate.GameTemplate})."),
                ErrorCode.AlreadyExists =>
                    "The folder holds files of the same names as the template's: nothing was made.",
                _ => "The project could not be made there (is the folder writable?).",
            });
            return;
        }

        if ((m_services.Create == null) || !m_services.Create(directory, editor))
        {
            Enter();
            SetStatus(string.Create(CultureInfo.InvariantCulture,
                $"The project was made in {directory}, but its editor did not start (see the log)."));
        }
    }

    /// The listed editor at `root` that runs, else the newest listed; null when none runs or the
    /// list does not read.
    private EditorInfo? ChosenEditor(string root)
    {
        List<ListedEditor> listed = [];
        if ((m_services.Registry == null) || !m_services.Registry.ReadListed(listed))
        {
            return null;
        }

        if (root.Length > 0)
        {
            string key = ProjectRegistry.RegistryKeyOf(EditorInfo.Absolute(root));
            foreach (ListedEditor entry in listed)
            {
                if ((entry.Info != null) && (entry.Info.Executable.Length > 0)
                    && (ProjectRegistry.RegistryKeyOf(entry.Info.Root) == key))
                {
                    return entry.Info;
                }
            }
        }

        return EditorRegistry.NewestFrom(listed);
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

    /// The project opened by the host in `editor`; on failure the manager again, saying so.
    private bool OpenProject(string directory, EditorInfo editor, bool restamp)
    {
        if ((m_services.Open != null) && m_services.Open(directory, editor, restamp))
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

    /// The other engine's question answered: Cancel (or a close) stays; the others open in `editor`
    /// at the next drain, Back Up and Open backing the manifest up first (not opening when that
    /// fails). An older engine's project is stamped with the editor's engine as it opens; a newer
    /// engine's keeps its stamp.
    private void Answered(ProjectOpenGate gate, string answer, string directory,
        EditorInfo editor)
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

            _ = OpenProject(directory, editor, restamp);
        });
    }
}
