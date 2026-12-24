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
using Diligent.GUI;

namespace Diligent.Editor.App;

// An asset slot's pick, shaped as the assets browser (the mock's asset-picker.xml): the project's
// groups a tree at its side (Favourites and All first), what the chosen group holds of the slot's
// types beside it as tiles or a list (the last one chosen kept with the project), the current value
// lit, the search over every group while it has text (by name or a guid's start, as the browser's;
// each match saying where it lives). Enter or a double click picks; Esc or its close keeps the value
// (a slot's own clear sets nothing, so a pick can never clear it by a slip). A row's menu pins it as
// a favourite, or unpins it; a whole guid of an asset the slot does not take says so. Its cells are
// the browser's (AssetCell); it opens in the window's middle, as every picker does. A type is taken
// by its full or its short name (AssetTypeNames.Matches), and none named, or
// AssetPickerSlot.AnyAsset among them, takes any.

/// What an asset slot asks the picker for.
public sealed class AssetPickRequest
{
    /// Its value now (nil: none).
    public Guid Current = Guid.Empty;

    /// The asset types it takes, by name (full or short); empty: any.
    public List<string> Types { get; } = [];

    /// A pick (nil: None).
    public System.Action<Guid>? Chosen { get; set; }
}

/// What the asset picker works over.
public sealed class AssetPickerServices
{
    /// The project, the favourites, the project's editor store. Not owned.
    public EditorContext? Context;

    /// A type's glyph; null: generic ones. Not owned.
    public EditorIcons? Icons;

    /// An asset's picture (the thumbnails'), null while there is none; null: glyphs only.
    public Func<Guid, Drawable?>? Picture { get; set; }
}

[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "The GUI tree owns the windows, menus and grids this holds: the Beef kept a " +
        "reference beside the tree's own, and what this type does as it goes is close them, " +
        "which its own teardown already does.")]
public sealed class AssetPickerWindow
{
    /// Its markup, under the data root.
    public const string MarkupPath = "Editor/AssetPicker.xml";

    private const int FavouritesSource = 0;

    private const int AllSource = 1;

    private const float TileWidth = 96.0f;

    private const float TileHeight = 92.0f;

    private readonly Node? m_content;

    private readonly AssetPickerServices m_services;

    private readonly TreeModel m_groups = new TreeModel();

    /// By the tree's node.
    private readonly List<Source> m_sources = [];

    private readonly List<Instance> m_rows = [];

    private readonly RowModel m_model;

    // The frame's: the tree holds them.
    private readonly TextField? m_search;
    private readonly TreeView? m_tree;
    private readonly ListView? m_list;
    private readonly Label? m_where;
    private readonly Label? m_state;
    private readonly Label? m_hint;

    /// The root it opened over, held weakly: a window closing destroys its root before the pickers
    /// of the editor go, and one that is gone reads as closed, so nothing reaches it.
    private Element<SceneRoot>? m_root;

    /// What it was opened with last; an empty one before.
    private AssetPickRequest m_request = new AssetPickRequest();

    private string m_query = string.Empty;

    private int m_source = AllSource;

    private bool m_tiles;

    /// The tree being built or selected from code: no choice of the user's.
    private bool m_building;

    /// The database and revision the tree's groups and the rows were collected at: a group or a row
    /// is reached only while both hold, so a delete while it is open never reaches a stale one.
    private ContentDatabase? m_treeDb;
    private ulong m_treeRevision;
    private ContentDatabase? m_rowsDb;
    private ulong m_rowsRevision;

    private readonly uint m_keyListener;
    private readonly uint m_listMenuListener;

    /// A row's menu.
    private Menu? m_menu;

    /// The context's thumbnail listener; 0: none.
    private ulong m_thumbnails;

    /// The picker in `content` (the markup's `asset-picker-search`, `asset-picker-tiles`,
    /// `asset-picker-list`, `asset-picker-groups`, `asset-picker-where`, `asset-picker-items`,
    /// `asset-picker-state`, `asset-picker-hint` and `asset-picker-close`, by id). Null makes a
    /// picker that never opens.
    [RequiresUnreferencedCode("Reaches AssetPickerWindow.BindCell, which reflects; see open question 6.")]
    public AssetPickerWindow(AssetPickerServices services, Node? content)
    {
        ArgumentNullException.ThrowIfNull(services);
        m_services = services;
        m_content = content;
        m_model = new RowModel(this);
        if (m_content == null)
        {
            return;
        }

        m_search = Find<TextField>("asset-picker-search");
        m_tree = Find<TreeView>("asset-picker-groups");
        m_list = Find<ListView>("asset-picker-items");
        m_where = Find<Label>("asset-picker-where");
        m_state = Find<Label>("asset-picker-state");
        m_hint = Find<Label>("asset-picker-hint");
        m_search?.SetOnTextChanging(text => Search(new string(text)));
        if (m_tree != null)
        {
            m_tree.Model = m_groups;
            m_tree.SetOnSelectionChanged(index =>
            {
                if (m_building || !index.IsValid)
                {
                    return;
                }

                m_source = (int)index.InternalId;
                BuildRows();
            });
        }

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
            m_list.SetOnActivated(index => PickRow(index.Row));
            m_listMenuListener = m_list.AddEventListener(EventType.ContextMenu, e =>
            {
                Float2 at = ((MouseEvent)e).Position;
                ShowRowMenu(m_list.ItemAt(at), at);
                e.Handled = true;
            });
        }

        Find<Button>("asset-picker-tiles")?.SetOnClick(() => SetTiles(true));
        Find<Button>("asset-picker-list")?.SetOnClick(() => SetTiles(false));
        CloseButton?.SetOnClick(Close);

        // The arrows and Enter before the search takes them; in tiles Up and Down cross a row.
        m_keyListener = m_content.AddEventListener(EventType.KeyDown, e =>
        {
            KeyEvent key = (KeyEvent)e;
            KeyCode code = (KeyCode)key.KeyCode;
            if (key.Modifiers != 0)
            {
                return;
            }

            int across = (m_tiles && (m_list != null))
                ? System.Math.Max(1, m_list.ColumnsAcross)
                : 1;
            if ((code == KeyCode.Down) || (code == KeyCode.Up))
            {
                Step((code == KeyCode.Down) ? across : -across);
                e.Handled = true;
            }
            else if (m_tiles && ((code == KeyCode.Right) || (code == KeyCode.Left)))
            {
                Step((code == KeyCode.Right) ? 1 : -1);
                e.Handled = true;
            }
            else if ((code == KeyCode.Return) || (code == KeyCode.KeypadEnter))
            {
                PickLit();
                e.Handled = true;
            }
        }, true);

        // A picture that arrives redraws the cells (the one showing it among them).
        if ((m_services.Context != null) && (m_services.Picture != null))
        {
            m_thumbnails = m_services.Context.AddThumbnailListener(id =>
            {
                if (IsOpen)
                {
                    m_model.Changed();
                }
            });
        }
    }

    /// The row menu, while it is open.
    public Menu? RowMenu => ((m_menu != null) && m_menu.IsOpen) ? m_menu : null;

    public bool IsOpen
    {
        get
        {
            SceneRoot? root = Root;
            return (root != null) && (m_content != null) && (root.EventDispatcher != null)
                && root.EventDispatcher.IsPopupOpen(m_content);
        }
    }

    public Node? Content => m_content;

    public bool ShowsTiles => m_tiles;

    public ListView? List => m_list;

    public Button? CloseButton => Find<Button>("asset-picker-close");

    public string Where => (m_where != null) ? m_where.Text : string.Empty;

    public string Hint => (m_hint != null) ? m_hint.Text : string.Empty;

    public string StateText =>
        ((m_state != null) && m_state.Displayed) ? m_state.Text : string.Empty;

    public string LitName
    {
        get
        {
            int lit = (m_list != null) ? m_list.SelectedItem : -1;
            return (RowsLive && (lit >= 0) && (lit < m_rows.Count))
                ? m_rows[lit].Name
                : string.Empty;
        }
    }

    private SceneRoot? Root => m_root?.Get();

    /// The tree's groups are of the database as it is now.
    private bool TreeLive
    {
        get
        {
            ContentDatabase? db = Sources();
            return (db != null) && (db == m_treeDb) && (db.Revision == m_treeRevision);
        }
    }

    /// The rows are of the database as it is now.
    private bool RowsLive
    {
        get
        {
            ContentDatabase? db = Sources();
            return (db == m_rowsDb) && ((db == null) || (db.Revision == m_rowsRevision));
        }
    }

    /// Whether an asset of type `typeName` (full or short) is one `types` takes.
    public static bool Takes(string typeName, IReadOnlyList<string> types)
    {
        ArgumentNullException.ThrowIfNull(types);
        foreach (string type in types)
        {
            if (type == AssetPickerSlot.AnyAsset)
            {
                return true;
            }
        }

        return (types.Count == 0) || AssetPickerSlot.Accepts(types, typeName);
    }

    /// A row's menu at `at` (world space, a pointer's): Pin as Favourite, or Unpin Favourite. No
    /// row, or no context: none.
    [RequiresUnreferencedCode("Reaches AssetPickerWindow.BuildRows, which reflects; see open question 6.")]
    public void ShowRowMenu(int row, Float2 at)
    {
        if ((m_list == null) || (m_services.Context == null) || (row < 0)
            || (row >= m_rows.Count))
        {
            return;
        }

        Guid id = m_rows[row].Id;
        if ((m_menu != null) && m_menu.IsOpen)
        {
            m_menu.Close();
        }

        m_menu = new Menu();
        _ = m_menu.AddItem(m_services.Context.IsFavorite(id)
            ? "Unpin Favourite"
            : "Pin as Favourite", () =>
        {
            m_services.Context.ToggleFavorite(id);
            if ((m_source == FavouritesSource) && (m_query.Length == 0))
            {
                // It joins or leaves the rows.
                BuildRows();
            }
            else
            {
                // Its star.
                m_model.Changed();
            }
        });

        // A menu opens in the root's space.
        m_menu.Open(m_list, m_list.RootNode.ConvertToNodeSpace(at));
    }

    /// Opens it over `root` for `request`, in the window's middle: the current value's group chosen
    /// (else All) and its row lit, the search empty and focused, tiles or a list as it was left.
    /// False with no frame, no project, a root in no GUI, or one open already.
    [RequiresUnreferencedCode("Reaches AssetPickerWindow.Noun and AssetPickerWindow.BuildRows, which reflect; see open question 6.")]
    public bool Open(SceneRoot root, AssetPickRequest request)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(request);
        EventDispatcher? dispatcher = root.EventDispatcher;
        ContentDatabase? db = Sources();
        if ((m_content == null) || (dispatcher == null) || IsOpen || (db == null))
        {
            return false;
        }

        m_root = new Element<SceneRoot>(root);
        m_request = request;
        m_query = string.Empty;
        m_tiles = StoredTiles();
        string noun = Noun();
        if (m_search != null)
        {
            m_search.Placeholder = string.Create(CultureInfo.InvariantCulture,
                $"Search {noun.ToLowerInvariant()}");
            m_search.Text = string.Empty;
        }

        BuildTree();
        Instance? current = (m_request.Current == Guid.Empty)
            ? null
            : db.GetInstance(m_request.Current);
        m_source = AllSource;
        if (current != null)
        {
            for (int i = 0; i < m_sources.Count; i++)
            {
                if (m_sources[i].Group == current.OwningGroup)
                {
                    m_source = i;
                }
            }
        }

        SelectSource(m_source);
        ShowLayout();
        BuildRows();
        if (m_hint != null)
        {
            m_hint.Text = (current != null)
                ? string.Create(CultureInfo.InvariantCulture,
                    $"Enter picks, Esc keeps {current.Name}")
                : "Enter picks, Esc closes";
        }

        PopupOptions options = new PopupOptions
        {
            // Escape and a press outside close it, keeping the current value.
            Kind = PopupKind.Auto,
            Modal = true,
            TakesFocus = true,
            FitContent = true,
            Centered = true,
        };
        dispatcher.OpenPopup(root, m_content, options);
        if (m_search != null)
        {
            dispatcher.FocusNode = m_search;
        }

        return true;
    }

    public void Close()
    {
        if (IsOpen)
        {
            _ = Root!.EventDispatcher!.ClosePopup(m_content!);
        }
    }

    /// What of the content calls back here goes first: the content may outlive this.
    public void Detach()
    {
        Close();
        if (m_thumbnails != 0)
        {
            m_services.Context!.RemoveThumbnailListener(m_thumbnails);
            m_thumbnails = 0;
        }

        if (m_content != null)
        {
            _ = m_content.RemoveEventListener(m_keyListener);
        }

        if ((m_menu != null) && m_menu.IsOpen)
        {
            m_menu.Close();
        }

        if (m_list != null)
        {
            _ = m_list.RemoveEventListener(m_listMenuListener);
            m_list.Model = null;
            m_list.SetRowFactory(null);
        }

        if (m_tree != null)
        {
            m_tree.Model = null;
        }
    }

    /// Tiles or a list, kept with the project for the next pick.
    public void SetTiles(bool tiles)
    {
        m_tiles = tiles;
        EditorContext? context = m_services.Context;
        Diligent.Settings.Settings? store = context?.ProjectEditorSettings;
        if (store != null)
        {
            store.Section<EditorAssetBrowserSettings>().PickerGridMode = tiles;
            store.MarkChanged<EditorAssetBrowserSettings>();
            context!.RequestProjectEditorSettingsSave();
        }

        ShowLayout();
    }

    /// Searches every group for `text` (as typing it); empty: the chosen group again.
    [RequiresUnreferencedCode("Reaches AssetPickerWindow.BuildRows, which reflects; see open question 6.")]
    public void Search(string text)
    {
        if (m_query == text)
        {
            return;
        }

        m_query = text;
        if ((m_search != null) && (m_search.Text != text))
        {
            m_search.Text = text;
        }

        BuildRows();
    }

    /// Chooses the group whose tree row reads `name` (as a click on it); false when none does.
    [RequiresUnreferencedCode("Reaches AssetPickerWindow.BuildRows, which reflects; see open question 6.")]
    public bool ChooseSource(string name)
    {
        for (int i = 0; i < m_sources.Count; i++)
        {
            if (m_sources[i].Name == name)
            {
                m_source = i;
                SelectSource(i);
                BuildRows();
                return true;
            }
        }

        return false;
    }

    /// Picks the lit row; with none lit, nothing.
    public void PickLit() => PickRow((m_list != null) ? m_list.SelectedItem : -1);

    /// Moves the light `by` rows, kept within them.
    public void Step(int by)
    {
        if ((m_list == null) || (m_rows.Count == 0) || !RowsLive)
        {
            return;
        }

        int lit = m_list.SelectedItem;
        Light((lit < 0) ? 0 : System.Math.Clamp(lit + by, 0, m_rows.Count - 1));
    }

    /// The tree's rows by name, in order ("Favourites | All Materials | Content | Props").
    public string Groups()
    {
        StringBuilder text = new StringBuilder();
        foreach (Source source in m_sources)
        {
            if (text.Length > 0)
            {
                _ = text.Append(" | ");
            }

            _ = text.Append(source.Name);
        }

        return text.ToString();
    }

    /// The rows shown by name, in order ("Wood | Wool").
    public string Rows()
    {
        if (!RowsLive)
        {
            return string.Empty;
        }

        StringBuilder text = new StringBuilder();
        foreach (Instance row in m_rows)
        {
            if (text.Length > 0)
            {
                _ = text.Append(" | ");
            }

            _ = text.Append(row.Name);
        }

        return text.ToString();
    }

    /// Where `group` is as the user reads it ("Content", "Content/Models/Town").
    private static string ShownPath(Group group) =>
        (group.Parent == null)
            ? AssetsView.TopGroup
            : (AssetsView.TopGroup + "/" + group.GetPath());

    private T? Find<T>(string id)
        where T : Node => m_content?.FindElement(id) as T;

    private ContentDatabase? Sources() => m_services.Context?.Project?.SourceDb;

    private bool StoredTiles() =>
        m_services.Context?.ProjectEditorSettings?.Find<EditorAssetBrowserSettings>()?
            .PickerGridMode ?? false;

    /// The type an asset type name names, full or short (a short one by an asset of it in the
    /// project); null when none does.
    [RequiresUnreferencedCode("Reaches EditorPageRegistry.ResolveType, which reflects; see open question 6.")]
    private Type? TypeOf(string typeName)
    {
        EditorContext? context = m_services.Context;
        if (context == null)
        {
            return null;
        }

        Type? type = context.Pages.ResolveType(typeName);
        if (type != null)
        {
            return type;
        }

        ContentDatabase? db = Sources();
        if (db == null)
        {
            return null;
        }

        List<Group> pending = [db.RootGroup];
        while (pending.Count > 0)
        {
            Group group = pending[^1];
            pending.RemoveAt(pending.Count - 1);
            foreach (Instance instance in group.Instances)
            {
                if (AssetTypeNames.Matches(instance.TypeName, typeName))
                {
                    return context.Pages.ResolveType(instance.TypeName);
                }
            }

            foreach (Group child in group.Groups)
            {
                pending.Add(child);
            }
        }

        return null;
    }

    /// What an asset type is called to the user: its [DisplayName], else its short name.
    [RequiresUnreferencedCode("Reaches AssetPickerWindow.TypeOf, which reflects; see open question 6.")]
    private string KindOf(string typeName)
    {
        Type? type = TypeOf(typeName);
        DisplayNameAttribute? shown = type?.GetCustomAttribute<DisplayNameAttribute>();
        return (shown != null) ? shown.Name : AssetTypeNames.Short(typeName);
    }

    // What the slot takes, plural, by its type's display name ("Materials", "Meshes"); more than
    // one type, or any, "Assets".
    [RequiresUnreferencedCode("Reaches AssetPickerWindow.KindOf, which reflects; see open question 6.")]
    private string Noun()
    {
        if ((m_request.Types.Count != 1)
            || (m_request.Types[0] == AssetPickerSlot.AnyAsset))
        {
            return "Assets";
        }

        string name = KindOf(m_request.Types[0]);
        if (name.EndsWith('s') || name.EndsWith('x')
            || name.EndsWith("sh", StringComparison.Ordinal)
            || name.EndsWith("ch", StringComparison.Ordinal))
        {
            return string.Create(CultureInfo.InvariantCulture, $"{name}es");
        }

        char before = (name.Length >= 2) ? name[^2] : 'a';
        bool vowel = (before == 'a') || (before == 'e') || (before == 'i') || (before == 'o')
            || (before == 'u');

        // "Body", "Bodies"; "Key", "Keys".
        return (name.EndsWith('y') && !vowel)
            ? string.Create(CultureInfo.InvariantCulture, $"{name[..^1]}ies")
            : string.Create(CultureInfo.InvariantCulture, $"{name}s");
    }

    // Favourites, All, then the project's groups (the top one Content), every one open.
    [RequiresUnreferencedCode("Reaches AssetPickerWindow.Noun, which reflects; see open question 6.")]
    private void BuildTree()
    {
        if (m_tree == null)
        {
            return;
        }

        m_building = true;
        m_groups.Clear();
        m_sources.Clear();
        AddSource(m_groups.AddNode(TreeModel.Root, "Favourites"), "Editor/Icons/star.svg",
            "Favourites", null);
        string all = string.Create(CultureInfo.InvariantCulture, $"All {Noun()}");
        AddSource(m_groups.AddNode(TreeModel.Root, all), "Editor/Icons/layers.svg", all, null);
        ContentDatabase? db = Sources();
        if (db != null)
        {
            AddGroup(db.RootGroup, TreeModel.Root);
        }

        m_treeDb = db;
        m_treeRevision = (db != null) ? db.Revision : 0;
        for (int node = 0; node < m_sources.Count; node++)
        {
            m_tree.SetIdExpanded((ulong)node, true);
        }

        m_building = false;
    }

    private void AddSource(int node, string icon, string name, Group? group)
    {
        m_groups.SetIcon(node, icon);
        while (m_sources.Count <= node)
        {
            m_sources.Add(new Source());
        }

        m_sources[node].Name = name;
        m_sources[node].Group = group;
    }

    private void AddGroup(Group group, int parent)
    {
        string name = (group.Parent == null) ? AssetsView.TopGroup : group.Name;
        int node = m_groups.AddNode(parent, name);
        AddSource(node, GroupIcons.Of(group), name, group);
        foreach (Group child in group.Groups)
        {
            AddGroup(child, node);
        }
    }

    private void SelectSource(int source)
    {
        if (m_tree == null)
        {
            return;
        }

        bool building = m_building;

        // A selection from code is no choice.
        m_building = true;
        for (int item = 0; item < m_tree.GetItemCount(); item++)
        {
            if (m_tree.GetItemIndex(item).InternalId == source)
            {
                // Every group is open: each is an item.
                m_tree.SelectedItem = item;
            }
        }

        m_building = building;
    }

    // What the chosen source holds of the slot's types, in the groups' order; a search's matches
    // from every group; then the count and the state. A group the database has moved on from is
    // never reached: All in its place.
    [RequiresUnreferencedCode("Reaches AssetPickerWindow.KindOf, which reflects; see open question 6.")]
    private void BuildRows()
    {
        m_rows.Clear();
        ContentDatabase? db = Sources();
        if (db != null)
        {
            Group? group = (TreeLive && (m_source >= 0) && (m_source < m_sources.Count))
                ? m_sources[m_source].Group
                : null;
            if ((m_query.Length > 0) || (m_source == AllSource)
                || ((m_source != FavouritesSource) && (group == null)))
            {
                Collect(db.RootGroup, true);
            }
            else if ((m_source == FavouritesSource) && (m_services.Context != null))
            {
                foreach (Guid id in m_services.Context.Favorites)
                {
                    Instance? instance = db.GetInstance(id);
                    if ((instance != null) && Takes(instance.TypeName, m_request.Types))
                    {
                        m_rows.Add(instance);
                    }
                }
            }
            else
            {
                Collect(group!, false);
            }
        }

        m_rowsDb = db;
        m_rowsRevision = (db != null) ? db.Revision : 0;
        m_model.Reset();

        // The current value lit when it is shown, else the first row.
        int lit = (m_rows.Count == 0) ? -1 : 0;
        for (int i = 0; i < m_rows.Count; i++)
        {
            if (m_rows[i].Id == m_request.Current)
            {
                lit = i;
            }
        }

        if (lit >= 0)
        {
            Light(lit);
        }

        string noun = Noun().ToLowerInvariant();
        if (m_where != null)
        {
            m_where.Text = (m_query.Length > 0)
                ? string.Create(CultureInfo.InvariantCulture,
                    $"In every group  ·  {m_rows.Count} {noun}")
                : ((m_source < m_sources.Count)
                    ? string.Create(CultureInfo.InvariantCulture,
                        $"{m_sources[m_source].Name}  ·  {m_rows.Count} {noun}")
                    : string.Create(CultureInfo.InvariantCulture,
                        $"{m_rows.Count} {noun}"));
        }

        if (m_state != null)
        {
            m_state.Displayed = m_rows.Count == 0;
            Instance? other = WrongTypeNamed();
            if (other != null)
            {
                m_state.Text = string.Create(CultureInfo.InvariantCulture,
                    $"'{other.Name}' is a {KindOf(other.TypeName)}, which this slot does not take.");
            }
            else if (m_query.Length > 0)
            {
                m_state.Text = string.Create(CultureInfo.InvariantCulture,
                    $"No {noun} match \"{m_query}\".");
            }
            else if (m_source == FavouritesSource)
            {
                m_state.Text = string.Create(CultureInfo.InvariantCulture,
                    $"No favourite {noun}: star one in the Assets panel.");
            }
            else
            {
                m_state.Text = string.Create(CultureInfo.InvariantCulture, $"No {noun} here.");
            }
        }
    }

    // The asset a search's whole guid names when the slot does not take its type; else null.
    private Instance? WrongTypeNamed()
    {
        ContentDatabase? db = Sources();
        if ((db == null) || !AssetFilter.AsGuid(m_query, out Guid id))
        {
            return null;
        }

        Instance? named = db.GetInstance(id);
        return ((named != null) && !Takes(named.TypeName, m_request.Types)) ? named : null;
    }

    private void Collect(Group group, bool deep)
    {
        foreach (Instance instance in group.Instances)
        {
            if (Takes(instance.TypeName, m_request.Types)
                && ((m_query.Length == 0) || AssetFilter.Matches(instance, m_query)))
            {
                m_rows.Add(instance);
            }
        }

        if (deep)
        {
            foreach (Group child in group.Groups)
            {
                Collect(child, true);
            }
        }
    }

    // Rows from more than one group say where each lives.
    private bool RowsSayWhere =>
        (m_query.Length > 0) || (m_source == AllSource) || (m_source == FavouritesSource);

    [RequiresUnreferencedCode("Reaches AssetPickerWindow.TypeOf, which reflects; see open question 6.")]
    private void BindCell(Node node, int index)
    {
        if ((node is not AssetCell cell) || !RowsLive || (index < 0) || (index >= m_rows.Count))
        {
            return;
        }

        Instance instance = m_rows[index];
        StringBuilder kind = new StringBuilder(KindOf(instance.TypeName));
        if (RowsSayWhere)
        {
            _ = kind.Append(" in ").Append(ShownPath(instance.OwningGroup));
        }

        AssetCell.Shown shown = new AssetCell.Shown
        {
            Name = instance.Name,
            Kind = kind.ToString(),

            // A pick asks neither its cook nor its export.
            HidesStateColumns = true,
            Favourite = (m_services.Context != null)
                && m_services.Context.IsFavorite(instance.Id),
        };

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

        if (m_services.Picture != null)
        {
            // A tile's, and a row's small.
            shown.Picture = m_services.Picture(instance.Id);
        }

        cell.Show(shown);

        // Hovered, the whole of where it lives (a row's is cut to fit) and what it is.
        cell.Tooltip = string.Create(CultureInfo.InvariantCulture,
            $"{ShownPath(instance.OwningGroup)}/{instance.Name} ({KindOf(instance.TypeName)})");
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

        Check("asset-picker-tiles", m_tiles);
        Check("asset-picker-list", !m_tiles);
    }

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

    private void Light(int row)
    {
        if ((m_list == null) || (row < 0))
        {
            return;
        }

        // Scrolled into view.
        m_list.SelectedItem = row;
    }

    private void PickRow(int row)
    {
        if (RowsLive && (row >= 0) && (row < m_rows.Count))
        {
            Pick(m_rows[row].Id);
        }
    }

    private void Pick(Guid id)
    {
        System.Action<Guid>? chosen = m_request.Chosen;

        // Ours until it has answered.
        m_request.Chosen = null;
        Close();
        chosen?.Invoke(id);
    }

    // A row of the tree, by its node: Favourites, All, or a group.
    private sealed class Source
    {
        public string Name = string.Empty;

        /// Null: Favourites or All. Reached only while the tree is of the database as it is.
        public Group? Group;
    }

    // The rows as the list's model, an asset's id its guid's.
    private sealed class RowModel : IModel
    {
        private readonly AssetPickerWindow m_owner;

        public RowModel(AssetPickerWindow owner) => m_owner = owner;

        public static ulong IdOfRow(Instance instance)
        {
            Span<byte> bytes = stackalloc byte[16];
            _ = instance.Id.TryWriteBytes(bytes);
            ulong low = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(bytes);
            ulong high = System.Buffers.Binary.BinaryPrimitives
                .ReadUInt64LittleEndian(bytes[8..]);
            return (low ^ (high * 31)) >> 1;
        }

        public override int RowCount(ModelIndex parent) =>
            (parent.IsValid || !m_owner.RowsLive) ? 0 : m_owner.m_rows.Count;

        public override int ColumnCount() => 1;

        public override Variant Data(ModelIndex index, ModelRole role = ModelRole.Display)
        {
            if ((role != ModelRole.Display) || !m_owner.RowsLive || (index.Row < 0)
                || (index.Row >= m_owner.m_rows.Count))
            {
                return default;
            }

            return new Variant(m_owner.m_rows[index.Row].Name);
        }

        public override ulong IdOf(ModelIndex index)
        {
            if (!m_owner.RowsLive || (index.Row < 0) || (index.Row >= m_owner.m_rows.Count))
            {
                return NoItem;
            }

            return IdOfRow(m_owner.m_rows[index.Row]);
        }

        public override ModelIndex IndexOfId(ulong id)
        {
            if (!m_owner.RowsLive)
            {
                return new ModelIndex();
            }

            for (int row = 0; row < m_owner.m_rows.Count; row++)
            {
                if (IdOfRow(m_owner.m_rows[row]) == id)
                {
                    return Index(row);
                }
            }

            return new ModelIndex();
        }

        public void Reset() => NotifyReset();

        public void Changed()
        {
            if (m_owner.m_rows.Count > 0)
            {
                NotifyRowsChanged(new ModelIndex(), 0, m_owner.m_rows.Count);
            }
        }
    }
}
