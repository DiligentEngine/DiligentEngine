namespace Diligent.Core.Serialization;

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Math = Diligent.Core.Math;

/// Describes a type's data once, running either direction and working for any backend.
///
/// Aggregates use named fields and array scopes, so text output stays readable and binary output
/// decomposes rather than copying a struct whose padding and endianness are the compiler's
/// business.
///
/// The Beef declared these at namespace scope, so a body said `Serialize(ar, ref value)` with no
/// qualifier. A C# class cannot hold a member of its own name, so the class is `Serializing` and
/// a body says `using static Diligent.Core.Serialization.Serializing;`, which leaves every call
/// site reading exactly as the Beef's did.
public static class Serializing
{
    /// How many elements a list read reserves up front at most. The reader bounds a count by the
    /// bytes left (an element is at least one), but an element may be far bigger than a byte:
    /// reserved whole, a misread count asked for that many times the stream. A real list grows
    /// past it as it reads.
    private const int ReserveAtMost = 4096;

    // ---- scalars ----
    //
    // One overload apiece rather than a scalar-kind trait cascade: the compiler already knows
    // which is which, and overload resolution says so without the cascade.

    public static void Serialize(ISerializer ar, ref bool value) =>
        Scalar(ar, ref value, ScalarKind.Bool);

    public static void Serialize(ISerializer ar, ref sbyte value) =>
        Scalar(ar, ref value, ScalarKind.Int8);

    public static void Serialize(ISerializer ar, ref byte value) =>
        Scalar(ar, ref value, ScalarKind.UInt8);

    public static void Serialize(ISerializer ar, ref short value) =>
        Scalar(ar, ref value, ScalarKind.Int16);

    public static void Serialize(ISerializer ar, ref ushort value) =>
        Scalar(ar, ref value, ScalarKind.UInt16);

    public static void Serialize(ISerializer ar, ref int value) =>
        Scalar(ar, ref value, ScalarKind.Int32);

    public static void Serialize(ISerializer ar, ref uint value) =>
        Scalar(ar, ref value, ScalarKind.UInt32);

    public static void Serialize(ISerializer ar, ref long value) =>
        Scalar(ar, ref value, ScalarKind.Int64);

    public static void Serialize(ISerializer ar, ref ulong value) =>
        Scalar(ar, ref value, ScalarKind.UInt64);

    public static void Serialize(ISerializer ar, ref float value) =>
        Scalar(ar, ref value, ScalarKind.Float32);

    public static void Serialize(ISerializer ar, ref double value) =>
        Scalar(ar, ref value, ScalarKind.Float64);

    /// nint and nuint are pointer sized, so they are stored at a fixed width rather than at
    /// whatever the writing machine happened to be. A file written on one target has to read on
    /// another. (These are the Beef's `int` and `uint`, which are its machine words; C#'s `int`
    /// is the Beef's `int32` and is above.)
    public static void Serialize(ISerializer ar, ref nint value)
    {
        long wide = value;
        Serialize(ar, ref wide);
        value = (nint)wide;
    }

    public static void Serialize(ISerializer ar, ref nuint value)
    {
        ulong wide = value;
        Serialize(ar, ref wide);
        value = (nuint)wide;
    }

    /// Enums move as their underlying integer. The width is what has to survive the round trip;
    /// the kind only tells a text backend which token to write.
    ///
    /// Named apart from the Serialize set as the Beef named it, although for a different reason:
    /// there a constrained generic in that set was picked eagerly when the set was called from
    /// another generic body. Here the name is kept so that every call site in the engine reads as
    /// it did.
    public static void SerializeEnum<T>(ISerializer ar, ref T value)
        where T : unmanaged, Enum =>
        SerializeBits(ar, MemoryMarshal.AsBytes(new Span<T>(ref value)));

    // ---- math value types ----
    //
    // Named fields, so text output is readable and binary carries no struct padding.

    public static void Serialize(ISerializer ar, ref Float2 v)
    {
        ar.BeginObject();
        ar.Key("x");
        Serialize(ar, ref v.X);
        ar.Key("y");
        Serialize(ar, ref v.Y);
        ar.EndObject();
    }

    public static void Serialize(ISerializer ar, ref Float3 v)
    {
        ar.BeginObject();
        ar.Key("x");
        Serialize(ar, ref v.X);
        ar.Key("y");
        Serialize(ar, ref v.Y);
        ar.Key("z");
        Serialize(ar, ref v.Z);
        ar.EndObject();
    }

    public static void Serialize(ISerializer ar, ref Float4 v)
    {
        ar.BeginObject();
        ar.Key("x");
        Serialize(ar, ref v.X);
        ar.Key("y");
        Serialize(ar, ref v.Y);
        ar.Key("z");
        Serialize(ar, ref v.Z);
        ar.Key("w");
        Serialize(ar, ref v.W);
        ar.EndObject();
    }

    public static void Serialize(ISerializer ar, ref Quaternion q)
    {
        ar.BeginObject();
        ar.Key("x");
        Serialize(ar, ref q.X);
        ar.Key("y");
        Serialize(ar, ref q.Y);
        ar.Key("z");
        Serialize(ar, ref q.Z);
        ar.Key("w");
        Serialize(ar, ref q.W);
        ar.EndObject();
    }

    public static void Serialize(ISerializer ar, ref Color c)
    {
        ar.BeginObject();
        ar.Key("r");
        Serialize(ar, ref c.R);
        ar.Key("g");
        Serialize(ar, ref c.G);
        ar.Key("b");
        Serialize(ar, ref c.B);
        ar.Key("a");
        Serialize(ar, ref c.A);
        ar.EndObject();
    }

    /// Sixteen elements, row major.
    public static void Serialize(ISerializer ar, ref Float4x4 m)
    {
        uint count = 16;
        ar.BeginArray(ref count);

        // Any other count is not a matrix: read as one, a stream with more elements was left
        // part-read and everything after it misread.
        if (count != 16)
        {
            ar.FailPayload(ErrorCode.InvalidArgument);
            ar.EndArray();
            return;
        }

        Span<float> all = m.AsSpan();
        for (int i = 0; i < 16; i++)
        {
            Serialize(ar, ref all[i]);
        }

        ar.EndArray();
    }

    /// A guid is whatever primitive the backend prefers, rather than a decomposed struct. It is
    /// one value everywhere it is used, and it should read as one.
    public static void Serialize(ISerializer ar, ref Guid value) => ar.GuidValue(ref value);

    // ---- reference types ----

    public static void Serialize(ISerializer ar, ref string value) => ar.Text(ref value);

    public static void Serialize(ISerializer ar, ISerializable value) => value.Serialize(ar);

    /// A value type that describes itself, through its own implementation rather than through the
    /// interface, which would box it and then read into the box. ISerializable says a value type
    /// may implement it, and this is what makes that true.
    public static void Serialize<T>(ISerializer ar, ref T value)
        where T : struct, ISerializable =>
        value.Serialize(ar);

    /// The entry point for a body that does not know its type concretely.
    ///
    /// The Beef needed this separately because its overload resolution ran where a generic body
    /// was compiled rather than per instantiation. C# has the same property, which is why the
    /// cascade below casts to the concrete type before calling: with a concrete argument the
    /// concrete overload wins, and `Serialize(ar, ref value)` on a `T` would otherwise bind
    /// straight back to this.
    ///
    /// Generated bodies never come through here, since they know each field's type and call the
    /// overload directly.
    public static void SerializeValue<T>(ISerializer ar, ref T value)
        where T : struct
    {
        if (typeof(T).IsEnum)
        {
            SerializeBits(ar, MemoryMarshal.AsBytes(new Span<T>(ref value)));
            return;
        }

        if (typeof(T) == typeof(bool))
        {
            Serialize(ar, ref Unsafe.As<T, bool>(ref value));
        }
        else if (typeof(T) == typeof(sbyte))
        {
            Serialize(ar, ref Unsafe.As<T, sbyte>(ref value));
        }
        else if (typeof(T) == typeof(byte))
        {
            Serialize(ar, ref Unsafe.As<T, byte>(ref value));
        }
        else if (typeof(T) == typeof(short))
        {
            Serialize(ar, ref Unsafe.As<T, short>(ref value));
        }
        else if (typeof(T) == typeof(ushort))
        {
            Serialize(ar, ref Unsafe.As<T, ushort>(ref value));
        }
        else if (typeof(T) == typeof(int))
        {
            Serialize(ar, ref Unsafe.As<T, int>(ref value));
        }
        else if (typeof(T) == typeof(uint))
        {
            Serialize(ar, ref Unsafe.As<T, uint>(ref value));
        }
        else if (typeof(T) == typeof(long))
        {
            Serialize(ar, ref Unsafe.As<T, long>(ref value));
        }
        else if (typeof(T) == typeof(ulong))
        {
            Serialize(ar, ref Unsafe.As<T, ulong>(ref value));
        }
        else if (typeof(T) == typeof(nint))
        {
            Serialize(ar, ref Unsafe.As<T, nint>(ref value));
        }
        else if (typeof(T) == typeof(nuint))
        {
            Serialize(ar, ref Unsafe.As<T, nuint>(ref value));
        }
        else if (typeof(T) == typeof(float))
        {
            Serialize(ar, ref Unsafe.As<T, float>(ref value));
        }
        else if (typeof(T) == typeof(double))
        {
            Serialize(ar, ref Unsafe.As<T, double>(ref value));
        }
        else if (typeof(T) == typeof(Float2))
        {
            Serialize(ar, ref Unsafe.As<T, Float2>(ref value));
        }
        else if (typeof(T) == typeof(Float3))
        {
            Serialize(ar, ref Unsafe.As<T, Float3>(ref value));
        }
        else if (typeof(T) == typeof(Float4))
        {
            Serialize(ar, ref Unsafe.As<T, Float4>(ref value));
        }
        else if (typeof(T) == typeof(Quaternion))
        {
            Serialize(ar, ref Unsafe.As<T, Quaternion>(ref value));
        }
        else if (typeof(T) == typeof(Color))
        {
            Serialize(ar, ref Unsafe.As<T, Color>(ref value));
        }
        else if (typeof(T) == typeof(Float4x4))
        {
            Serialize(ar, ref Unsafe.As<T, Float4x4>(ref value));
        }
        else if (typeof(T) == typeof(Guid))
        {
            Serialize(ar, ref Unsafe.As<T, Guid>(ref value));
        }
        else
        {
            // A defect in the caller, not a condition to handle: the Beef called this a fatal
            // error, and an exception is the loudest thing available here.
            throw new NotSupportedException(
                $"No Serialize for {typeof(T)}. Add an overload, or give the type a hand written "
                + "body.");
        }
    }

    /// Count prefixed, each element through the dispatcher. Reading clears the list first, so a
    /// reused one does not accumulate.
    public static void SerializeList<T>(ISerializer ar, List<T> list)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(list);

        uint count = (uint)list.Count;
        ar.BeginArray(ref count);
        if (ar.Mode == SerializeMode.Read && !ar.IsPayloadOk)
        {
            count = 0; // the read has failed: the count it read is not data
        }

        // A run of scalars in a backend whose element layout IS the raw run moves as ONE blob.
        // Byte identical to the per element loop below, each element being a scalar of exactly its
        // own size, so the stored format is unchanged; what changes is one virtual call per list
        // instead of one per element.
        if (ar.BulkScalarArrays && IsScalarRun<T>())
        {
            if (ar.Mode == SerializeMode.Read)
            {
                CollectionsMarshal.SetCount(list, (int)count);
            }

            if (count > 0)
            {
                ar.Blob(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(list)));
            }

            ar.EndArray();
            return;
        }

        if (ar.Mode == SerializeMode.Read)
        {
            list.Clear();
            list.EnsureCapacity(Math.Min((int)count, ReserveAtMost));
            for (uint i = 0; i < count; i++)
            {
                T element = default;
                SerializeValue(ar, ref element);
                if (!ar.IsPayloadOk)
                {
                    break; // stop at the first failure; the rest would read past it
                }

                list.Add(element);
            }
        }
        else
        {
            Span<T> elements = CollectionsMarshal.AsSpan(list);
            for (int i = 0; i < elements.Length; i++)
            {
                SerializeValue(ar, ref elements[i]);
            }
        }

        ar.EndArray();
    }

    /// The same for a list of STRINGS, which the value type overload cannot take: a string is a
    /// reference, and its BYTES rather than its handle are what get stored.
    ///
    /// Reading replaces what was there, so a reused list does not accumulate. The Beef also owned
    /// its items and had to delete them; the collector does that.
    public static void SerializeList(ISerializer ar, List<string> list)
    {
        ArgumentNullException.ThrowIfNull(list);

        uint count = (uint)list.Count;
        ar.BeginArray(ref count);
        if (ar.Mode == SerializeMode.Read && !ar.IsPayloadOk)
        {
            count = 0;
        }

        if (ar.Mode == SerializeMode.Read)
        {
            list.Clear();
            list.EnsureCapacity(Math.Min((int)count, ReserveAtMost));
            for (uint i = 0; i < count; i++)
            {
                string element = string.Empty;
                ar.Text(ref element);
                if (!ar.IsPayloadOk)
                {
                    break;
                }

                list.Add(element);
            }
        }
        else
        {
            for (int i = 0; i < list.Count; i++)
            {
                string element = list[i];
                ar.Text(ref element);
            }
        }

        ar.EndArray();
    }

    /// The same for a list of OBJECTS that describe themselves, which neither overload above can
    /// take: the element is a reference, and what gets stored is the object it points at.
    ///
    /// Reading replaces what was there with fresh objects, so a reused list does not accumulate.
    public static void SerializeObjectList<T>(ISerializer ar, List<T> list)
        where T : class, ISerializable, new()
    {
        ArgumentNullException.ThrowIfNull(list);

        uint count = (uint)list.Count;
        ar.BeginArray(ref count);
        if (ar.Mode == SerializeMode.Read && !ar.IsPayloadOk)
        {
            count = 0;
        }

        if (ar.Mode == SerializeMode.Read)
        {
            list.Clear();
            list.EnsureCapacity(Math.Min((int)count, ReserveAtMost));
            for (uint i = 0; i < count; i++)
            {
                T element = new T();
                element.Serialize(ar);
                if (!ar.IsPayloadOk)
                {
                    break;
                }

                list.Add(element);
            }
        }
        else
        {
            for (int i = 0; i < list.Count; i++)
            {
                list[i].Serialize(ar);
            }
        }

        ar.EndArray();
    }

    // ---- named fields ----
    //
    // The key is emitted for every field whatever the backend is: binary ignores it, text needs
    // it, and a body that keys only sometimes would describe two different shapes.

    public static void SerializeValue<T>(ISerializer ar, ReadOnlySpan<char> key, ref T value)
        where T : struct
    {
        ar.Key(key);
        SerializeValue(ar, ref value);
    }

    public static void Serialize(ISerializer ar, ReadOnlySpan<char> key, ref string value)
    {
        ar.Key(key);
        ar.Text(ref value);
    }

    public static void Serialize(ISerializer ar, ReadOnlySpan<char> key, ISerializable value)
    {
        ar.Key(key);
        value.Serialize(ar);
    }

    /// Whether T is a scalar whose stored bytes ARE its memory, which is what makes the bulk path
    /// byte identical. Bool is excluded: its stored width is its own question.
    ///
    /// The Beef answered this at comptime. Here it is an ordinary run-time test that the compiler
    /// folds for a concrete T, which is every call: the type is known at the instantiation.
    private static bool IsScalarRun<T>()
        where T : struct =>
        typeof(T).IsPrimitive && typeof(T) != typeof(bool);

    private static void Scalar<T>(ISerializer ar, ref T value, ScalarKind kind)
        where T : unmanaged =>
        ar.Scalar(MemoryMarshal.AsBytes(new Span<T>(ref value)), kind);

    /// Moves a value of a given width, for the callers that know the size but not the type.
    private static void SerializeBits(ISerializer ar, Span<byte> data)
    {
        switch (data.Length)
        {
            case 1:
                ar.Scalar(data, ScalarKind.UInt8);
                break;
            case 2:
                ar.Scalar(data, ScalarKind.UInt16);
                break;
            case 8:
                ar.Scalar(data, ScalarKind.UInt64);
                break;
            default:
                ar.Scalar(data, ScalarKind.Int32);
                break;
        }
    }
}
