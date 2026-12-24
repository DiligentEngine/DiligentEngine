using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core.IO;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene;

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

    public override bool Execute()
    {
        if (!Resolve(out ComponentManagerBase? manager, out EntityHandle e, out FieldAccessor? field))
        {
            return false;
        }

        object? box = ComponentFieldAccess.Box(manager, e);
        if ((box == null) || (field!.GetBoxed(box) is not EntityRef reference))
        {
            return false;
        }

        if (!m_hasOld)
        {
            m_old = reference.Id;
            m_hasOld = true;
        }

        reference.Id = m_new;
        _ = field.SetBoxed(box, reference);
        return ComponentFieldAccess.Store(manager, e, box);
    }

    public override void Undo()
    {
        if (!Resolve(out ComponentManagerBase? manager, out EntityHandle e, out FieldAccessor? field))
        {
            return;
        }

        object? box = ComponentFieldAccess.Box(manager, e);
        if ((box == null) || (field!.GetBoxed(box) is not EntityRef reference))
        {
            return;
        }

        reference.Id = m_old;
        _ = field.SetBoxed(box, reference);
        _ = ComponentFieldAccess.Store(manager, e, box);
    }

    private bool Resolve(out ComponentManagerBase? outManager, out EntityHandle outEntity,
        out FieldAccessor? outField)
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

        FieldAccessor? field = ComponentFieldAccess.FindField(m_type, m_property);
        if ((field == null) || (field.FieldType != typeof(EntityRef)))
        {
            return false;
        }

        outField = field;
        return true;
    }
}
