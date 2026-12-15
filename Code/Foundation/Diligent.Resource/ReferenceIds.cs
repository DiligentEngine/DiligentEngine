using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using Diligent.Core;

namespace Diligent.Resource;

/// The resource ids a value names, read by reflection: every Ref&lt;T&gt; field, in a nested
/// struct or in a list field's elements (an element object's fields too), whatever T. Any other
/// object a field points at is runtime state (a manager, a GPU object) and is not followed. What a
/// holder answers the manager with before it releases anything (a scene: its components and
/// settings), so a reference re-pointed by any path (a script, an agent's component_set, the
/// inspector, an undo) is seen without being told. A type's walk is planned once and cached.
///
/// The Beef walked ADDRESSES: a component lives in a pool, and its fields were reached by offset.
/// C# reflection reads a field's VALUE, so a nested struct is walked as the boxed value the field
/// gave back. Nothing is written, so the copy costs only time.
///
/// Walking a type's fields by reflection is what trimming and NativeAOT cannot see, so Collect
/// says so. A scene answers the manager through this IN THE PLAYER, so the lasting answer is a
/// generator rather than a host that roots its components; see PORT_STATUS, open question 6.
public static class ReferenceIds
{
    /// How deep a walk follows nested values: a reflected object graph may loop.
    private const int MaxDepth = 8;

    // WEAK IN ITS KEYS: a type of a project's own code, loaded into a collectible context, is
    // let go of with that context; a strong key here kept the context alive after its unload.
    private static readonly ConditionalWeakTable<Type, List<Step>> Plans = new();
    private static readonly object PlansLock = new object();

    /// Adds the ids a value names to the set (nil ids left out).
    [RequiresUnreferencedCode("Walks a type's fields by reflection.")]
    public static void Collect(object? value, HashSet<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);
        Walk(value, outIds, 0);
    }

    [RequiresUnreferencedCode("Walks a type's fields by reflection.")]
    private static void Walk(object? value, HashSet<Guid> outIds, int depth)
    {
        if (value is null || depth > MaxDepth)
        {
            return;
        }

        Type type = value.GetType();

        if (ReferenceShape.IsBound(type))
        {
            AddId(value, outIds);
            return;
        }

        foreach (Step step in PlanOf(type))
        {
            object? at = step.Field.GetValue(value);
            if (at is null)
            {
                continue;
            }

            switch (step.Kind)
            {
                case StepKind.Reference:
                {
                    AddId(at, outIds);
                    break;
                }

                case StepKind.Struct:
                {
                    Walk(at, outIds, depth + 1);
                    break;
                }

                default:
                {
                    WalkList(at as IList, outIds, depth + 1);
                    break;
                }
            }
        }
    }

    [RequiresUnreferencedCode("Walks a type's fields by reflection.")]
    private static void WalkList(IList? list, HashSet<Guid> outIds, int depth)
    {
        if (list is null || depth > MaxDepth)
        {
            return;
        }

        Type? element = list.GetType().IsGenericType
            ? list.GetType().GetGenericArguments()[0]
            : null;

        if (!MayHoldReferences(element))
        {
            return;
        }

        foreach (object? item in list)
        {
            // An element object (an IK leg, a vegetation layer): its own fields, by its type.
            Walk(item, outIds, depth + 1);
        }
    }

    private static bool IsList(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>);

    [RequiresUnreferencedCode("Reads the Id field by name.")]
    private static void AddId(object reference, HashSet<Guid> outIds)
    {
        Result<Guid> id = ReferenceShape.Id(reference);
        if (id.IsOk && id.Value != Guid.Empty)
        {
            _ = outIds.Add(id.Value);
        }
    }

    /// Whether a value of this type can hold a reference at all: a primitive, an enum or a string
    /// never does, so its walk is skipped.
    private static bool MayHoldReferences(Type? type) =>
        type is not null && !type.IsPrimitive && !type.IsEnum && type != typeof(string)
            && type != typeof(Guid);

    /// The steps a value of this type takes: each field that is a reference, a struct that may
    /// hold one, or a list. Cached per type.
    [RequiresUnreferencedCode("Walks a type's fields by reflection.")]
    private static List<Step> PlanOf(Type type)
    {
        lock (PlansLock)
        {
            if (Plans.TryGetValue(type, out List<Step>? cached))
            {
                return cached;
            }

            List<Step> steps = [];
            Plans.AddOrUpdate(type, steps);

            foreach (FieldInfo field in type.GetFields(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                Type fieldType = field.FieldType;
                if (!MayHoldReferences(fieldType))
                {
                    continue;
                }

                if (ReferenceShape.IsBound(fieldType))
                {
                    steps.Add(new Step(StepKind.Reference, field));
                }
                else if (IsList(fieldType)
                    && field.GetCustomAttribute<HiddenAttribute>() is null)
                {
                    // A [Hidden] list holds runtime state, not data.
                    steps.Add(new Step(StepKind.List, field));
                }
                else if (fieldType.IsValueType && !fieldType.IsPointer)
                {
                    steps.Add(new Step(StepKind.Struct, field));
                }
            }

            return steps;
        }
    }

    private enum StepKind
    {
        /// A Ref&lt;T&gt;: its Id.
        Reference,

        /// A struct value: its own steps.
        Struct,

        /// A list field: its elements.
        List,
    }

    private readonly struct Step
    {
        public Step(StepKind kind, FieldInfo field)
        {
            Kind = kind;
            Field = field;
        }

        public StepKind Kind { get; }

        public FieldInfo Field { get; }
    }
}
