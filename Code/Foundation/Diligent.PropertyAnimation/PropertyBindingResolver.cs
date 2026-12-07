using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Diligent.Core;

namespace Diligent.PropertyAnimation;

/// A resolved property path: the chain of fields from the component's type down to the leaf.
///
/// The field descriptions are STATIC type metadata, so caching the chain is safe. The nested sub
/// objects are not cached and are re-derived from the live instance on every read and write: a
/// cached one is stale the moment anything structural changes underneath it.
public sealed class PropertyBinding
{
    private readonly List<FieldInfo> m_chain = [];

    /// The chain, outermost first. Empty means the path did not resolve.
    public IReadOnlyList<FieldInfo> Chain => m_chain;

    public bool IsResolved => m_chain.Count != 0;

    public void Add(FieldInfo field) => m_chain.Add(field);

    public void Clear() => m_chain.Clear();
}

/// Resolving a dot joined property path against a reflected type, and reading or writing the leaf
/// through it.
///
/// Reflection ONLY, with no scene dependency at all: the caller hands over a component instance,
/// and the engine is what binds an entity to a component. That is what lets a headless consumer,
/// an editor page or a test, evaluate a clip without any of the scene.
///
/// THE ADDRESSES BECOME OBJECTS, and this is where open question 6's write-back half is settled.
/// The Beef walked raw `void*` offsets into a live component: pointer arithmetic for a value
/// member, a pointer-follow for a reference one, with the leaf read and written through a Variant
/// over that address. A C# component lives in a managed array the collector may move, so there is
/// no address to walk and no offset to add.
///
/// So the instance is an OBJECT: a real one for a settings block, or a BOX of the component. A
/// read is `FieldInfo.GetValue` down the chain. A write is the standard nested-struct dance:
/// descend collecting each level's box, set the leaf on the innermost, then walk back UP storing
/// each value-type level into its parent, because setting a field on a box mutates that box and
/// nothing else. The top box is mutated in place, so a caller holding a boxed component writes it
/// back where it came from; a reference instance needs nothing further.
///
/// Reflection over fields the trimmer cannot see is what the whole module is, hence the
/// annotations. The generated accessors open question 6 contemplates would replace the reflection
/// here, and the walk above is the shape they would have to produce.
public static class PropertyBindingResolver
{
    /// Resolves a dot joined path against a type, walking a nested struct for each intermediate
    /// segment.
    ///
    /// Answers an UNRESOLVED binding when a segment is missing, or when an intermediate one is not
    /// something that can be walked into. Pure over the static metadata: no instance is touched.
    [RequiresUnreferencedCode("Resolves a property path by reflection; see open question 6.")]
    public static void Resolve(Type? componentType, string propertyPath, PropertyBinding outBinding)
    {
        ArgumentNullException.ThrowIfNull(outBinding);

        outBinding.Clear();
        if (string.IsNullOrEmpty(propertyPath) || (componentType == null))
        {
            return;
        }

        Type? current = componentType;
        int start = 0;

        while (true)
        {
            int dot = start;
            while ((dot < propertyPath.Length) && (propertyPath[dot] != '.'))
            {
                dot++;
            }

            string segment = propertyPath[start..dot];
            if ((segment.Length == 0) || (current == null))
            {
                outBinding.Clear();
                return;
            }

            FieldInfo? field = current.GetField(segment,
                BindingFlags.Public | BindingFlags.Instance);
            if (field == null)
            {
                outBinding.Clear();
                return;
            }

            outBinding.Add(field);

            if (dot >= propertyPath.Length)
            {
                break;
            }

            // An intermediate segment has to be something with fields of its own, or there is
            // nowhere further to walk.
            if (!CanWalkInto(field.FieldType))
            {
                outBinding.Clear();
                return;
            }

            current = field.FieldType;
            start = dot + 1;
        }
    }

    /// Reads the leaf's current value through a resolved binding, which is the inverse of a write
    /// and what SNAPSHOTS a property before a transient one.
    ///
    /// Answers an empty value for an unresolved binding, an absent instance, or a leaf whose type
    /// is not one a track animates.
    [RequiresUnreferencedCode("Reads a field by reflection; see open question 6.")]
    public static PropertyValue Read(PropertyBinding? binding, object? instance)
    {
        if ((binding == null) || !binding.IsResolved || (instance == null))
        {
            return PropertyValue.Empty;
        }

        object? owner = WalkToLeafOwner(binding, instance, null);
        if (owner == null)
        {
            return PropertyValue.Empty;
        }

        FieldInfo leaf = binding.Chain[^1];
        object? stored = leaf.GetValue(owner);
        if (stored == null)
        {
            return PropertyValue.Empty;
        }

        if (leaf.FieldType == typeof(float))
        {
            return PropertyValue.FromFloat((float)stored);
        }

        if (leaf.FieldType == typeof(Float3))
        {
            return PropertyValue.FromFloat3((Float3)stored);
        }

        if (leaf.FieldType == typeof(Color))
        {
            return PropertyValue.FromColor((Color)stored);
        }

        if (leaf.FieldType == typeof(Quaternion))
        {
            return PropertyValue.FromQuaternion((Quaternion)stored);
        }

        return PropertyValue.Empty;
    }

    /// Writes a value through a resolved binding.
    ///
    /// The nested sub objects are re-derived from the LIVE instance every call, never cached.
    /// Fails for an unresolved binding, an absent instance, or a value whose kind does not match
    /// the leaf.
    ///
    /// The write lands IN the object handed over. When that object is a boxed component, the
    /// caller stores the box back; when it is a settings block, there is nothing more to do.
    [RequiresUnreferencedCode("Writes a field by reflection; see open question 6.")]
    public static Result Write(PropertyBinding? binding, object? instance, PropertyValue value)
    {
        if ((binding == null) || !binding.IsResolved || (instance == null) || !value.HasValue)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        FieldInfo leaf = binding.Chain[^1];
        if (!MatchesLeaf(leaf.FieldType, value))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        // The boxes down to the leaf's owner, kept so the value-type levels can be stored back up.
        List<object> levels = [instance];
        object? owner = WalkToLeafOwner(binding, instance, levels);
        if (owner == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        leaf.SetValue(owner, LeafObject(value));

        // BACK UP the chain. Setting a field on a box mutates that box alone, so a nested VALUE
        // level has to be stored into the level that holds it, innermost first. A reference level
        // is shared, so it needs nothing.
        for (int i = levels.Count - 2; i >= 0; i--)
        {
            FieldInfo field = binding.Chain[i];
            if (field.FieldType.IsValueType)
            {
                field.SetValue(levels[i], levels[i + 1]);
            }
        }

        return Result.Ok;
    }

    /// Whether an intermediate segment's type can be walked into for a further segment.
    private static bool CanWalkInto(Type? type)
    {
        if (type == null)
        {
            return false;
        }

        // A leaf value is the end of the path even though it has fields of its own: a vector's
        // components are not separately animated, the whole vector is.
        if ((type == typeof(float)) || (type == typeof(Float3)) || (type == typeof(Color))
            || (type == typeof(Quaternion)))
        {
            return false;
        }

        return !type.IsPrimitive && !type.IsEnum;
    }

    /// Walks the chain down to the leaf's OWNER, from the live instance every time. When levels is
    /// given, each level visited is appended to it, which is what the write needs to store the
    /// value-type ones back.
    [RequiresUnreferencedCode("Walks a property path by reflection; see open question 6.")]
    private static object? WalkToLeafOwner(PropertyBinding binding, object instance,
        List<object>? levels)
    {
        object owner = instance;
        IReadOnlyList<FieldInfo> chain = binding.Chain;
        for (int i = 0; (i + 1) < chain.Count; i++)
        {
            object? nested = chain[i].GetValue(owner);
            if (nested == null)
            {
                return null;
            }

            owner = nested;
            levels?.Add(nested);
        }

        return owner;
    }

    /// Whether a sampled value's kind is the leaf's own type, refusing a mismatch rather than
    /// writing the wrong thing into it.
    private static bool MatchesLeaf(Type fieldType, PropertyValue value) =>
        value.Kind switch
        {
            TrackValueKind.Float => fieldType == typeof(float),
            TrackValueKind.Float3 => fieldType == typeof(Float3),
            TrackValueKind.Color => fieldType == typeof(Color),
            TrackValueKind.Quat => fieldType == typeof(Quaternion),
            _ => false,
        };

    /// The sampled value as the object a reflected set takes, where the Beef built a Variant.
    private static object LeafObject(PropertyValue value) =>
        value.Kind switch
        {
            TrackValueKind.Float => value.Scalar,
            TrackValueKind.Float3 => value.Vector,
            TrackValueKind.Color => value.Color,
            _ => value.Rotation,
        };
}
