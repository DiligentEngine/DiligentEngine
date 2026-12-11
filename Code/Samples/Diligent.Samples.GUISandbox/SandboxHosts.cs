using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.GUI;
using Diligent.Imaging;
using Diligent.RHI;
using CoreMath = Diligent.Core.Math;
using DockNodeId = System.UInt32;
using GuiImage = Diligent.GUI.Image;

namespace Diligent.Samples.GUISandbox;

/// The hosts the pages leave to native code: a generated image, the viewport's cube, drag and
/// drop, the data views over native models, the menu bar and the context menu, the dock space,
/// and (SandboxToolkit.cs) the Toolkit page's sources.
public partial class GUISandboxApp
{
    /// The registered panels' ids, for "Show the closed panels".
    private readonly List<string> m_dockPanels = [];

    /// How often each panel's content was made (its close policy shows).
    private readonly uint[] m_dockMade = new uint[8];

    // What native hosts hold. The Beef deleted the models after the root and let go of its
    // references to the context menu and the dock space before it; the collector does both here.
    private OwnedImageData? m_checker;
    private StringListModel? m_listModel;

    /// Rows the Data views page inserted at the top.
    private int m_insertedRows;
    private TableModel? m_tableModel;
    private SortingProxyModel? m_tableProxy;
    private TreeModel? m_treeModel;
    private Menu? m_contextMenu;

    // === The Docking page ===

    private DockController? m_dock;
    private DockArea? m_dockArea;

    /// The floats in OS windows, while switched on.
    private DockHostWindows? m_dockWindows;

    /// The Menus page's floating window.
    private Window? m_floating;

    /// The Menus page's message box.
    private MessageBox? m_dialog;

    private void FillNativeHosts()
    {
        // Controls: a generated image.
        Node? imageHost = FindById(m_shellNode, "controls-image");
        if (imageHost != null)
        {
            byte[] pixels = new byte[16 * 16 * 4];
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    int o = ((y * 16) + x) * 4;
                    bool checker = (((x / 4) + (y / 4)) % 2) == 0;
                    pixels[o + 0] = (byte)(checker ? (40 + (x * 12)) : 20);
                    pixels[o + 1] = (byte)(checker ? 90 : (40 + (y * 12)));
                    pixels[o + 2] = (byte)(checker ? 160 : 80);
                    pixels[o + 3] = 255;
                }
            }

            m_checker = new OwnedImageData(16, 16, PixelFormat.RGBA8, pixels);
            GuiImage view = new GuiImage
            {
                Size = (imageHost.Size.X > 0.0f) ? imageHost.Size : new Float2(160.0f, 160.0f),
                Fit = ObjectFit.Contain,
                Tooltip = "An Image from code: a generated picture, object-fit: contain",
            };

            view.SetDrawable(new ImageDrawable(m_checker));
            _ = imageHost.AddChild(view);
        }

        // Docking: a dock space over a controller.
        Node? docking = FindById(m_shellNode, "docking-host");
        if (docking != null)
        {
            FillDocking(docking);
        }

        // Toolkit: the tool bars' commands, their keys and the status bar's messages.
        Node? frame = FindById(m_shellNode, "toolkit-frame");
        if (frame != null)
        {
            FillToolkit(frame);
        }

        // Toolkit: the property grid over three lamps.
        if (FindById(m_shellNode, "props-grid") is PropertyGrid props)
        {
            FillProperties(props);
        }

        // Toolkit: a reflected object's grid.
        if (FindById(m_shellNode, "reflected-grid") is PropertyGrid reflected)
        {
            FillReflected(reflected);
        }

        // Toolkit: a clip of the lamps' values in a dopesheet and a curve view, after the lamps.
        Node? clip = FindById(m_shellNode, "clip-section");
        if (clip != null)
        {
            FillClip(clip);
        }

        // Toolkit: a dataflow graph and a lamp's state machine, after the clip.
        Node? graphs = FindById(m_shellNode, "graph-section");
        if (graphs != null)
        {
            FillGraphs(graphs);
        }

        // Code: a script and a shader in the shared languages.
        if (FindById(m_shellNode, "code-script") is CodeEditor script)
        {
            // The sandbox's samples, and the languages, the editor's too.
            const string Dir = SandboxDir + "code/";
            const string Languages = "Editor/Code/";
            m_code = new CodePage();
            m_code.AttachScript(
                script,
                ReadText(Languages + "angelscript.xml"),
                ReadText(Dir + "sample.as"),
                ById<Label>(m_shellNode, "code-status"));
            if (FindById(m_shellNode, "code-shader") is CodeEditor shader)
            {
                m_code.AttachShader(
                    shader, ReadText(Languages + "hlsl.xml"), ReadText(Dir + "sample.hlsl"));
            }
        }

        Node? crumbs = FindById(m_shellNode, "crumbs-section");
        if (crumbs != null)
        {
            FillCrumbs(crumbs);
        }

        Node? toasts = FindById(m_shellNode, "toasts-section");
        if (toasts != null)
        {
            FillToasts(toasts);
        }

        FillViewport();
        FillDragAndDrop();
        FillDataViews();
        FillMenus();
    }

    /// The Docking page's layout as it starts and resets: the scene in the middle, the hierarchy
    /// on the left, the inspector on the right, the console, the log and the assets under the
    /// scene, and a profiler the layout names before it is registered (a placeholder until it is).
    private static DockLayout DefaultDockLayout()
    {
        DockLayout layout = new DockLayout();
        DockNodeId central = layout.CentralStack;
        _ = layout.InsertTab("scene", central);
        _ = layout.InsertBeside("hierarchy", central, DockSide.Start, 0.22f);
        _ = layout.InsertBeside("inspector", central, DockSide.End, 0.3f);
        _ = layout.InsertBeside("console", central, DockSide.Bottom, 0.34f);
        DockNodeId bottom = layout.StackOf("console");
        _ = layout.InsertTab("log", bottom);
        _ = layout.InsertTab("assets", bottom);
        _ = layout.InsertTab("profiler", bottom);
        _ = layout.Activate("console");

        // A float, over them.
        _ = layout.Float("assets", new Rectangle(350.0f, 70.0f, 220.0f, 160.0f));
        return layout;
    }

    /// Viewport: a cube drawn into the widget's targets, under the page's note.
    private void FillViewport()
    {
        Node? host = FindById(m_shellNode, "viewport-host");
        if (host == null)
        {
            return;
        }

        m_viewport = new Viewport();
        m_viewport.AddClass("viewport-scene");

        // Under the note.
        _ = host.AddChildAt(m_viewport, 0);
        m_viewport.HostIn(m_guiHost!);
        m_viewport.OnRender = (viewport, encoder, frameIndex) =>
        {
            uint width = viewport.RenderWidth;
            uint height = viewport.RenderHeight;
            float aspect = (float)width / System.Math.Max(height, 1u);
            Float4x4 projection = Float4x4.PerspectiveFovRH(1.0f, aspect, 0.1f, 100.0f);
            Float4x4 view = Float4x4.LookAtRH(
                m_camera.Position, m_camera.Position + m_camera.Forward, m_camera.Up);
            Float4x4 model = Float4x4.RotationY(m_spin) * Float4x4.RotationX(m_spin * 0.5f);

            // Row vectors: v * M * V * P.
            m_cube.Render(
                encoder,
                viewport.ColorView,
                viewport.DepthView,
                width,
                height,
                viewport.LinearClearColor,
                model * view * projection,
                frameIndex);
        };

        m_root!.OnCommand("viewport.reset", (ref CommandEvent e) => ResetCamera());
        m_root.OnCommand("viewport.fit", (ref CommandEvent e) =>
        {
            // A fixed 16:9 picture letterboxed in the widget, or the widget's own pixels.
            bool fixedSize = m_viewport.FitMode != FitMode.Letterbox;
            m_viewport.SetFixedResolution(fixedSize ? 1280u : 0u, fixedSize ? 720u : 0u);
            m_viewport.FitMode = fixedSize ? FitMode.Letterbox : FitMode.Stretch;
            if (FindById(m_shellNode, "viewport-fit") is Button button)
            {
                button.Text = fixedSize ? "Follow the widget" : "Letterbox at 16:9";
            }
        });

        ResetCamera();
    }

    /// Drag and drop: the cards are sources, the bins targets; the hand takes cards, the discard
    /// pile refuses aces with a reason; the chip goes nowhere.
    private void FillDragAndDrop()
    {
        Label? said = ById<Label>(m_shellNode, "dnd-said");
        string[] cards = ["dnd-ace", "dnd-king", "dnd-chip"];
        foreach (string id in cards)
        {
            Node? card = FindById(m_shellNode, id);
            if (card == null)
            {
                continue;
            }

            bool chip = id == "dnd-chip";

            // Ctrl+Shift+D or the pad's North picks it up.
            card.TabFocusable = true;
            Label? label = card as Label;
            card.SetDragSource(r =>
            {
                r.Payload.Type = chip ? "chip" : "card";
                r.Payload.Label = (label != null) ? label.Text : string.Empty;
                r.Payload.Value = r.Payload.Label;
                return true;
            });

            card.SetOnDragEnd(r =>
            {
                if (label == null)
                {
                    return;
                }

                // The card goes where it was dropped (a move), or a copy of it does.
                if ((r.Target != null) && (r.Effect == DropEffect.Move))
                {
                    _ = r.Target.ChildHost.AddChild(label);
                }
                else if ((r.Target != null) && (r.Effect == DropEffect.Copy))
                {
                    Label copy = new Label
                    {
                        Text = label.Text,
                    };

                    copy.AddClass("dnd-card");
                    _ = r.Target.ChildHost.AddChild(copy);
                }

                if (said == null)
                {
                    return;
                }

                string how = "dropped nowhere";
                if (r.Cancelled)
                {
                    how = "cancelled";
                }
                else if (r.Effect == DropEffect.Copy)
                {
                    how = "copied";
                }
                else if (r.Effect == DropEffect.Move)
                {
                    how = "moved";
                }
                else if (r.Effect == DropEffect.Link)
                {
                    how = "linked";
                }

                said.Text = string.Create(
                    CultureInfo.InvariantCulture, $"{label.Text}: {how}");
            });
        }

        string[] targets = ["dnd-hand", "dnd-discard", "dnd-files"];
        foreach (string id in targets)
        {
            Node? target = FindById(m_shellNode, id);
            if (target != null)
            {
                // A keyboard drag goes where the focus goes.
                target.TabFocusable = true;
            }
        }

        Node? hand = FindById(m_shellNode, "dnd-hand");
        hand?.SetOnDragQuery(q =>
        {
            if (q.Payload.Type != "card")
            {
                return;
            }

            q.Accept();
            q.Reason = (q.Effect == DropEffect.Copy)
                ? "Copy it to the hand"
                : "Move it to the hand";
        });

        // Files from the OS: the files pile takes them; dropped anywhere else, the GUI's own
        // handler says so.
        Node? files = FindById(m_shellNode, "dnd-files");
        if (files != null)
        {
            files.DropTypes = "files";
            _ = files.AddEventListener(EventType.Drop, e =>
            {
                if ((e is not DragEvent drag) || (said == null))
                {
                    return;
                }

                List<string> paths = [];
                Events.DroppedPaths(drag.Payload, paths);
                if (paths.Count != 0)
                {
                    said.Text = string.Create(
                        CultureInfo.InvariantCulture,
                        $"Dropped {paths.Count} file(s), the first {paths[0]}");
                }
            });
        }

        m_root!.EventDispatcher!.SetOnFileDrop((paths, at) =>
        {
            if (said != null)
            {
                said.Text = string.Create(
                    CultureInfo.InvariantCulture,
                    $"{paths.Count} file(s) dropped where nothing takes them");
            }

            return true;
        });

        string[] piles = ["dnd-long", "dnd-hidden"];
        foreach (string id in piles)
        {
            Node? pile = FindById(m_shellNode, id);
            if (pile != null)
            {
                pile.DropTypes = "card";
            }
        }

        Node? discard = FindById(m_shellNode, "dnd-discard");
        discard?.SetOnDragQuery(q =>
        {
            if (q.Payload.Type != "card")
            {
                return;
            }

            if (q.Payload.Label.StartsWith("Ace", StringComparison.Ordinal))
            {
                q.Refuse("The discard pile takes no aces");
            }
            else
            {
                q.Accept(DropEffect.Move);
                q.Reason = "Discard it";
            }
        });
    }

    /// Data views over native models.
    private void FillDataViews()
    {
        Node? listHost = FindById(m_shellNode, "views-list");
        if (listHost != null)
        {
            m_listModel = new StringListModel();
            List<string> rows = [];
            for (int i = 0; i < 500; i++)
            {
                rows.Add(string.Create(CultureInfo.InvariantCulture, $"Row {i}"));
            }

            m_listModel.SetItems(rows.ToArray());
            StringListModel model = m_listModel;

            // F2 renames a row.
            model.Editable = true;
            ListView list = new ListView
            {
                Size = new Float2(320.0f, 180.0f),
                Font = m_font,
                RowHeight = 24.0f,
                Model = model,

                // Rows drag to reorder.
                DragType = "row",
            };

            Label? picked = ById<Label>(m_shellNode, "views-picked");
            list.SetOnSelectionChanged(index =>
            {
                if ((picked != null) && index.IsValid)
                {
                    picked.Text = string.Create(
                        CultureInfo.InvariantCulture, $"picked: {model.ItemAt(index.Row)}");
                }
            });

            list.SetOnActivated(index =>
            {
                if ((picked != null) && index.IsValid)
                {
                    picked.Text = string.Create(
                        CultureInfo.InvariantCulture, $"activated: {model.ItemAt(index.Row)}");
                }
            });

            _ = listHost.AddChild(list);
            if (FindById(m_shellNode, "views-insert") is Button insert)
            {
                insert.SetOnClick(() =>
                {
                    m_insertedRows++;
                    model.InsertItem(
                        0,
                        string.Create(
                            CultureInfo.InvariantCulture, $"Inserted {m_insertedRows}"));
                });
            }
        }

        Node? tableHost = FindById(m_shellNode, "views-table");
        if (tableHost != null)
        {
            m_tableModel = new TableModel();
            m_tableModel.SetColumns(["Name", "Score"]);
            string[] names = ["Ivy", "Cara", "Bo", "Ada", "Eve", "Dan"];
            long[] scores = [42, 7, 91, 15, 68, 30];
            for (int i = 0; i < 6; i++)
            {
                Variant[] cells = [new Variant(names[i]), new Variant(scores[i])];
                m_tableModel.AddRow(cells);
            }

            // F2 edits a name.
            m_tableModel.Editable = true;
            m_tableProxy = new SortingProxyModel(m_tableModel);
            TableView table = new TableView
            {
                Size = new Float2(320.0f, 180.0f),
                Font = m_font,
                RowHeight = 24.0f,

                // A header click sorts through the proxy (the model's sort capability).
                Model = m_tableProxy,
                ColumnWidthsText = "60% auto",
            };

            _ = tableHost.AddChild(table);
        }

        Node? treeHost = FindById(m_shellNode, "views-tree");
        if (treeHost != null)
        {
            m_treeModel = new TreeModel();
            int code = m_treeModel.AddNode(TreeModel.Root, "Code");
            int experimental = m_treeModel.AddNode(code, "Experimental");
            _ = m_treeModel.AddNode(experimental, "GUI");
            _ = m_treeModel.AddNode(experimental, "GUI.Sandbox");
            int foundation = m_treeModel.AddNode(code, "Foundation");
            _ = m_treeModel.AddNode(foundation, "VG");
            _ = m_treeModel.AddNode(foundation, "Script");
            int data = m_treeModel.AddNode(TreeModel.Root, "Data");
            _ = m_treeModel.AddNode(data, "Assets");
            TreeView tree = new TreeView
            {
                Size = new Float2(320.0f, 180.0f),
                Font = m_font,
                RowHeight = 24.0f,
                Model = m_treeModel,

                // Nodes drag onto and beside others.
                DragType = "node",
            };

            tree.ExpandItem(0);
            _ = treeHost.AddChild(tree);
        }
    }

    /// A menu item's action: it says what was picked through the data (`what` is a literal).
    private System.Action MenuSaid(string what)
    {
        DataModel data = m_gui!.Data;
        return () => data.Set("menu", what);
    }

    /// Menus: a menu bar and a context menu, each saying what was picked through the data.
    private void FillMenus()
    {
        Node? barHost = FindById(m_shellNode, "menus-bar");
        if (barHost != null)
        {
            MenuBar bar = new MenuBar
            {
                Size = new Float2(590.0f, 28.0f),
                Font = m_font,
            };

            Menu file = bar.AddMenu("File");
            _ = file.AddItem("New", MenuSaid("File > New"));
            _ = file.AddItem("Open...", MenuSaid("File > Open"));
            file.AddSeparator();
            _ = file.AddItem("Close", MenuSaid("File > Close"));
            Menu edit = bar.AddMenu("Edit");
            edit.AddItem("Undo", MenuSaid("Edit > Undo")).Shortcut = "Ctrl+Z";
            edit.AddItem("Redo", MenuSaid("Edit > Redo")).Shortcut = "Ctrl+Y";
            Menu insert = edit.AddSubMenu("Insert");
            _ = insert.AddItem("Image", MenuSaid("Edit > Insert > Image"));
            _ = insert.AddItem("Table", MenuSaid("Edit > Insert > Table"));
            Menu view = bar.AddMenu("View");
            DataModel data = m_gui!.Data;
            _ = view.AddCheckItem(
                "Show grid", true, on => data.Set("menu", on ? "grid on" : "grid off"));
            _ = barHost.AddChild(bar);
        }

        Node? area = FindById(m_shellNode, "menus-context");
        if (area != null)
        {
            for (int i = 0; i < area.ChildCount; i++)
            {
                Node? hint = area.GetChildAt(i);
                if (hint != null)
                {
                    // The hint lets the click reach the box.
                    hint.HitTestVisible = false;
                }
            }

            m_contextMenu = new Menu
            {
                Font = m_font,
            };

            m_contextMenu.SetWidth(200.0f);
            m_contextMenu.AddItem("Cut", MenuSaid("context > Cut")).Shortcut = "Ctrl+X";
            m_contextMenu.AddItem("Copy", MenuSaid("context > Copy")).Shortcut = "Ctrl+C";
            m_contextMenu.AddSeparator();
            Menu more = m_contextMenu.AddSubMenu("More");
            more.Font = m_font;
            more.SetWidth(140.0f);
            _ = more.AddItem("Rename", MenuSaid("context > More > Rename"));
            Menu menu = m_contextMenu;

            // A right release, a long press or Shift+F10 asks for it.
            _ = area.AddEventListener(EventType.ContextMenu, e =>
            {
                if (e is not MouseEvent mouse)
                {
                    return;
                }

                e.Handled = true;
                menu.Open(area, area.RootNode!.ConvertToNodeSpace(mouse.Position));
            });
        }
    }

    private void RegisterDockPanel(string id, string title, DockClosePolicy close, string line)
    {
        int index = m_dockPanels.Count;
        m_dockPanels.Add(id);
        string policy = close switch
        {
            DockClosePolicy.Hide => "closing hides it, its content kept",
            DockClosePolicy.Rebuild =>
                "closing lets its content go; shown again, it is made anew",
            _ => "closing forgets it, its place too",
        };

        bool closable = id != "scene";
        string note = closable ? policy : "it cannot be closed";
        DockPanelDescription description = new DockPanelDescription
        {
            Id = id,
            Title = title,
            Close = close,
            Closable = closable,
            Default = new DockDefault(id, id == "scene", DockSide.End, 0.25f),
            Factory = () =>
            {
                m_dockMade[index]++;
                Panel content = new Panel();
                content.AddClass("dock-content");
                content.EditLayoutStyle(s => s.Direction = FlexDirection.Column);
                string made = string.Create(
                    CultureInfo.InvariantCulture,
                    $"Made {m_dockMade[index]} time{((m_dockMade[index] == 1) ? "" : "s")}.");
                string[] lines = [line, note, made];
                foreach (string l in lines)
                {
                    Label label = new Label
                    {
                        Text = l,
                    };

                    _ = content.AddChild(label);
                }

                return content;
            },
        };

        _ = m_dock!.Register(description);
    }

    private void FillDocking(Node host)
    {
        Docking.DefineDockingCommands(m_gui!);
        m_dock = new DockController();
        RegisterDockPanel(
            "scene",
            "Scene",
            DockClosePolicy.Hide,
            "The central stack: it stays when every tab leaves it.");
        RegisterDockPanel(
            "hierarchy", "Hierarchy", DockClosePolicy.Hide, "World, Camera, Light, Cube.");
        RegisterDockPanel(
            "inspector", "Inspector", DockClosePolicy.Hide, "The cube: position 0 0 0, spin 1.");
        RegisterDockPanel("console", "Console", DockClosePolicy.Rebuild, "> ready");
        RegisterDockPanel("log", "Log", DockClosePolicy.Hide, "Loaded the sandbox.");
        RegisterDockPanel(
            "assets", "Assets", DockClosePolicy.Destroy, "cube.glb, sky.png, theme.css.");
        _ = m_dock.Adopt(DefaultDockLayout());
        m_dockArea = new DockArea();
        _ = host.AddChild(m_dockArea);
        m_dockArea.Show(m_dock);

        m_root!.OnCommand("docking.reset", (ref CommandEvent e) =>
        {
            // The default layout's float stands in the area's units: adopted there, then taken
            // back to its own window when floats are.
            bool own = m_dockWindows != null;
            SetDockWindows(false);
            _ = m_dock!.Adopt(DefaultDockLayout());
            SetDockWindows(own);
        });

        // The floats in the area or in OS windows of their own, where the host opens windows.
        m_root.OnCommand("docking.os-windows", (ref CommandEvent e) => SetDockWindows(m_dockWindows == null));
        m_root.OnCommand("docking.show-closed", (ref CommandEvent e) =>
        {
            foreach (string id in m_dockPanels)
            {
                if (m_dock!.Layout.StackOf(id) == Docking.NoDock)
                {
                    _ = m_dock.Show(id);
                }
            }
        });

        m_root.OnCommand("docking.register", (ref CommandEvent e) =>
        {
            if (m_dock!.Describe("profiler") == null)
            {
                RegisterDockPanel(
                    "profiler",
                    "Profiler",
                    DockClosePolicy.Hide,
                    "Registered late: it fills the place the layout kept for it.");
            }
        });

        // What a torn tab leaves, both to try: its strip closing up, or it dimmed in place (the
        // page's sheet, for every dock space in the area: the floats' too).
        m_root.OnCommand("docking.torn-tab", (ref CommandEvent e) =>
        {
            if (host is not UIWidget holder)
            {
                return;
            }

            bool dim = holder.HasClass("torn-close");
            if (dim)
            {
                holder.RemoveClass("torn-close");
            }
            else
            {
                holder.AddClass("torn-close");
            }

            Node? page = host.Parent?.Parent;
            if ((page != null) && (FindById(page, "docking-torn") is Button button))
            {
                button.Text = dim ? "A torn tab dims" : "A torn tab closes up";
            }
        });
    }

    /// The Docking page's floats in OS windows of their own (`own`), or in the area. A window's
    /// root is styled as the page is, its sheet scoped to the page reaching no other root.
    private void SetDockWindows(bool own)
    {
        if ((m_dockArea == null) || (own == (m_dockWindows != null)))
        {
            return;
        }

        if (own)
        {
            if (!m_guiHost!.CanOpenWindows)
            {
                return;
            }

            m_dockWindows = new DockHostWindows(m_guiHost, m_dockArea);
            m_dockWindows.SetOnRootMade(root =>
            {
                foreach (Page page in m_pages)
                {
                    if (page.Id != "docking")
                    {
                        continue;
                    }

                    StyleSheet sheet = new StyleSheet();
                    CSSParser.Parse(page.Sheet, "pages/docking.css", sheet);
                    m_styles!.SetSubtreeSheet(root, sheet);
                }
            });

            m_dockArea.SetWindows(m_dockWindows);
            if (m_dockArea.Windows == null)
            {
                // A window would not open: the floats stayed in the area.
                m_dockWindows = null;
            }
        }
        else
        {
            m_dockArea.SetWindows(null);
            m_dockWindows = null;
        }

        if (FindById(m_root, "docking-windows") is Button button)
        {
            button.Text = (m_dockWindows != null)
                ? "Floats in OS windows"
                : "Floats in the window";
        }
    }

    private void OpenWindow()
    {
        if (m_floating == null)
        {
            // A window to drag by its title and resize from its corner, holding tabs.
            m_floating = new Window
            {
                Size = new Float2(340.0f, 280.0f),
                Title = "A floating window",
                Font = m_font,
            };

            TabView tabs = new TabView
            {
                Font = m_font,
            };

            tabs.EditLayoutStyle(s => s.Grow = 1.0f);
            _ = m_floating.Content.AddChild(tabs);
            string[] names = ["First", "Second", "Third"];
            string[] bodies =
            [
                "Tabs switch the page below them.",
                "Drag the title bar to move the window.",
                "Drag the bottom-right corner to resize it.",
            ];

            for (int i = 0; i < 3; i++)
            {
                Node page = tabs.AddPage(names[i]);
                Label body = new Label
                {
                    Padding = new Thickness(12.0f),
                    Font = m_font,
                    WhiteSpace = TextWhiteSpace.Normal,
                    Text = bodies[i],
                };

                body.AddClass("text");
                _ = page.AddChild(body);
            }
        }

        // The button toggles it, opening it in the middle each time; closed (its close button, or
        // this), it opens there again.
        if (m_floating.Parent != null)
        {
            m_floating.Close();
        }
        else
        {
            m_floating.Open(m_root!);
        }
    }

    private void ShowMessage()
    {
        m_dialog ??= new MessageBox
        {
            Font = m_font,
        };

        m_dialog.Configure(
            "A message box",
            "A modal dialog: the page behind it takes no clicks until it is answered.",
            MessageBox.Buttons.Ok);
        m_dialog.OpenModal(m_root!);
    }

    /// The Viewport page's camera, framing the cube.
    private void ResetCamera()
    {
        m_camera.Position = new Float3(0.0f, 0.0f, 4.5f);
        m_camera.Yaw = 0.0f;
        m_camera.Pitch = 0.0f;
        m_camera.MoveSpeed = 4.0f;
        m_camera.FastSpeed = 12.0f;
    }
}
