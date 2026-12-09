using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.GUI;

// TreeModel: a concrete hierarchical model, nodes with a text label and children. Nodes are kept
// in a flat array; a ModelIndex's InternalId is the node's array index, which the tree methods
// (Index, ParentIndex, RowCount of a parent, HasChildren) navigate by. A removed node keeps its
// slot, detached rather than erased, so node ids stay stable and a view keeps its selection and
// expansion by id. Each edit tells the views the rows it touched under their parent.
//
// Its nested Node is its own private class, and nothing to do with the GUI's Node: the graph that
// first measured the cycle counted this file as naming the widget, which it never did.
public partial class TreeModel : IModel
{
    /// The parent id of a top-level node.
    public const int Root = -1;

    private readonly List<Node> m_nodes = [];
    private readonly List<int> m_roots = [];

    /// Add a node under `parentId`, Root for a top-level one; returns the new node's id.
    public int AddNode(int parentId, ReadOnlySpan<char> text)
    {
        int id = m_nodes.Count;
        Node node = new Node
        {
            Text = new string(text),
            Parent = parentId,
        };
        m_nodes.Add(node);

        List<int> siblings = SiblingsUnder(parentId);
        siblings.Add(id);
        NotifyRowsInserted(IndexOfNode(parentId), siblings.Count - 1, 1);
        return id;
    }

    /// Removes a node and what is under it; their ids are not reused.
    public void RemoveNode(int nodeId)
    {
        if (!IsLive(nodeId))
        {
            return;
        }

        int parentId = m_nodes[nodeId].Parent;
        ModelIndex parent = IndexOfNode(parentId);
        int row = RowOf(nodeId);
        SiblingsUnder(parentId).RemoveAt(row);
        Detach(nodeId);
        NotifyRowsRemoved(parent, row, 1);
    }

    public void SetText(int nodeId, ReadOnlySpan<char> text)
    {
        if (!IsLive(nodeId))
        {
            return;
        }

        m_nodes[nodeId].Text = new string(text);
        NotifyRowsChanged(IndexOfNode(m_nodes[nodeId].Parent), RowOf(nodeId), 1);
    }

    /// A node's icon: its image's source, and a class on it a sheet styles; empty is none.
    public void SetIcon(int nodeId, ReadOnlySpan<char> source, ReadOnlySpan<char> iconClass = default)
    {
        if (!IsLive(nodeId))
        {
            return;
        }

        m_nodes[nodeId].Icon = new string(source);
        m_nodes[nodeId].IconClass = new string(iconClass);
        NotifyRowsChanged(IndexOfNode(m_nodes[nodeId].Parent), RowOf(nodeId), 1);
    }

    /// Moves a node, with what is under it, under `parentId` at `row`; past the end is last.
    /// False when that would put it inside itself.
    public bool MoveNode(int nodeId, int parentId, int row)
    {
        if (!IsLive(nodeId) || ((parentId != Root) && !IsLive(parentId))
            || IsWithin(parentId, nodeId))
        {
            return false;
        }

        Unlink(nodeId);
        List<int> siblings = SiblingsUnder(parentId);
        siblings.Insert(((row < 0) || (row > siblings.Count)) ? siblings.Count : row, nodeId);
        m_nodes[nodeId].Parent = parentId;
        NotifyReset();
        return true;
    }

    // Its own nodes move: onto a node, becoming its last child, or beside one; never inside
    // themselves. A text payload comes in as a new node.
    public override DropEffect CanDrop(ModelDrop drop, StringBuilder reason)
    {
        ArgumentNullException.ThrowIfNull(reason);

        int parent = DropParent(drop);
        if (ReferenceEquals(drop.Source, this) && !drop.Ids.IsEmpty)
        {
            foreach (ulong id in drop.Ids)
            {
                if (IsWithin(parent, (int)id))
                {
                    reason.Clear();
                    reason.Append("A node cannot go inside itself");
                    return DropEffect.None;
                }
            }

            // A tree moves its nodes; copying a subtree is not taken.
            return DropEffect.Move;
        }

        if ((drop.Payload != null)
            && string.Equals(drop.Payload.Type, "text", StringComparison.Ordinal))
        {
            return DropEffect.Copy;
        }

        return DropEffect.None;
    }

    public override bool Drop(ModelDrop drop)
    {
        if (CanDrop(drop, new StringBuilder()) == DropEffect.None)
        {
            return false;
        }

        int parent = DropParent(drop);
        int row = DropRow(drop, parent);

        if (!ReferenceEquals(drop.Source, this) || drop.Ids.IsEmpty)
        {
            // The payload's string, or its label.
            DragPayload payload = drop.Payload!;
            string text = (payload.Value is string held) ? held : payload.Label;

            int id = AddNode(parent, text);
            MoveNode(id, parent, row);
            return true;
        }

        foreach (ulong dragged in drop.Ids)
        {
            int node = (int)dragged;

            // A node moving down within its own parent: the row past it shifts back by one.
            List<int> siblings = SiblingsUnder(parent);
            for (int i = 0; (i < siblings.Count) && (i < row); i++)
            {
                if (siblings[i] == node)
                {
                    row--;
                    break;
                }
            }

            if (MoveNode(node, parent, row))
            {
                row++;
            }
        }

        return true;
    }

    public void Clear()
    {
        m_nodes.Clear();
        m_roots.Clear();
        NotifyReset();
    }

    /// The index of a node; invalid for Root or a removed node.
    public ModelIndex IndexOfNode(int nodeId) =>
        IsLive(nodeId) ? ModelIndex.Make(RowOf(nodeId), 0, nodeId) : new ModelIndex();

    /// The node's text; empty for no node.
    public string TextOf(int nodeId) =>
        ((nodeId >= 0) && (nodeId < m_nodes.Count)) ? m_nodes[nodeId].Text : string.Empty;

    public override int ColumnCount() => 1;

    public override int RowCount(ModelIndex parent)
    {
        if (!parent.IsValid)
        {
            return m_roots.Count;
        }

        int id = (int)parent.InternalId;
        return ((id >= 0) && (id < m_nodes.Count)) ? m_nodes[id].Children.Count : 0;
    }

    public override ModelIndex Index(int row, int column, ModelIndex parent)
    {
        int childId = ChildIdAt(parent, row);
        if (childId < 0)
        {
            return new ModelIndex();
        }

        return ModelIndex.Make(row, column, childId);
    }

    public override ModelIndex ParentIndex(ModelIndex child)
    {
        int id = (int)child.InternalId;
        if ((id < 0) || (id >= m_nodes.Count))
        {
            return new ModelIndex();
        }

        int parentId = m_nodes[id].Parent;
        if (parentId == Root)
        {
            // Top-level: no parent.
            return new ModelIndex();
        }

        return ModelIndex.Make(RowOf(parentId), 0, parentId);
    }

    public override bool HasChildren(ModelIndex parent) => RowCount(parent) > 0;

    public override Variant Data(ModelIndex index, ModelRole role = ModelRole.Display)
    {
        int id = (int)index.InternalId;
        if ((id < 0) || (id >= m_nodes.Count))
        {
            return default;
        }

        Node node = m_nodes[id];
        if ((role == ModelRole.Display) || (role == ModelRole.Sort))
        {
            return new Variant(node.Text);
        }

        if ((role == ModelRole.Icon) && (node.Icon.Length != 0))
        {
            return new Variant(node.Icon);
        }

        if ((role == ModelRole.IconClass) && (node.IconClass.Length != 0))
        {
            return new Variant(node.IconClass);
        }

        return default;
    }

    /// The child list a node is under: the top level's for Root.
    private List<int> SiblingsUnder(int parentId) =>
        (parentId == Root) ? m_roots : m_nodes[parentId].Children;

    private int ChildIdAt(ModelIndex parent, int row)
    {
        if (!parent.IsValid)
        {
            return ((row >= 0) && (row < m_roots.Count)) ? m_roots[row] : -1;
        }

        int id = (int)parent.InternalId;
        if ((id < 0) || (id >= m_nodes.Count))
        {
            return -1;
        }

        List<int> children = m_nodes[id].Children;
        return ((row >= 0) && (row < children.Count)) ? children[row] : -1;
    }

    /// The row index of `nodeId` within its parent's child list, or the root list.
    private int RowOf(int nodeId)
    {
        if ((nodeId < 0) || (nodeId >= m_nodes.Count))
        {
            return -1;
        }

        List<int> siblings = SiblingsUnder(m_nodes[nodeId].Parent);
        for (int i = 0; i < siblings.Count; i++)
        {
            if (siblings[i] == nodeId)
            {
                return i;
            }
        }

        return -1;
    }

    private bool IsLive(int nodeId) =>
        (nodeId >= 0) && (nodeId < m_nodes.Count) && !m_nodes[nodeId].Removed;

    /// Marks a node and what is under it removed, their slots kept.
    private void Detach(int nodeId)
    {
        Node node = m_nodes[nodeId];
        node.Removed = true;
        foreach (int child in node.Children)
        {
            Detach(child);
        }

        node.Children.Clear();
    }

    /// Takes a live node out of its parent's children, to be put back elsewhere.
    private void Unlink(int nodeId)
    {
        List<int> siblings = SiblingsUnder(m_nodes[nodeId].Parent);
        for (int i = 0; i < siblings.Count; i++)
        {
            if (siblings[i] == nodeId)
            {
                siblings.RemoveAt(i);
                break;
            }
        }
    }

    /// Whether `nodeId` is `ancestorId` or lies under it.
    private bool IsWithin(int nodeId, int ancestorId)
    {
        for (int n = nodeId; (n != Root) && IsLive(n); n = m_nodes[n].Parent)
        {
            if (n == ancestorId)
            {
                return true;
            }
        }

        return false;
    }

    /// The node a drop goes under: onto a node, that node; beside one, its parent.
    private int DropParent(ModelDrop drop)
    {
        if (!drop.Index.IsValid)
        {
            return Root;
        }

        int at = (int)drop.Index.InternalId;
        if (drop.Place == DropPlace.On)
        {
            return at;
        }

        return IsLive(at) ? m_nodes[at].Parent : Root;
    }

    /// The row under that parent a drop goes to, past the end when the row it is beside is gone.
    private int DropRow(ModelDrop drop, int parent)
    {
        List<int> siblings = SiblingsUnder(parent);
        if (!drop.Index.IsValid || (drop.Place == DropPlace.On))
        {
            return siblings.Count;
        }

        int row = RowOf((int)drop.Index.InternalId);
        int at = (drop.Place == DropPlace.Before) ? row : (row + 1);
        return (at < 0) ? siblings.Count : at;
    }

    private partial class Node
    {
        public string Text { get; set; } = string.Empty;

        /// Its image's source, or none.
        public string Icon { get; set; } = string.Empty;

        /// A class on that image.
        public string IconClass { get; set; } = string.Empty;

        public int Parent { get; set; } = -1;

        public List<int> Children { get; } = [];

        /// Detached: its slot kept so ids stay stable.
        public bool Removed { get; set; }
    }
}
