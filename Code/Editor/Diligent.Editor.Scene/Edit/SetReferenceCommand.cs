using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene;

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

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SetReferenceCommand.Resolve, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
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

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SetReferenceCommand.Resolve, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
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

    private static Result<Guid> IdOf(object? reference) => ReferenceShape.Id(reference);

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

    [RequiresUnreferencedCode("Reaches ComponentFieldAccess.FindField, which reflects; see open question 6.")]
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
