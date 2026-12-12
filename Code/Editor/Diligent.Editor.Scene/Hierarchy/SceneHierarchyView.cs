using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.Scenes;
using ItemId = System.UInt64;
using Variant = Diligent.GUI.Variant;

namespace Diligent.Editor.Scene;

// The entity tree inside a scene page, one per page (everything scene-scoped is the page's), on the
// GUI's TreeView. Its model is built again from the live scene when the scene's revision moves, so
// every edit, undo and redo shows; a row's id is its entity's guid, so the selection and what is
// open survive each build.
//   - The scene is the top row (its settings are the scene selected); each entity by its first
//     component's type icon, a prefab's members and inactive entities marked as such.
//   - The selection is the page's, shared with the viewport both ways, several at once.
//   - A double-click frames the entity; F2 renames in place; dragging a row onto another reparents
//     it, between two reorders it, onto the scene's row makes it a root.
//   - The row menu, the background menu, the add button and Delete are the scene editor's actions
//     over the page, one path, so they are refused visibly while it simulates.
//   - The search keeps a match's ancestors; a whole guid selects that entity and opens its way.
//   - A dragged row carries its entities, for an entity slot; a prefab dropped in is spawned, under
//     the row it lands on.

/// What a drag of entities carries (a hierarchy's rows), for an entity slot to take.
///
/// The value is one text, the guids one to a line, rather than a list of strings, as the Beef's was:
/// its Variant freed only the object it owned, so a list would have leaked its texts (AssetDrag's
/// reason). Here the shape is kept because the payload's format is read on both sides.
public static class EntityDrag
{
    public const string PayloadType = "scene/entity";

    /// Fills `outPayload` with what dragging `entities` carries, labelled by `name` (the first's) or
    /// their count.
    public static void Payload(ReadOnlySpan<Guid> entities, string name, DragPayload outPayload)
    {
        ArgumentNullException.ThrowIfNull(outPayload);

        StringBuilder text = new StringBuilder();
        foreach (Guid id in entities)
        {
            _ = text.Append(id.ToString("D")).Append('\n');
        }

        outPayload.Type = PayloadType;
        outPayload.Value = text.ToString();
        outPayload.Label = (entities.Length == 1) ? name : $"{entities.Length} entities";
        outPayload.Allowed = (byte)(Events.DropEffectsLink | Events.DropEffectsMove);
    }

    /// The entities `payload` carries, appended to `outEntities`; false when it carries none.
    public static bool Read(DragPayload payload, List<Guid> outEntities)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(outEntities);

        if ((payload.Type != PayloadType) || (payload.Value is not string text))
        {
            return false;
        }

        int count = outEntities.Count;
        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Guid.TryParse(line, out Guid id))
            {
                outEntities.Add(id);
            }
        }

        return outEntities.Count > count;
    }
}

/// What a hierarchy asks of its page. The hooks are its own; the rest is borrowed.
public sealed class SceneHierarchyServices
{
    public EditorContext? Context;

    /// The page its actions run over.
    public EditorPage? Page;

    /// The entities' type icons; null: none.
    public EditorIcons? Icons;

    /// The top row's icon.
    public string SceneIcon = string.Empty;

    /// The top row's text.
    public Func<string>? SceneName;

    /// A double-click frames an entity.
    public Action<Guid>? Frame;

    /// A prefab dropped in, under `parent` (nil: the scene's root); false when it was not.
    public Func<Guid, Guid, bool>? SpawnPrefab;
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "The GUI tree owns its nodes; Detach closes the menu, as the Beef's destructor did.")]
public sealed class SceneHierarchyView
{
    private const ItemId SceneRowId = SceneTreeModel.SceneRowId;

    private readonly SceneEditContext m_edit;
    private readonly SceneHierarchyServices m_services;
    private readonly Model m_model;

    /// Rows built with children before: one new to children opens.
    private readonly HashSet<ItemId> m_known = [];

    private readonly TreeView? m_tree;
    private readonly TextField? m_search;
    private readonly Diligent.GUI.Button? m_clear;

    /// The add button.
    private readonly PageActionBar? m_bar;

    private Menu? m_menu;
    private readonly uint m_menuListener;
    private readonly uint m_keyListener;
    private string m_filter = string.Empty;
    private ulong m_revision = ulong.MaxValue;
    private bool m_syncing;
    private bool m_built;

    /// The first build is done: what gains children from now on opens.
    private bool m_opened;

    /// The hierarchy over `edit`'s scene in `pane` (the markup's `hierarchy-tree`,
    /// `hierarchy-search`, `hierarchy-clear`, `hierarchy-add`, by id). `edit` and `pane` are
    /// borrowed and outlive it.
    public SceneHierarchyView(SceneEditContext edit, SceneHierarchyServices services, Node pane)
    {
        ArgumentNullException.ThrowIfNull(services);

        m_edit = edit;
        m_services = services;
        m_model = new Model(this);
        m_tree = Find<TreeView>(pane, "hierarchy-tree");
        m_search = Find<TextField>(pane, "hierarchy-search");
        m_clear = Find<Diligent.GUI.Button>(pane, "hierarchy-clear");
        if ((m_services.Context != null) && (m_services.Page != null))
        {
            m_bar = new PageActionBar(m_services.Context.Actions, m_services.Page);
            m_bar.Bind(Find<ButtonBase>(pane, "hierarchy-add"), SceneActionIds.EntityCreate);
        }

        m_search?.SetOnTextChanging(text => Search(text.ToString()));
        if (m_clear != null)
        {
            m_clear.Visible = false;
            m_clear.SetOnClick(() =>
            {
                if (m_search != null)
                {
                    m_search.Text = "";
                }

                Search("");
            });
        }

        if (m_tree != null)
        {
            m_tree.SelectionMode = SelectionMode.Multi;
            m_tree.Model = m_model;
            m_tree.SetOnSelectionChanged(index => SyncSelectionFromTree());
            m_tree.SetOnActivated(index =>
            {
                Guid entity = EntityOfNode(index.InternalId);
                if ((entity != Guid.Empty) && (m_services.Frame != null))
                {
                    m_services.Frame(entity);
                }
            });

            m_tree.DragType = EntityDrag.PayloadType;
            m_tree.SetOnDragPayload((payload, ids) =>
            {
                List<Guid> entities = [];
                foreach (ItemId id in ids)
                {
                    Guid entity = EntityOfId(id);
                    if (entity != Guid.Empty)
                    {
                        entities.Add(entity);
                    }
                }

                if (entities.Count > 0)
                {
                    DragOf([.. entities], payload);
                }
            });

            m_menuListener = m_tree.AddEventListener(EventType.ContextMenu, e =>
            {
                Float2 at = ((MouseEvent)e).Position;
                ShowMenu(m_tree.ItemAt(at), at);
                e.Handled = true;
            });

            m_keyListener = m_tree.AddEventListener(EventType.KeyDown, e =>
            {
                KeyEvent key = (KeyEvent)e;

                // The tree's own: an edit's field keeps its Delete.
                if (((KeyCode)key.KeyCode == KeyCode.Delete) && (key.Modifiers == 0)
                    && !m_tree.IsEditing)
                {
                    RunAction(SceneActionIds.EntityDelete);
                    e.Handled = true;
                }
            });
        }

        // The page's selection into the tree (a viewport pick, a marquee, an undo).
        m_edit.EntitySelection.OnChanged = () =>
        {
            if (!m_syncing)
            {
                SyncSelectionToTree();
            }
        };

        Refresh();
    }

    /// Lets the selection, the tree and the pane's controls go, before the scene does. What the
    /// Beef's destructor did.
    public void Detach()
    {
        m_edit.EntitySelection.OnChanged = null;
        if ((m_menu != null) && m_menu.IsOpen)
        {
            m_menu.Close();
        }

        if (m_tree != null)
        {
            _ = m_tree.RemoveEventListener(m_menuListener);
            _ = m_tree.RemoveEventListener(m_keyListener);
            m_tree.SetOnSelectionChanged(null);
            m_tree.SetOnActivated(null);
            m_tree.SetOnDragPayload(null);
            m_tree.Model = null;
        }

        m_search?.SetOnTextChanging(null);
        m_clear?.SetOnClick(null);
    }

    /// Once a frame: built again when the scene changed; the add button as its action is now.
    public void Refresh()
    {
        if (!m_built || (m_edit.Scene.Revision != m_revision))
        {
            m_revision = m_edit.Scene.Revision;
            Build();
        }

        m_bar?.Sync();
    }

    /// The search, as typing it does.
    public void Search(string text)
    {
        if ((m_filter == text) && m_built)
        {
            return;
        }

        m_filter = text ?? string.Empty;
        if (m_clear != null)
        {
            m_clear.Visible = m_filter.Length > 0;
        }

        // A whole guid asks for that entity: shown with its way open, selected and scrolled to.
        Diligent.Scenes.Scene scene = m_edit.Scene;
        bool whole = SearchFilter.FilterAsGuid(m_filter, out Guid wanted)
            && scene.IsValid(scene.FindEntity(wanted));
        Build();
        if (whole)
        {
            OpenWayTo(wanted);
            m_edit.EntitySelection.Set(wanted);
        }
    }

    /// Whether the scene's own row is selected (the scene's settings are the scene selected; the
    /// inspector shows them).
    public bool SceneSelected => (m_tree != null) && m_tree.IsIdSelected(SceneRowId);

    /// The in-place rename of an entity's row (F2, the menu's Rename).
    public void BeginRename(Guid entity)
    {
        if (m_tree == null)
        {
            return;
        }

        OpenWayTo(entity);
        int item = ItemOf(entity);
        if (item >= 0)
        {
            _ = m_tree.BeginEdit(item);
        }
    }

    /// The menu of the row at item `item` (-1: the background's) at `at`, where the press was.
    public void ShowMenu(int item, Float2 at)
    {
        if ((m_tree == null) || (m_services.Context == null))
        {
            return;
        }

        EditorActionRegistry actions = m_services.Context.Actions;
        EditorPage? page = m_services.Page;
        if ((m_menu != null) && m_menu.IsOpen)
        {
            m_menu.Close();
        }

        m_menu = new Menu();
        Guid entity = EntityAt(item);
        if (entity == Guid.Empty)
        {
            // The scene's row or the background: what makes a root.
            _ = actions.AppendActionItems(m_menu, page, SceneActionIds.EntityCreate,
                SceneActionIds.EntitySpawnPrefab, SceneActionIds.EntityPaste);
        }
        else
        {
            // A press on a row not selected selects it alone first, so the actions act on it.
            if (!m_edit.EntitySelection.Contains(entity))
            {
                m_edit.EntitySelection.Set(entity);
            }

            _ = actions.AppendActionItems(m_menu, page, SceneActionIds.EntityCreateChild);
            m_menu.AddItem("Rename", () => BeginRename(entity)).Shortcut = "F2";
            m_menu.AddItem("Copy ID", () =>
            {
                EventDispatcher? dispatcher = m_tree.EventDispatcher;
                m_services.Context?.CopyText(dispatcher?.Clipboard, entity.ToString("D"),
                    "entity ID");
            });

            m_menu.AddSeparator();
            _ = actions.AppendActionItems(m_menu, page, SceneActionIds.EntityDuplicate,
                SceneActionIds.EntityCreatePrefab, SceneActionIds.EntitySpawnPrefabAsChild,
                SceneActionIds.EntitySpawnPrefab);
            if (actions.IsEnabled(SceneActionIds.PrefabApply, page))
            {
                m_menu.AddSeparator();
                _ = actions.AppendActionItems(m_menu, page, SceneActionIds.PrefabApply,
                    SceneActionIds.PrefabRevert);
            }

            m_menu.AddSeparator();
            _ = actions.AppendActionItems(m_menu, page, SceneActionIds.EntityCopy,
                SceneActionIds.EntityPasteAsChild);
            m_menu.AddSeparator();
            _ = actions.AppendActionItems(m_menu, page, SceneActionIds.EntityDelete);
        }

        // `at` is a pointer's, in world space.
        m_menu.Open(m_tree, m_tree.RootNode!.ConvertToNodeSpace(at));
    }

    // === For tests ===

    public TreeView? Tree => m_tree;

    /// The shown rows' texts in order, the scene's first, nested by two spaces a level, joined by
    /// " | ", into `outText`.
    public void Rows(StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        if (m_tree == null)
        {
            return;
        }

        StringBuilder text = new StringBuilder();
        for (int item = 0; item < m_tree.GetItemCount(); item++)
        {
            if (outText.Length > 0)
            {
                _ = outText.Append(" | ");
            }

            for (int depth = m_tree.ItemDepth(item); depth > 0; depth--)
            {
                _ = outText.Append("  ");
            }

            _ = text.Clear();
            m_tree.GetItemText(item, text);
            _ = outText.Append(text);
        }
    }

    /// The entity of shown item `item` (nil: the scene's row, or none).
    public Guid EntityAt(int item)
    {
        if ((m_tree == null) || (item < 0) || (item >= m_tree.GetItemCount()))
        {
            return Guid.Empty;
        }

        return EntityOfNode(m_tree.GetItemIndex(item).InternalId);
    }

    /// The item showing `entity`; -1 when it is not shown.
    public int ItemOf(Guid entity)
    {
        if ((m_tree == null) || (entity == Guid.Empty))
        {
            return -1;
        }

        for (int item = 0; item < m_tree.GetItemCount(); item++)
        {
            if (EntityAt(item) == entity)
            {
                return item;
            }
        }

        return -1;
    }

    public Menu? OpenMenu => ((m_menu != null) && m_menu.IsOpen) ? m_menu : null;

    /// What a drag of `entities` carries, into `outPayload`.
    public void DragOf(ReadOnlySpan<Guid> entities, DragPayload outPayload)
    {
        Diligent.Scenes.Scene scene = m_edit.Scene;
        EntityHandle first = entities.IsEmpty
            ? new EntityHandle()
            : scene.FindEntity(entities[0]);
        EntityDrag.Payload(entities, first.IsAssigned ? scene.GetEntityName(first) : "",
            outPayload);
    }

    /// Whether `drop` would be taken, and takes it (what a drag ending on the tree does).
    public bool CanTake(ModelDrop drop) => m_model.CanDrop(drop, new StringBuilder())
        != DropEffect.None;

    public bool Take(ModelDrop drop) => CanTake(drop) && m_model.Drop(drop);

    /// The model index of `entity` (nil: the scene's row).
    public ModelIndex IndexOf(Guid entity) => m_model.IndexOf(entity);

    // === Underneath ===

    private void Build()
    {
        m_built = true;
        Diligent.Scenes.Scene scene = m_edit.Scene;
        m_model.Build(scene, (m_services.SceneName != null) ? m_services.SceneName() : scene.Name,
            m_services.SceneIcon, m_services.Icons, m_filter);

        // The scene's row is always open. The scene opens with its top level shown (a model's
        // skeleton stays closed); after that an entity seen with children for the first time opens
        // (what an edit makes shows), and one the user closed stays closed.
        if (m_tree != null)
        {
            m_tree.SetIdExpanded(SceneRowId, true);
            bool first = !m_opened;
            m_opened = true;
            foreach (SceneTreeModel.Row row in m_model.Rows)
            {
                if ((row.Entity == Guid.Empty) || (row.Children.Count == 0))
                {
                    continue;
                }

                ItemId id = IdOfEntity(row.Entity);
                if (m_known.Add(id) && !first)
                {
                    m_tree.SetIdExpanded(id, true);
                }
            }

            // A search opens every way to its matches.
            if (m_filter.Length > 0)
            {
                foreach (SceneTreeModel.Row row in m_model.Rows)
                {
                    if ((row.Entity != Guid.Empty) && (row.Children.Count > 0))
                    {
                        m_tree.SetIdExpanded(IdOfEntity(row.Entity), true);
                    }
                }
            }
        }

        m_model.Reset();
        SyncSelectionToTree();
    }

    /// A drop's target: the entity it goes under (nil: a root) and the sibling it goes before (nil:
    /// last); false when the row it names is gone.
    private bool DropTarget(ModelDrop drop, out Guid parent, out Guid before)
    {
        parent = Guid.Empty;
        before = Guid.Empty;
        if (!drop.Index.IsValid)
        {
            // Below the rows: the end of the roots.
            return true;
        }

        Guid target = EntityOfNode(drop.Index.InternalId);
        if ((target == Guid.Empty) || (drop.Place == DropPlace.On))
        {
            // Onto an entity: under it; onto the scene's row: a root.
            parent = target;
            return true;
        }

        Diligent.Scenes.Scene scene = m_edit.Scene;
        EntityHandle e = scene.FindEntity(target);
        if (!scene.IsValid(e))
        {
            return false;
        }

        EntityHandle up = scene.GetParent(e);
        parent = scene.IsValid(up) ? scene.GetEntityId(up) : Guid.Empty;
        if (drop.Place == DropPlace.Before)
        {
            before = target;
        }
        else
        {
            EntityHandle next = scene.GetNextSibling(e);
            before = scene.IsValid(next) ? scene.GetEntityId(next) : Guid.Empty;
        }

        return true;
    }

    private void SyncSelectionToTree()
    {
        if (m_tree == null)
        {
            return;
        }

        List<ItemId> ids = [];
        foreach (Guid entity in m_edit.EntitySelection.Items)
        {
            ids.Add(IdOfEntity(entity));
        }

        m_syncing = true;
        m_tree.SetSelectedIds([.. ids]);
        m_syncing = false;
    }

    private void SyncSelectionFromTree()
    {
        if (m_syncing || (m_tree == null))
        {
            return;
        }

        List<ItemId> ids = [];
        m_tree.GetSelectedIds(ids);

        List<Guid> entities = [];
        foreach (ItemId id in ids)
        {
            Guid entity = EntityOfId(id);
            if (entity != Guid.Empty)
            {
                entities.Add(entity);
            }
        }

        m_syncing = true;
        if (entities.Count == 0)
        {
            // The scene's row, or nothing: no entity.
            m_edit.EntitySelection.Clear();
        }
        else
        {
            m_edit.EntitySelection.Set([.. entities]);
        }

        m_syncing = false;
    }

    private void OpenWayTo(Guid entity)
    {
        if (m_tree == null)
        {
            return;
        }

        Diligent.Scenes.Scene scene = m_edit.Scene;
        for (EntityHandle e = scene.GetParent(scene.FindEntity(entity)); scene.IsValid(e);
            e = scene.GetParent(e))
        {
            m_tree.SetIdExpanded(IdOfEntity(scene.GetEntityId(e)), true);
        }
    }

    private void RunAction(string id)
    {
        if (m_services.Context == null)
        {
            return;
        }

        // Refused (while simulating, say): said, not swallowed.
        Result ran = m_services.Context.Actions.Execute(id, m_services.Page);
        if (ran.IsError && (ran.Error == ErrorCode.NotSupported))
        {
            m_services.Context.SetStatus("Not while the scene simulates: stop it first.");
        }
    }

    private Guid EntityOfNode(long node) => m_model.EntityOfNode(node);

    private Guid EntityOfId(ItemId id) => m_model.EntityOfId(id);

    private static ItemId IdOfEntity(Guid entity) => SceneTreeModel.IdOfEntity(entity);

    private static T? Find<T>(Node under, string id)
        where T : Node
    {
        ArgumentNullException.ThrowIfNull(under);

        List<Node> pending = [under];
        while (pending.Count > 0)
        {
            Node node = pending[^1];
            pending.RemoveAt(pending.Count - 1);
            if ((node is UIWidget widget) && (widget.Id == id))
            {
                return node as T;
            }

            for (int i = 0; i < node.ChildCount; i++)
            {
                pending.Add(node.GetChildAt(i)!);
            }
        }

        return null;
    }

    // The tree's model: the scene as the shared tree shows it (SceneTreeModel), plus rename in
    // place and drops (a reparent, a reorder, a prefab spawned). A build tells the view once.
    private sealed class Model : SceneTreeModel
    {
        private readonly SceneHierarchyView m_view;

        internal Model(SceneHierarchyView view) => m_view = view;

        /// An entity's name is edited in place (F2, the menu's Rename); the scene's row is not.
        public override bool IsEditable(ModelIndex index) =>
            EntityOfNode(index.InternalId) != Guid.Empty;

        /// The rename, one undo; refused for an empty name.
        public override bool SetData(ModelIndex index, Variant value)
        {
            Guid entity = EntityOfNode(index.InternalId);
            string name = value.AsString;
            if ((entity == Guid.Empty) || (name.Length == 0))
            {
                return false;
            }

            m_view.m_edit.RenameEntity(entity, name);
            return true;
        }

        public override DropEffect CanDrop(ModelDrop drop, StringBuilder reason)
        {
            ArgumentNullException.ThrowIfNull(reason);

            if (!m_view.DropTarget(drop, out Guid parent, out Guid before))
            {
                return DropEffect.None;
            }

            // The scene's own entities move: never inside themselves.
            List<Guid> moved = [];
            if (MovedEntities(drop, moved, reason))
            {
                foreach (Guid entity in moved)
                {
                    if ((parent != Guid.Empty) && m_view.m_edit.IsSelfOrAncestor(parent, entity))
                    {
                        _ = reason.Clear().Append("An entity cannot go inside itself");
                        return DropEffect.None;
                    }
                }

                return DropEffect.Move;
            }

            if (reason.Length > 0)
            {
                return DropEffect.None;
            }

            // Prefabs from the assets: an instance of each, there.
            List<AssetDrag> assets = [];
            if ((drop.Payload != null) && (m_view.m_services.SpawnPrefab != null)
                && AssetDrag.ReadAll(drop.Payload, assets))
            {
                foreach (AssetDrag asset in assets)
                {
                    if (!AssetTypeNames.Matches(asset.TypeName, "PrefabDocument"))
                    {
                        _ = reason.Clear().Append("Only a prefab goes into the scene");
                        return DropEffect.None;
                    }
                }

                return DropEffect.Copy;
            }

            _ = before;
            return DropEffect.None;
        }

        public override bool Drop(ModelDrop drop)
        {
            if (CanDrop(drop, new StringBuilder()) == DropEffect.None)
            {
                return false;
            }

            _ = m_view.DropTarget(drop, out Guid parent, out Guid before);
            SceneEditContext edit = m_view.m_edit;

            // What moves, read before the first move builds nothing (the rows are as dropped).
            List<Guid> moved = [];
            if (MovedEntities(drop, moved, new StringBuilder()))
            {
                foreach (Guid entity in moved)
                {
                    if ((entity == before) || (entity == parent))
                    {
                        continue;
                    }

                    if ((before != Guid.Empty) || (parent == Guid.Empty))
                    {
                        // Nil before a root: the end of the roots.
                        edit.MoveEntityBefore(entity, before);
                    }
                    else
                    {
                        // The end of the parent's children.
                        edit.ReparentEntity(entity, parent);
                    }
                }

                return true;
            }

            List<AssetDrag> assets = [];
            if (drop.Payload != null)
            {
                _ = AssetDrag.ReadAll(drop.Payload, assets);
            }

            bool spawned = false;
            foreach (AssetDrag asset in assets)
            {
                spawned = m_view.m_services.SpawnPrefab!(asset.Id, parent) || spawned;
            }

            return spawned;
        }

        /// The entities a drop moves within the scene, in order: this tree's rows, whether the drop
        /// names them (its ids) or carries them (an entity drag, which is what the rows' own drag
        /// carries: the view no longer knows its rows then). False when it moves none; `reason` says
        /// why when that is a refusal, not another kind of drop.
        private bool MovedEntities(ModelDrop drop, List<Guid> outEntities, StringBuilder reason)
        {
            outEntities.Clear();
            if (ReferenceEquals(drop.Source, this) && !drop.Ids.IsEmpty)
            {
                foreach (ItemId id in drop.Ids)
                {
                    Guid entity = EntityOfId(id);
                    if (entity == Guid.Empty)
                    {
                        _ = reason.Clear().Append("The scene stays where it is");
                        return false;
                    }

                    outEntities.Add(entity);
                }

                return true;
            }

            if ((drop.Payload == null) || !EntityDrag.Read(drop.Payload, outEntities)
                || (outEntities.Count == 0))
            {
                return false;
            }

            Diligent.Scenes.Scene scene = m_view.m_edit.Scene;
            foreach (Guid entity in outEntities)
            {
                if (!scene.IsValid(scene.FindEntity(entity)))
                {
                    _ = reason.Clear().Append("These entities are in another scene");
                    return false;
                }
            }

            return true;
        }
    }
}
