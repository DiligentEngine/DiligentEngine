using System;
using System.Collections.Generic;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using ItemId = System.UInt64;

namespace Diligent.Editor.Scene;

// The scene as its hierarchy shows it, a GUI tree model built from the live scene, for the
// hierarchy and the entity picker alike (the picker is the hierarchy's tree in a picker's frame).
// The scene is the top row (node 0); under it the roots in list order, each one's children depth
// first; each entity by its first component's type icon (a plain entity the generic one), a
// prefab's members and inactive entities marked as such. With a search, an entity shows when its
// subtree holds a match, so a match keeps what holds it. A row's id is its entity's guid (the
// scene's row a fixed one), so what is open and selected survives each build. It is read only; the
// hierarchy's own model adds rename and drops.
public class SceneTreeModel : IModel
{
    /// The scene's row: an id no entity's guid gives (they are masked apart from it).
    public const ItemId SceneRowId = 0x5ce4e0000000001UL;

    /// By node id.
    private readonly List<Row> m_rows = [];
    private readonly Dictionary<ItemId, Guid> m_entityOfId = [];
    private string m_filter = string.Empty;

    /// Borrowed for a build.
    private EditorIcons? m_icons;

    /// The rows as built, by node id.
    public IReadOnlyList<Row> Rows => m_rows;

    /// An entity's row id from its guid, masked apart from the scene's row.
    public static ItemId IdOfEntity(Guid entity)
    {
        if (entity == Guid.Empty)
        {
            return SceneRowId;
        }

        // The Beef read the guid's two words through a pointer; a C# guid gives its bytes.
        Span<byte> bytes = stackalloc byte[16];
        _ = entity.TryWriteBytes(bytes);
        ulong low = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(bytes);
        ulong high = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(bytes[8..]);
        return (low ^ (high * 31)) & ~SceneRowId;
    }

    /// The rows from `scene`, its own row reading `sceneName` by `sceneIcon`, the entities by
    /// `icons`' type icons (null: none), only what `filter` keeps (empty: all). It does not tell
    /// the view: the owner opens what it wants open, then calls Reset.
    public void Build(Diligent.Scenes.Scene scene, string sceneName, string sceneIcon,
        EditorIcons? icons, string filter)
    {
        ArgumentNullException.ThrowIfNull(scene);

        m_rows.Clear();
        m_entityOfId.Clear();
        m_filter = filter ?? string.Empty;
        m_icons = icons;

        m_rows.Add(new Row
        {
            Name = sceneName,
            Icon = sceneIcon,
        });

        // Roots in list order (the order reordering keeps and saving writes), then each one's
        // children depth first; with a search, an entity whose subtree holds a match.
        for (EntityHandle r = scene.FirstRoot; r.IsAssigned; r = scene.GetNextSibling(r))
        {
            if (SubtreeMatches(scene, r))
            {
                AddEntity(scene, r, 0);
            }
        }

        m_icons = null;
    }

    public void Reset() => NotifyReset();

    /// The entity of a model node (nil: the scene's row, or none).
    public Guid EntityOfNode(long node) =>
        ((node >= 0) && (node < m_rows.Count)) ? m_rows[(int)node].Entity : Guid.Empty;

    /// The entity of a row id (nil: the scene's row, or none).
    public Guid EntityOfId(ItemId id) =>
        m_entityOfId.TryGetValue(id, out Guid entity) ? entity : Guid.Empty;

    /// The model index of `entity` (nil: the scene's row); invalid when it is not shown.
    public ModelIndex IndexOf(Guid entity)
    {
        for (int node = 0; node < m_rows.Count; node++)
        {
            if (m_rows[node].Entity == entity)
            {
                return ModelIndex.Make(m_rows[node].RowInParent, 0, node);
            }
        }

        return new ModelIndex();
    }

    // === IModel ===

    public override int RowCount(ModelIndex parent)
    {
        if (!parent.IsValid)
        {
            return (m_rows.Count == 0) ? 0 : 1;
        }

        long node = parent.InternalId;
        return ((node >= 0) && (node < m_rows.Count)) ? m_rows[(int)node].Children.Count : 0;
    }

    public override int ColumnCount() => 1;

    public override ModelIndex Index(int row, int column, ModelIndex parent)
    {
        if (!parent.IsValid)
        {
            return ((row == 0) && (m_rows.Count != 0))
                ? ModelIndex.Make(0, column, 0)
                : new ModelIndex();
        }

        long node = parent.InternalId;
        if ((node < 0) || (node >= m_rows.Count))
        {
            return new ModelIndex();
        }

        List<int> children = m_rows[(int)node].Children;
        return ((row >= 0) && (row < children.Count))
            ? ModelIndex.Make(row, column, children[row])
            : new ModelIndex();
    }

    public override ModelIndex ParentIndex(ModelIndex child)
    {
        long node = child.InternalId;
        if ((node <= 0) || (node >= m_rows.Count))
        {
            return new ModelIndex();
        }

        int parent = m_rows[(int)node].Parent;
        return (parent >= 0)
            ? ModelIndex.Make(m_rows[parent].RowInParent, 0, parent)
            : new ModelIndex();
    }

    public override ItemId IdOf(ModelIndex index) =>
        index.IsValid ? IdOfEntity(EntityOfNode(index.InternalId)) : NoItem;

    public override Variant Data(ModelIndex index, ModelRole role = ModelRole.Display)
    {
        long node = index.InternalId;
        if ((node < 0) || (node >= m_rows.Count))
        {
            return new Variant();
        }

        Row row = m_rows[(int)node];
        return role switch
        {
            ModelRole.Display or ModelRole.Sort => new Variant(row.Name),
            ModelRole.Icon => (row.Icon.Length == 0) ? new Variant() : new Variant(row.Icon),
            ModelRole.IconClass => (row.IconClass.Length == 0)
                ? new Variant()
                : new Variant(row.IconClass),
            ModelRole.RowClass => (row.Classes.Length == 0)
                ? new Variant()
                : new Variant(row.Classes),
            _ => new Variant(),
        };
    }

    // === Underneath ===

    private void AddEntity(Diligent.Scenes.Scene scene, EntityHandle e, int parent)
    {
        int node = m_rows.Count;
        Row row = new Row
        {
            Entity = scene.GetEntityId(e),
            Parent = parent,
            RowInParent = m_rows[parent].Children.Count,
            Name = scene.GetEntityName(e),
        };

        if (row.Name.Length == 0)
        {
            row.Name = "(unnamed)";
        }

        // A prefab's members read apart; an entity that is not active, with what is under it, dims.
        if (PrefabOverrides.FindMember(scene, row.Entity, out _))
        {
            row.Classes = "member";
        }

        if (!scene.IsEffectivelyActive(e))
        {
            row.Classes = (row.Classes.Length == 0) ? "inactive" : (row.Classes + " inactive");
        }

        IconOf(scene, e, row);
        m_entityOfId[IdOfEntity(row.Entity)] = row.Entity;
        m_rows[parent].Children.Add(node);
        m_rows.Add(row);

        for (EntityHandle c = scene.GetFirstChild(e); c.IsAssigned; c = scene.GetNextSibling(c))
        {
            if (SubtreeMatches(scene, c))
            {
                AddEntity(scene, c, node);
            }
        }
    }

    /// An entity by its first component that has an icon of its own; a plain entity by the generic
    /// one.
    private void IconOf(Diligent.Scenes.Scene scene, EntityHandle e, Row row)
    {
        if (m_icons == null)
        {
            return;
        }

        scene.ForEachManager(manager =>
        {
            if ((row.Icon.Length != 0) || (manager.ComponentType == null)
                || !manager.HasComponent(e))
            {
                return;
            }

            TypeIcon icon = m_icons.For(manager.ComponentType, string.Empty);
            row.Icon = icon.Source;
            row.IconClass = icon.Class;
        });

        if (row.Icon.Length == 0)
        {
            row.Icon = "Editor/Icons/cube.svg";
        }
    }

    private bool SubtreeMatches(Diligent.Scenes.Scene scene, EntityHandle e)
    {
        if ((m_filter.Length == 0)
            || SearchFilter.NameOrGuidMatches(scene.GetEntityName(e), scene.GetEntityId(e),
                m_filter))
        {
            return true;
        }

        for (EntityHandle c = scene.GetFirstChild(e); c.IsAssigned; c = scene.GetNextSibling(c))
        {
            if (SubtreeMatches(scene, c))
            {
                return true;
            }
        }

        return false;
    }

    public sealed class Row
    {
        /// Nil: the scene's row.
        public Guid Entity;
        public int Parent = -1;
        public int RowInParent;
        public string Name = string.Empty;

        /// "member", "inactive".
        public string Classes = string.Empty;
        public string Icon = string.Empty;
        public string IconClass = string.Empty;

        public List<int> Children { get; } = [];
    }
}
