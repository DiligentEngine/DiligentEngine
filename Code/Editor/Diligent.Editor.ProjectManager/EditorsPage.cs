using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Runtime;
using Diligent.Shell;

namespace Diligent.Editor.App;

/// The launcher's Editors page, over its parts in the manager's markup
/// (Data/Editor/ProjectManager.xml): the editors listed, each with its version, how it was listed
/// (installed, a folder, a checkout), its folder and the projects that open with it, with Show in
/// Folder and Remove..., which asks first and names those projects; Add Folder... lists a checkout
/// or an editor unpacked by hand. Under them, the editors the releases offer for this platform,
/// each with Install (or Installed), and while it installs, its bar and Cancel. The first visit asks
/// the releases; Check for Editors asks again.
public sealed class EditorsPage
{
    /// BORROWED, all: the manager's frame, the editors, the shell's dialogs (null: none).
    private readonly Node m_content;

    private readonly EditorManager m_editors;

    private readonly IDialogService? m_dialogs;

    /// The view's status line: a problem's words.
    private readonly System.Action<string> m_status;

    private readonly List<InstallBar> m_bars = [];

    private readonly string m_home;

    /// Remove's question, while it is the last one asked.
    private MessageBox? m_asking;

    private bool m_visited;

    private int m_changeSeen;

    private int m_messageSeen;

    public EditorsPage(Node content, EditorManager editors, IDialogService? dialogs,
        System.Action<string> status)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(editors);
        ArgumentNullException.ThrowIfNull(status);
        m_content = content;
        m_editors = editors;
        m_dialogs = dialogs;
        m_status = status;
        m_changeSeen = editors.ChangeSerial;
        m_messageSeen = editors.MessageSerial;
        m_home = SystemPaths.HomeDirectory;
        Find<Button>("manager-editors-add")?.SetOnClick(BrowseAndAdd);
        Find<Button>("manager-editors-refresh")?.SetOnClick(() =>
        {
            m_editors.FetchAvailable();
            Later();
        });
    }

    /// Remove's question, while it is open (null else).
    public MessageBox? Asking => ((m_asking != null) && m_asking.IsOpen) ? m_asking : null;

    /// The page comes into view: the listed editors read again, and the first time, the releases
    /// asked what they offer.
    public void Shown()
    {
        m_editors.ReadInstalled();
        if (!m_visited)
        {
            m_visited = true;
            if (m_editors.AvailableState == EditorManager.ListState.NotFetched)
            {
                m_editors.FetchAvailable();
            }
        }

        m_changeSeen = m_editors.ChangeSerial;
        Populate();
    }

    /// Once a frame while the page shows: what the editors said passed to the status line, a
    /// change of the editors laid out at the next drain, else the bars of the installs under way.
    public void Tick()
    {
        if (m_editors.MessageSerial != m_messageSeen)
        {
            m_messageSeen = m_editors.MessageSerial;
            m_status(m_editors.Message);
        }

        if (m_editors.ChangeSerial != m_changeSeen)
        {
            m_changeSeen = m_editors.ChangeSerial;
            Later();
            return;
        }

        ShowProgress();
    }

    /// The lists laid out from what the editors last read and fetched.
    public void Populate()
    {
        Node? installed = Find<Node>("manager-editors-installed");
        Node? available = Find<Node>("manager-editors-available");
        installed?.RemoveAllChildren();
        available?.RemoveAllChildren();
        m_bars.Clear();
        if (installed != null)
        {
            foreach (InstalledEditor editor in m_editors.Installed)
            {
                installed.AddChild(InstalledRow(editor));
            }
        }

        Label? count = Find<Label>("manager-editors-count");
        if (count != null)
        {
            int listed = m_editors.Installed.Count;
            count.Text = string.Create(CultureInfo.InvariantCulture,
                $"{listed} editor{((listed == 1) ? string.Empty : "s")}");
        }

        Node? none = Find<Node>("manager-editors-none");
        if (none != null)
        {
            none.Displayed = m_editors.Installed.Count == 0;
        }

        if (available != null)
        {
            foreach (AvailableEditor editor in m_editors.Available)
            {
                available.AddChild(AvailableRow(editor));
            }
        }

        Label? state = Find<Label>("manager-editors-available-state");
        if (state != null)
        {
            state.Text = AvailableStateText();
        }

        ShowProgress();
    }

    /// Remove's question for the editor at `root`: what happens to it and the projects that open
    /// with it; Remove removes it. Nothing with no window, or with one open already.
    public void AskRemove(string root)
    {
        if ((m_content.RootNode is not SceneRoot scene) || (Asking != null)
            || !m_editors.RemovalQuestion(root, out string title, out string body))
        {
            return;
        }

        MessageBox question = new MessageBox();
        m_asking = question;
        question.Configure(title, body, MessageBox.Buttons.Ok);
        question.ClearButtons();
        _ = question.AddButton("Cancel", "cancel", DialogRole.Cancel);
        _ = question.AddButton("Remove", "remove", DialogRole.Primary);
        _ = question.AddEventListener(EventType.Changed, e =>
        {
            if (question.ResultName == "remove")
            {
                Remove(root);
            }
        });
        question.OpenModal(scene);
    }

    /// Removes the editor at `root` (Remove's second half), at the next drain; how it went is the
    /// editors' message, or why not on the status line.
    public void Remove(string root)
    {
        LaterDo(() =>
        {
            if (!m_editors.Remove(root, out string why))
            {
                m_status(why);
            }

            Populate();
        });
    }

    /// Installs the offered editor `display` (the row's Install), saying why when it cannot start.
    public void Install(string display)
    {
        foreach (AvailableEditor editor in m_editors.Available)
        {
            if (editor.Display != display)
            {
                continue;
            }

            if (!m_editors.Install(editor, out string why))
            {
                m_status(why);
            }

            Later();
            return;
        }
    }

    /// The projects that open with `editor`, in words.
    private static string UsedBy(InstalledEditor editor) =>
        (editor.Projects.Count == 0)
            ? "No project you have listed opens with it"
            : "Opens " + string.Join(", ", editor.Projects);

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

    /// Add Folder...: asks for the folder, then lists the editor in it.
    private void BrowseAndAdd()
    {
        m_dialogs?.ShowOpenFolder(paths =>
        {
            if (paths.Length == 0)
            {
                // Cancelled.
                return;
            }

            if (!m_editors.AddFolder(paths[0], out string why))
            {
                m_status(why);
            }

            Later();
        }, string.Empty, false, 0);
    }

    /// Where the list of what the releases offer stands, in words.
    private string AvailableStateText()
    {
        string platform = PluginHost.HostPlatform;
        return m_editors.AvailableState switch
        {
            EditorManager.ListState.NotFetched => "Check for Editors asks the releases.",
            EditorManager.ListState.Fetching => "Asking the releases...",
            EditorManager.ListState.Failed => string.Create(CultureInfo.InvariantCulture,
                $"The releases were not reached: {m_editors.AvailableError}."),
            _ => (m_editors.Available.Count == 0)
                ? string.Create(CultureInfo.InvariantCulture,
                    $"No release offers an editor for {platform} yet.")
                : string.Create(CultureInfo.InvariantCulture, $"for {platform}"),
        };
    }

    /// A listed editor's row: its name with how it was listed (and missing), its folder and the
    /// projects that open with it, then Show in Folder and Remove....
    private Panel InstalledRow(InstalledEditor editor)
    {
        Panel row = new Panel();
        row.AddClass("manager-row");
        row.AddClass("manager-editor");
        if (editor.Missing)
        {
            row.AddClass("missing");
        }

        Panel text = new Panel();
        text.AddClass("manager-text");
        Panel title = new Panel();
        title.AddClass("manager-title");
        title.AddChild(Text(editor.Name, "manager-name"));
        title.AddChild(Text(InstalledEditor.KindName(editor.Kind), "badge info"));
        if (editor.Missing)
        {
            title.AddChild(Text("missing", "badge warning"));
        }
        else if (editor.Info!.Executable.Length == 0)
        {
            title.AddChild(Text("not built", "badge warning"));
        }

        text.AddChild(title);
        StringBuilder shortened = new StringBuilder();
        RecentProjects.ShortenHomePath(editor.Root, m_home, shortened);
        Label path = Text(shortened.ToString(), "manager-path");
        path.Tooltip = editor.Root;
        text.AddChild(path);
        text.AddChild(Text(UsedBy(editor), "manager-path"));
        row.AddChild(text);
        if (!editor.Missing && (m_dialogs != null))
        {
            Button show = new Button
            {
                Text = "Show in Folder",
            };
            string folder = editor.Root;
            show.SetOnClick(() => m_dialogs.OpenPath(folder));
            row.AddChild(show);
        }

        Button remove = new Button
        {
            Text = "Remove...",
            Tooltip = (editor.Kind == EditorKind.Installed)
                ? "Delete this editor's folder"
                : "Take it off the list; its files stay",
        };
        remove.AddClass("ghost");
        string root = editor.Root;
        remove.SetOnClick(() => AskRemove(root));
        row.AddChild(remove);
        return row;
    }

    /// An offered editor's row: its name and label, its platform and sizes, then Install,
    /// Installed, or while it installs its bar, its words and Cancel.
    private Panel AvailableRow(AvailableEditor editor)
    {
        Panel row = new Panel();
        row.AddClass("manager-row");
        row.AddClass("manager-editor");
        Panel text = new Panel();
        text.AddClass("manager-text");
        Panel title = new Panel();
        title.AddClass("manager-title");
        title.AddChild(Text("Editor " + editor.Display, "manager-name"));
        if (editor.Release != EditorRelease.Final)
        {
            title.AddChild(Text((editor.Release == EditorRelease.Dev)
                ? "dev build"
                : "pre-release", "badge info"));
        }

        text.AddChild(title);
        string sizes = string.Create(CultureInfo.InvariantCulture,
            $"{editor.Platform} · {new ByteSize(editor.Size)} download");
        if (editor.UnpackedSize > 0)
        {
            sizes += string.Create(CultureInfo.InvariantCulture,
                $" · {new ByteSize(editor.UnpackedSize)} installed");
        }

        text.AddChild(Text(sizes, "manager-path"));
        row.AddChild(text);
        string display = editor.Display;
        if (m_editors.InstallOf(display) != null)
        {
            Panel progress = new Panel();
            progress.AddClass("manager-editor-progress");
            ProgressBar bar = new ProgressBar
            {
                Min = 0.0,
                Max = 1.0,
            };
            progress.AddChild(bar);
            Label words = Text("Downloading", "manager-meta");
            progress.AddChild(words);
            row.AddChild(progress);
            Button cancel = new Button
            {
                Text = "Cancel",
            };
            cancel.AddClass("ghost");
            cancel.SetOnClick(() => m_editors.CancelInstall(display));
            row.AddChild(cancel);
            m_bars.Add(new InstallBar(display, bar, words));
        }
        else if (m_editors.IsInstalled(editor))
        {
            row.AddChild(Text("Installed", "manager-sample-have"));
        }
        else
        {
            Button install = new Button
            {
                Text = "Install",
            };
            install.AddClass("primary");
            install.SetOnClick(() => Install(display));
            row.AddChild(install);
        }

        return row;
    }

    /// The bars and words of the installs under way, without laying the page out again.
    private void ShowProgress()
    {
        foreach (InstallBar shown in m_bars)
        {
            ReleaseDownload? download = m_editors.InstallOf(shown.Display);
            if (download == null)
            {
                continue;
            }

            shown.Bar.Value = download.Progress;
            shown.Words.Text = string.Create(CultureInfo.InvariantCulture,
                $"{new ByteSize(download.Received)} of {new ByteSize(download.Total)}");
        }
    }

    /// Laid out again at the GUI's next drain (the clicked button is in what goes); at once in no
    /// GUI.
    private void Later() => LaterDo(Populate);

    /// `work` at the GUI's next drain; at once with no GUI.
    private void LaterDo(System.Action work)
    {
        MutationQueue? queue = m_content.MutationQueue;
        if (queue == null)
        {
            work();
            return;
        }

        queue.Enqueue(work);
    }

    private T? Find<T>(string id)
        where T : Node => m_content.FindElement(id) as T;

    /// An install's bar and words on its row, while the row shows: the tree's.
    private sealed class InstallBar
    {
        public InstallBar(string display, ProgressBar bar, Label words)
        {
            Display = display;
            Bar = bar;
            Words = words;
        }

        public string Display { get; }

        public ProgressBar Bar { get; }

        public Label Words { get; }
    }
}
