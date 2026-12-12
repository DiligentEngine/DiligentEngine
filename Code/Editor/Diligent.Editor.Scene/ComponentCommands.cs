using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene;

/// Adds a default component; dropped when the entity already has one.
public sealed class AddComponentCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly Type m_type;

    public AddComponentCommand(SceneEditContext ctx, Guid entity, Type componentType)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_type = componentType;
    }

    public override string TypeId => "add_component";

    public override bool Execute()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        ComponentManagerBase? manager = m_ctx.FindManager(m_type);
        return e.IsAssigned && (manager != null) && manager.AddDefaultComponent(e);
    }

    public override void Undo()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        ComponentManagerBase? manager = m_ctx.FindManager(m_type);
        if (e.IsAssigned && (manager != null))
        {
            manager.RemoveComponent(e);
        }
    }
}

/// Removes a component, keeping enough to bring it back exactly: its serialized bytes when the
/// manager has them, otherwise a snapshot of every reflected field.
public sealed class RemoveComponentCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly Type m_type;
    private readonly List<byte> m_blob = [];
    private readonly List<PropertySnapshot> m_properties = [];

    public RemoveComponentCommand(SceneEditContext ctx, Guid entity, Type componentType)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_type = componentType;
    }

    public override string TypeId => "remove_component";

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Snapshots a component's fields by reflection; the editor is not trimmed.")]
    [UnconditionalSuppressMessage("Trimming", "IL2080",
        Justification = "Walks a component type's public fields; the editor is not trimmed.")]
    public override bool Execute()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        ComponentManagerBase? manager = m_ctx.FindManager(m_type);
        if (!e.IsAssigned || (manager == null) || !manager.HasComponent(e))
        {
            return false;
        }

        m_blob.Clear();
        m_properties.Clear();
        if (manager.IsSerializable)
        {
            SceneStreamFormat.ComponentToBlob(manager, e, m_blob);
        }
        else
        {
            object? box = ComponentFieldAccess.Box(manager, e);
            if (box != null)
            {
                foreach (FieldInfo field in m_type.GetFields())
                {
                    // A reference field names storage the destroyed component owned; restoring it
                    // would point at what is gone. The default component gets fresh storage.
                    if (field.IsStatic || !field.FieldType.IsValueType)
                    {
                        continue;
                    }

                    m_properties.Add(new PropertySnapshot
                    {
                        Name = field.Name,
                        Value = field.GetValue(box),
                    });
                }
            }
        }

        manager.RemoveComponent(e);
        return true;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Restores a component's fields by reflection; the editor is not trimmed.")]
    public override void Undo()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        ComponentManagerBase? manager = m_ctx.FindManager(m_type);
        if (!e.IsAssigned || (manager == null))
        {
            return;
        }

        if (manager.IsSerializable && (m_blob.Count != 0))
        {
            // Adds and fills, then the restored references' proxies bind so the component renders
            // this frame.
            SceneStreamFormat.ComponentFromBlob(manager, e, m_blob);
            m_ctx.ResolveRestoredResources();
            return;
        }

        if (!manager.AddDefaultComponent(e))
        {
            return;
        }

        object? box = ComponentFieldAccess.Box(manager, e);
        if (box == null)
        {
            return;
        }

        foreach (PropertySnapshot snap in m_properties)
        {
            FieldInfo? field = ComponentFieldAccess.FindField(m_type, snap.Name);
            field?.SetValue(box, snap.Value);
        }

        _ = ComponentFieldAccess.Store(manager, e, box);
        m_ctx.ResolveRestoredResources();
    }
}

/// Sets one reflected field of a component. Consecutive sets of the same field on the same
/// component merge, so a slider drag is one undo step.
///
/// The component is re-boxed on every Execute and Undo: it lives in a pool that moves as components
/// come and go (see ComponentFieldAccess).
public sealed class SetComponentPropertyCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly Type m_componentType;
    private readonly string m_property;
    private object? m_new;
    private object? m_old;
    private bool m_hasOld;

    public SetComponentPropertyCommand(SceneEditContext ctx, Guid entity, Type componentType,
        string property, object? value)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_componentType = componentType;
        m_property = property;
        m_new = value;
    }

    public override string TypeId => "set_component_property";

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Writes a component's field by reflection; the editor is not trimmed.")]
    public override bool Execute()
    {
        if (!Resolve(out ComponentManagerBase? manager, out EntityHandle e, out FieldInfo? field))
        {
            return false;
        }

        if (!m_hasOld)
        {
            object? box = ComponentFieldAccess.Box(manager, e);
            if (box == null)
            {
                return false;
            }

            m_old = field!.GetValue(box);
            m_hasOld = true;
        }

        return ComponentFieldAccess.Write(manager, e, field!, m_new);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Writes a component's field by reflection; the editor is not trimmed.")]
    public override void Undo()
    {
        if (Resolve(out ComponentManagerBase? manager, out EntityHandle e, out FieldInfo? field))
        {
            _ = ComponentFieldAccess.Write(manager, e, field!, m_old);
        }
    }

    public override bool MergeInto(EditorCommand previous)
    {
        if ((previous is not SetComponentPropertyCommand prev) || (prev.m_entity != m_entity)
            || (prev.m_componentType != m_componentType) || (prev.m_property != m_property))
        {
            return false;
        }

        // The previous keeps its ORIGINAL old value and takes over the new one.
        prev.m_new = m_new;
        m_new = null;
        return true;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Finds a component's field by name; the editor is not trimmed.")]
    private bool Resolve(out ComponentManagerBase? outManager, out EntityHandle outEntity,
        out FieldInfo? outField)
    {
        outManager = null;
        outField = null;
        outEntity = m_ctx.Resolve(m_entity);
        if (!outEntity.IsAssigned)
        {
            return false;
        }

        outManager = m_ctx.FindManager(m_componentType);
        if (outManager == null)
        {
            return false;
        }

        outField = ComponentFieldAccess.FindField(m_componentType, m_property);
        return outField != null;
    }
}

/// Sets a component's string field, as the inspector's text row does. Refused when the field holds
/// no string. Not merged: an agent's call is one step.
///
/// THE BEEF SET THE STRING IN PLACE, since a component owned its String object and the manager
/// freed it; a C# string is immutable, so this assigns the field like any other value.
public sealed class SetComponentStringCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly Type m_type;
    private readonly string m_property;
    private readonly string m_new;
    private string m_old = string.Empty;
    private bool m_hasOld;

    public SetComponentStringCommand(SceneEditContext ctx, Guid entity, Type componentType,
        string property, string text)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_type = componentType;
        m_property = property;
        m_new = text;
    }

    public override string TypeId => "set_component_string";

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Writes a component's field by reflection; the editor is not trimmed.")]
    public override bool Execute()
    {
        if (!Resolve(out ComponentManagerBase? manager, out EntityHandle e, out FieldInfo? field))
        {
            return false;
        }

        if (!m_hasOld)
        {
            object? box = ComponentFieldAccess.Box(manager, e);
            m_old = (box != null) ? ((string?)field!.GetValue(box) ?? string.Empty) : string.Empty;
            m_hasOld = true;
        }

        return ComponentFieldAccess.Write(manager, e, field!, m_new);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Writes a component's field by reflection; the editor is not trimmed.")]
    public override void Undo()
    {
        if (Resolve(out ComponentManagerBase? manager, out EntityHandle e, out FieldInfo? field))
        {
            _ = ComponentFieldAccess.Write(manager, e, field!, m_old);
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Finds a component's field by name; the editor is not trimmed.")]
    private bool Resolve(out ComponentManagerBase? outManager, out EntityHandle outEntity,
        out FieldInfo? outField)
    {
        outManager = null;
        outField = null;
        outEntity = m_ctx.Resolve(m_entity);
        if (!outEntity.IsAssigned)
        {
            return false;
        }

        outManager = m_ctx.FindManager(m_type);
        if (outManager == null)
        {
            return false;
        }

        FieldInfo? field = ComponentFieldAccess.FindField(m_type, m_property);
        if ((field == null) || (field.FieldType != typeof(string)))
        {
            return false;
        }

        outField = field;
        return true;
    }
}

/// Points a component's EntityRef field at another entity.
public sealed class SetEntityRefCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly Type m_type;
    private readonly string m_property;
    private readonly Guid m_new;
    private Guid m_old;
    private bool m_hasOld;

    public SetEntityRefCommand(SceneEditContext ctx, Guid entity, Type componentType,
        string property, Guid target)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_type = componentType;
        m_property = property;
        m_new = target;
    }

    public override string TypeId => "set_entity_ref";

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Writes a component's field by reflection; the editor is not trimmed.")]
    public override bool Execute()
    {
        if (!Resolve(out ComponentManagerBase? manager, out EntityHandle e, out FieldInfo? field))
        {
            return false;
        }

        object? box = ComponentFieldAccess.Box(manager, e);
        if ((box == null) || (field!.GetValue(box) is not EntityRef reference))
        {
            return false;
        }

        if (!m_hasOld)
        {
            m_old = reference.Id;
            m_hasOld = true;
        }

        reference.Id = m_new;
        field.SetValue(box, reference);
        return ComponentFieldAccess.Store(manager, e, box);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Writes a component's field by reflection; the editor is not trimmed.")]
    public override void Undo()
    {
        if (!Resolve(out ComponentManagerBase? manager, out EntityHandle e, out FieldInfo? field))
        {
            return;
        }

        object? box = ComponentFieldAccess.Box(manager, e);
        if ((box == null) || (field!.GetValue(box) is not EntityRef reference))
        {
            return;
        }

        reference.Id = m_old;
        field.SetValue(box, reference);
        _ = ComponentFieldAccess.Store(manager, e, box);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Finds a component's field by name; the editor is not trimmed.")]
    private bool Resolve(out ComponentManagerBase? outManager, out EntityHandle outEntity,
        out FieldInfo? outField)
    {
        outManager = null;
        outField = null;
        outEntity = m_ctx.Resolve(m_entity);
        if (!outEntity.IsAssigned)
        {
            return false;
        }

        outManager = m_ctx.FindManager(m_type);
        if (outManager == null)
        {
            return false;
        }

        FieldInfo? field = ComponentFieldAccess.FindField(m_type, m_property);
        if ((field == null) || (field.FieldType != typeof(EntityRef)))
        {
            return false;
        }

        outField = field;
        return true;
    }
}

/// Points a component's reference-shaped field (a Ref&lt;T&gt;, whatever T) at another asset
/// through ReferenceShape, so no T is named: what the inspector's picker and an agent's
/// component_set both use. The identity is set and rebound through the manager, or with no manager
/// the stale binding dropped so the next resolve binds it. Undo restores the old identity the same
/// way. Not merged.
///
/// THE BEEF HAD TWO COMMANDS, a typed `SetResourceRefCommand&lt;T&gt;` for the page and this
/// generic one for an agent. `ReferenceShape` works on the boxed reference here, so the typed one
/// has nothing left to do that this does not: the page's verb keeps its own TypeId
/// ("set_resource_ref"), which is what an undo entry is named by, and both run this code.
public sealed class SetReferenceCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly Type m_type;
    private readonly string m_property;
    private readonly Guid m_new;
    private readonly ResourceManager? m_resources;
    private readonly string m_typeId;
    private Guid m_old;
    private bool m_hasOld;

    public SetReferenceCommand(SceneEditContext ctx, Guid entity, Type componentType,
        string property, Guid value, ResourceManager? resources, string typeId = "set_reference")
    {
        m_ctx = ctx;
        m_entity = entity;
        m_type = componentType;
        m_property = property;
        m_new = value;
        m_resources = resources;
        m_typeId = typeId;
    }

    public override string TypeId => m_typeId;

    public override bool Execute()
    {
        if (!Resolve(out ComponentManagerBase? manager, out EntityHandle e, out FieldInfo? field))
        {
            return false;
        }

        object? box = ComponentFieldAccess.Box(manager, e);
        if (box == null)
        {
            return false;
        }

        object? reference = field!.GetValue(box);
        if (!m_hasOld)
        {
            Result<Guid> old = IdOf(reference);
            if (!old.IsOk)
            {
                return false;
            }

            m_old = old.Value;
            m_hasOld = true;
        }

        return Assign(manager, e, box, field, reference, m_new);
    }

    public override void Undo()
    {
        if (!Resolve(out ComponentManagerBase? manager, out EntityHandle e, out FieldInfo? field))
        {
            return;
        }

        object? box = ComponentFieldAccess.Box(manager, e);
        if (box != null)
        {
            _ = Assign(manager, e, box, field!, field!.GetValue(box), m_old);
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads a reference's Id field by name; the editor is not trimmed.")]
    private static Result<Guid> IdOf(object? reference) => ReferenceShape.Id(reference);

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Writes a component's field by reflection; the editor is not trimmed.")]
    private bool Assign(ComponentManagerBase? manager, EntityHandle e, object box, FieldInfo field,
        object? reference, Guid id)
    {
        if (!ReferenceShape.Assign(reference, id, m_resources).IsOk)
        {
            return false;
        }

        field.SetValue(box, reference);
        return ComponentFieldAccess.Store(manager, e, box);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Finds a component's field by name; the editor is not trimmed.")]
    private bool Resolve(out ComponentManagerBase? outManager, out EntityHandle outEntity,
        out FieldInfo? outField)
    {
        outManager = null;
        outField = null;
        outEntity = m_ctx.Resolve(m_entity);
        if (!outEntity.IsAssigned)
        {
            return false;
        }

        outManager = m_ctx.FindManager(m_type);
        if (outManager == null)
        {
            return false;
        }

        FieldInfo? field = ComponentFieldAccess.FindField(m_type, m_property);
        if ((field == null) || !ReferenceShape.Is(field.FieldType))
        {
            return false;
        }

        outField = field;
        return true;
    }
}

/// Pastes a component blob (its manager's id, then the component's bytes) onto an entity, adding or
/// overwriting. Undo removes what was added, or restores the exact prior bytes.
public sealed class PasteComponentCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly List<byte> m_blob = [];
    private readonly List<byte> m_previous = [];

    /// Non empty makes consecutive pastes of the SAME key one undo step, which is what turns a
    /// slider drag over a nested value into a single entry. Empty never merges.
    private readonly string m_mergeKey;

    private string m_typeId = string.Empty;
    private bool m_hadComponent;
    private bool m_captured;

    public PasteComponentCommand(SceneEditContext ctx, Guid entity, ReadOnlySpan<byte> blob,
        string mergeKey = "")
    {
        m_ctx = ctx;
        m_entity = entity;
        m_blob.AddRange(blob);
        m_mergeKey = mergeKey;
    }

    public override string TypeId => "paste_component";

    public override bool MergeInto(EditorCommand previous)
    {
        if ((previous is not PasteComponentCommand prev) || (m_mergeKey.Length == 0)
            || (prev.m_mergeKey != m_mergeKey) || (prev.m_entity != m_entity))
        {
            return false;
        }

        // The previous keeps its ORIGINAL prior state and takes over this one's blob.
        prev.m_blob.Clear();
        prev.m_blob.AddRange(m_blob);
        return true;
    }

    public override bool Execute()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (!e.IsAssigned)
        {
            return false;
        }

        MemoryStream buffer = new MemoryStream();
        _ = buffer.Write([.. m_blob]);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Read);
        Serialize(ar, "type", ref m_typeId);

        ComponentManagerBase? manager = scene.FindManagerBySerializationId(m_typeId);
        if ((manager == null) || !ar.IsPayloadOk)
        {
            return false;
        }

        if (!m_captured)
        {
            m_hadComponent = manager.HasComponent(e);
            if (m_hadComponent)
            {
                SceneStreamFormat.ComponentToBlob(manager, e, m_previous);
            }

            m_captured = true;
        }

        // Adds or overwrites.
        manager.ReadComponent(ar, e);
        m_ctx.ResolveRestoredResources();
        return ar.IsPayloadOk;
    }

    public override void Undo()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        ComponentManagerBase? manager = m_ctx.Scene.FindManagerBySerializationId(m_typeId);
        if (!e.IsAssigned || (manager == null))
        {
            return;
        }

        if (!m_hadComponent)
        {
            manager.RemoveComponent(e);
            return;
        }

        SceneStreamFormat.ComponentFromBlob(manager, e, m_previous);
        m_ctx.ResolveRestoredResources();
    }
}
