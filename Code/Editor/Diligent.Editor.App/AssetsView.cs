using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Pipeline.Core;

namespace Diligent.Editor.App;

// The Assets panel, over its markup (Data/Editor/Assets.xml) as the mock draws it: the project's
// source content, the content database the truth. The group tree on the left (folders, Content at the
// top); the toolbar's breadcrumb where it is; the group's subgroups then its assets on the right, as
// tiles or a list (kept per project), each by its type's glyph (its category's tint; a tile's
// thumbnail in its place once there is one, drawn again when it arrives), its name, what it is, its
// cook badge and a star when a favourite. The search looks in the group shown and every group under
// it (Content: the whole project), by name or a guid's start, each match saying where it is, and is
// kept when another group is chosen, so a search narrows by picking where to look; a whole guid
// selects its asset. The type filter keeps one type. With nothing to show it says what is so and
// offers the way on (clear the search, show every type). Enter or a double click opens an asset or
// enters a group; Reveal shows an asset where it lives. A drag of the selection carries its assets
// (AssetDrag) to a slot; dropped on a group's row, a group in the tree or a breadcrumb segment, they
// move into that group (AssetOperations.MoveTo), the drag saying "Move into ..." over a group, or why
// not (all there already, a name taken there). It builds again when the database's shape moves,
// however the change came, and when a cook moves the badges.
//
// Beside Content, the project's code as it is on disk (CodeTree), browsed as Content is: a Code node,
// the game's code, before Content and a Plugins node, its local plugins, after it, when it has that
// folder (the top nodes by name). The tree holds the code folders only, closed but the top ones; a
// folder chosen shows its folders then its files on the right, the breadcrumb following (Code >
// Enemies). Enter or a double click enters a folder or opens a file where the Code Editor preference
// says. A code row's menu opens it, or in the other editor, reveals it in the file manager or copies
// its path; the empty area's reveals or copies the folder shown. The search looks in the folder shown
// and under it, by name; the type filter is Content's and hides while code is shown. Code rows do not
// drag, rename or delete.
//
// Its verbs are AssetOperations', the ones an agent's delete takes too: an asset's menu (open,
// rename, duplicate, copy its guid or path, pin it, always export it; cook, rebuild or delete the
// selection holding it), a group's row's, and the shown group's (New from the creators, New Group,
// Import... of files picked with the OS's dialog, cook or rebuild it, or all at the top). Delete asks
// first, naming what goes. F2 or the menus' Rename edit a row's name or a tree group's in place,
// through their models: a refused name says why and keeps the edit open.

/// What the Assets panel works over.
public sealed class AssetsViewServices
{
    /// The project, the favourites, the project's editor store, and the page registry that knows an
    /// asset's type by the name its instance stores. Borrowed.
    public EditorContext? Context;

    /// The badges; null: none. Borrowed.
    public EditorCookService? Cook;

    /// A type's glyph; null: generic ones. Borrowed.
    public EditorIcons? Icons;

    /// Rename, duplicate, delete, cook; null: no menus and no edits in place. Borrowed.
    public AssetOperations? Operations;

    /// An asset opened (its page).
    public System.Action<Instance>? Open { get; set; }

    /// Opens a code asset in the built-in editor, whichever editor the user prefers; unset: no Open
    /// in Built-in Editor item.
    public System.Action<Instance>? OpenBuiltIn { get; set; }

    /// An asset's picture (the thumbnails'), borrowed, null while there is none; unset: glyphs only.
    /// A picture that arrives later is told through the context's thumbnail listeners.
    public Func<Guid, Drawable?>? Picture { get; set; }

    /// Runs a creator into a group under a name (empty: the creator's own), as File &gt; New's
    /// create-and-open does; unset: no New menu.
    public System.Action<AssetCreator, Group, string>? Create { get; set; }

    /// Asks for a name (the name prompt) before something new is made; unset: what is made takes a
    /// name of its own ("Group", "Group.2"), as in a test.
    public System.Action<NameRequest>? AskName { get; set; }

    /// Asks for files to import into a group (the OS's picker); unset: no Import....
    public System.Action<Group>? Import { get; set; }

    /// The project's code folders as a tree; unset, or null: no code nodes.
    public Func<CodeTree?>? Code { get; set; }

    /// Opens a file of the project's code (a path on disk) where the Code Editor preference says,
    /// or in the built-in editor when asked; unset: code files do not open.
    public System.Action<string, bool>? OpenCode { get; set; }

    /// Whether the Code Editor preference is an outside editor; unset: the built-in one.
    public Func<bool>? CodeOpensOutside { get; set; }

    /// Hands a path on disk to the desktop: a file to the program it opens with, a folder to the
    /// file manager; unset: no such items.
    public System.Action<string>? OpenPath { get; set; }
}

[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "The GUI tree owns the windows, menus and grids this holds: the Beef kept a " +
        "reference beside the tree's own, and what this type does as it goes is close them, " +
        "which its own teardown already does.")]
public sealed class AssetsView
{
    /// Its markup, under the data root.
    public const string MarkupPath = "Editor/Assets.xml";

    /// What the top group is called: it has no name of its own.
    public const string TopGroup = "Content";

    private const float TileWidth = 96.0f;

    private const float TileHeight = 92.0f;

    /// A group's row id has it; an asset's never does.
    private const ulong GroupBit = 1UL << 62;

    /// A code file's or folder's row id has it.
    private const ulong CodeBit = 1UL << 63;

    private const ulong IdBits = ~(GroupBit | CodeBit);

    /// What starts a breadcrumb id of a code folder: no group's path does.
    private const char CodeCrumb = '/';

    private readonly Node? m_content;

    private readonly AssetsViewServices m_services;

    private readonly List<Row> m_rows = [];

    /// By the tree's node id.
    private readonly List<Group?> m_treeGroups = [];

    /// By the tree's node id: a code node's entry.
    private readonly List<CodeEntry?> m_treeCode = [];

    /// The code tree the tree was built from, and its version then.
    private CodeTree? m_codeTree;
    private int m_codeVersion;

    /// The code folder shown on the right, by its path within the project (Code/Enemies); null while
    /// a group of Content is. Found again in the code tree whenever it is reached.
    private string? m_codeFolder;

    /// The code tree's version the rows were collected at, while they are a code folder's.
    private int m_rowsCodeVersion;

    /// The code folders shown open, by path; a top one is open when it first shows.
    private readonly HashSet<string> m_codeOpen = [];
    private readonly HashSet<string> m_codeTopsShown = [];

    private readonly GroupTreeModel m_groupModel;

    private readonly RowModel m_model;

    // The content's: the tree holds them.
    private readonly TreeView? m_tree;
    private readonly ListView? m_list;
    private readonly BreadcrumbBar? m_crumbs;

    /// The open menu (the type filter's, a row's, the group's), while it is ours.
    private Menu? m_menu;

    /// The last delete asked about, while it is ours (a test answers it).
    private MessageBox? m_confirm;

    // The menus' and the Delete key's listeners on the list, the tree and the state.
    private readonly uint m_listMenuListener;
    private readonly uint m_listKeyListener;
    private readonly uint m_treeMenuListener;
    private readonly uint m_treeKeyListener;
    private readonly uint m_stateMenuListener;

    /// The context's thumbnail listener; 0: none.
    private ulong m_pictureListener;

    /// The database it shows (the project's), and the group: compared, reached only while the
    /// database's revision says they are still there.
    private ContentDatabase? m_db;
    private Group? m_current;

    /// The revision it built at; none yet, so the first Refresh builds.
    private ulong m_dbRevision = ulong.MaxValue;
    private ulong m_cookRevision;

    /// The database and revision the rows were collected at: a row is reached only while both hold,
    /// so a delete between a write and the next Refresh never reaches a stale instance.
    private ContentDatabase? m_rowsDb;
    private ulong m_rowsRevision;

    private string m_search = string.Empty;

    /// The type kept (as instances store its name, or its short name); empty: every type.
    private string m_type = string.Empty;

    private bool m_tiles = true;

    /// Over its frame `content` (the markup's: its parts by id); null content shows nothing.
    [RequiresUnreferencedCode("Reaches AssetsView.BindCell, which reflects; see open question 6.")]
    public AssetsView(AssetsViewServices services, Node? content)
    {
        ArgumentNullException.ThrowIfNull(services);
        m_services = services;
        m_content = content;
        m_model = new RowModel(this);
        m_groupModel = new GroupTreeModel(this);
        if (m_content == null)
        {
            return;
        }

        m_tree = Find<TreeView>("assets-groups");
        if (m_tree != null)
        {
            m_tree.Model = m_groupModel;

            // The user's choice only: a selection from code reports nothing.
            m_tree.SetOnSelectionChanged(index =>
            {
                CodeEntry? code = TreeCodeAt(index);
                if (code != null)
                {
                    _ = NavigateCode(code.Path);
                    return;
                }

                long node = index.InternalId;
                if ((node >= 0) && (node < m_treeGroups.Count))
                {
                    Navigate(m_treeGroups[(int)node]);
                }
            });

            // A code folder's menu, or the group it shows (a right press has selected the one under
            // it); Delete deletes the group.
            m_treeMenuListener = m_tree.AddEventListener(EventType.ContextMenu, e =>
            {
                CodeEntry? code = SelectedTreeCode();
                if (code != null)
                {
                    ShowCodeMenu(m_tree, ((MouseEvent)e).Position, code, false);
                }
                else if ((m_services.Operations != null) && (m_current != null)
                    && Contains(m_current))
                {
                    ShowGroupMenu(m_tree, ((MouseEvent)e).Position, m_current, true);
                }

                e.Handled = true;
            });

            m_treeKeyListener = m_tree.AddEventListener(EventType.KeyDown, e =>
            {
                KeyEvent key = (KeyEvent)e;

                // The tree's own: an edit's field keeps its Delete.
                if ((e.Target == m_tree) && ((KeyCode)key.KeyCode == KeyCode.Delete)
                    && (key.Modifiers == 0) && (SelectedTreeCode() == null)
                    && (m_current != null) && Contains(m_current))
                {
                    ConfirmDeleteGroup(m_current);
                    e.Handled = true;
                }
            });
        }

        m_list = Find<ListView>("assets-content");
        if (m_list != null)
        {
            RowFactory rows = new RowFactory
            {
                TypeOf = index => m_tiles ? 0u : 1u,
                Create = type => new AssetCell(type == 0),
                Bind = (cell, index) => BindCell(cell, index.Row),
            };
            m_list.SetRowFactory(rows);
            m_list.Model = m_model;
            m_list.SetOnActivated(index => OpenRow(index.Row));
            m_list.DragType = AssetDrag.PayloadType;
            m_list.SetOnDragPayload(DragPayloadFor);

            // A row's menu, or the group's where no row is; Delete asks to delete the selection.
            m_listMenuListener = m_list.AddEventListener(EventType.ContextMenu, e =>
            {
                Float2 at = ((MouseEvent)e).Position;
                ShowMenuAt(m_list, at, m_list.ItemAt(at));
                e.Handled = true;
            });

            m_listKeyListener = m_list.AddEventListener(EventType.KeyDown, e =>
            {
                KeyEvent key = (KeyEvent)e;

                // The list's own: an edit's field keeps its Delete.
                if ((e.Target == m_list) && ((KeyCode)key.KeyCode == KeyCode.Delete)
                    && (key.Modifiers == 0))
                {
                    DeleteSelection();
                    e.Handled = true;
                }
            });
        }

        UIWidget? state = Find<UIWidget>("assets-state");
        if (state != null)
        {
            m_stateMenuListener = state.AddEventListener(EventType.ContextMenu, e =>
            {
                ShowMenuAt(state, ((MouseEvent)e).Position, -1);
                e.Handled = true;
            });
        }

        m_crumbs = Find<BreadcrumbBar>("assets-crumbs");
        if (m_crumbs != null)
        {
            m_crumbs.SetOnNavigate(item =>
            {
                if (IsCodeCrumb(item.Id))
                {
                    _ = NavigateCode(item.Id[1..]);
                }
                else
                {
                    Navigate(GroupAt(item.Id));
                }
            });

            // Assets dropped on a segment (the current one takes none) move up into that group; a
            // code folder's takes none.
            m_crumbs.SetSegmentDropTypes(AssetDrag.PayloadType);
            m_crumbs.SetOnSegmentDrop((item, payload, effect) =>
            {
                Group? group = IsCodeCrumb(item.Id) ? null : GroupAt(item.Id);
                if (group != null)
                {
                    _ = Take(payload, group);
                }
            });
        }

        Find<TextField>("assets-search")?.SetOnTextChanging(
            text => Search(new string(text)));
        OnClick("assets-clear-search", () => SetSearch(string.Empty));
        OnClick("assets-types", ShowTypeMenu);
        OnClick("assets-tiles", () => SetTiles(true));
        OnClick("assets-list", () => SetTiles(false));
        OnClick("assets-state-verb", StateVerb);
        ShowLayout();

        // A picture that arrives redraws the cells (the one showing it among them).
        if ((m_services.Context != null) && (m_services.Picture != null))
        {
            m_pictureListener = m_services.Context.AddThumbnailListener(id => m_model.Changed());
        }
    }

    /// Its frame.
    public Node? Content => m_content;

    /// The group it shows, or showed last before a code folder; null without a project.
    public Group? CurrentGroup => m_current;

    /// The code folder it shows, by its path within the project (Code/Enemies); null while it shows
    /// a group.
    public string? CodeFolder => m_codeFolder;

    public string SearchText => m_search;

    public string TypeFilter => m_type;

    public bool ShowsTiles => m_tiles;

    /// The rows shown, by their place: a group's or an asset's.
    public int RowCount => RowsLive ? m_rows.Count : 0;

    public ListView? List => m_list;

    public TreeView? Tree => m_tree;

    public BreadcrumbBar? Crumbs => m_crumbs;

    /// The type filter's menu while it is open, for a test.
    public Menu? TypeMenu => ((m_menu != null) && m_menu.IsOpen) ? m_menu : null;

    /// The open menu (the type filter's, a row's, the group's), for a test.
    public Menu? OpenMenu => ((m_menu != null) && m_menu.IsOpen) ? m_menu : null;

    /// The delete asked about while it is open, for a test.
    public MessageBox? OpenConfirm => ((m_confirm != null) && m_confirm.IsOpen) ? m_confirm : null;

    public bool ShowsState
    {
        get
        {
            UIWidget? state = Find<UIWidget>("assets-state");
            return (state != null) && state.Displayed;
        }
    }

    public string StateTitle => Find<Label>("assets-state-title")?.Text ?? string.Empty;

    /// The rows are of the database as it is now, and a code folder's of the code tree as it is.
    private bool RowsLive
    {
        get
        {
            ContentDatabase? db = Sources();
            if ((db != m_rowsDb) || ((db != null) && (db.Revision != m_rowsRevision)))
            {
                return false;
            }

            return (m_codeFolder == null)
                || ((m_codeTree != null) && (m_codeTree.Version == m_rowsCodeVersion));
        }
    }

    /// The tree is of the database as it is now: its groups are reached only while it is.
    private bool TreeLive
    {
        get
        {
            ContentDatabase? db = Sources();
            return (db != null) && (db == m_db) && (db.Revision == m_dbRevision);
        }
    }

    /// Once a frame: builds again when the project, its database's shape or the badges moved.
    [RequiresUnreferencedCode("Reaches AssetsView.Rebuild, which reflects; see open question 6.")]
    public void Refresh()
    {
        ContentDatabase? db = Sources();
        ulong revision = (db != null) ? db.Revision : 0;
        ulong cooked = (m_services.Cook != null) ? m_services.Cook.Revision : 0;
        CodeTree? code = m_services.Code?.Invoke();
        if ((db != m_db) || (revision != m_dbRevision))
        {
            Rebuild();
        }
        else if ((code != m_codeTree) || ((code != null) && (code.Version != m_codeVersion)))
        {
            BuildTree();
            if (m_codeFolder != null)
            {
                // The folder shown, or the nearest one still there.
                ShowCodeFolder(m_codeFolder);
            }
        }
        else if (cooked != m_cookRevision)
        {
            m_cookRevision = cooked;

            // The badges.
            m_model.Changed();
        }
    }

    /// Builds the tree and the content again from the database, keeping where it is, the selection
    /// and the scroll where they still are.
    [RequiresUnreferencedCode("Reaches AssetsView.ShowTypeButton, which reflects; see open question 6.")]
    public void Rebuild()
    {
        ContentDatabase? db = Sources();
        if (db != m_db)
        {
            // Another project (or none): back to its top, as it opens, in its own view. The rows
            // point into the old database, which may be gone: they go before anything resets the
            // list (LoadTiles does), since the list reads the rows it keeps selected.
            m_rows.Clear();
            m_db = db;
            m_current = null;
            m_codeFolder = null;
            m_search = string.Empty;
            m_type = string.Empty;
            TextField? search = Find<TextField>("assets-search");
            if (search != null)
            {
                search.Text = string.Empty;
            }

            ShowTypeButton();
            LoadTiles();
        }

        m_dbRevision = (db != null) ? db.Revision : 0;
        m_cookRevision = (m_services.Cook != null) ? m_services.Cook.Revision : 0;
        if ((m_current == null) || !Contains(m_current))
        {
            m_current = db?.RootGroup;
        }

        BuildTree();
        if (m_codeFolder != null)
        {
            ShowCodeFolder(m_codeFolder);
            return;
        }

        BuildRows();
    }

    /// Shows `group`'s content (with a search, its matches in it and under it: the search is kept),
    /// its tree row selected, the breadcrumb following.
    [RequiresUnreferencedCode("Reaches AssetsView.BuildRows, which reflects; see open question 6.")]
    public void Navigate(Group? group)
    {
        if (!Contains(group))
        {
            return;
        }

        m_current = group;
        m_codeFolder = null;
        SelectTreeGroup(group!);
        BuildRows();
    }

    /// Shows the code folder at `path` (within the project: Code/Enemies): its folders then its
    /// files (with a search, the files matching in it and under it: the search is kept), its tree
    /// row selected and the folders around it open, the breadcrumb following. False when the code
    /// tree has no such folder.
    [RequiresUnreferencedCode("Reaches AssetsView.BuildRows, which reflects; see open question 6.")]
    public bool NavigateCode(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        CodeEntry? folder = m_codeTree?.Find(path);
        if ((folder == null) || !folder.IsFolder)
        {
            return false;
        }

        m_codeFolder = folder.Path;
        SelectTreeCode(folder);
        BuildRows();
        return true;
    }

    /// Shows the asset `id` where it lives: its group (the search and the type filter cleared), it
    /// selected and in view. False when the project has no such asset.
    [RequiresUnreferencedCode("Reaches AssetsView.ShowTypeButton, which reflects; see open question 6.")]
    public bool Reveal(Guid id)
    {
        Instance? instance = Sources()?.GetInstance(id);
        if (instance == null)
        {
            return false;
        }

        m_type = string.Empty;
        ShowTypeButton();
        if (m_search.Length > 0)
        {
            // Where it lives, not among a search's matches.
            SetSearch(string.Empty);
        }

        Navigate(instance.OwningGroup);
        for (int row = 0; row < m_rows.Count; row++)
        {
            if ((m_rows[row].Instance == instance) && (m_list != null))
            {
                m_list.SelectedItem = row;
            }
        }

        return true;
    }

    /// Looks in every group for assets whose name holds `text` (any case) or whose guid starts with
    /// it (AssetFilter); a whole guid selects its asset. Empty shows the group again.
    [RequiresUnreferencedCode("Reaches AssetsView.Search, which reflects; see open question 6.")]
    public void SetSearch(string text)
    {
        TextField? search = Find<TextField>("assets-search");
        if (search != null)
        {
            search.Text = text;
        }

        Search(text);
    }

    /// Keeps only the assets of the type named `typeName` (in full, as instances store it, or short:
    /// AssetTypeNames.Matches); empty: every type.
    [RequiresUnreferencedCode("Reaches AssetsView.ShowTypeButton, which reflects; see open question 6.")]
    public void SetTypeFilter(string typeName)
    {
        m_type = typeName;
        ShowTypeButton();
        BuildRows();
    }

    /// Tiles or a list, kept with the project.
    public void SetTiles(bool tiles)
    {
        if (m_tiles == tiles)
        {
            return;
        }

        m_tiles = tiles;
        EditorContext? context = m_services.Context;
        Diligent.Settings.Settings? store = context?.ProjectEditorSettings;
        if (store != null)
        {
            store.Section<EditorAssetBrowserSettings>().GridMode = tiles;
            store.MarkChanged<EditorAssetBrowserSettings>();
            context!.RequestProjectEditorSettingsSave();
        }

        ShowLayout();
    }

    public string RowName(int row)
    {
        if (!RowsLive || (row < 0) || (row >= m_rows.Count))
        {
            return string.Empty;
        }

        Row shown = m_rows[row];
        if (shown.Group != null)
        {
            return shown.Group.Name;
        }

        return (shown.Code != null) ? shown.Code.Name : shown.Instance!.Name;
    }

    public Group? RowGroup(int row) =>
        (RowsLive && (row >= 0) && (row < m_rows.Count)) ? m_rows[row].Group : null;

    public Instance? RowAsset(int row) =>
        (RowsLive && (row >= 0) && (row < m_rows.Count)) ? m_rows[row].Instance : null;

    /// A code row's file or folder; null for a group's or an asset's.
    public CodeEntry? RowCode(int row) =>
        (RowsLive && (row >= 0) && (row < m_rows.Count)) ? m_rows[row].Code : null;

    /// Opens an asset's page or a code file, or enters a group or a code folder (Enter, a double
    /// click).
    [RequiresUnreferencedCode("Reaches AssetsView.Navigate and AssetsView.NavigateCode, which reflect; see open question 6.")]
    public void OpenRow(int row)
    {
        if (!RowsLive || (row < 0) || (row >= m_rows.Count))
        {
            return;
        }

        Group? group = m_rows[row].Group;
        CodeEntry? code = m_rows[row].Code;
        if (group != null)
        {
            Navigate(group);
        }
        else if (code != null)
        {
            if (code.IsFolder)
            {
                _ = NavigateCode(code.Path);
            }
            else
            {
                OpenCode(code.Path, false);
            }
        }
        else if ((m_rows[row].Instance != null) && (m_services.Open != null))
        {
            m_services.Open(m_rows[row].Instance!);
        }
    }

    /// The selected assets, in their order (groups left out), added to `outAssets`.
    public void SelectedAssets(List<Instance> outAssets)
    {
        ArgumentNullException.ThrowIfNull(outAssets);
        if ((m_list == null) || !RowsLive)
        {
            return;
        }

        for (int row = 0; row < m_rows.Count; row++)
        {
            if ((m_rows[row].Instance != null) && m_list.IsItemSelected(row))
            {
                outAssets.Add(m_rows[row].Instance!);
            }
        }
    }

    /// The menu `row` would show (-1: the group's own), opened at the list's corner.
    [RequiresUnreferencedCode("Reaches AssetsView.ShowMenuAt, which reflects; see open question 6.")]
    public void ShowMenuFor(int row)
    {
        if (m_list != null)
        {
            ShowMenuAt(m_list, m_list.ConvertToWorldSpace(new Float2(4.0f, 4.0f)), row);
        }
    }

    /// Asks to delete the selected assets, else the selected group's row (Delete).
    [RequiresUnreferencedCode("Reaches AssetsView.ConfirmDeleteGroup, which reflects; see open question 6.")]
    public void DeleteSelection()
    {
        if ((m_services.Operations == null) || (m_list == null) || !RowsLive)
        {
            return;
        }

        List<Instance> selected = [];
        SelectedAssets(selected);
        if (selected.Count > 0)
        {
            List<Guid> ids = [];
            foreach (Instance instance in selected)
            {
                ids.Add(instance.Id);
            }

            ConfirmDelete(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(ids));
            return;
        }

        Group? group = RowGroup(m_list.SelectedItem);
        if (group != null)
        {
            ConfirmDeleteGroup(group);
        }
    }

    /// The panel may hold the content past this view: what of it calls back here goes first. What
    /// the Beef's destructor did.
    public void Detach()
    {
        if (m_pictureListener != 0)
        {
            m_services.Context!.RemoveThumbnailListener(m_pictureListener);
            m_pictureListener = 0;
        }

        if ((m_menu != null) && m_menu.IsOpen)
        {
            m_menu.Close();
        }

        // An open question would answer into a view that has gone.
        if ((m_confirm != null) && m_confirm.IsOpen)
        {
            m_confirm.Close();
        }

        if (m_list != null)
        {
            if (m_list.IsEditing)
            {
                // Its commit would reach the models going.
                _ = m_list.EndEdit(false);
            }

            _ = m_list.RemoveEventListener(m_listMenuListener);
            _ = m_list.RemoveEventListener(m_listKeyListener);
            m_list.Model = null;
            m_list.SetRowFactory(null);
            m_list.SetOnActivated(null);
            m_list.SetOnDragPayload(null);
        }

        if (m_tree != null)
        {
            if (m_tree.IsEditing)
            {
                _ = m_tree.EndEdit(false);
            }

            _ = m_tree.RemoveEventListener(m_treeMenuListener);
            _ = m_tree.RemoveEventListener(m_treeKeyListener);
            m_tree.Model = null;
            m_tree.SetOnSelectionChanged(null);
        }

        UIWidget? state = Find<UIWidget>("assets-state");
        if (state != null)
        {
            _ = state.RemoveEventListener(m_stateMenuListener);
        }

        if (m_crumbs != null)
        {
            m_crumbs.SetOnNavigate(null);
            m_crumbs.SetOnSegmentDrop(null);
        }

        Find<TextField>("assets-search")?.SetOnTextChanging(null);
        foreach (string id in (string[])["assets-clear-search", "assets-types", "assets-tiles",
            "assets-list", "assets-state-verb"])
        {
            OnClick(id, null);
        }
    }

    /// A code row's id: from its path, with the code bit.
    private static ulong IdOf(CodeEntry code) =>
        ((ulong)(uint)code.Path.GetHashCode(StringComparison.Ordinal) & IdBits) | CodeBit;

    /// A row's id: an asset's from its guid, a group's from its path, with the group bit.
    private static ulong IdOf(Group? group, Instance? instance)
    {
        if (group != null)
        {
            return ((ulong)(uint)group.GetPath().GetHashCode(StringComparison.Ordinal) & IdBits)
                | GroupBit;
        }

        Span<byte> bytes = stackalloc byte[16];
        _ = instance!.Id.TryWriteBytes(bytes);
        ulong low = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(bytes);
        ulong high = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(bytes[8..]);
        return (low ^ (high * 31)) & IdBits;
    }

    /// Whether a breadcrumb id is a code folder's.
    private static bool IsCodeCrumb(string id) => (id.Length > 0) && (id[0] == CodeCrumb);

    /// Where `group` is as the user reads it ("Content", "Content/Models/Town").
    private static string ShownPath(Group group) =>
        (group.Parent == null) ? TopGroup : (TopGroup + "/" + group.GetPath());

    /// The guids of the assets `payload` carries, in order, added to `outIds`; false when it carries
    /// none.
    private static bool DraggedIds(DragPayload payload, List<Guid> outIds)
    {
        List<AssetDrag> assets = [];
        if (!AssetDrag.ReadAll(payload, assets))
        {
            return false;
        }

        foreach (AssetDrag asset in assets)
        {
            outIds.Add(asset.Id);
        }

        return true;
    }

    private ContentDatabase? Sources() => m_services.Context?.Project?.SourceDb;

    /// Whether `group` is in the project's tree now (compared, never reached until found).
    private bool Contains(Group? group)
    {
        ContentDatabase? db = Sources();
        if ((db == null) || (group == null))
        {
            return false;
        }

        List<Group> pending = [db.RootGroup];
        while (pending.Count > 0)
        {
            Group at = pending[^1];
            pending.RemoveAt(pending.Count - 1);
            if (at == group)
            {
                return true;
            }

            foreach (Group child in at.Groups)
            {
                pending.Add(child);
            }
        }

        return false;
    }

    /// A group by its breadcrumb id (its path; empty: the top).
    private Group? GroupAt(string path)
    {
        Group? group = Sources()?.RootGroup;
        int at = 0;
        while ((group != null) && (at < path.Length))
        {
            int end = at;
            while ((end < path.Length) && (path[end] != '/'))
            {
                end++;
            }

            group = group.GetGroup(path.AsSpan(at, end - at));
            at = end + 1;
        }

        return group;
    }

    /// The type an instance's type name names; null when none does.
    [RequiresUnreferencedCode("Reaches EditorPageRegistry.ResolveType, which reflects; see open question 6.")]
    private Type? TypeOf(string typeName) => m_services.Context?.Pages.ResolveType(typeName);

    /// What a type is called to the user: its [DisplayName], else its short name.
    [RequiresUnreferencedCode("Reaches AssetsView.TypeOf, which reflects; see open question 6.")]
    private string KindOf(string typeName)
    {
        DisplayNameAttribute? shown = TypeOf(typeName)?.GetCustomAttribute<DisplayNameAttribute>();
        return (shown != null) ? shown.Name : AssetTypeNames.Short(typeName);
    }

    [RequiresUnreferencedCode("Reaches AssetsView.BuildRows, which reflects; see open question 6.")]
    private void Search(string text)
    {
        if (m_search == text)
        {
            return;
        }

        m_search = text;
        BuildRows();
    }

    private bool Matches(Instance instance)
    {
        if ((m_type.Length > 0) && !AssetTypeNames.Matches(instance.TypeName, m_type))
        {
            return false;
        }

        return (m_search.Length == 0) || AssetFilter.Matches(instance, m_search);
    }

    // The tree: a node per group, the top one Content, all open; a node per code folder, the top ones
    // Code and Plugins; the top nodes by name, so Code comes first.
    private void BuildTree()
    {
        if (m_tree == null)
        {
            return;
        }

        // The code folders open as the user left them.
        for (int node = 0; node < m_treeCode.Count; node++)
        {
            CodeEntry? entry = m_treeCode[node];
            if ((entry != null) && entry.IsFolder)
            {
                if (m_tree.IsIdExpanded((ulong)node))
                {
                    _ = m_codeOpen.Add(entry.Path);
                }
                else
                {
                    _ = m_codeOpen.Remove(entry.Path);
                }
            }
        }

        m_groupModel.Clear();
        m_treeGroups.Clear();
        m_treeCode.Clear();
        m_codeTree = m_services.Code?.Invoke();
        m_codeVersion = (m_codeTree != null) ? m_codeTree.Version : 0;
        List<CodeEntry> tops = [];
        foreach (string folder in CodeTree.Folders)
        {
            CodeEntry? top = m_codeTree?.Root(folder);
            if (top != null)
            {
                if (m_codeTopsShown.Add(top.Path))
                {
                    _ = m_codeOpen.Add(top.Path);
                }

                tops.Add(top);
            }
        }

        tops.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        ContentDatabase? db = Sources();
        bool contentAdded = db == null;
        foreach (CodeEntry top in tops)
        {
            if (!contentAdded && (string.CompareOrdinal(TopGroup, top.Name) < 0))
            {
                AddTreeGroup(db!.RootGroup, TreeModel.Root);
                contentAdded = true;
            }

            AddTreeCode(top, TreeModel.Root);
        }

        if (!contentAdded)
        {
            AddTreeGroup(db!.RootGroup, TreeModel.Root);
        }

        // Every group is open; a code folder as it was.
        for (int node = 0; node < m_treeGroups.Count; node++)
        {
            CodeEntry? entry = m_treeCode[node];
            m_tree.SetIdExpanded((ulong)node,
                (m_treeGroups[node] != null) || ((entry != null) && m_codeOpen.Contains(entry.Path)));
        }

        // A code folder shown is selected by whoever shows it, once it is found again.
        if ((m_current != null) && (m_codeFolder == null))
        {
            SelectTreeGroup(m_current);
        }
    }

    private void AddTreeGroup(Group group, int parent)
    {
        int node = m_groupModel.AddNode(parent,
            (group.Parent == null) ? TopGroup : group.Name);
        m_groupModel.SetIcon(node, GroupIcons.Of(group));
        Pad(node);
        m_treeGroups[node] = group;
        foreach (Group child in group.Groups)
        {
            AddTreeGroup(child, node);
        }
    }

    /// A code folder and the folders in it; their files show on the right.
    private void AddTreeCode(CodeEntry entry, int parent)
    {
        int node = m_groupModel.AddNode(parent, entry.Name);
        m_groupModel.SetIcon(node, CodeIcon(entry));
        Pad(node);
        m_treeCode[node] = entry;
        foreach (CodeEntry child in entry.Children)
        {
            if (child.IsFolder)
            {
                AddTreeCode(child, node);
            }
        }
    }

    /// Both node tables reach `node`.
    private void Pad(int node)
    {
        while (m_treeGroups.Count <= node)
        {
            m_treeGroups.Add(null);
        }

        while (m_treeCode.Count <= node)
        {
            m_treeCode.Add(null);
        }
    }

    private static string CodeIcon(CodeEntry entry)
    {
        if (entry.IsFolder)
        {
            return GroupIcons.Folder;
        }

        return entry.Name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            ? "Editor/Icons/script.svg"
            : "Editor/Icons/file.svg";
    }

    /// The code folder `folder`'s tree row selected, the folders around it opened so it is an item;
    /// from code, so no navigation follows.
    private void SelectTreeCode(CodeEntry folder)
    {
        if (m_tree == null)
        {
            return;
        }

        for (CodeEntry? around = folder.Parent; around != null; around = around.Parent)
        {
            _ = m_codeOpen.Add(around.Path);
        }

        int found = -1;
        for (int node = 0; node < m_treeCode.Count; node++)
        {
            CodeEntry? entry = m_treeCode[node];
            if (entry == null)
            {
                continue;
            }

            if (m_codeOpen.Contains(entry.Path) && !m_tree.IsIdExpanded((ulong)node))
            {
                m_tree.SetIdExpanded((ulong)node, true);
            }

            if (string.Equals(entry.Path, folder.Path, StringComparison.Ordinal))
            {
                found = node;
            }
        }

        for (int item = 0; (found >= 0) && (item < m_tree.GetItemCount()); item++)
        {
            if (m_tree.GetItemIndex(item).InternalId == found)
            {
                m_tree.SelectedItem = item;
            }
        }
    }

    /// The code folder at `path` shown again after the code tree changed, or the nearest folder
    /// around it still there; with none, the group shown before it.
    [RequiresUnreferencedCode("Reaches AssetsView.BuildRows, which reflects; see open question 6.")]
    private void ShowCodeFolder(string path)
    {
        string at = path;
        while (at.Length > 0)
        {
            if (NavigateCode(at))
            {
                return;
            }

            int slash = at.LastIndexOf('/');
            at = (slash < 0) ? string.Empty : at[..slash];
        }

        m_codeFolder = null;
        if ((m_current == null) || !Contains(m_current))
        {
            m_current = Sources()?.RootGroup;
        }

        if (m_current != null)
        {
            SelectTreeGroup(m_current);
        }

        BuildRows();
    }

    /// Its tree row selected; from code, so no navigation follows.
    private void SelectTreeGroup(Group group)
    {
        if (m_tree == null)
        {
            return;
        }

        for (int node = 0; node < m_treeGroups.Count; node++)
        {
            if (m_treeGroups[node] != group)
            {
                continue;
            }

            for (int item = 0; item < m_tree.GetItemCount(); item++)
            {
                if (m_tree.GetItemIndex(item).InternalId == node)
                {
                    // Every group is open: each is an item.
                    m_tree.SelectedItem = item;
                }
            }
        }
    }

    // The content: the group's subgroups, then its assets; a search's matches from every group; a
    // code folder's folders then files, or a search's matching files under it; then the breadcrumb
    // and the state.
    [RequiresUnreferencedCode("Reaches AssetsView.ShowState, which reflects; see open question 6.")]
    private void BuildRows()
    {
        m_rows.Clear();
        ContentDatabase? db = Sources();
        CodeEntry? folder = (m_codeFolder != null) ? m_codeTree?.Find(m_codeFolder) : null;
        if (folder != null)
        {
            if (m_search.Length > 0)
            {
                CollectCodeMatches(folder);
            }
            else
            {
                foreach (CodeEntry child in folder.Children)
                {
                    m_rows.Add(new Row(child));
                }
            }
        }
        else if ((db != null) && (m_current != null))
        {
            if (m_search.Length > 0)
            {
                CollectMatches(m_current);
            }
            else
            {
                if (m_type.Length == 0)
                {
                    foreach (Group child in m_current.Groups)
                    {
                        m_rows.Add(new Row(child, null));
                    }
                }

                foreach (Instance instance in m_current.Instances)
                {
                    if (Matches(instance))
                    {
                        m_rows.Add(new Row(null, instance));
                    }
                }
            }
        }

        m_rowsDb = db;
        m_rowsRevision = (db != null) ? db.Revision : 0;
        m_rowsCodeVersion = (m_codeTree != null) ? m_codeTree.Version : 0;
        m_model.Reset();

        // A whole guid typed or pasted names one asset: it is selected, so Enter opens it.
        if ((m_list != null) && AssetFilter.AsGuid(m_search, out Guid typed))
        {
            for (int row = 0; row < m_rows.Count; row++)
            {
                if ((m_rows[row].Instance != null) && (m_rows[row].Instance!.Id == typed))
                {
                    m_list.SelectedItem = row;
                    break;
                }
            }
        }

        Button? clear = Find<Button>("assets-clear-search");
        if (clear != null)
        {
            // Keeps its place: the field does not jump.
            clear.Visible = m_search.Length > 0;
        }

        // The type filter is Content's, and only assets drag.
        Button? types = Find<Button>("assets-types");
        if (types != null)
        {
            types.Displayed = m_codeFolder == null;
        }

        if (m_list != null)
        {
            m_list.DragType = (m_codeFolder == null) ? AssetDrag.PayloadType : string.Empty;
        }

        ShowCrumbs();
        ShowState();
    }

    /// The files under `folder` whose name holds the search (any case), folder by folder.
    private void CollectCodeMatches(CodeEntry folder)
    {
        foreach (CodeEntry child in folder.Children)
        {
            if (!child.IsFolder && child.Name.Contains(m_search, StringComparison.OrdinalIgnoreCase))
            {
                m_rows.Add(new Row(child));
            }
        }

        foreach (CodeEntry child in folder.Children)
        {
            if (child.IsFolder)
            {
                CollectCodeMatches(child);
            }
        }
    }

    private void CollectMatches(Group group)
    {
        foreach (Instance instance in group.Instances)
        {
            if (Matches(instance))
            {
                m_rows.Add(new Row(null, instance));
            }
        }

        foreach (Group child in group.Groups)
        {
            CollectMatches(child);
        }
    }

    private void ShowCrumbs()
    {
        if (m_crumbs == null)
        {
            return;
        }

        List<BreadcrumbItem> items = [];
        CodeEntry? folder = (m_codeFolder != null) ? m_codeTree?.Find(m_codeFolder) : null;
        if (folder != null)
        {
            // Code > Enemies; assets are not dropped on code.
            List<CodeEntry> folders = [];
            for (CodeEntry? at = folder; at != null; at = at.Parent)
            {
                folders.Add(at);
            }

            for (int i = folders.Count; i > 0; i--)
            {
                CodeEntry entry = folders[i - 1];
                items.Add(new BreadcrumbItem(CodeCrumb + entry.Path, entry.Name, entry.Path));
            }

            m_crumbs.SetSegmentDropTypes(string.Empty);
            m_crumbs.SetItems(items);
            return;
        }

        List<Group> chain = [];
        for (Group? at = m_current; at != null; at = at.Parent)
        {
            chain.Add(at);
        }

        for (int i = chain.Count; i > 0; i--)
        {
            Group group = chain[i - 1];
            items.Add(new BreadcrumbItem(group.GetPath(),
                (group.Parent == null) ? TopGroup : group.Name, ShownPath(group)));
        }

        m_crumbs.SetSegmentDropTypes(AssetDrag.PayloadType);
        m_crumbs.SetItems(items);
    }

    [RequiresUnreferencedCode("Reaches AssetsView.KindOf, which reflects; see open question 6.")]
    private void ShowState()
    {
        bool none = m_rows.Count == 0;
        if (m_list != null)
        {
            m_list.Displayed = !none;
        }

        UIWidget? state = Find<UIWidget>("assets-state");
        if (state != null)
        {
            state.Displayed = none;
        }

        if (!none)
        {
            return;
        }

        string icon = "Editor/Icons/folder-open.svg";
        string title;
        string text = string.Empty;
        string verb = string.Empty;
        if (Sources() == null)
        {
            title = "No project is open";
        }
        else if (m_codeFolder != null)
        {
            if (m_search.Length > 0)
            {
                icon = "Editor/Icons/search.svg";
                title = string.Create(CultureInfo.InvariantCulture,
                    $"Nothing matches {m_search} in {m_codeFolder}");
                verb = "Clear the search";
            }
            else
            {
                title = string.Create(CultureInfo.InvariantCulture,
                    $"Nothing in {m_codeFolder} yet");
            }
        }
        else if (m_search.Length > 0)
        {
            icon = "Editor/Icons/search.svg";
            title = ((m_current != null) && (m_current != Sources()!.RootGroup))
                ? string.Create(CultureInfo.InvariantCulture,
                    $"Nothing matches {m_search} in {ShownPath(m_current)}")
                : string.Create(CultureInfo.InvariantCulture, $"Nothing matches {m_search}");
            verb = "Clear the search";
        }
        else if (m_type.Length > 0)
        {
            icon = "Editor/Icons/filter.svg";
            title = string.Create(CultureInfo.InvariantCulture, $"No {KindOf(m_type)} here");
            verb = "Show every type";
        }
        else
        {
            title = string.Create(CultureInfo.InvariantCulture,
                $"Nothing in {((m_current != null) ? ShownPath(m_current) : TopGroup)} yet");
            text = "Create an asset or import files into it.";
        }

        GUI.Image? image = Find<GUI.Image>("assets-state-icon");
        if (image != null)
        {
            image.Source = icon;
        }

        Label? titleLabel = Find<Label>("assets-state-title");
        if (titleLabel != null)
        {
            titleLabel.Text = title;
        }

        Label? textLabel = Find<Label>("assets-state-text");
        if (textLabel != null)
        {
            textLabel.Text = text;
            textLabel.Displayed = text.Length > 0;
        }

        Button? button = Find<Button>("assets-state-verb");
        if (button != null)
        {
            button.Text = verb;
            button.Displayed = verb.Length > 0;
        }
    }

    [RequiresUnreferencedCode("Reaches AssetsView.SetTypeFilter, which reflects; see open question 6.")]
    private void StateVerb()
    {
        if (m_search.Length > 0)
        {
            SetSearch(string.Empty);
        }
        else if (m_type.Length > 0)
        {
            SetTypeFilter(string.Empty);
        }
    }

    // The cell for a row, as it shows now.
    [RequiresUnreferencedCode("Reaches AssetsView.TypeOf, which reflects; see open question 6.")]
    private void BindCell(Node node, int index)
    {
        if ((node is not AssetCell cell) || !RowsLive || (index < 0) || (index >= m_rows.Count))
        {
            return;
        }

        Row row = m_rows[index];
        AssetCell.Shown shown = new AssetCell.Shown();
        StringBuilder kind = new StringBuilder();
        if (row.Code != null)
        {
            // A file or folder on disk: its name and glyph; a search's match says where it is.
            shown.Group = row.Code.IsFolder;
            shown.Glyph = CodeIcon(row.Code);
            shown.Name = row.Code.Name;
            if ((m_search.Length > 0) && (row.Code.Parent != null))
            {
                _ = kind.Append("in ").Append(row.Code.Parent.Path);
            }
        }
        else if (row.Group != null)
        {
            shown.Group = true;
            shown.Glyph = GroupIcons.Of(row.Group);

            // Its folder says what it is.
            shown.Name = row.Group.Name;
            shown.AlwaysExported = (m_services.Operations != null)
                && m_services.Operations.IsAlwaysExported(row.Group);
        }
        else
        {
            Instance instance = row.Instance!;
            shown.Name = instance.Name;
            _ = kind.Append(KindOf(instance.TypeName));
            if (m_search.Length > 0)
            {
                _ = kind.Append(" in ").Append(ShownPath(instance.OwningGroup));
            }

            if (m_services.Icons != null)
            {
                Type? type = TypeOf(instance.TypeName);
                if (type != null)
                {
                    TypeIcon icon = m_services.Icons.For(type, "Asset");
                    shown.Glyph = icon.Source;
                    shown.GlyphClass = icon.Class;
                }
            }

            if (shown.Glyph.Length == 0)
            {
                shown.Glyph = "Editor/Icons/file.svg";
            }

            shown.Favourite = (m_services.Context != null)
                && m_services.Context.IsFavorite(instance.Id);
            shown.AlwaysExported = (m_services.Operations != null)
                && m_services.Operations.IsAlwaysExported(instance.Id);
            if (m_services.Picture != null)
            {
                shown.Picture = m_services.Picture(instance.Id);
            }

            if (m_services.Cook != null)
            {
                switch (m_services.Cook.BadgeFor(instance))
                {
                    case CookBadge.Cooked:
                        shown.Badge = "Cooked";
                        shown.BadgeClass = "success";
                        break;
                    case CookBadge.Missing:
                        shown.Badge = "Stale";
                        shown.BadgeClass = "warning";
                        break;
                    case CookBadge.Failed:
                        shown.Badge = "Failed";
                        shown.BadgeClass = "danger";
                        break;

                    // Its plugin is not loaded (the Console says which).
                    case CookBadge.Skipped:
                        shown.Badge = "Skipped";
                        shown.BadgeClass = "info";
                        break;
                    default:
                        break;
                }
            }
        }

        shown.Kind = kind.ToString();
        cell.Show(shown);
    }

    // Tiles or a list, the toggles saying which.
    private void ShowLayout()
    {
        if (m_list != null)
        {
            m_list.LayoutMode = m_tiles ? ItemLayout.Grid : ItemLayout.List;
            if (m_tiles)
            {
                m_list.CellWidth = TileWidth;
                m_list.CellHeight = TileHeight;
                m_list.RemoveClass("asset-list");
                m_list.AddClass("asset-tiles");
            }
            else
            {
                m_list.RemoveClass("asset-tiles");
                m_list.AddClass("asset-list");
            }

            // The rows' kind follows.
            m_model.Reset();
        }

        Check("assets-tiles", m_tiles);
        Check("assets-list", !m_tiles);
        Button? clear = Find<Button>("assets-clear-search");
        if (clear != null)
        {
            clear.Visible = m_search.Length > 0;
        }
    }

    // The project's saved choice (tiles when it saved none).
    private void LoadTiles()
    {
        m_tiles = m_services.Context?.ProjectEditorSettings?
            .Find<EditorAssetBrowserSettings>()?.GridMode ?? true;
        ShowLayout();
    }

    /// The type filter's button: checked while it keeps a type, its tooltip saying which.
    [RequiresUnreferencedCode("Reaches AssetsView.KindOf, which reflects; see open question 6.")]
    private void ShowTypeButton()
    {
        Button? types = Find<Button>("assets-types");
        if (types == null)
        {
            return;
        }

        if (m_type.Length == 0)
        {
            types.RemoveClass("checked");
            types.Tooltip = "Filter by type";
            return;
        }

        types.AddClass("checked");
        types.Tooltip = string.Create(CultureInfo.InvariantCulture,
            $"Showing {KindOf(m_type)} only");
    }

    // The type filter: every type the project's assets have, by what each is called (then by name,
    // where two are called alike).
    [RequiresUnreferencedCode("Reaches AssetsView.KindOf, which reflects; see open question 6.")]
    private void ShowTypeMenu()
    {
        Button? anchor = Find<Button>("assets-types");
        ContentDatabase? db = Sources();
        if ((anchor == null) || (db == null))
        {
            return;
        }

        List<TypeChoice> choices = [];
        List<Group> pending = [db.RootGroup];
        while (pending.Count > 0)
        {
            Group group = pending[^1];
            pending.RemoveAt(pending.Count - 1);
            foreach (Instance instance in group.Instances)
            {
                bool known = false;
                foreach (TypeChoice offered in choices)
                {
                    known = known || (offered.Name == instance.TypeName);
                }

                if (known)
                {
                    continue;
                }

                choices.Add(new TypeChoice
                {
                    Name = instance.TypeName,
                    Kind = KindOf(instance.TypeName),
                });
            }

            foreach (Group child in group.Groups)
            {
                pending.Add(child);
            }
        }

        choices.Sort((a, b) =>
        {
            int byKind = string.CompareOrdinal(a.Kind, b.Kind);
            return (byKind != 0) ? byKind : string.CompareOrdinal(a.Name, b.Name);
        });

        Menu menu = NewMenu();
        MenuItem every = menu.AddItem("Every type", () => SetTypeFilter(string.Empty));
        every.Checkable = true;
        every.SetCheckedSilently(m_type.Length == 0);
        menu.AddSeparator();
        foreach (TypeChoice choice in choices)
        {
            string typeName = choice.Name;
            MenuItem item = menu.AddItem(choice.Kind, () => SetTypeFilter(typeName));
            item.Checkable = true;
            item.SetCheckedSilently((m_type.Length > 0)
                && AssetTypeNames.Matches(choice.Name, m_type));
        }

        menu.OpenBelow(anchor, anchor);
    }

    /// A row's new name, from the list's edit: false (said) when it is refused.
    private bool RenameRow(int row, string name)
    {
        AssetOperations? ops = m_services.Operations;
        if ((ops == null) || !RowsLive || (row < 0) || (row >= m_rows.Count))
        {
            return false;
        }

        Group? group = m_rows[row].Group;
        if (group != null)
        {
            return RenameGroup(group, name);
        }

        if (m_rows[row].Instance == null)
        {
            return false;
        }

        StringBuilder why = new StringBuilder();
        if (ops.Rename(m_rows[row].Instance!.Id, name, why))
        {
            return true;
        }

        Warn(why.ToString());
        return false;
    }

    /// A group's new name, from a row's or the tree's edit: false (said) when it is refused.
    private bool RenameGroup(Group group, string name)
    {
        AssetOperations? ops = m_services.Operations;
        if (ops == null)
        {
            return false;
        }

        StringBuilder why = new StringBuilder();
        if (ops.RenameGroup(group, name, why))
        {
            return true;
        }

        Warn(why.ToString());
        return false;
    }

    private void Warn(string text) =>
        m_services.Context?.Notify(NoticeKind.Warning, text);

    /// The code entry a tree index is; null for a group's, or none.
    private CodeEntry? TreeCodeAt(ModelIndex index)
    {
        long node = index.InternalId;
        return ((m_codeTree != null) && (m_codeTree.Version == m_codeVersion) && (node >= 0)
            && (node < m_treeCode.Count))
            ? m_treeCode[(int)node]
            : null;
    }

    /// The code entry selected in the tree; null when a group is, or nothing.
    private CodeEntry? SelectedTreeCode()
    {
        int item = (m_tree == null) ? -1 : m_tree.SelectedItem;
        return (item < 0) ? null : TreeCodeAt(m_tree!.GetItemIndex(item));
    }

    // A code file's or folder's: open a file (where the preference says, or in the other editor) or
    // a folder's row (`row`; the tree's and the one shown are open already), reveal it in the file
    // manager, copy its path within the project.
    [RequiresUnreferencedCode("Reaches AssetsView.NavigateCode, which reflects; see open question 6.")]
    private void ShowCodeMenu(Node owner, Float2 at, CodeEntry entry, bool row)
    {
        string path = entry.Path;
        Menu menu = NewMenu();
        if (entry.IsFolder && row)
        {
            _ = menu.AddItem("Open", () => _ = NavigateCode(path));
            menu.AddSeparator();
        }
        else if (!entry.IsFolder && (m_services.OpenCode != null))
        {
            _ = menu.AddItem("Open", () => OpenCode(path, false));
            if (m_services.CodeOpensOutside?.Invoke() == true)
            {
                _ = menu.AddItem("Open in Built-in Editor", () => OpenCode(path, true));
            }
            else if (m_services.OpenPath != null)
            {
                _ = menu.AddItem("Open in Outside Editor",
                    () => m_services.OpenPath(OnDisk(path)));
            }

            menu.AddSeparator();
        }

        if (m_services.OpenPath != null)
        {
            string folder = entry.IsFolder ? path : entry.Parent?.Path ?? path;
            _ = menu.AddItem("Reveal in File Manager", () => m_services.OpenPath(OnDisk(folder)));
        }

        _ = menu.AddItem("Copy Path", () => CopyText(path, "path"));

        // A menu opens in the root's space.
        menu.Open(owner, owner.RootNode.ConvertToNodeSpace(at));
    }

    /// Opens a code file by its path within the project.
    private void OpenCode(string path, bool builtIn)
    {
        string? directory = m_services.Context?.Project?.Directory;
        if ((m_services.OpenCode != null) && (directory != null))
        {
            m_services.OpenCode(OnDisk(path), builtIn);
        }
    }

    private string OnDisk(string path) =>
        Diligent.Core.IO.Path.Join(m_services.Context?.Project?.Directory ?? string.Empty, path);

    /// The group a tree node shows, while the tree is live; null otherwise.
    private Group? TreeGroupAt(ModelIndex index)
    {
        if (!TreeLive)
        {
            return null;
        }

        long node = index.InternalId;
        return ((node >= 0) && (node < m_treeGroups.Count)) ? m_treeGroups[(int)node] : null;
    }

    private Instance? FindAsset(Guid id) => Sources()?.GetInstance(id);

    private void OpenAsset(Guid id)
    {
        Instance? instance = FindAsset(id);
        if ((instance != null) && (m_services.Open != null))
        {
            m_services.Open(instance);
        }
    }

    /// The menu a new one replaces closed and let go; the new one is m_menu.
    private Menu NewMenu()
    {
        if ((m_menu != null) && m_menu.IsOpen)
        {
            m_menu.Close();
        }

        m_menu = new Menu();
        return m_menu;
    }

    /// A menu's action on `group`, which finds it again by its path when it runs (gone by then:
    /// nothing).
    private System.Action OnGroup(Group group, System.Action<Group> act)
    {
        string path = group.GetPath();
        return () =>
        {
            Group? found = GroupAt(path);
            if (found != null)
            {
                act(found);
            }
        };
    }

    /// A row's menu at `at` (world space, a pointer's), or the shown group's or code folder's where
    /// no row is.
    [RequiresUnreferencedCode("Reaches AssetsView.ShowCodeMenu and AssetsView.ShowGroupMenu, which reflect; see open question 6.")]
    private void ShowMenuAt(Node owner, Float2 at, int row)
    {
        if (m_codeFolder != null)
        {
            bool isRow = RowsLive && (row >= 0) && (row < m_rows.Count);
            CodeEntry? code = isRow ? m_rows[row].Code : m_codeTree?.Find(m_codeFolder);
            if (code != null)
            {
                ShowCodeMenu(owner, at, code, isRow);
            }

            return;
        }

        if ((m_services.Operations == null) || (Sources() == null))
        {
            return;
        }

        if (RowsLive && (row >= 0) && (row < m_rows.Count))
        {
            Group? group = m_rows[row].Group;
            if (group != null)
            {
                ShowGroupMenu(owner, at, group, false, m_rows[row].Id);
            }
            else
            {
                ShowAssetMenu(owner, at, row);
            }
        }
        else if ((m_current != null) && Contains(m_current))
        {
            ShowGroupMenu(owner, at, m_current, true);
        }
    }

    // An asset's: what acts on one (open, rename, duplicate, copy, pin, export) on it, what acts on
    // many (cook, rebuild, delete) on the selection holding it, else on it alone.
    private void ShowAssetMenu(Node owner, Float2 at, int row)
    {
        Guid id = m_rows[row].Instance!.Id;
        ulong rowId = m_rows[row].Id;
        List<Guid> targets = [];
        List<Instance> selected = [];
        SelectedAssets(selected);
        foreach (Instance instance in selected)
        {
            targets.Add(instance.Id);
        }

        if (!targets.Contains(id))
        {
            targets.Clear();
            targets.Add(id);
        }

        AssetOperations ops = m_services.Operations!;
        Menu menu = NewMenu();
        _ = menu.AddItem("Open", () => OpenAsset(id));
        if ((m_services.OpenBuiltIn != null) && EditorCodeOpener.IsCode(m_rows[row].Instance!))
        {
            _ = menu.AddItem("Open in Built-in Editor", () =>
            {
                Instance? instance = FindAsset(id);
                if (instance != null)
                {
                    m_services.OpenBuiltIn(instance);
                }
            });
        }

        menu.AddSeparator();
        menu.AddItem("Rename", () => BeginRename(rowId)).Shortcut = "F2";
        _ = menu.AddItem("Duplicate", () => _ = ops.Duplicate(id));
        menu.AddSeparator();

        // The OS clipboard: the guid as a script writes it (hyphened, no braces) and the content
        // path, for pasting into scripts and docs.
        _ = menu.AddItem("Copy GUID",
            () => CopyText(id.ToString("D", CultureInfo.InvariantCulture), "GUID"));
        _ = menu.AddItem("Copy Path", () =>
        {
            Instance? instance = FindAsset(id);
            if (instance != null)
            {
                CopyText(instance.GetPath(), "path");
            }
        });

        bool favourite = (m_services.Context != null) && m_services.Context.IsFavorite(id);
        _ = menu.AddItem(favourite ? "Unpin Favourite" : "Pin as Favourite", () =>
        {
            m_services.Context?.ToggleFavorite(id);

            // Its star.
            m_model.Changed();
        });

        MenuItem always = menu.AddItem("Always Export", () =>
        {
            ops.ToggleAlwaysExport(id);

            // Its mark.
            m_model.Changed();
        });
        always.Checkable = true;
        always.SetCheckedSilently(ops.IsAlwaysExported(id));
        menu.AddSeparator();
        int count = targets.Count;
        List<Guid> cooks = [.. targets];
        _ = menu.AddItem((count == 1)
                ? "Cook"
                : string.Create(CultureInfo.InvariantCulture, $"Cook {count} Assets"),
            () => ops.Cook(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(cooks),
                false));
        List<Guid> rebuilds = [.. targets];
        _ = menu.AddItem((count == 1)
                ? "Rebuild"
                : string.Create(CultureInfo.InvariantCulture, $"Rebuild {count} Assets"),
            () => ops.Cook(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(rebuilds),
                true));
        menu.AddSeparator();
        List<Guid> deletes = [.. targets];
        menu.AddItem((count == 1)
                ? "Delete..."
                : string.Create(CultureInfo.InvariantCulture, $"Delete {count} Assets..."),
            () => ConfirmDelete(System.Runtime.InteropServices.CollectionsMarshal
                .AsSpan(deletes))).Shortcut = "Del";

        // A menu opens in the root's space.
        menu.Open(owner, owner.RootNode.ConvertToNodeSpace(at));
    }

    // A group's: a row's, or the one shown (`shown`), which also makes new things in it. The top
    // group is neither renamed, flagged nor deleted, and cooks everything.
    [RequiresUnreferencedCode("Reaches AssetsView.Navigate, which reflects; see open question 6.")]
    private void ShowGroupMenu(Node owner, Float2 at, Group group, bool shown,
        ulong rowId = IModel.NoItem)
    {
        AssetOperations? ops = m_services.Operations;

        // A browser with no verbs opens no menu, however it is asked for (a crash once, where one
        // way in did not ask first).
        if (ops == null)
        {
            return;
        }

        Menu menu = NewMenu();
        bool top = group.Parent == null;
        if (shown)
        {
            AddNewMenu(menu, group);
            _ = menu.AddItem("New Group...", OnGroup(group, NewGroup));
            if (m_services.Import != null)
            {
                _ = menu.AddItem("Import...", OnGroup(group, into => m_services.Import(into)));
            }

            menu.AddSeparator();
        }
        else
        {
            _ = menu.AddItem("Open", OnGroup(group, Navigate));
            menu.AddSeparator();
        }

        if (!top)
        {
            menu.AddItem("Rename",
                OnGroup(group, found => BeginRenameGroup(found, rowId))).Shortcut = "F2";
            MenuItem always = menu.AddItem("Always Export Its Contents", OnGroup(group, found =>
            {
                ops.ToggleAlwaysExport(found);

                // Its mark.
                m_model.Changed();
            }));
            always.Checkable = true;
            always.SetCheckedSilently(ops.IsAlwaysExported(group));
            menu.AddSeparator();
            _ = menu.AddItem("Cook Group", OnGroup(group, found => ops.CookGroup(found, false)));
            _ = menu.AddItem("Rebuild Group", OnGroup(group, found => ops.CookGroup(found, true)));
            menu.AddSeparator();
            _ = menu.AddItem("Delete Group...", OnGroup(group, ConfirmDeleteGroup));
        }
        else
        {
            _ = menu.AddItem("Cook All", () => ops.CookAll(false));
            _ = menu.AddItem("Rebuild All", () => ops.CookAll(true));
        }

        menu.Open(owner, owner.RootNode.ConvertToNodeSpace(at));
    }

    // New: every creator into the group, those of no category first, then a submenu per category.
    private void AddNewMenu(Menu menu, Group group)
    {
        EditorContext? context = m_services.Context;
        if ((m_services.Create == null) || (context == null))
        {
            return;
        }

        Menu create = menu.AddSubMenu("New");
        string into = group.GetPath();
        EditorAssetCreation.AddCreatorItems(create, context.Creators, true,
            (sub, creator, inCategory) => _ = sub.AddItem(creator.Label, () =>
            {
                Group? found = GroupAt(into);
                if (found != null)
                {
                    NewAsset(creator, found);
                }
            }));
    }

    /// A group just made (null: none) shown, in the tree too.
    [RequiresUnreferencedCode("Reaches AssetsView.Rebuild, which reflects; see open question 6.")]
    private void ShowMade(Group? made)
    {
        if (made == null)
        {
            return;
        }

        // The tree shows it.
        Rebuild();
        Navigate(made);
    }

    /// A new group in `parent`, its name asked first (the name prompt) when there is one to ask
    /// with; then shown. The request finds the group again by its path each time it runs.
    [RequiresUnreferencedCode("Reaches AssetsView.ShowMade, which reflects; see open question 6.")]
    private void NewGroup(Group parent)
    {
        AssetOperations? ops = m_services.Operations;
        if (ops == null)
        {
            return;
        }

        if (m_services.AskName == null)
        {
            ShowMade(ops.CreateGroup(parent));
            return;
        }

        string path = parent.GetPath();
        NameRequest request = new NameRequest
        {
            Title = string.Create(CultureInfo.InvariantCulture,
                $"New Group in {GroupPicker.ShownName(parent)}"),
            Suggested = parent.UniqueGroupName("Group"),
            Accept = "Create",
        };
        request.Refusal = (name, outWhy) =>
        {
            Group? found = GroupAt(path);
            if (found != null)
            {
                AssetNames.GroupRefusal(found, name, outWhy);
            }
        };
        request.Describe = (name, outText) =>
        {
            Group? found = GroupAt(path);
            if (found != null)
            {
                _ = outText.Append(CultureInfo.InvariantCulture,
                    $"Makes the group {name} in {GroupPicker.ShownName(found)}.");
            }
        };
        request.Accepted = name =>
        {
            Group? found = GroupAt(path);
            if ((found != null) && (m_services.Operations != null))
            {
                ShowMade(m_services.Operations.CreateGroup(found, name));
            }
        };
        m_services.AskName(request);
    }

    /// A new asset by `creator` in `group`, its name asked first (the name prompt) when there is one
    /// to ask with: the creator's label as a name ("Input Map" suggests InputMap).
    private void NewAsset(AssetCreator creator, Group group)
    {
        if (m_services.Create == null)
        {
            return;
        }

        if (m_services.AskName == null)
        {
            m_services.Create(creator, group, string.Empty);
            return;
        }

        string stem = creator.Label.Replace(" ", string.Empty, StringComparison.Ordinal);
        string path = group.GetPath();
        NameRequest request = new NameRequest
        {
            Title = string.Create(CultureInfo.InvariantCulture,
                $"New {creator.Label} in {GroupPicker.ShownName(group)}"),
            Suggested = group.UniqueInstanceName(stem),
            Accept = "Create",
        };
        request.Refusal = (name, outWhy) =>
        {
            Group? found = GroupAt(path);
            if (found != null)
            {
                AssetNames.Refusal(found, name, outWhy);
            }
        };
        request.Describe = (name, outText) =>
        {
            Group? found = GroupAt(path);
            if (found != null)
            {
                _ = outText.Append(CultureInfo.InvariantCulture,
                    $"Makes {name} in {GroupPicker.ShownName(found)}.");
            }
        };
        request.Accepted = name =>
        {
            Group? found = GroupAt(path);
            if ((found != null) && (m_services.Create != null))
            {
                m_services.Create(creator, found, name);
            }
        };
        m_services.AskName(request);
    }

    /// Edits the name of the row `rowId` names in place, once the menu that asked has closed (its
    /// close gives the focus back to the list, which would end an edit begun before it).
    private void BeginRename(ulong rowId) =>
        Later(() =>
        {
            if ((m_list == null) || !RowsLive)
            {
                return;
            }

            for (int row = 0; row < m_rows.Count; row++)
            {
                if (m_rows[row].Id != rowId)
                {
                    continue;
                }

                m_list.SelectedItem = row;
                _ = m_list.BeginEdit(row);
                return;
            }
        });

    /// A group's row in place (`rowId`), else its node in the tree, once the menu has closed.
    private void BeginRenameGroup(Group group, ulong rowId)
    {
        if (rowId != IModel.NoItem)
        {
            BeginRename(rowId);
            return;
        }

        string path = group.GetPath();
        Later(() =>
        {
            Group? found = GroupAt(path);
            if ((m_tree == null) || (found == null) || !TreeLive)
            {
                return;
            }

            for (int node = 0; node < m_treeGroups.Count; node++)
            {
                if (m_treeGroups[node] != found)
                {
                    continue;
                }

                for (int item = 0; item < m_tree.GetItemCount(); item++)
                {
                    if (m_tree.GetItemIndex(item).InternalId == node)
                    {
                        _ = m_tree.BeginEdit(item);
                    }
                }
            }
        });
    }

    /// `work` at the GUI's next drain; at once in no GUI.
    private void Later(System.Action work)
    {
        MutationQueue? queue = m_content?.MutationQueue;
        if (queue == null)
        {
            work();
            return;
        }

        queue.Enqueue(work);
    }

    private void CopyText(string text, string what)
    {
        EventDispatcher? dispatcher = m_content?.EventDispatcher;
        _ = m_services.Context?.CopyText(dispatcher?.Clipboard, text, what);
    }

    // Asks first, naming what goes and what follows; Delete deletes.
    private void ConfirmDelete(ReadOnlySpan<Guid> ids)
    {
        AssetOperations? ops = m_services.Operations;
        if (ids.IsEmpty || (ops == null))
        {
            return;
        }

        bool one = ids.Length == 1;
        string names = ops.Names(ids);
        string message = string.Create(CultureInfo.InvariantCulture,
            $"Delete {names}? {(one ? "Its" : "Their")} source {(one ? "file" : "files")} and cooked {(one ? "product" : "products")} go, and {(one ? "its" : "their")} open pages close.");
        List<Guid> targets = [.. ids];
        Confirm(one
                ? "Delete Asset"
                : string.Create(CultureInfo.InvariantCulture, $"Delete {ids.Length} Assets"),
            message,
            () => ops.Delete(System.Runtime.InteropServices.CollectionsMarshal
                .AsSpan(targets)));
    }

    [RequiresUnreferencedCode("Reaches AssetsView.Navigate, which reflects; see open question 6.")]
    private void ConfirmDeleteGroup(Group group)
    {
        if ((group.Parent == null) || (m_services.Operations == null))
        {
            return;
        }

        int count = AssetOperations.CountAssets(group);
        string message = (count == 0)
            ? string.Create(CultureInfo.InvariantCulture,
                $"Delete the empty group {group.Name}?")
            : ((count == 1)
                ? string.Create(CultureInfo.InvariantCulture,
                    $"Delete the group {group.Name} and the asset in it? Its source file and cooked product go, and its open page closes.")
                : string.Create(CultureInfo.InvariantCulture,
                    $"Delete the group {group.Name} and the {count} assets in it? Their source files and cooked products go, and their open pages close."));

        // What shows it moves to its parent before it goes.
        Confirm("Delete Group", message, OnGroup(group,
            found => m_services.Operations!.DeleteGroup(found, Navigate)));
    }

    /// Asks `title` with `message`, Cancel or Delete; Delete runs `yes`. Nothing when there is no
    /// GUI to ask over, or a question is open already.
    private void Confirm(string title, string message, System.Action yes)
    {
        Node? root = m_content?.RootNode;
        if ((root is not SceneRoot sceneRoot) || ((m_confirm != null) && m_confirm.IsOpen))
        {
            return;
        }

        MessageBox question = new MessageBox();
        m_confirm = question;
        question.Configure(title, message, MessageBox.Buttons.Ok);
        question.ClearButtons();
        _ = question.AddButton("Cancel", "cancel", DialogRole.Cancel);
        _ = question.AddButton("Delete", "delete", DialogRole.Destructive);
        _ = question.AddEventListener(EventType.Changed, e =>
        {
            if (question.ResultName == "delete")
            {
                yes();
            }
        });
        question.OpenModal(sceneRoot);
    }

    // A drag of the selection carries its assets (a group's row carries none).
    private void DragPayloadFor(DragPayload payload, IReadOnlyList<ulong> ids)
    {
        if (!RowsLive)
        {
            return;
        }

        List<AssetDrag> assets = [];
        foreach (ulong id in ids)
        {
            foreach (Row row in m_rows)
            {
                if ((row.Instance != null) && (row.Id == id))
                {
                    assets.Add(new AssetDrag(row.Instance.Id, row.Instance.TypeName,
                        row.Instance.Name));
                }
            }
        }

        if (assets.Count > 0)
        {
            AssetDrag.Payload(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(assets),
                payload);
        }
    }

    /// Whether the assets a drag carries can move into `group`: when they can, "Move into" and the
    /// group's name set into `outWhy`; when not, why (nothing when it carries no assets).
    private bool CanTake(DragPayload payload, Group group, StringBuilder outWhy)
    {
        _ = outWhy.Clear();
        AssetOperations? ops = m_services.Operations;
        List<Guid> ids = [];
        if ((ops == null) || !DraggedIds(payload, ids)
            || !ops.CanMove(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(ids), group,
                outWhy))
        {
            return false;
        }

        _ = outWhy.Append(CultureInfo.InvariantCulture,
            $"Move into {((group.Parent == null) ? TopGroup : group.Name)}");
        return true;
    }

    /// Moves the assets a drag carries into `group`; false, nothing moved, when CanTake refuses.
    private bool Take(DragPayload payload, Group group)
    {
        if (!CanTake(payload, group, new StringBuilder()))
        {
            return false;
        }

        List<Guid> ids = [];
        _ = DraggedIds(payload, ids);
        m_services.Operations!.MoveTo(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(ids), group);
        return true;
    }

    /// The frame's button `id` runs `click` (null: nothing).
    private void OnClick(string id, System.Action? click) =>
        Find<Button>(id)?.SetOnClick(click);

    /// The frame's button `id` checked or not.
    private void Check(string id, bool on)
    {
        Button? button = Find<Button>(id);
        if (button == null)
        {
            return;
        }

        if (on)
        {
            button.AddClass("checked");
        }
        else
        {
            button.RemoveClass("checked");
        }
    }

    /// The frame's part with this id, as a T; null when it has none.
    private T? Find<T>(string id)
        where T : Node => m_content?.FindElement(id) as T;

    /// A shown row: a subgroup's, an asset's or a code file's or folder's, with the list's id for it.
    private readonly struct Row
    {
        public Row(Group? group, Instance? instance)
        {
            Group = group;
            Instance = instance;
            Id = IdOf(group, instance);
        }

        public Row(CodeEntry code)
        {
            Code = code;
            Id = IdOf(code);
        }

        public Group? Group { get; }

        public Instance? Instance { get; }

        public CodeEntry? Code { get; }

        public ulong Id { get; }
    }

    /// A type the filter offers: its name as instances store it, and what it is called.
    private sealed class TypeChoice
    {
        public string Name = string.Empty;

        public string Kind = string.Empty;
    }

    /// The rows as the list's model: an asset's id from its guid, a group's from its path, so a
    /// selection follows them through a rebuild.
    private sealed class RowModel : IModel
    {
        private readonly AssetsView m_view;

        public RowModel(AssetsView view) => m_view = view;

        public override int RowCount(ModelIndex parent) =>
            parent.IsValid ? 0 : m_view.m_rows.Count;

        public override int ColumnCount() => 1;

        public override Variant Data(ModelIndex index, ModelRole role = ModelRole.Display) =>
            ((role != ModelRole.Display) || (index.Row < 0))
                ? default
                : new Variant(m_view.RowName(index.Row));

        public override ulong IdOf(ModelIndex index) =>
            ((index.Row < 0) || (index.Row >= m_view.m_rows.Count))
                ? NoItem
                : m_view.m_rows[index.Row].Id;

        public override ModelIndex IndexOfId(ulong id)
        {
            for (int row = 0; row < m_view.m_rows.Count; row++)
            {
                if (m_view.m_rows[row].Id == id)
                {
                    return Index(row);
                }
            }

            return new ModelIndex();
        }

        /// A row's name is edited in place (F2, the menu's Rename): the asset or group renamed. A
        /// code row's is not.
        public override bool IsEditable(ModelIndex index) =>
            (m_view.m_services.Operations != null) && m_view.RowsLive && (index.Row >= 0)
                && (index.Row < m_view.m_rows.Count) && (m_view.m_rows[index.Row].Code == null);

        /// False, the edit kept open, when the name is refused (said).
        public override bool SetData(ModelIndex index, Variant value) =>
            (index.Row >= 0) && m_view.RenameRow(index.Row, value.AsString);

        /// Assets dropped onto a group's row move into it; between rows is no move.
        public override DropEffect CanDrop(ModelDrop drop, StringBuilder reason)
        {
            Group? group = (drop.Place == DropPlace.On)
                ? m_view.RowGroup(drop.Index.Row)
                : null;
            return ((group != null) && (drop.Payload != null)
                && m_view.CanTake(drop.Payload, group, reason))
                ? DropEffect.Move
                : DropEffect.None;
        }

        public override bool Drop(ModelDrop drop)
        {
            Group? group = (drop.Place == DropPlace.On)
                ? m_view.RowGroup(drop.Index.Row)
                : null;
            return (group != null) && (drop.Payload != null)
                && m_view.Take(drop.Payload, group);
        }

        public void Reset() => NotifyReset();

        public void Changed()
        {
            if (m_view.m_rows.Count > 0)
            {
                NotifyRowsChanged(new ModelIndex(), 0, m_view.m_rows.Count);
            }
        }
    }

    /// The group tree's model: a group (not the top one) renamed in place; assets dropped onto a
    /// group move into it. TreeModel's own drops (its nodes moved, text made a node) are replaced:
    /// the tree is the database's, changed only through it.
    private sealed class GroupTreeModel : TreeModel
    {
        private readonly AssetsView m_view;

        public GroupTreeModel(AssetsView view) => m_view = view;

        public override bool IsEditable(ModelIndex index)
        {
            Group? group = m_view.TreeGroupAt(index);
            return (m_view.m_services.Operations != null) && (group != null)
                && (group.Parent != null);
        }

        /// False, the edit kept open, when the name is refused (said).
        public override bool SetData(ModelIndex index, Variant value)
        {
            Group? group = m_view.TreeGroupAt(index);
            return (group != null) && m_view.RenameGroup(group, value.AsString);
        }

        public override DropEffect CanDrop(ModelDrop drop, StringBuilder reason)
        {
            Group? group = (drop.Place == DropPlace.On)
                ? m_view.TreeGroupAt(drop.Index)
                : null;
            return ((group != null) && (drop.Payload != null)
                && m_view.CanTake(drop.Payload, group, reason))
                ? DropEffect.Move
                : DropEffect.None;
        }

        public override bool Drop(ModelDrop drop)
        {
            Group? group = (drop.Place == DropPlace.On)
                ? m_view.TreeGroupAt(drop.Index)
                : null;
            return (group != null) && (drop.Payload != null)
                && m_view.Take(drop.Payload, group);
        }
    }
}
