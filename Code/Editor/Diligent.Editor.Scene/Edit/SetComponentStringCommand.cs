using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene;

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
        Justification = "Reaches SetComponentStringCommand.Resolve, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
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
        Justification = "Reaches SetComponentStringCommand.Resolve, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override void Undo()
    {
        if (Resolve(out ComponentManagerBase? manager, out EntityHandle e, out FieldInfo? field))
        {
            _ = ComponentFieldAccess.Write(manager, e, field!, m_old);
        }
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
        if ((field == null) || (field.FieldType != typeof(string)))
        {
            return false;
        }

        outField = field;
        return true;
    }
}
