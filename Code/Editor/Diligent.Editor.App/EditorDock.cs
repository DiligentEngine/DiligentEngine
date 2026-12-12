using System;
using Diligent.GUI;

using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App;

/// What an EditorDock is given to make its panels' contents (the window's markup, say). Each makes a
/// node; one not given, or one that makes none, is an empty panel.
public sealed class EditorDockContents
{
    /// The Project panel without a project.
    public Func<Node?>? Welcome { get; set; }

    public Func<Node?>? Assets { get; set; }

    public Func<Node?>? Console { get; set; }

    public Func<Node?>? Mcp { get; set; }

    public Func<Node?>? Profiler { get; set; }
}

/// The editor's dock. A GUI.Docking controller with its area in the frame's `frame-dock`, its floats
/// in OS windows of their own where the GUI's host opens them (else over the main window), and the
/// panels every project shares: the Project panel (the open project's page, or the welcome without
/// one), Assets, Console, MCP (a tab behind the Console) and the Profiler (a tab in the page area,
/// not in the default layout until shown). Their ids are the ones saved layouts and the MCP layout
/// tools name: `welcome` (the Project panel kept the id it had as the Welcome panel), `assets`,
/// `console`, `mcp`, `profiler`. Pages come through it (EditorPages).
public sealed class EditorDock : IDisposable
{
    public const string PanelProject = "welcome";

    public const string PanelAssets = "assets";

    public const string PanelConsole = "console";

    public const string PanelMcp = "mcp";

    public const string PanelProfiler = "profiler";

    /// The pane under the document: 30% of the height.
    private const float PaneShare = 0.3f;

    /// The Console beside Assets: 35% of the pane.
    private const float ConsoleShare = 0.35f;

    private readonly DockController m_controller = new DockController();

    private DockArea? m_area;

    private DockHostWindows? m_windows;

    private EditorDockContents? m_contents;

    /// The Project panel's content: a holder of what it shows.
    private Panel? m_holder;

    /// Made the first time the holder shows it, kept after.
    private Node? m_welcome;

    /// The open project's page; null shows the welcome.
    private Node? m_project;

    public DockController Controller => m_controller;

    /// Null while closed. The dock's.
    public DockArea? Area => m_area;

    /// Whether its floats open as OS windows (else over the main window).
    public bool FloatsInWindows => m_windows != null;

    /// The default layout: the Project panel in the central stack, under it a pane of Assets and
    /// Console side by side (the document 70% of the height; Assets 65% of the pane), the MCP panel
    /// a tab behind the Console.
    public static DockLayout DefaultLayout()
    {
        DockLayout layout = new DockLayout();
        DockNodeId central = layout.CentralStack;
        _ = layout.InsertTab(PanelProject, central);
        _ = layout.InsertBeside(PanelAssets, central, DockSide.Bottom, PaneShare);
        _ = layout.InsertBeside(PanelConsole, layout.StackOf(PanelAssets), DockSide.End,
            ConsoleShare);
        _ = layout.InsertTab(PanelMcp, layout.StackOf(PanelConsole));
        _ = layout.Activate(PanelConsole);
        return layout;
    }

    /// Registers the shared panels, takes the default layout and shows it in `into` (the frame's
    /// dock node). `host` (nullable, borrowed: it outlives the dock or the dock closes first) opens
    /// the floats' windows when it can.
    public void Open(Node into, GuiHost? host, EditorDockContents contents)
    {
        ArgumentNullException.ThrowIfNull(into);
        Close();
        m_contents = contents;

        // Read when a panel is made, so a second Open's contents make what comes after it.
        RegisterPanel(PanelProject, "Project", false, Holder);
        RegisterPanel(PanelAssets, "Assets", true, () => Make(m_contents?.Assets));
        RegisterPanel(PanelConsole, "Console", true, () => Make(m_contents?.Console));
        RegisterPanel(PanelMcp, "MCP", true, () => Make(m_contents?.Mcp));
        RegisterPanel(PanelProfiler, "Profiler", true, () => Make(m_contents?.Profiler));
        AdoptDefault();
        m_area = new DockArea();
        into.AddChild(m_area);
        m_area.Show(m_controller);
        if ((host != null) && host.CanOpenWindows)
        {
            m_windows = new DockHostWindows(host, m_area);
            m_area.SetWindows(m_windows);
            if (m_area.Windows == null)
            {
                // A window would not open: the floats stay over the main window.
                m_windows.Dispose();
                m_windows = null;
            }
        }
    }

    /// The area and its windows taken down (before the GUI's host goes). The panels, their contents
    /// and the layout stay, for an Open after.
    /// Dispose by another name: Close is the teardown, which the dock needs before the device
    /// goes, so it is called in order rather than by a using.
    public void Dispose() => Close();

    public void Close()
    {
        if (m_area == null)
        {
            return;
        }

        // The floats' windows close, their content back to the area.
        m_area.SetWindows(null);
        m_windows?.Dispose();
        m_windows = null;
        m_area.RemoveFromParent();
        m_area = null;
    }

    /// The default layout taken again (View &gt; Reset Layout): a closed panel shows where it
    /// belongs.
    public void ResetLayout() => AdoptDefault();

    /// The layout a project opens with: the one saved in its store, else the default (the dock may
    /// be showing another project's). `store` null: the default.
    public void TakeLayout(SettingsStore? store)
    {
        if ((store == null) || ProjectEditorSettings.ApplyDockLayout(m_controller, store).IsError)
        {
            ResetLayout();
        }
    }

    /// The layout into a project's store, a copy (each time the store is written).
    public void CaptureLayout(SettingsStore store) =>
        ProjectEditorSettings.CaptureDockLayout(m_controller, store);

    /// `panel` to the front: shown where it was closed, and its tab made its stack's current one
    /// (Show alone leaves a docked panel behind the tab in front of it).
    public void BringToFront(string panel)
    {
        if (m_controller.Layout.StackOf(panel) == Docking.NoDock)
        {
            _ = m_controller.Show(panel);
        }

        _ = m_controller.Edit(layout => layout.Activate(panel));
    }

    /// The Project panel's content: the open project's page, or the welcome when null. The panel's
    /// own content is a holder of it, so it shows wherever the panel is docked.
    public void SetProjectContent(Node? content)
    {
        if (content == m_project)
        {
            return;
        }

        m_project = content;
        if (m_holder != null)
        {
            FillHolder();
        }
    }

    /// What `make` makes, else an empty panel.
    private static Node Make(Func<Node?>? make) => make?.Invoke() ?? new Panel();

    // The default layout, the Profiler closed in it: adopting places every registered panel, and
    // the Profiler is a page shown when asked (View > Profiler), where it was last.
    private void AdoptDefault()
    {
        _ = m_controller.Adopt(DefaultLayout());
        _ = m_controller.Close(PanelProfiler);
    }

    private void RegisterPanel(string id, string title, bool closable, Func<Node?> factory)
    {
        if (m_controller.Describe(id) != null)
        {
            // Opened before: registered then.
            return;
        }

        DockPanelDescription description = new DockPanelDescription
        {
            Id = id,
            Title = title,
            Closable = closable,

            // The Profiler is a page.
            Default = new DockDefault(id, (id == PanelProject) || (id == PanelProfiler),
                DockSide.Bottom, 0.0f),
            Factory = factory,
        };

        // The controller's.
        _ = m_controller.Register(description);
    }

    /// The Project panel's factory: the holder, made once.
    private Node Holder()
    {
        if (m_holder == null)
        {
            m_holder = new Panel();
            m_holder.AddClass("project-panel");
            FillHolder();
        }

        return m_holder;
    }

    /// The holder shows the project's page, else the welcome (made the first time).
    private void FillHolder()
    {
        Node? shown = m_project;
        if (shown == null)
        {
            m_welcome ??= Make(m_contents?.Welcome);
            shown = m_welcome;
        }

        if ((m_holder!.ChildCount == 1) && (m_holder.GetChildAt(0) == shown))
        {
            return;
        }

        m_holder.RemoveAllChildren();
        shown.RemoveFromParent();
        m_holder.AddChild(shown);
    }
}
