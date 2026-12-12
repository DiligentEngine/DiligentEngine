using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// Creates an entity. The Guid is minted on the first Execute and REUSED by every redo, so later
/// commands that name the entity keep resolving.
public sealed class CreateEntityCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly string m_name;
    private readonly Guid m_parent;
    private Guid m_id;

    public CreateEntityCommand(SceneEditContext ctx, string name, Guid parent)
    {
        m_ctx = ctx;
        m_name = name;
        m_parent = parent;
    }

    public Guid CreatedId => m_id;

    public override string TypeId => "create_entity";

    public override bool Execute()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;
        EntityHandle parent = m_ctx.Resolve(m_parent);
        if ((m_parent != Guid.Empty) && !parent.IsAssigned)
        {
            // Parent gone.
            return false;
        }

        EntityHandle entity = (m_id != Guid.Empty)
            ? scene.CreateEntity(m_id, m_name)
            : scene.CreateEntity(m_name);
        if (!entity.IsAssigned)
        {
            return false;
        }

        if (m_id == Guid.Empty)
        {
            m_id = scene.GetEntityId(entity);
        }

        if (parent.IsAssigned)
        {
            scene.SetParent(entity, parent);
        }

        return true;
    }

    public override void Undo() => m_ctx.Scene.DestroyEntity(m_ctx.Resolve(m_id));
}

/// Destroys a subtree, remembering every entity and serializable component in it so undo rebuilds
/// it exactly: same guids, same parents, same transforms, same component bytes.
public sealed class DestroyEntityCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly List<SubtreeRecord> m_records = [];

    public DestroyEntityCommand(SceneEditContext ctx, Guid entity)
    {
        m_ctx = ctx;
        m_entity = entity;
    }

    public override string TypeId => "destroy_entity";

    public override bool Execute()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;
        EntityHandle root = m_ctx.Resolve(m_entity);
        if (!root.IsAssigned)
        {
            return false;
        }

        m_records.Clear();
        SubtreeRecords.Capture(scene, root, m_records, false);
        scene.DestroyEntity(root);
        return true;
    }

    public override void Undo()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;

        // Parents before children, so each record's parent is already back.
        foreach (SubtreeRecord record in m_records)
        {
            EntityHandle e = scene.CreateEntity(record.Id, record.Name);
            scene.SetLocalTransform(e, record.Local);
            scene.SetActive(e, record.Active);

            EntityHandle parent = m_ctx.Resolve(record.Parent);
            if (parent.IsAssigned)
            {
                scene.SetParent(e, parent);
            }

            SubtreeRecords.ApplyComponents(scene, e, record);
        }

        m_ctx.ResolveRestoredResources();
    }
}

/// Renames an entity. Consecutive renames of the same entity merge, so typing in the hierarchy's
/// edit box is one undo step back to the ORIGINAL name.
public sealed class RenameEntityCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private string m_newName;
    private string m_oldName = string.Empty;
    private bool m_hasOld;

    public RenameEntityCommand(SceneEditContext ctx, Guid entity, string newName)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_newName = newName;
    }

    public override string TypeId => "rename_entity";

    public override bool Execute()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (!e.IsAssigned)
        {
            return false;
        }

        if (!m_hasOld)
        {
            m_oldName = m_ctx.Scene.GetEntityName(e);
            m_hasOld = true;
        }

        m_ctx.Scene.SetEntityName(e, m_newName);
        return true;
    }

    public override void Undo()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (e.IsAssigned)
        {
            m_ctx.Scene.SetEntityName(e, m_oldName);
        }
    }

    public override bool MergeInto(EditorCommand previous)
    {
        if ((previous is not RenameEntityCommand prev) || (prev.m_entity != m_entity))
        {
            return false;
        }

        // The previous keeps its ORIGINAL old name.
        prev.m_newName = m_newName;
        return true;
    }
}

/// Reparents an entity, keeping it where it is in the world. Undo restores the exact old local
/// transform and sibling slot rather than decomposing a world matrix back, so a reparent-undo round
/// trip drifts by nothing.
public sealed class ReparentEntityCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly Guid m_newParent;
    private Guid m_oldParent;
    private Guid m_oldNextSibling;
    private Transform m_oldLocal = new Transform();
    private bool m_hasOld;

    public ReparentEntityCommand(SceneEditContext ctx, Guid entity, Guid newParent)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_newParent = newParent;
    }

    public override string TypeId => "reparent_entity";

    public override bool Execute()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (!e.IsAssigned)
        {
            return false;
        }

        EntityHandle parent = m_ctx.Resolve(m_newParent);
        if ((m_newParent != Guid.Empty) && !parent.IsAssigned)
        {
            return false;
        }

        if ((m_newParent != Guid.Empty) && m_ctx.IsSelfOrAncestor(m_newParent, m_entity))
        {
            // A cycle.
            return false;
        }

        if (!m_hasOld)
        {
            m_oldParent = scene.GetEntityId(scene.GetParent(e));
            m_oldNextSibling = scene.GetEntityId(scene.GetNextSibling(e));
            m_oldLocal = scene.GetLocalTransform(e);
            m_hasOld = true;
        }

        if (m_oldParent == m_newParent)
        {
            // Already there: no undo pollution.
            return false;
        }

        scene.SetParent(e, parent, true);
        return true;
    }

    public override void Undo()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (!e.IsAssigned)
        {
            return;
        }

        Diligent.Scenes.Scene scene = m_ctx.Scene;
        scene.SetParent(e, m_ctx.Resolve(m_oldParent));

        EntityHandle before = m_ctx.Resolve(m_oldNextSibling);
        if (before.IsAssigned)
        {
            scene.MoveBefore(e, before);
        }

        scene.SetLocalTransform(e, m_oldLocal);
    }
}

/// Sibling reordering: puts an entity immediately before `sibling`, under the sibling's parent, or
/// at the end of the root list when the sibling is nil. The world transform is kept only when the
/// parent actually changes; a pure reorder leaves the local alone. A move that changes nothing is
/// dropped, told by the scene's revision.
public sealed class MoveEntityCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly Guid m_sibling;
    private Guid m_oldParent;
    private Guid m_oldNext;
    private Transform m_oldLocal = new Transform();
    private bool m_hasOld;

    public MoveEntityCommand(SceneEditContext ctx, Guid entity, Guid sibling)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_sibling = sibling;
    }

    public override string TypeId => "move_entity";

    public override bool Execute()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (!e.IsAssigned)
        {
            return false;
        }

        EntityHandle sibling = m_ctx.Resolve(m_sibling);
        if ((m_sibling != Guid.Empty) && !sibling.IsAssigned)
        {
            return false;
        }

        if (m_sibling == m_entity)
        {
            return false;
        }

        if (sibling.IsAssigned)
        {
            // The slot's parent inside the moving subtree would be a cycle.
            EntityHandle parent = scene.GetParent(sibling);
            if (parent.IsAssigned
                && m_ctx.IsSelfOrAncestor(scene.GetEntityId(parent), m_entity))
            {
                return false;
            }
        }

        if (!m_hasOld)
        {
            m_oldParent = scene.GetEntityId(scene.GetParent(e));
            m_oldNext = scene.GetEntityId(scene.GetNextSibling(e));
            m_oldLocal = scene.GetLocalTransform(e);
            m_hasOld = true;
        }

        EntityHandle newParent = sibling.IsAssigned
            ? scene.GetParent(sibling)
            : EntityHandle.Invalid;
        bool parentChanges = scene.GetEntityId(newParent) != m_oldParent;

        ulong before = scene.Revision;
        if (sibling.IsAssigned)
        {
            scene.MoveBefore(e, sibling, parentChanges);
        }
        else
        {
            scene.SetParent(e, EntityHandle.Invalid, parentChanges);
        }

        return scene.Revision != before;
    }

    public override void Undo()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (!e.IsAssigned)
        {
            return;
        }

        EntityHandle oldNext = m_ctx.Resolve(m_oldNext);
        if (oldNext.IsAssigned)
        {
            scene.MoveBefore(e, oldNext);
        }
        else
        {
            // Was last: append.
            scene.SetParent(e, m_ctx.Resolve(m_oldParent));
        }

        scene.SetLocalTransform(e, m_oldLocal);
    }
}

/// Toggles an entity's active flag; setting what is already set is dropped.
public sealed class SetActiveCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly bool m_active;
    private bool m_old;

    public SetActiveCommand(SceneEditContext ctx, Guid entity, bool active)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_active = active;
    }

    public override string TypeId => "set_active";

    public override bool Execute()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (!e.IsAssigned)
        {
            return false;
        }

        m_old = m_ctx.Scene.IsActive(e);
        if (m_old == m_active)
        {
            return false;
        }

        m_ctx.Scene.SetActive(e, m_active);
        return true;
    }

    public override void Undo()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (e.IsAssigned)
        {
            m_ctx.Scene.SetActive(e, m_old);
        }
    }
}

/// Sets an entity's local transform. Consecutive sets on one entity merge, so a gizmo drag is one
/// undo step back to where the drag STARTED.
public sealed class SetTransformCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private Transform m_new;
    private Transform m_old = new Transform();
    private bool m_hasOld;

    public SetTransformCommand(SceneEditContext ctx, Guid entity, Transform transform)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_new = transform;
    }

    public override string TypeId => "set_transform";

    public override bool Execute()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (!e.IsAssigned)
        {
            return false;
        }

        if (!m_hasOld)
        {
            m_old = m_ctx.Scene.GetLocalTransform(e);
            m_hasOld = true;
        }

        m_ctx.Scene.SetLocalTransform(e, m_new);
        return true;
    }

    public override void Undo()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (e.IsAssigned)
        {
            m_ctx.Scene.SetLocalTransform(e, m_old);
        }
    }

    public override bool MergeInto(EditorCommand previous)
    {
        if ((previous is not SetTransformCommand prev) || (prev.m_entity != m_entity))
        {
            return false;
        }

        // The previous keeps its ORIGINAL old transform.
        prev.m_new = m_new;
        return true;
    }
}
