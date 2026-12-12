using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// One reflected field of a live component, read and written through its manager.
///
/// WHERE THE BEEF TOOK ADDRESSES. Its commands asked a manager for the component's address
/// (`EditComponentAddress`) and wrote a field through `RawFieldAccess`, the pointer arithmetic that
/// an editor needs when a component lives in a pool. A C# pool is a managed array the collector may
/// move, so there is no address to hold: the manager hands out a BOX of the component
/// (`GetComponentBoxed`), reflection writes the field of that box, and the box goes back
/// (`SetComponentBoxed`), which is also how the manager learns the component was written. Every
/// command here re-resolves the box on each Execute and Undo, exactly as the Beef re-derived the
/// address, so a pool that moved in between is no trouble.
///
/// The raw integer face is gone with the addresses: an enum row's value is written as the enum's
/// own boxed value instead, which is what a reflected write wants anyway.
public static class ComponentFieldAccess
{
    /// The reflected instance field of `owner` named `name` (case insensitive in its first letter,
    /// as the inspector's and the agents' keys are); null when there is none.
    [RequiresUnreferencedCode("Finds a component's field by name.")]
    public static FieldInfo? FindField(Type? owner, string name)
    {
        if ((owner == null) || (name.Length == 0))
        {
            return null;
        }

        foreach (FieldInfo field in owner.GetFields())
        {
            if (field.IsStatic)
            {
                continue;
            }

            if (string.Equals(field.Name, name, StringComparison.Ordinal))
            {
                return field;
            }

            if ((char.ToLowerInvariant(field.Name[0]) == char.ToLowerInvariant(name[0]))
                && string.Equals(field.Name[1..], name[1..], StringComparison.Ordinal))
            {
                return field;
            }
        }

        return null;
    }

    /// `entity`'s component of `manager`, boxed; null when it has none or the handle is stale.
    public static object? Box(ComponentManagerBase? manager, EntityHandle entity) =>
        (manager != null) && entity.IsAssigned ? manager.GetComponentBoxed(entity) : null;

    /// Writes `box` back over the live component, which marks it written; false when it cannot.
    public static bool Store(ComponentManagerBase? manager, EntityHandle entity, object? box) =>
        (manager != null) && entity.IsAssigned && (box != null)
            && manager.SetComponentBoxed(entity, box);

    /// `field`'s value on the live component; null when there is no component or no such field.
    [RequiresUnreferencedCode("Reads a component's field by reflection.")]
    public static object? Read(ComponentManagerBase? manager, EntityHandle entity, FieldInfo field)
    {
        ArgumentNullException.ThrowIfNull(field);

        object? box = Box(manager, entity);
        return (box != null) ? field.GetValue(box) : null;
    }

    /// `value` into `field` of the live component; false when there is no component, no such field,
    /// or the value is not of the field's type.
    [RequiresUnreferencedCode("Writes a component's field by reflection.")]
    public static bool Write(ComponentManagerBase? manager, EntityHandle entity, FieldInfo field,
        object? value)
    {
        ArgumentNullException.ThrowIfNull(field);

        object? box = Box(manager, entity);
        if (box == null)
        {
            return false;
        }

        if ((value != null) && !field.FieldType.IsInstanceOfType(value))
        {
            return false;
        }

        field.SetValue(box, value);
        return Store(manager, entity, box);
    }
}
