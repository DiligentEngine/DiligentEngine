using System;
using System.Globalization;
using Diligent.GUI;
using Diligent.Shell;

namespace Diligent.Editor.App;

/// The launcher's Setup page, over its parts in the manager's markup
/// (Data/Editor/ProjectManager.xml): a line for each thing a project's build and exports need
/// besides an editor (the .NET SDK, the web's workload, the Android SDK and NDK, the engine's
/// package feed), each with its state, what was found, and what to do with a command to copy;
/// under them the feed's form, which stores a GitHub token or adds a folder of packages. The
/// first visit checks; Check Again checks again.
public sealed class SetupPage
{
    /// BORROWED, all: the manager's frame, the checks, the shell's dialogs (null: none).
    private readonly Node m_content;

    private readonly SetupChecks m_setup;

    private readonly IDialogService? m_dialogs;

    /// The view's status line.
    private readonly System.Action<string> m_status;

    private bool m_visited;

    private int m_changeSeen;

    private int m_messageSeen;

    public SetupPage(Node content, SetupChecks setup, IDialogService? dialogs,
        System.Action<string> status)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(status);
        m_content = content;
        m_setup = setup;
        m_dialogs = dialogs;
        m_status = status;
        m_changeSeen = setup.ChangeSerial;
        m_messageSeen = setup.MessageSerial;
        Find<Button>("manager-setup-refresh")?.SetOnClick(() =>
        {
            _ = m_setup.Check();
            Later();
        });
        Find<Button>("manager-setup-feed-save")?.SetOnClick(StoreToken);
        Find<Button>("manager-setup-feed-folder")?.SetOnClick(BrowseFeed);
    }

    /// The page comes into view: the first time, the checks run.
    public void Shown()
    {
        if (!m_visited)
        {
            m_visited = true;
            _ = m_setup.Check();
        }

        m_changeSeen = m_setup.ChangeSerial;
        Populate();
    }

    /// Once a frame while the page shows: what an action came to passed to the status line, and
    /// the lines laid out again when they changed.
    public void Tick()
    {
        if (m_setup.MessageSerial != m_messageSeen)
        {
            m_messageSeen = m_setup.MessageSerial;
            m_status(m_setup.Message);
        }

        if (m_setup.ChangeSerial != m_changeSeen)
        {
            m_changeSeen = m_setup.ChangeSerial;
            Later();
        }
    }

    /// The lines laid out from the last check.
    public void Populate()
    {
        Node? lines = Find<Node>("manager-setup-lines");
        if (lines != null)
        {
            lines.RemoveAllChildren();
            foreach (SetupLine line in m_setup.Lines)
            {
                lines.AddChild(Row(line));
            }
        }

        Label? state = Find<Label>("manager-setup-state");
        if (state != null)
        {
            int missing = 0;
            foreach (SetupLine line in m_setup.Lines)
            {
                missing += (line.State == SetupState.Missing) ? 1 : 0;
            }

            state.Text = (m_setup.Busy && !m_setup.Checked)
                ? "Checking..."
                : ((missing == 0)
                    ? "Ready to build and export"
                    : string.Create(CultureInfo.InvariantCulture,
                        $"{missing} to set up"));
        }

        Button? save = Find<Button>("manager-setup-feed-save");
        if (save != null)
        {
            save.Enabled = !m_setup.Busy;
        }
    }

    /// Store Token: the user name and token from the form go to NuGet's configuration; the token
    /// field is emptied once handed over.
    public void StoreToken()
    {
        TextField? user = Find<TextField>("manager-setup-feed-user");
        TextField? token = Find<TextField>("manager-setup-feed-token");
        if ((user == null) || (token == null))
        {
            return;
        }

        if (!m_setup.SaveGitHubToken(user.Text, token.Text, out string why))
        {
            m_status(why);
            return;
        }

        token.Text = string.Empty;
        m_status("Storing the token...");
        Later();
    }

    /// A line: its title and state, what was found, what to do, and its command with Copy.
    private Panel Row(SetupLine line)
    {
        Panel row = new Panel();
        row.AddClass("manager-row");
        row.AddClass("manager-editor");
        Panel text = new Panel();
        text.AddClass("manager-text");
        Panel title = new Panel();
        title.AddClass("manager-title");
        title.AddChild(Text(line.Title, "manager-name"));
        title.AddChild(line.State switch
        {
            SetupState.Ready => Text("ready", "badge success"),
            SetupState.Missing => Text("to set up", "badge warning"),
            _ => Text("checking", "badge info"),
        });
        text.AddChild(title);
        if (line.Detail.Length > 0)
        {
            text.AddChild(Text(line.Detail, "manager-path"));
        }

        if (line.Advice.Length > 0)
        {
            text.AddChild(Text(line.Advice, "manager-setup-advice"));
        }

        if (line.Command.Length > 0)
        {
            text.AddChild(Text(line.Command, "manager-setup-command"));
        }

        row.AddChild(text);
        if (line.Command.Length > 0)
        {
            Button copy = new Button
            {
                Text = "Copy",
                Tooltip = "Copy the command",
            };
            copy.AddClass("ghost");
            string command = line.Command;
            copy.SetOnClick(() => Copy(command));
            row.AddChild(copy);
        }

        return row;
    }

    private void Copy(string command)
    {
        EventDispatcher? dispatcher = m_content.EventDispatcher;
        if (dispatcher?.Clipboard != null)
        {
            dispatcher.Clipboard.SetText(command);
            m_status("Copied the command.");
        }
    }

    /// Add Feed Folder...: asks for a folder of the engine's packages, then adds it as a feed.
    private void BrowseFeed()
    {
        m_dialogs?.ShowOpenFolder(paths =>
        {
            if (paths.Length == 0)
            {
                // Cancelled.
                return;
            }

            if (!m_setup.AddLocalFeed(paths[0], out string why))
            {
                m_status(why);
            }

            Later();
        }, string.Empty, false, 0);
    }

    private static Label Text(string text, string classes)
    {
        Label label = new Label();
        label.AddClasses(classes);
        label.Text = text;
        return label;
    }

    /// Laid out again at the GUI's next drain; at once with no GUI.
    private void Later()
    {
        MutationQueue? queue = m_content.MutationQueue;
        if (queue == null)
        {
            Populate();
            return;
        }

        queue.Enqueue(Populate);
    }

    private T? Find<T>(string id)
        where T : Node => m_content.FindElement(id) as T;
}
