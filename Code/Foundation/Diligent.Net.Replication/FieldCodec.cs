using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Threading;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Core.Logging;

namespace Diligent.Net.Replication;

/// The ordered replicated field layout for a component type, harvested from reflection once and
/// cached.
///
/// Both peers derive the layout from the same type, so the order and the set match by
/// construction: that is the whole reason the wire format carries no field names.
public static class ReplicatedLayout
{
    /// Harvested layouts, keyed by type. The FieldInfo values are stable, being views onto the
    /// type's own static data. WEAK IN ITS KEYS: a type of a project's own code, loaded into a
    /// collectible context, is let go of with that context; a strong key kept it alive.
    private static readonly ConditionalWeakTable<Type, FieldInfo[]> Cache = new();
    private static readonly Lock CacheLock = new Lock();

    /// Whether the field codec can encode a value of this type.
    ///
    /// Enums, strings, Guids and resource references are deliberately absent: each needs a wire
    /// representation decided on purpose, and guessing one would encode something a peer could not
    /// decode back.
    public static bool IsFieldTypeSupported(Type? type) =>
        (type == typeof(bool))
        || (type == typeof(float)) || (type == typeof(double))
        || (type == typeof(sbyte)) || (type == typeof(byte))
        || (type == typeof(short)) || (type == typeof(ushort))
        || (type == typeof(int)) || (type == typeof(uint))
        || (type == typeof(long)) || (type == typeof(ulong))
        || (type == typeof(Float2)) || (type == typeof(Float3)) || (type == typeof(Float4))
        || (type == typeof(Quaternion));

    /// Whether this field replicates: MARKED and of a supported type.
    ///
    /// The AND is deliberate. A marked field of an unsupported type is EXCLUDED from the layout,
    /// so a server and a client harvesting the same type always agree on the field set. Including
    /// it on one side and not the other is a desync, which is far worse than a field that quietly
    /// does not replicate.
    public static bool IsReplicated(FieldInfo field)
    {
        ArgumentNullException.ThrowIfNull(field);

        return (field.GetCustomAttribute<ReplicatedAttribute>() != null)
            && IsFieldTypeSupported(field.FieldType);
    }

    /// The layout for a type, in declaration order. Empty for a type with no replicated fields.
    [RequiresUnreferencedCode("Harvests a component's fields by reflection; see open question 6.")]
    public static ReadOnlySpan<FieldInfo> Fields(Type? type)
    {
        if (type == null)
        {
            return default;
        }

        lock (CacheLock)
        {
            if (Cache.TryGetValue(type, out FieldInfo[]? cached))
            {
                return cached;
            }

            List<FieldInfo> layout = [];
            foreach (FieldInfo field in type.GetFields(BindingFlags.Public
                | BindingFlags.Instance))
            {
                if (field.GetCustomAttribute<ReplicatedAttribute>() == null)
                {
                    continue;
                }

                if (!IsFieldTypeSupported(field.FieldType))
                {
                    string name = field.Name;
                    string owner = type.Name;
                    GlobalLogger.Log(LogLevel.Warning,
                        $"Net: replicated field '{name}' on '{owner}' has an unsupported type and is excluded");
                    continue;
                }

                layout.Add(field);
            }

            FieldInfo[] harvested = [.. layout];
            Cache.AddOrUpdate(type, harvested);
            return harvested;
        }
    }

    /// Whether a type has any field worth smoothing. A purely discrete component is applied
    /// directly rather than buffered, because interpolating a bool means nothing.
    [RequiresUnreferencedCode("Harvests a component's fields by reflection; see open question 6.")]
    public static bool HasInterpolatableField(Type? type)
    {
        foreach (FieldInfo field in Fields(type))
        {
            if (FieldInterpolation.IsInterpolatableType(field.FieldType))
            {
                return true;
            }
        }

        return false;
    }
}

/// The field codec: one reflected field between memory and the bit stream.
///
/// THE ADDRESSES BECOME VALUES. The Beef read and wrote the field's storage directly at its
/// offset, to keep Beef's allocating Variant out of a per frame path. A C# component is a struct
/// in a managed pool with no address to offset, so the codec moves VALUES: the caller reads one
/// with `FieldInfo.GetValue` and writes one with `SetValue`, as the property animation resolver
/// does. The boxing that costs is the same boxing open question 6's accessors would remove.
public static class FieldCodec
{
    /// Encodes one field value. False, writing nothing, for an unsupported type.
    public static bool WriteValue(BitWriter writer, Type type, object value)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);

        if (type == typeof(bool))
        {
            writer.WriteBool((bool)value);
        }
        else if (type == typeof(float))
        {
            writer.WriteFloat((float)value);
        }
        else if (type == typeof(double))
        {
            writer.WriteDouble((double)value);
        }
        else if (type == typeof(sbyte))
        {
            writer.WriteU8((byte)(sbyte)value);
        }
        else if (type == typeof(byte))
        {
            writer.WriteU8((byte)value);
        }
        else if (type == typeof(short))
        {
            writer.WriteU16((ushort)(short)value);
        }
        else if (type == typeof(ushort))
        {
            writer.WriteU16((ushort)value);
        }
        else if (type == typeof(int))
        {
            writer.WriteI32((int)value);
        }
        else if (type == typeof(uint))
        {
            writer.WriteU32((uint)value);
        }
        else if (type == typeof(long))
        {
            writer.WriteU64((ulong)(long)value);
        }
        else if (type == typeof(ulong))
        {
            writer.WriteU64((ulong)value);
        }
        else if (type == typeof(Float2))
        {
            Float2 v = (Float2)value;
            writer.WriteFloat(v.X);
            writer.WriteFloat(v.Y);
        }
        else if (type == typeof(Float3))
        {
            Float3 v = (Float3)value;
            writer.WriteFloat(v.X);
            writer.WriteFloat(v.Y);
            writer.WriteFloat(v.Z);
        }
        else if (type == typeof(Float4))
        {
            Float4 v = (Float4)value;
            writer.WriteFloat(v.X);
            writer.WriteFloat(v.Y);
            writer.WriteFloat(v.Z);
            writer.WriteFloat(v.W);
        }
        else if (type == typeof(Quaternion))
        {
            Quaternion v = (Quaternion)value;
            writer.WriteFloat(v.X);
            writer.WriteFloat(v.Y);
            writer.WriteFloat(v.Z);
            writer.WriteFloat(v.W);
        }
        else
        {
            return false;
        }

        return true;
    }

    /// Decodes one field of the given type. Null, reading nothing, for an unsupported type.
    ///
    /// The stream is self describing only by POSITION, so the reader has to know the layout. It
    /// does, from the shared harvest.
    public static object? ReadValue(BitReader reader, Type type)
    {
        ArgumentNullException.ThrowIfNull(reader);

        if (type == typeof(bool))
        {
            return reader.ReadBool();
        }

        if (type == typeof(float))
        {
            return reader.ReadFloat();
        }

        if (type == typeof(double))
        {
            return reader.ReadDouble();
        }

        if (type == typeof(sbyte))
        {
            return (sbyte)reader.ReadU8();
        }

        if (type == typeof(byte))
        {
            return reader.ReadU8();
        }

        if (type == typeof(short))
        {
            return (short)reader.ReadU16();
        }

        if (type == typeof(ushort))
        {
            return reader.ReadU16();
        }

        if (type == typeof(int))
        {
            return reader.ReadI32();
        }

        if (type == typeof(uint))
        {
            return reader.ReadU32();
        }

        if (type == typeof(long))
        {
            return (long)reader.ReadU64();
        }

        if (type == typeof(ulong))
        {
            return reader.ReadU64();
        }

        if (type == typeof(Float2))
        {
            float x = reader.ReadFloat();
            float y = reader.ReadFloat();
            return new Float2(x, y);
        }

        if (type == typeof(Float3))
        {
            float x = reader.ReadFloat();
            float y = reader.ReadFloat();
            float z = reader.ReadFloat();
            return new Float3(x, y, z);
        }

        if (type == typeof(Float4))
        {
            float x = reader.ReadFloat();
            float y = reader.ReadFloat();
            float z = reader.ReadFloat();
            float w = reader.ReadFloat();
            return new Float4(x, y, z, w);
        }

        if (type == typeof(Quaternion))
        {
            float x = reader.ReadFloat();
            float y = reader.ReadFloat();
            float z = reader.ReadFloat();
            float w = reader.ReadFloat();
            return new Quaternion(x, y, z, w);
        }

        return null;
    }

    /// Writes every replicated field of the boxed component, in layout order. Returns the field
    /// count written.
    [RequiresUnreferencedCode("Reads a component's fields by reflection; see open question 6.")]
    public static int WriteState(BitWriter writer, Type? type, object? component)
    {
        if ((type == null) || (component == null))
        {
            return 0;
        }

        int written = 0;
        foreach (FieldInfo field in ReplicatedLayout.Fields(type))
        {
            object? value = field.GetValue(component);
            if ((value != null) && WriteValue(writer, field.FieldType, value))
            {
                written++;
            }
        }

        return written;
    }

    /// Reads and applies the fields WriteState wrote, in the same order. Returns the count
    /// applied, and the caller stores the box back.
    ///
    /// A read past the end stops EARLY and applies nothing further: the wire is overflow safe, and
    /// applying a garbage read would corrupt live state rather than merely lose an update. The
    /// Beef decoded into a scratch buffer first so an overflow could not half write the live
    /// field; decoding to a value gives that for nothing, the field being set only once the read
    /// is known good.
    [RequiresUnreferencedCode("Writes a component's fields by reflection; see open question 6.")]
    public static int ReadState(BitReader reader, Type? type, object? component)
    {
        if ((type == null) || (component == null))
        {
            return 0;
        }

        int applied = 0;
        foreach (FieldInfo field in ReplicatedLayout.Fields(type))
        {
            object? value = ReadValue(reader, field.FieldType);
            if ((value == null) || !reader.Ok)
            {
                break;
            }

            field.SetValue(component, value);
            applied++;
        }

        return applied;
    }
}

/// Interpolating one reflected field between two received samples.
public static class FieldInterpolation
{
    /// Whether this field type is smoothly interpolated rather than snapped.
    public static bool IsInterpolatableType(Type? type) =>
        (type == typeof(float)) || (type == typeof(double))
        || (type == typeof(Float2)) || (type == typeof(Float3)) || (type == typeof(Float4))
        || (type == typeof(Quaternion));

    /// The value between a and b at t.
    ///
    /// A non interpolatable type SNAPS to a, which is the value in effect at the render time: the
    /// earlier bracketing sample is what was true then, and inventing a midpoint for a bool or an
    /// integer would be a value the server never sent.
    ///
    /// The Beef wrote into a destination address and memcpy'd the snap case; a value is returned
    /// here and the snap is simply a.
    public static object Lerp(Type type, object a, object b, float t)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);

        if (type == typeof(float))
        {
            return Mix((float)a, (float)b, t);
        }

        if (type == typeof(double))
        {
            double from = (double)a;
            return from + (((double)b - from) * t);
        }

        if (type == typeof(Float2))
        {
            Float2 from = (Float2)a;
            Float2 to = (Float2)b;
            return new Float2(Mix(from.X, to.X, t), Mix(from.Y, to.Y, t));
        }

        if (type == typeof(Float3))
        {
            Float3 from = (Float3)a;
            Float3 to = (Float3)b;
            return new Float3(Mix(from.X, to.X, t), Mix(from.Y, to.Y, t), Mix(from.Z, to.Z, t));
        }

        if (type == typeof(Float4))
        {
            Float4 from = (Float4)a;
            Float4 to = (Float4)b;
            return new Float4(Mix(from.X, to.X, t), Mix(from.Y, to.Y, t), Mix(from.Z, to.Z, t),
                Mix(from.W, to.W, t));
        }

        if (type == typeof(Quaternion))
        {
            return NLerp((Quaternion)a, (Quaternion)b, t);
        }

        // Snap: a verbatim.
        return a;
    }

    private static float Mix(float a, float b, float t) => a + ((b - a) * t);

    /// Normalised lerp with shortest path selection. Cheap and stable for the small per tick
    /// deltas interpolation actually sees; a full slerp is overkill at ten to twenty hertz.
    private static Quaternion NLerp(Quaternion a, Quaternion b, float t)
    {
        float dot = (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z) + (a.W * b.W);
        float sign = (dot < 0.0f) ? -1.0f : 1.0f;

        Quaternion result = new Quaternion(Mix(a.X, sign * b.X, t), Mix(a.Y, sign * b.Y, t),
            Mix(a.Z, sign * b.Z, t), Mix(a.W, sign * b.W, t));

        float length = MathF.Sqrt((result.X * result.X) + (result.Y * result.Y)
            + (result.Z * result.Z) + (result.W * result.W));
        if (length > 1e-6f)
        {
            result.X /= length;
            result.Y /= length;
            result.Z /= length;
            result.W /= length;
        }

        return result;
    }
}
