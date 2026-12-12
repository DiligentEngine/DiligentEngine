using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Diligent.Core;
using Diligent.PropertyAnimation;

namespace Diligent.Editor.PropertyAnimation;

/// The reflected-type to track-kind mapping and the animatable-property walk over a component
/// type: own fields, nested structs recursing with dotted paths, each seed validated against the
/// runtime's binding resolver so every one is a path the animator can drive.
public static class AnimatableProperties
{
    /// The kind a leaf value type animates as; null when it is not animatable: only float, Float3,
    /// Color and Quaternion are.
    public static TrackValueKind? InferTrackKind(Type leafType)
    {
        if (leafType == typeof(float))
        {
            return TrackValueKind.Float;
        }

        if (leafType == typeof(Float3))
        {
            return TrackValueKind.Float3;
        }

        if (leafType == typeof(Color))
        {
            return TrackValueKind.Color;
        }

        if (leafType == typeof(Quaternion))
        {
            return TrackValueKind.Quat;
        }

        return null;
    }

    /// Enumerates the animatable leaf properties of `type`, as properties of `target` under the
    /// source `source`.
    [RequiresUnreferencedCode("Walks a component type's fields by reflection.")]
    public static void Collect(string source, string target, Type type,
        List<AnimatablePropertyInfo> outInfos) =>
        CollectInto(source, target, type, type, string.Empty, outInfos);

    /// Enumerates the animatable leaf properties of a component type, as its component's.
    [RequiresUnreferencedCode("Walks a component type's fields by reflection.")]
    public static void Collect(Type componentType, List<AnimatablePropertyInfo> outInfos)
    {
        ArgumentNullException.ThrowIfNull(componentType);
        Collect(PropertyTargetSources.Component, componentType.Name, componentType, outInfos);
    }

    [RequiresUnreferencedCode("Walks a component type's fields by reflection.")]
    private static void CollectInto(string source, string target, Type type, Type current,
        string prefix, List<AnimatablePropertyInfo> outInfos)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(outInfos);

        foreach (FieldInfo field in current.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            Type fieldType = field.FieldType;
            string path = (prefix.Length == 0)
                ? field.Name
                : string.Create(CultureInfo.InvariantCulture, $"{prefix}.{field.Name}");

            TrackValueKind? kind = InferTrackKind(fieldType);
            if (kind.HasValue)
            {
                // Only properties the runtime can actually resolve and drive are seeded.
                PropertyBinding binding = new PropertyBinding();
                PropertyBindingResolver.Resolve(type, path, binding);
                if (!binding.IsResolved)
                {
                    continue;
                }

                outInfos.Add(new AnimatablePropertyInfo(source, target, path, kind.Value));
                continue;
            }

            // A nested struct recurses; anything else (ints, strings, lists, references) is not
            // animatable and not walked.
            if (fieldType.IsValueType && !fieldType.IsPrimitive && !fieldType.IsEnum
                && !fieldType.IsPointer)
            {
                CollectInto(source, target, type, fieldType, path, outInfos);
            }
        }
    }
}
