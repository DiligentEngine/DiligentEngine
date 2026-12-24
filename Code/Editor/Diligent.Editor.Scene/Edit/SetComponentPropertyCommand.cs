using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene;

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
        Justification = "Reaches SetComponentPropertyCommand.Resolve, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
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
        Justification = "Reaches SetComponentPropertyCommand.Resolve, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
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

        outManager = m_ctx.FindManager(m_componentType);
        if (outManager == null)
        {
            return false;
        }

        outField = ComponentFieldAccess.FindField(m_componentType, m_property);
        return outField != null;
    }
}
