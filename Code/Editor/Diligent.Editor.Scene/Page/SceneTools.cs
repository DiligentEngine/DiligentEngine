using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.GUI;
using GuiImage = Diligent.GUI.Image;

namespace Diligent.Editor.Scene;

// The scene page's viewport tools: each an action, `scene.tool.<id>`, toggling it over the page (so
// the menu bar, the palette, a chord the user binds and MCP reach it; it had only the bar),
// disabled where it has nothing to work on and saying why. On the bar from the tool registry: a
// category of several tools one menu by its first tool's icon, a lone tool a toggle. The active
// tool's panel in one place: the HUD's top start under the chips, in a chrome of the tool's name, a
// fold and a close (back to Select); dragged by its head anywhere in the viewport (kept inside it as
// it shrinks), its place kept per scene, a double click on its head putting it back under the chips.

/// The tool panel's head: what a drag holds and a double click resets.
public sealed class ToolPanelHead : UIWidget
{
    private bool m_dragging;
    private Float2 m_from = new Float2(0.0f, 0.0f);

    public ToolPanelHead() => AddClass("hud-panel-head");

    /// A drag by the head: its delta since the press, in pixels.
    public System.Action? DragStarted { get; set; }

    public System.Action<Float2>? Dragged { get; set; }

    public System.Action? DragEnded { get; set; }

    public System.Action? ResetAsked { get; set; }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        if (e.ClickCount == 2)
        {
            ResetAsked?.Invoke();
            return;
        }

        m_dragging = true;
        m_from = e.Position;
        EventDispatcher?.CapturePointer(this);
        DragStarted?.Invoke();
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!m_dragging)
        {
            return;
        }

        e.Handled = true;
        Dragged?.Invoke(e.Position - m_from);
    }

    protected override void OnMouseUp(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!m_dragging || (e.Button != MouseButton.Left))
        {
            return;
        }

        e.Handled = true;
        m_dragging = false;
        EventDispatcher?.ReleasePointer(this);
        DragEnded?.Invoke();
    }
}

/// What a page's tools ask of it. The hooks are its own; the rest is borrowed and outlives it.
public sealed class SceneToolsServices
{
    public EditorContext? Context;
    public EditorPage? Page;
    public ViewportToolManager? Tools;
    public ViewportToolHostContext HostContext = new ViewportToolHostContext();

    /// The bar's buttons go before this node, in its parent (the bar).
    public Node? BarEnd;

    /// The viewport's pane (the panel's room, a stack) and the chips' zone it sits under until
    /// moved.
    public Node? Pane;
    public Node? Zone;

    /// The panel was moved or put back: the page keeps its view state.
    public System.Action? PlaceChanged;
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "The GUI tree owns these nodes; Detach drops the panel, as the Beef's destructor did.")]
public sealed class SceneTools
{
    private readonly SceneToolsServices m_services;

    // The lone tools' toggles.
    private readonly PageActionBar? m_bar;

    // Ours, besides the bar's.
    private readonly List<ButtonBase> m_buttons = [];
    private readonly List<Category> m_categories = [];

    private readonly ViewportToolPanelHost? m_host;

    // The panel's frame: head, then the tool's body.
    private readonly Panel m_chrome;
    private readonly ToolPanelHead m_head;

    // The head's, which the chrome keeps.
    private readonly GuiImage m_icon;
    private readonly Label m_title;
    private readonly Diligent.GUI.Button m_fold;

    // The tool's, while it is active: borrowed from the panel host.
    private Node? m_body;
    private bool m_panelShown;
    private bool m_moved;
    private bool m_folded;
    private Float2 m_place = new Float2(0.0f, 0.0f);
    private Float2 m_dragFrom = new Float2(0.0f, 0.0f);

    public SceneTools(SceneToolsServices services)
    {
        ArgumentNullException.ThrowIfNull(services);

        m_services = services;
        m_chrome = new Panel();
        m_head = new ToolPanelHead();
        m_icon = new GuiImage();
        m_title = new Label();
        m_fold = new Diligent.GUI.Button();
        RegisterActions();
        m_bar = BuildBar();
        BuildChrome();
        if (m_services.Tools != null)
        {
            m_host = new ViewportToolPanelHost(m_services.Tools, ViewportToolPanelRegistry.Global,
                m_services.HostContext, Mount, Clear);
        }
    }

    // === For tests ===

    public Node? Panel => m_panelShown ? m_chrome : null;

    public string PanelTitle => m_panelShown ? m_title.Text : string.Empty;

    public ToolPanelHead Head => m_head;

    public bool Folded => m_folded;

    public int ButtonCount => m_buttons.Count;

    /// Where the panel was moved to (its top start corner in the viewport); null while it sits
    /// under the chips.
    public Float2? Place => m_moved ? m_place : null;

    /// The action that toggles tool `id` over a scene page (registered by the first page that has
    /// it, each the same).
    public static string ActionOf(string id) => $"scene.tool.{id}";

    /// Lets the panel and its host go, before the page does. What the Beef's destructor did.
    public void Detach()
    {
        Clear();
        m_head.DragStarted = null;
        m_head.Dragged = null;
        m_head.DragEnded = null;
        m_head.ResetAsked = null;
    }

    /// Once a frame: the buttons as their actions are, the panel as the active tool's.
    public void Sync()
    {
        m_bar?.Sync();
        if ((m_services.Context != null) && (m_services.Page != null))
        {
            EditorActionRegistry actions = m_services.Context.Actions;
            foreach (Category category in m_categories)
            {
                bool any = false;
                for (int i = 0; i < category.Ids.Count; i++)
                {
                    string action = ActionOf(category.Ids[i]);
                    bool on = actions.IsChecked(action, m_services.Page);
                    bool enabled = actions.IsEnabled(action, m_services.Page);
                    any = any || on;

                    MenuItem item = category.Items[i];
                    if (item.Checked != on)
                    {
                        item.SetCheckedSilently(on);
                    }

                    if (item.Enabled != enabled)
                    {
                        item.Enabled = enabled;
                    }

                    StringBuilder reason = new StringBuilder();
                    actions.DisabledReason(action, m_services.Page, reason);
                    item.Tooltip = reason.ToString();
                }

                // Lit while one of its tools is on; it opens even when all are disabled (each item
                // says why).
                category.Button!.OnBoundCommandState(new BoundCommandState
                {
                    Available = true,
                    Checked = any,
                });
            }
        }

        m_host?.Sync();

        // A panel made of the kit shows what the tool has now (its keys change it too).
        if (m_body is ToolPanelBody body)
        {
            body.Sync();
        }

        if (m_panelShown)
        {
            Clamp();
        }
    }

    /// The panel moved to `place` (kept inside the viewport), or back under the chips (null).
    public void SetPlace(Float2? place)
    {
        m_moved = place.HasValue;
        if (place.HasValue)
        {
            m_place = place.Value;
        }

        Reparent();
    }

    public void SetFolded(bool folded)
    {
        m_folded = folded;
        if (m_body != null)
        {
            m_body.Displayed = !folded;
        }

        m_fold.Icon = folded
            ? "Editor/Icons/chevron-right.svg"
            : "Editor/Icons/chevron-down.svg";
        m_fold.Tooltip = folded ? "Unfold the panel" : "Fold the panel to its title";
    }

    public ToolMenuButton? CategoryButton(string category)
    {
        foreach (Category known in m_categories)
        {
            if (known.Name == category)
            {
                return known.Button;
            }
        }

        return null;
    }

    // === Building ===

    // The page's tool `id`, when the subject is a scene page that has it (and its manager).
    private static IViewportTool? ToolOf(EditorPage? page, string id,
        out ViewportToolManager? manager)
    {
        manager = (page as ISceneEditorPage)?.ViewportTools;
        return manager?.FindById(id);
    }

    // `button` in `bar`, before `end`.
    private static void Insert(Node bar, Node end, ButtonBase button)
    {
        int at = 0;
        while ((at < bar.ChildCount) && (bar.GetChildAt(at) != end))
        {
            at++;
        }

        _ = bar.AddChildAt(button, at);
    }

    private void RegisterActions()
    {
        if ((m_services.Context == null) || (m_services.Tools == null))
        {
            return;
        }

        EditorActionRegistry actions = m_services.Context.Actions;
        EditorContext context = m_services.Context;

        // Every tool but the default (Select is the bar's own choice), the first page to have it
        // declaring it; the bindings name the tool by id, so they serve every page.
        for (int i = 1; i < m_services.Tools.Count; i++)
        {
            IViewportTool? tool = m_services.Tools.ToolAt(i);
            if (tool == null)
            {
                continue;
            }

            string action = ActionOf(tool.Id);
            if (actions.Find(action) != null)
            {
                continue;
            }

            StringBuilder menuPath = new StringBuilder("Scene/Tools/");
            if (tool.Category.Length > 0)
            {
                _ = menuPath.Append(tool.Category).Append('/');
            }

            _ = menuPath.Append(tool.DisplayName);

            string id = tool.Id;
            _ = actions.Register(new EditorActionDeclaration(action, tool.DisplayName,
                $"Use the {tool.DisplayName} tool in the scene view (again: back to Select)",
                menuPath.ToString(), 400 + i)
            {
                Icon = tool.Icon,
                Kind = EditorActionKind.Toggle,
                Enabled = page =>
                {
                    IViewportTool? found = ToolOf(page, id, out _);
                    return (found != null) && !((ISceneEditorPage)page!).IsSimulating
                        && found.IsAvailable;
                },
                DisabledReason = (page, outReason) =>
                {
                    IViewportTool? found = ToolOf(page, id, out _);
                    if (found == null)
                    {
                        return;
                    }

                    if (((ISceneEditorPage)page!).IsSimulating)
                    {
                        _ = outReason.Append("Stop the simulation to edit the scene.");
                    }
                    else if (!found.IsAvailable)
                    {
                        _ = outReason.Append(found.UnavailableReason);
                    }
                },
                Checked = page =>
                {
                    IViewportTool? found = ToolOf(page, id, out ViewportToolManager? manager);
                    return (found != null) && (manager!.ActiveTool == found);
                },
                Execute = page =>
                {
                    IViewportTool? found = ToolOf(page, id, out ViewportToolManager? manager);
                    if (found == null)
                    {
                        return;
                    }

                    if (manager!.ActiveTool == found)
                    {
                        manager.ActivateDefault();
                    }
                    else if (!manager.ActivateById(id))
                    {
                        // Said, not a silent snap-back.
                        context.Notify(NoticeKind.Warning, found.UnavailableReason);
                    }
                },
            });
        }
    }

    private PageActionBar? BuildBar()
    {
        Node? end = m_services.BarEnd;
        Node? bar = end?.Parent;
        if ((bar == null) || (m_services.Tools == null) || (m_services.Context == null)
            || (m_services.Page == null))
        {
            return null;
        }

        PageActionBar made = new PageActionBar(m_services.Context.Actions, m_services.Page);
        List<ViewportToolGroup> groups = [];
        ViewportToolGrouping.Group(m_services.Tools, groups);
        foreach (ViewportToolGroup group in groups)
        {
            if ((group.Category.Length == 0) || (group.ToolIds.Count < 2))
            {
                foreach (string id in group.ToolIds)
                {
                    IViewportTool? tool = m_services.Tools.FindById(id);
                    ToolButton button = new ToolButton
                    {
                        IsToggle = true,
                    };

                    if ((tool != null) && (tool.Icon.Length > 0))
                    {
                        button.Icon = tool.Icon;
                    }
                    else
                    {
                        button.ShowsText = true;
                    }

                    Insert(bar, end!, button);
                    made.Bind(button, ActionOf(id));
                    m_buttons.Add(button);
                }

                continue;
            }

            // A category: one menu by its first tool's icon, each tool an item.
            ToolMenuButton menuButton = new ToolMenuButton
            {
                // Lit while one of its tools is on.
                IsToggle = true,
            };

            IViewportTool? first = m_services.Tools.FindById(group.ToolIds[0]);
            if ((first != null) && (first.Icon.Length > 0))
            {
                menuButton.Icon = first.Icon;
            }
            else
            {
                menuButton.Text = group.Category;
                menuButton.ShowsText = true;
            }

            menuButton.Tooltip = $"{group.Category} tools";

            Category category = new Category
            {
                Name = group.Category,
                Button = menuButton,
            };

            EditorActionRegistry actions = m_services.Context.Actions;
            EditorPage page = m_services.Page;
            foreach (string id in group.ToolIds)
            {
                IViewportTool? tool = m_services.Tools.FindById(id);
                string action = ActionOf(id);
                MenuItem item = menuButton.Menu.AddCheckItem(tool?.DisplayName ?? id, false,
                    on => _ = actions.Execute(action, page));
                category.Ids.Add(id);
                category.Items.Add(item);
            }

            Insert(bar, end!, menuButton);
            m_buttons.Add(menuButton);
            m_categories.Add(category);
        }

        return made;
    }

    private void BuildChrome()
    {
        m_chrome.AddClass("hud-panel");
        m_chrome.AddClass("tool-panel");
        m_icon.AddClass("row-icon");
        _ = m_head.AddChild(m_icon);
        m_title.AddClass("hud-panel-title");
        _ = m_head.AddChild(m_title);

        Panel spacer = new Panel();
        spacer.EditLayoutStyle(s => s.Grow = 1.0f);
        _ = m_head.AddChild(spacer);

        m_fold.AddClass("slot-button");
        m_fold.Icon = "Editor/Icons/chevron-down.svg";
        m_fold.Tooltip = "Fold the panel to its title";
        m_fold.SetOnClick(() => SetFolded(!m_folded));
        _ = m_head.AddChild(m_fold);

        Diligent.GUI.Button close = new Diligent.GUI.Button();
        close.AddClass("slot-button");
        close.Icon = "Editor/Icons/close.svg";
        close.Tooltip = "Close the tool (back to Select)";
        close.SetOnClick(() => m_services.Tools?.ActivateDefault());
        _ = m_head.AddChild(close);
        m_head.Tooltip = "Drag to move; double-click to put it back under the view's chips";
        _ = m_chrome.AddChild(m_head);

        m_head.DragStarted = () =>
        {
            // From where it stands (under the chips until it was moved).
            m_moved = true;
            m_dragFrom = m_place;
        };

        m_head.Dragged = delta =>
        {
            m_place = m_dragFrom + delta;
            Clamp();
        };

        m_head.DragEnded = PlaceChanged;
        m_head.ResetAsked = () =>
        {
            SetPlace(null);
            PlaceChanged();
        };
    }

    private void PlaceChanged() => m_services.PlaceChanged?.Invoke();

    private void Mount(Node panel, IViewportTool tool)
    {
        ArgumentNullException.ThrowIfNull(panel);
        ArgumentNullException.ThrowIfNull(tool);

        m_body = panel;
        m_body.Displayed = !m_folded;
        _ = m_chrome.AddChild(m_body);
        m_title.Text = tool.DisplayName;
        m_icon.Displayed = tool.Icon.Length > 0;
        if (tool.Icon.Length > 0)
        {
            m_icon.Source = tool.Icon;
        }

        m_panelShown = true;
        Reparent();
    }

    private void Clear()
    {
        if (m_body != null)
        {
            m_body.RemoveFromParent();
            m_body = null;
        }

        if (m_chrome.Parent != null)
        {
            m_chrome.RemoveFromParent();
        }

        m_panelShown = false;
    }

    // In the viewport's room (a stack), at its top start, its place its margins: always there, so a
    // drag never takes it out of the tree under the pointer.
    private void Reparent()
    {
        if (!m_panelShown || (m_services.Pane == null))
        {
            return;
        }

        if (m_chrome.Parent != m_services.Pane)
        {
            if (m_chrome.Parent != null)
            {
                m_chrome.RemoveFromParent();
            }

            _ = m_services.Pane.AddChild(m_chrome);
            m_chrome.EditLayoutStyle(s =>
            {
                s.AlignSelf = Align.Start;
                s.JustifySelf = Align.Start;
            });
        }

        Clamp();
    }

    // Under the chips while it has not moved (the zone's content edge, below the zone); else its
    // place, kept inside the viewport (which may have shrunk since).
    private void Clamp()
    {
        if (m_services.Pane == null)
        {
            return;
        }

        Rect pane = m_services.Pane.ScreenBounds;
        if (!m_moved && (m_services.Zone != null))
        {
            Rect zone = m_services.Zone.ScreenBounds;
            m_place = new Float2(zone.X - pane.X + m_services.Zone.ContentBounds.X,
                zone.Y + zone.Height - pane.Y);
        }

        Float2 size = m_chrome.Size;
        m_place.X = System.Math.Max(0.0f, System.Math.Min(m_place.X, pane.Width - size.X));
        m_place.Y = System.Math.Max(0.0f, System.Math.Min(m_place.Y, pane.Height - size.Y));

        Thickness now = m_chrome.LayoutStyle.Margin;
        if ((now.Left != m_place.X) || (now.Top != m_place.Y))
        {
            Float2 place = m_place;
            m_chrome.EditLayoutStyle(s =>
                s.Margin = new Thickness(place.X, place.Y, 0.0f, 0.0f));
        }
    }

    private sealed class Category
    {
        public string Name = string.Empty;

        /// Ours, besides the bar's.
        public ToolMenuButton? Button;

        public List<string> Ids { get; } = [];

        /// The menu's, which the button keeps.
        public List<MenuItem> Items { get; } = [];
    }
}
