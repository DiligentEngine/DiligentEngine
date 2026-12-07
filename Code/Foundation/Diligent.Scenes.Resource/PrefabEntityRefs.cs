using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Diligent.Scenes.Resource;

/// Rewriting the entity references INSIDE a component when a prefab is spawned.
///
/// An owner remaps through the source to live map, but a component can also point at
/// entities through its own EntityRef fields: an animator's meshes, a spawner's target.
/// Those have to become the instance's copies, or every instance of a prefab would point
/// back at the template's entities.
///
/// A reference that resolves OUTSIDE the prefab is left alone. It points at the wider
/// scene rather than at the template, and rewriting it would silently redirect it to
/// whichever member happened to share a guid.
///
/// Driven by REFLECTION, so a component with a reference field is covered without a line
/// of per type code.
///
/// THE ADDRESSES BECOME BOXES, as they do everywhere a component's fields are reached
/// generically in this port. The Beef took the component's address out of the pool and
/// added each field's offset to it, writing an EntityRef in place. A C# component is a
/// struct in a managed pool with no address, so the component is boxed, the walk reads and
/// writes through FieldInfo, and the box is stored back through SetComponentBoxed. A nested
/// VALUE level has to be stored into the level that holds it, because setting a field on a
/// box mutates that box and nothing else; a reference level and a list are shared, so they
/// need nothing. That is the same write-back the property animation binder does, and it is
/// recorded under open question 6.
public static class PrefabEntityRefs
{
    /// How deep the walk follows nested values: a type may contain itself through a list.
    private const int MaxDepth = 8;

    /// Remaps every reference in <paramref name="owner"/>'s component of this manager's type.
    ///
    /// Run after the component is read and BEFORE its baseline is captured, so the
    /// baseline records the remapped value and a save does not then see a difference that
    /// spawning itself introduced.
    [RequiresUnreferencedCode("Walks a component's fields by reflection to find its EntityRefs; "
        + "see PORT_STATUS open question 6.")]
    public static void Remap(ComponentManagerBase manager, EntityHandle owner,
        Dictionary<Guid, Guid> liveBySource)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(liveBySource);

        Type? type = manager.ComponentType;
        if (type == null)
        {
            return;
        }

        object? component = manager.GetComponentBoxed(owner);
        if (component == null)
        {
            return;
        }

        RemapIn(type, component, liveBySource, 0);

        // Back into the pool. The Beef wrote through the address it took, so the component it
        // changed WAS the pooled one; a box is a copy, and this is what makes the change real.
        _ = manager.SetComponentBoxed(owner, component);
    }

    /// Every reference reachable in the value of <paramref name="type"/> held by
    /// <paramref name="instance"/>: its own EntityRef fields and lists of them, and the same
    /// inside its struct members, lists of structs (a binding table of {name, entity} rows) and
    /// the objects of a list (a sequence's cast), each remapped in place.
    [RequiresUnreferencedCode("Walks a value's fields by reflection.")]
    private static void RemapIn(Type type, object instance, Dictionary<Guid, Guid> liveBySource,
        int depth)
    {
        if (depth > MaxDepth)
        {
            return;
        }

        foreach (FieldInfo field in type.GetFields(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            Type fieldType = field.FieldType;

            if (fieldType == typeof(EntityRef))
            {
                if (field.GetValue(instance) is EntityRef reference
                    && Remapped(ref reference, liveBySource))
                {
                    field.SetValue(instance, reference);
                }

                continue;
            }

            // A LIST, which is how a component names several entities or holds a table of rows.
            // The elements are remapped in place through the list's own storage, which the
            // component's box shares: a list is a reference, so nothing is stored back for it.
            if (IsList(fieldType))
            {
                if (field.GetValue(instance) is IList list)
                {
                    RemapList(fieldType.GetGenericArguments()[0], list, liveBySource, depth);
                }

                continue;
            }

            if (IsPlainStruct(fieldType))
            {
                object? nested = field.GetValue(instance);
                if (nested == null)
                {
                    continue;
                }

                RemapIn(fieldType, nested, liveBySource, depth + 1);

                // A VALUE level: the box just walked is a copy, so it goes back into the level
                // that holds it.
                field.SetValue(instance, nested);
            }
        }
    }

    [RequiresUnreferencedCode("Walks a list element's fields by reflection.")]
    private static void RemapList(Type element, IList list, Dictionary<Guid, Guid> liveBySource,
        int depth)
    {
        bool references = element == typeof(EntityRef);
        bool objects = !element.IsValueType && (element != typeof(string));
        if (!references && !objects && !IsPlainStruct(element))
        {
            return;
        }

        for (int i = 0; i < list.Count; i++)
        {
            if (references)
            {
                if (list[i] is EntityRef reference && Remapped(ref reference, liveBySource))
                {
                    list[i] = reference;
                }

                continue;
            }

            object? boxed = list[i];
            if (boxed == null)
            {
                continue;
            }

            if (objects)
            {
                // An element object (a cast row): its own fields, by its own type. Shared, so
                // there is nothing to store back.
                RemapIn(boxed.GetType(), boxed, liveBySource, depth + 1);
                continue;
            }

            RemapIn(element, boxed, liveBySource, depth + 1);
            list[i] = boxed;
        }
    }

    private static bool IsList(Type type) =>
        type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(List<>));

    /// A struct whose members may hold a reference: not a primitive, an enum or a pointer.
    private static bool IsPlainStruct(Type? type) =>
        (type != null) && type.IsValueType && !type.IsPrimitive && !type.IsEnum
            && !type.IsPointer && (type != typeof(Guid));

    /// True when the reference moved, which is what says the level holding it has to be stored
    /// back. The Beef wrote through a pointer and had nothing to report.
    private static bool Remapped(ref EntityRef reference, Dictionary<Guid, Guid> liveBySource)
    {
        if (reference.IsNil)
        {
            return false;
        }

        if (!liveBySource.TryGetValue(reference.Id, out Guid live))
        {
            return false;
        }

        reference.Id = live;
        return true;
    }
}
