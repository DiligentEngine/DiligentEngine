using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Serialization;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// The reflected source's values: a place read and written through its links, the grid's Variant
// either way, a compound's parts, each object's value as the format's text, the lists, the
// references and the registered curves and gradients.

public partial class ReflectedPropertySource
{
    // "e3" for element 3, "t3" for its type.
    protected static string ElementKey(long index, bool type) =>
        string.Create(CultureInfo.InvariantCulture, $"{(type ? "t" : "e")}{index}");

    protected static string ListWords(ReadOnlySpan<char> path, ListEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);

        return edit.Kind switch
        {
            ListEdit.ListOp.Insert =>
                string.Create(CultureInfo.InvariantCulture, $"Added to {path}"),
            ListEdit.ListOp.Remove =>
                string.Create(CultureInfo.InvariantCulture, $"Removed from {path}"),
            _ => string.Create(CultureInfo.InvariantCulture, $"Moved in {path}"),
        };
    }

    // A table's value as the grid's.
    protected static Variant FromCore(object? value, Shape shape, Type? type)
    {
        if (value == null)
        {
            return default;
        }

        switch (shape)
        {
            case Shape.Bool:
                return new Variant((bool)value);

            case Shape.Integer:
            case Shape.Enum:
                return new Variant(ReflectedSourceDetail.ReadInteger(value, type));

            case Shape.Float:
                return (value is float single)
                    ? new Variant((double)single)
                    : new Variant((double)value);

            case Shape.String:
                return new Variant((value as string) ?? string.Empty);

            case Shape.Color:
                return new Variant((Color)value);

            case Shape.Curve:
                return (value is Curve curve)
                    ? Variant.FromCurve([.. curve.Keys])
                    : default;

            case Shape.Gradient:
                return (value is ColorGradient gradient) ? new Variant(gradient).Copy() : default;

            default:
                return default;
        }
    }

    // The grid's value as the table's, of the member's own type.
    protected static object? ToCore(Variant value, Shape shape, Type? type) => shape switch
    {
        Shape.Bool => value.AsBool,
        Shape.Integer => ReflectedSourceDetail.IntegerOf(
            ReflectedSourceDetail.ClampInteger(value.AsInt, type), type),
        Shape.Enum => ReflectedSourceDetail.IntegerOf(value.AsInt, type),
        Shape.Float => (type == typeof(float)) ? (float)value.AsFloat : value.AsFloat,
        Shape.String => value.AsString,
        Shape.Color => value.AsColor,

        // A compound: through its parts.
        _ => null,
    };

    // The list's elements as `T` (Core's key or stop), by value, appended to `outValues`.
    protected static void ReadElements<T>(GuiListInfo info, object list, List<T> outValues)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(outValues);

        for (int i = 0; i < info.Count(list); i++)
        {
            if (info.GetAt(list, i) is T element)
            {
                outValues.Add(element);
            }
        }
    }

    // The list made `values`: grown or cut to their count (a bounded list to its most), then each
    // set. False when it could not hold them all.
    protected static bool WriteElements<T>(GuiListInfo info, object list, ReadOnlySpan<T> values)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(info);

        while (info.Count(list) > values.Length)
        {
            info.RemoveAt(list, info.Count(list) - 1);
        }

        while (info.Count(list) < values.Length)
        {
            if (!info.Insert(list, info.Count(list)))
            {
                // At its most.
                break;
            }
        }

        bool all = info.Count(list) == values.Length;
        for (int i = 0; i < info.Count(list); i++)
        {
            all = info.SetAt(list, i, values[i]) && all;
        }

        return all;
    }

    // The Beef's Variant.IsObject: a value held by reference, not a boxed struct.
    private static bool IsReferenceValue(object? value) =>
        (value != null) && (value is not ValueType);

    // The value `depth` links below a place's property (0: the property's own), read through the
    // tables: a field from the struct above (a copy), an element from the list above.
    protected static object? ReadLink(Target target, int depth)
    {
        if (target.Property == null)
        {
            return null;
        }

        if (depth == 0)
        {
            return target.Property.Get(target.Owner!);
        }

        object? above = ReadLink(target, depth - 1);
        if (above == null)
        {
            return null;
        }

        Link link = target.Links[depth - 1];
        if (link.Field != null)
        {
            // A field of a value struct only.
            return IsReferenceValue(above) ? null : link.Field.Get(above);
        }

        object? list = IsReferenceValue(above) ? above : null;
        if ((list == null) || (link.Elements == null)
            || (link.Index >= link.Elements.Count(list)))
        {
            return null;
        }

        return link.Elements.GetAt(list, link.Index);
    }

    // Writes `value` `depth` links below a place's property: a field into a copy of the struct
    // above, written back whole; an element into the list above (in place).
    protected static bool WriteLink(Target target, int depth, object? value)
    {
        if (target.Property == null)
        {
            return false;
        }

        if (depth == 0)
        {
            return target.Property.Set(target.Owner!, value);
        }

        object? above = ReadLink(target, depth - 1);
        if (above == null)
        {
            return false;
        }

        Link link = target.Links[depth - 1];
        if (link.Field != null)
        {
            if (IsReferenceValue(above))
            {
                return false;
            }

            object box = above;
            return link.Field.TrySet(ref box, value) && WriteLink(target, depth - 1, box);
        }

        object? list = IsReferenceValue(above) ? above : null;
        return (list != null) && (link.Elements != null)
            && (link.Index < link.Elements.Count(list))
            && link.Elements.SetAt(list, link.Index, value);
    }

    // A value at a place.
    protected Variant Read(Target target)
    {
        if ((target.Property == null) || IsGroup(target))
        {
            return default;
        }

        Shape shape = ShapeOf(target);
        if (target.Part == HdrColorPart)
        {
            return ReadCompound(target, Shape.Float4, out Float4 hdr)
                ? new Variant(new Color(hdr.X, hdr.Y, hdr.Z, 1.0f))
                : default;
        }

        if (target.AsColor)
        {
            return ReadCompound(target, Shape.Float4, out Float4 parts)
                ? new Variant(new Color(parts.X, parts.Y, parts.Z, parts.W))
                : default;
        }

        if (target.Part >= 0)
        {
            return new Variant(PartOf(target, shape));
        }

        Type? type = TypeOf(target);
        switch (shape)
        {
            case Shape.List:
                {
                    object? held = ReadLink(target, target.Depth);
                    object? list = IsReferenceValue(held) ? held : null;
                    GuiListInfo? info = ValueInfoOf(target)?.ListInfo;
                    return ((list != null) && (info != null))
                        ? new Variant((long)info.Count(list))
                        : default;
                }

            case Shape.Curve:
                if (FindCurveType(type) != null)
                {
                    return ReadCurve(target);
                }

                break;

            case Shape.Gradient:
                if (FindGradientType(type) != null)
                {
                    return ReadGradient(target);
                }

                break;

            case Shape.Reference:
                return ReadReference(target);

            default:
                break;
        }

        return FromCore(ReadLink(target, target.Depth), shape, type);
    }

    // Writes `value` to a place; false when it cannot be written.
    protected bool WriteTarget(Target target, Variant value)
    {
        if ((target.Property == null) || target.ReadOnly || value.IsEmpty || IsGroup(target))
        {
            return false;
        }

        Shape shape = ShapeOf(target);
        if (target.Part == HdrColorPart)
        {
            // The colour's rgb, its intensity kept.
            if (!ReadCompound(target, Shape.Float4, out Float4 parts))
            {
                return false;
            }

            Color hdr = value.AsColor;
            return WriteCompound(
                target, Shape.Float4, new Float4(hdr.R, hdr.G, hdr.B, parts.W));
        }

        if (target.AsColor)
        {
            Color color = value.AsColor;
            return WriteCompound(
                target, Shape.Float4, new Float4(color.R, color.G, color.B, color.A));
        }

        if (target.Part >= 0)
        {
            return SetPart(target, shape, value.AsFloat);
        }

        Type? type = TypeOf(target);
        switch (shape)
        {
            case Shape.Curve:
                {
                    if (value.Kind != VariantType.Curve)
                    {
                        return false;
                    }

                    // The value may be a view of the curve's own keys.
                    List<CurveKey> keys = [.. value.AsCurve];
                    if (FindCurveType(type) != null)
                    {
                        return WriteCurve(target, CollectionsMarshal.AsSpan(keys));
                    }

                    // Written into the curve it holds.
                    if (ReadLink(target, target.Depth) is not Curve curve)
                    {
                        return false;
                    }

                    curve.Keys.Clear();
                    curve.Keys.AddRange(keys);
                    return true;
                }

            case Shape.Gradient:
                {
                    if (value.Kind != VariantType.Gradient)
                    {
                        return false;
                    }

                    if (FindGradientType(type) != null)
                    {
                        return WriteGradient(target, value.AsGradient);
                    }

                    if (ReadLink(target, target.Depth) is not ColorGradient gradient)
                    {
                        return false;
                    }

                    gradient.Set(value.AsGradient);
                    return true;
                }

            case Shape.Reference:
                return (value.Kind == VariantType.String)
                    && WriteReference(target, value.AsString);

            case Shape.List:
            case Shape.Group:
            case Shape.Other:
                // Through its elements, fields or rows.
                return false;

            default:
                break;
        }

        object? boxed = ToCore(value, shape, type);
        return (boxed != null) && WriteLink(target, target.Depth, boxed);
    }

    protected void WriteValue(ReadOnlySpan<char> path, int objectIndex, PropertyWrite write)
    {
        if (Resolve(objectIndex, path, out Target target))
        {
            _ = WriteTarget(target, Toolkit.ApplyPropertyWrite(Read(target), write));
        }
    }

    // A Float's part, or a Quaternion's Euler angle in degrees.
    protected static double PartOf(Target target, Shape shape)
    {
        if (!ReadCompound(target, shape, out Float4 parts))
        {
            return 0.0;
        }

        float[] values = [parts.X, parts.Y, parts.Z, parts.W];
        return values[target.Part];
    }

    protected static bool SetPart(Target target, Shape shape, double value)
    {
        if (!ReadCompound(target, shape, out Float4 parts))
        {
            return false;
        }

        switch (target.Part)
        {
            case 0:
                parts.X = (float)value;
                break;

            case 1:
                parts.Y = (float)value;
                break;

            case 2:
                parts.Z = (float)value;
                break;

            default:
                parts.W = (float)value;
                break;
        }

        return WriteCompound(target, shape, parts);
    }

    // A Float2/3/4 as x, y, z, w; a Quaternion as its Euler degrees (pitch, yaw, roll). The whole
    // value, whatever part the place names.
    protected static bool ReadCompound(Target target, Shape shape, out Float4 outParts)
    {
        outParts = new Float4(0.0f, 0.0f, 0.0f, 0.0f);
        if (target.Property == null)
        {
            return false;
        }

        object? value = ReadLink(target, target.Depth);
        if ((value == null) || IsReferenceValue(value))
        {
            return false;
        }

        switch (shape)
        {
            case Shape.Float2:
                {
                    Float2 v = (Float2)value;
                    outParts = new Float4(v.X, v.Y, 0.0f, 0.0f);
                    return true;
                }

            case Shape.Float3:
                {
                    Float3 v = (Float3)value;
                    outParts = new Float4(v.X, v.Y, v.Z, 0.0f);
                    return true;
                }

            case Shape.Float4:
                outParts = (Float4)value;
                return true;

            case Shape.Quaternion:
                {
                    CoreMath.ToYawPitchRoll(
                        (Quaternion)value, out float yaw, out float pitch, out float roll);
                    outParts = new Float4(
                        CoreMath.RadiansToDegrees(pitch),
                        CoreMath.RadiansToDegrees(yaw),
                        CoreMath.RadiansToDegrees(roll),
                        0.0f);
                    return true;
                }

            default:
                return false;
        }
    }

    protected static bool WriteCompound(Target target, Shape shape, Float4 parts)
    {
        if ((target.Property == null) || target.ReadOnly)
        {
            return false;
        }

        object boxed;
        switch (shape)
        {
            case Shape.Float2:
                boxed = new Float2(parts.X, parts.Y);
                break;

            case Shape.Float3:
                boxed = new Float3(parts.X, parts.Y, parts.Z);
                break;

            case Shape.Float4:
                boxed = parts;
                break;

            case Shape.Quaternion:
                boxed = CoreMath.FromYawPitchRoll(
                    CoreMath.DegreesToRadians(parts.Y),
                    CoreMath.DegreesToRadians(parts.X),
                    CoreMath.DegreesToRadians(parts.Z));
                break;

            default:
                return false;
        }

        return WriteLink(target, target.Depth, boxed);
    }

    protected string WriteState(ReadOnlySpan<char> path, int objectIndex)
    {
        if ((m_format == null) || !Resolve(objectIndex, path, out Target target))
        {
            return string.Empty;
        }

        return m_format.Write(ar => SerializeTarget(ar, "value", target));
    }

    protected bool ReadState(ReadOnlySpan<char> path, int objectIndex, ReadOnlySpan<char> text)
    {
        if ((m_format == null) || !Resolve(objectIndex, path, out Target target))
        {
            return false;
        }

        return m_format.Read(text, ar => SerializeTarget(ar, "value", target));
    }

    // A place either way under `key`: a value as its type, a Float or a Quaternion as Core's own,
    // a curve as its keys and a gradient as its stops (a registered struct's too, read and written
    // whole), a list as its count and elements, an object or a value struct as an object of its
    // members by name.
    protected void SerializeTarget(ISerializer ar, string key, Target target)
    {
        ArgumentNullException.ThrowIfNull(ar);

        if ((target.Property == null) && (target.Table == null))
        {
            return;
        }

        bool reading = ar.Mode == SerializeMode.Read;
        if (IsGroup(target))
        {
            SerializeObject(ar, key, target);
            return;
        }

        Shape shape = ShapeOf(target);
        if ((target.Part == HdrColorPart) || target.AsColor)
        {
            Color value = Read(target).AsColor;
            ar.Key(key);
            Serializing.Serialize(ar, ref value);
            if (reading)
            {
                _ = WriteTarget(target, new Variant(value));
            }

            return;
        }

        if (target.Part >= 0)
        {
            double value = PartOf(target, shape);
            ar.Key(key);
            Serializing.Serialize(ar, ref value);
            if (reading)
            {
                _ = SetPart(target, shape, value);
            }

            return;
        }

        switch (shape)
        {
            case Shape.Bool:
                {
                    bool value = Read(target).AsBool;
                    ar.Key(key);
                    Serializing.Serialize(ar, ref value);
                    if (reading)
                    {
                        _ = WriteTarget(target, new Variant(value));
                    }

                    break;
                }

            case Shape.Integer:
            case Shape.Enum:
                {
                    long value = Read(target).AsInt;
                    ar.Key(key);
                    Serializing.Serialize(ar, ref value);
                    if (reading)
                    {
                        _ = WriteTarget(target, new Variant(value));
                    }

                    break;
                }

            case Shape.Float:
                {
                    double value = Read(target).AsFloat;
                    ar.Key(key);
                    Serializing.Serialize(ar, ref value);
                    if (reading)
                    {
                        _ = WriteTarget(target, new Variant(value));
                    }

                    break;
                }

            // A reference as its Guid's text.
            case Shape.String:
            case Shape.Reference:
                {
                    string value = Read(target).AsString;
                    Serializing.Serialize(ar, key, ref value);
                    if (reading)
                    {
                        _ = WriteTarget(target, new Variant(value));
                    }

                    break;
                }

            case Shape.Color:
                {
                    Color value = Read(target).AsColor;
                    ar.Key(key);
                    Serializing.Serialize(ar, ref value);
                    if (reading)
                    {
                        _ = WriteTarget(target, new Variant(value));
                    }

                    break;
                }

            case Shape.Float2:
            case Shape.Float3:
            case Shape.Float4:
            case Shape.Quaternion:
                {
                    _ = ReadCompound(target, shape, out Float4 parts);
                    ar.Key(key);
                    if (shape == Shape.Float2)
                    {
                        Float2 value = new Float2(parts.X, parts.Y);
                        Serializing.Serialize(ar, ref value);
                        parts = new Float4(value.X, value.Y, 0.0f, 0.0f);
                    }
                    else if (shape == Shape.Float4)
                    {
                        Serializing.Serialize(ar, ref parts);
                    }
                    else
                    {
                        // A Quaternion as its Euler degrees, as the grid shows it.
                        Float3 value = new Float3(parts.X, parts.Y, parts.Z);
                        Serializing.Serialize(ar, ref value);
                        parts = new Float4(value.X, value.Y, value.Z, 0.0f);
                    }

                    if (reading)
                    {
                        _ = WriteCompound(target, shape, parts);
                    }

                    break;
                }

            case Shape.Curve:
                {
                    // Its keys whole, Core's or a registered struct's alike.
                    List<CurveKey> keys = [.. Read(target).AsCurve];
                    ar.Key(key);
                    ReflectedSourceDetail.SerializeKeys(ar, keys);
                    if (reading)
                    {
                        _ = WriteTarget(target, Variant.FromCurve([.. keys]));
                    }

                    break;
                }

            case Shape.Gradient:
                {
                    ColorGradient gradient = new ColorGradient();
                    gradient.Set(Read(target).AsGradient);
                    ar.Key(key);
                    ReflectedSourceDetail.SerializeGradient(ar, gradient);
                    if (reading)
                    {
                        _ = WriteTarget(target, new Variant(gradient));
                    }

                    break;
                }

            case Shape.Group:
                SerializeFields(ar, key, target);
                break;

            case Shape.List:
                SerializeList(ar, key, target);
                break;

            default:
                break;
        }
    }

    // An object with a table either way: an object of its properties by name, its type's first.
    protected void SerializeObject(ISerializer ar, string key, Target target)
    {
        ArgumentNullException.ThrowIfNull(ar);

        bool reading = ar.Mode == SerializeMode.Read;
        ar.Key(key);
        ar.BeginObject();
        for (GuiTypeInfo? t = target.Table; t != null; t = t.Base)
        {
            foreach (GuiPropertyInfo property in t.OwnProperties)
            {
                Target child = Target.None;
                child.Owner = target.Instance;
                child.Property = property;
                child.ReadOnly = target.ReadOnly || IsReadOnlyMember(property);
                child.Hdr = IsHdr(property);
                child.AsColor = IsColor(property);
                if (child.ReadOnly && reading)
                {
                    continue;
                }

                if (reading && !ar.HasKey(property.Name))
                {
                    continue;
                }

                if (BaseShapeOf(property.ValueType) == Shape.Group)
                {
                    // A node it holds is its own, not written with its holder.
                    continue;
                }

                SerializeTarget(ar, property.Name, child);
            }
        }

        ar.EndObject();
    }

    // A value struct either way: an object of its fields by name, each written into a copy of the
    // struct and the copy written back.
    protected void SerializeFields(ISerializer ar, string key, Target target)
    {
        ArgumentNullException.ThrowIfNull(ar);

        GuiValueInfo? value = ValueInfoOf(target);
        if ((value == null) || (target.Depth >= MostLinks))
        {
            return;
        }

        bool reading = ar.Mode == SerializeMode.Read;
        ar.Key(key);
        ar.BeginObject();
        foreach (GuiFieldInfo field in value.Fields)
        {
            if (reading && !ar.HasKey(field.Name))
            {
                continue;
            }

            Target child = target;
            child.Links[child.Depth] = new Link(field);
            child.Depth++;
            child.Hdr = IsHdr(field);
            child.AsColor = IsColor(field);
            SerializeTarget(ar, field.Name, child);
        }

        ar.EndObject();
    }

    // A list either way: its count, each object's type (a list of objects), then each element.
    // Read, the list takes the count before its elements are read: a list of objects is rebuilt
    // from the types written, a list of values grown or cut at its end.
    protected void SerializeList(ISerializer ar, string key, Target target)
    {
        ArgumentNullException.ThrowIfNull(ar);

        GuiListInfo? info = ValueInfoOf(target)?.ListInfo;
        object? held = ReadLink(target, target.Depth);
        object? list = IsReferenceValue(held) ? held : null;
        if ((info == null) || (list == null) || (target.Depth >= MostLinks))
        {
            return;
        }

        bool reading = ar.Mode == SerializeMode.Read;
        ar.Key(key);
        ar.BeginObject();
        long count = info.Count(list);
        ar.Key("count");
        Serializing.Serialize(ar, ref count);
        if (reading && !target.ReadOnly)
        {
            if (info.HoldsObjects)
            {
                while (info.Count(list) != 0)
                {
                    info.RemoveAt(list, info.Count(list) - 1);
                }

                List<GuiTypeInfo> creatable = [];
                CreatableTypes(info, creatable);
                for (long i = 0; i < count; i++)
                {
                    string type = string.Empty;
                    Serializing.Serialize(ar, ElementKey(i, true), ref type);
                    foreach (GuiTypeInfo one in creatable)
                    {
                        if (!string.Equals(one.Type.Name, type, StringComparison.Ordinal))
                        {
                            continue;
                        }

                        object? made = one.Create();
                        if (made != null)
                        {
                            _ = info.InsertObject(list, info.Count(list), made);
                        }

                        break;
                    }
                }
            }
            else
            {
                while ((info.Count(list) > count) && (count >= 0))
                {
                    info.RemoveAt(list, info.Count(list) - 1);
                }

                while (info.Count(list) < count)
                {
                    if (!info.Insert(list, info.Count(list)))
                    {
                        // A bounded list at its most.
                        break;
                    }
                }
            }
        }
        else if (info.HoldsObjects)
        {
            // Written, each element's type; read into a list that is read only, passed over.
            for (long i = 0; i < count; i++)
            {
                string type = string.Empty;
                if (i < info.Count(list))
                {
                    object? element = info.GetAt(list, (int)i);
                    if (element != null)
                    {
                        type = element.GetType().Name;
                    }
                }

                Serializing.Serialize(ar, ElementKey(i, true), ref type);
            }
        }

        int size = info.Count(list);
        for (int i = 0; i < size; i++)
        {
            string elementKey = ElementKey(i, false);
            if (reading && !ar.HasKey(elementKey))
            {
                continue;
            }

            Target element = target;
            element.Links[element.Depth] = new Link(info, i);
            element.Depth++;
            element.Hdr = false;
            element.AsColor = false;
            if (info.HoldsObjects)
            {
                object? instance = info.GetAt(list, i);
                GuiTypeInfo? table = (instance != null) ? TableOf(info, instance) : null;
                if (table == null)
                {
                    continue;
                }

                element.Table = table;
                element.Instance = instance;
            }

            SerializeTarget(ar, elementKey, element);
        }

        ar.EndObject();
    }

    // Each value at `path` and under it in object `objectIndex` given its default; a list whole,
    // as the type's instance has it. Whether anything changed.
    protected bool RevertUnder(ReadOnlySpan<char> path, int objectIndex)
    {
        if (!Resolve(objectIndex, path, out Target target) || target.ReadOnly)
        {
            return false;
        }

        Shape shape = (target.Part >= 0) ? Shape.Float : ShapeOf(target);
        if (shape == Shape.List)
        {
            if ((m_typeDefault == null) || (m_format == null))
            {
                return false;
            }

            string before = WriteState(path, objectIndex);
            if (!ResolveIn(m_typeDefault, m_type, path, out Target byDefault))
            {
                return false;
            }

            string text = m_format.Write(ar => SerializeTarget(ar, "value", byDefault));
            _ = ReadState(path, objectIndex, text);
            return !string.Equals(
                WriteState(path, objectIndex), before, StringComparison.Ordinal);
        }

        if ((shape == Shape.Group) || (shape == Shape.Float2) || (shape == Shape.Float3)
            || (shape == Shape.Float4) || (shape == Shape.Quaternion))
        {
            List<PropertyInfo> children = [];
            GetProperties(path, children);
            bool changed = false;
            foreach (PropertyInfo child in children)
            {
                changed = RevertUnder(Toolkit.JoinPropertyPath(path, child.Name), objectIndex)
                    || changed;
            }

            return changed;
        }

        Variant byValue = GetDefault(path, objectIndex);
        Variant now = Read(target);
        if (byValue.IsEmpty || (now.Compare(byValue) == 0))
        {
            return false;
        }

        return WriteTarget(target, byValue);
    }

    // What a copy is, so a paste takes only its like: a Float's name (a Quaternion's Euler degrees
    // a Float3, as the grid shows it), a struct's or an object's type, a list of its elements'
    // type, a value's kind.
    protected string ShapeTag(Target target)
    {
        if ((target.Part == HdrColorPart) || target.AsColor)
        {
            return "Color";
        }

        if (target.Part >= 0)
        {
            return "number";
        }

        if (target.Hdr)
        {
            return "ColorHdr";
        }

        if (IsGroup(target))
        {
            return target.Table!.Type.Name;
        }

        switch (ShapeOf(target))
        {
            case Shape.Bool:
                return "bool";

            case Shape.Integer:
            case Shape.Enum:
                return "integer";

            case Shape.Float:
                return "number";

            case Shape.String:
                return "text";

            case Shape.Float2:
                return "Float2";

            case Shape.Float3:
            case Shape.Quaternion:
                return "Float3";

            case Shape.Float4:
                return "Float4";

            case Shape.Color:
                return "Color";

            case Shape.Reference:
                {
                    // Only a reference to its like.
                    Type? to = ReferenceTargetOf(TypeOf(target));
                    return string.Create(
                        CultureInfo.InvariantCulture,
                        $"reference to {((to != null) ? to.Name : "?")}");
                }

            case Shape.Curve:
            case Shape.Gradient:
            case Shape.Group:
                return TypeOf(target)?.Name ?? string.Empty;

            case Shape.List:
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"list of {ValueInfoOf(target)!.ListInfo!.ElementType.Name}");

            default:
                return string.Empty;
        }
    }

    // One object's list changed as `edit` asks.
    protected static bool ChangeList(Target target, ListEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);

        GuiListInfo? info = ValueInfoOf(target)?.ListInfo;
        object? held = ReadLink(target, target.Depth);
        object? list = IsReferenceValue(held) ? held : null;
        if ((info == null) || (list == null))
        {
            return false;
        }

        int size = info.Count(list);
        switch (edit.Kind)
        {
            case ListEdit.ListOp.Insert:
                {
                    int at = System.Math.Min(System.Math.Max(edit.Index, 0), size);
                    if (info.HoldsObjects)
                    {
                        List<GuiTypeInfo> creatable = [];
                        CreatableTypes(info, creatable);
                        foreach (GuiTypeInfo one in creatable)
                        {
                            if ((edit.ElementType.Length != 0)
                                && !string.Equals(
                                    TypeShownName(one),
                                    edit.ElementType,
                                    StringComparison.Ordinal))
                            {
                                continue;
                            }

                            if (info.IsFull(list))
                            {
                                return false;
                            }

                            object? made = one.Create();
                            return (made != null) && info.InsertObject(list, at, made);
                        }

                        return false;
                    }

                    return info.Insert(list, at);
                }

            case ListEdit.ListOp.Remove:
                if ((edit.Index < 0) || (edit.Index >= size))
                {
                    return false;
                }

                info.RemoveAt(list, edit.Index);
                return true;

            default:
                // A move.
                if ((edit.Index < 0) || (edit.Index >= size) || (edit.To < 0)
                    || (edit.To >= size) || (edit.Index == edit.To))
                {
                    return false;
                }

                info.Move(list, edit.Index, edit.To);
                return true;
        }
    }

    // What a reference of `type` points at: a registered struct itself, nothing for a bare Guid
    // (its member may say), else what the application's shape says.
    protected Type? ReferenceTargetOf(Type? type)
    {
        if (type == null)
        {
            return null;
        }

        if (FindReferenceType(type) != null)
        {
            return type;
        }

        if (type == typeof(Guid))
        {
            return null;
        }

        return m_referenceShape?.TargetOf(type);
    }

    // The Guid in `value`, the reference at `target` as read (a bare Guid, a registered struct's
    // field, or through the shape); false when it has none.
    protected bool ReferenceIdOf(Target target, object? value, out Guid outId)
    {
        outId = default;
        if ((value == null) || IsReferenceValue(value))
        {
            return false;
        }

        Type? type = TypeOf(target);
        if (type == typeof(Guid))
        {
            outId = (Guid)value;
            return true;
        }

        ReferenceTypeEntry? parts = FindReferenceType(type);
        if (parts != null)
        {
            GuiFieldInfo? field = ValueInfoOf(target)?.FindField(parts.Id);
            if ((field == null) || (field.ValueType != typeof(Guid)))
            {
                return false;
            }

            if (field.Get(value) is not Guid id)
            {
                return false;
            }

            outId = id;
            return true;
        }

        if ((m_referenceShape == null) || (type == null) || !m_referenceShape.IsReference(type))
        {
            return false;
        }

        return m_referenceShape.Id(type, value, out outId);
    }

    // A reference's Guid as text; empty when it names nothing (or has no Guid to read).
    protected Variant ReadReference(Target target)
    {
        object? value = ReadLink(target, target.Depth);
        if (!ReferenceIdOf(target, value, out Guid id) || (id == Guid.Empty))
        {
            return new Variant(string.Empty);
        }

        return new Variant(id.ToString());
    }

    // Writes the Guid `text` names (empty: none) to the reference at `target`: a bare Guid through
    // its setter; a registered struct's field, or the shape's Assign (which drops the binding, so
    // the next resolve binds the new id), into a copy written back whole. False for text that is
    // no Guid.
    protected bool WriteReference(Target target, ReadOnlySpan<char> text)
    {
        ReadOnlySpan<char> trimmed = ParseUtil.Trim(text);
        Guid id = Guid.Empty;
        if ((trimmed.Length != 0) && !Guid.TryParse(trimmed, out id))
        {
            return false;
        }

        Type? type = TypeOf(target);
        if (type == typeof(Guid))
        {
            return WriteLink(target, target.Depth, id);
        }

        object? whole = ReadLink(target, target.Depth);
        if ((whole == null) || IsReferenceValue(whole))
        {
            return false;
        }

        ReferenceTypeEntry? parts = FindReferenceType(type);
        if (parts != null)
        {
            GuiFieldInfo? field = ValueInfoOf(target)?.FindField(parts.Id);
            if ((field == null) || (field.ValueType != typeof(Guid)))
            {
                return false;
            }

            object box = whole;
            return field.TrySet(ref box, id) && WriteLink(target, target.Depth, box);
        }

        if ((m_referenceShape == null) || (type == null) || !m_referenceShape.IsReference(type))
        {
            return false;
        }

        object shaped = whole;
        return m_referenceShape.Assign(type, ref shaped, id)
            && WriteLink(target, target.Depth, shaped);
    }

    protected Variant ReadCurve(Target target)
    {
        CurveTypeEntry? parts = FindCurveType(TypeOf(target));
        if ((parts == null)
            || !PartList(target, parts.Keys, out object? list, out GuiListInfo? info))
        {
            return default;
        }

        List<CurveKey> keys = [];
        ReadElements(info!, list!, keys);
        return Variant.FromCurve([.. keys]);
    }

    protected bool WriteCurve(Target target, ReadOnlySpan<CurveKey> keys)
    {
        CurveTypeEntry? parts = FindCurveType(TypeOf(target));
        return (parts != null)
            && PartList(target, parts.Keys, out object? list, out GuiListInfo? info)
            && WriteElements(info!, list!, keys);
    }

    protected Variant ReadGradient(Target target)
    {
        GradientTypeEntry? parts = FindGradientType(TypeOf(target));
        if (parts == null)
        {
            return default;
        }

        ColorGradient gradient = new ColorGradient();
        if (PartList(target, parts.Colors, out object? list, out GuiListInfo? info))
        {
            ReadElements(info!, list!, gradient.Colors);
        }

        if (PartList(target, parts.Alphas, out list, out info))
        {
            ReadElements(info!, list!, gradient.Alphas);
        }

        GuiFieldInfo? blend = ValueInfoOf(target)?.FindField(parts.Interpolation);
        if (blend != null)
        {
            object? whole = ReadLink(target, target.Depth);
            if ((whole != null) && !IsReferenceValue(whole))
            {
                gradient.Interpolation = (GradientInterpolation)
                    ReflectedSourceDetail.ReadInteger(blend.Get(whole), blend.ValueType);
            }
        }

        return new Variant(gradient).Copy();
    }

    protected bool WriteGradient(Target target, ColorGradient gradient)
    {
        ArgumentNullException.ThrowIfNull(gradient);

        GradientTypeEntry? parts = FindGradientType(TypeOf(target));
        if (parts == null)
        {
            return false;
        }

        bool ok = PartList(target, parts.Colors, out object? list, out GuiListInfo? info)
            && WriteElements<GradientColorStop>(
                info!, list!, CollectionsMarshal.AsSpan(gradient.Colors));
        ok = PartList(target, parts.Alphas, out list, out info)
            && WriteElements<GradientAlphaStop>(
                info!, list!, CollectionsMarshal.AsSpan(gradient.Alphas))
            && ok;
        GuiFieldInfo? blend = ValueInfoOf(target)?.FindField(parts.Interpolation);
        if (blend != null)
        {
            // The blend into a copy of the struct, written back whole.
            object? whole = ReadLink(target, target.Depth);
            if ((whole != null) && !IsReferenceValue(whole))
            {
                object box = whole;
                object? bits = ReflectedSourceDetail.IntegerOf(
                    (long)gradient.Interpolation, blend.ValueType);
                ok = blend.TrySet(ref box, bits) && WriteLink(target, target.Depth, box) && ok;
            }
        }

        return ok;
    }

    // The list field `name` of the value struct at `target`: its list and what it is; false when
    // absent.
    protected static bool PartList(Target target, string name, out object? outList,
        out GuiListInfo? outInfo)
    {
        outList = null;
        outInfo = null;
        GuiFieldInfo? field = ValueInfoOf(target)?.FindField(name);
        GuiListInfo? info = field?.Value?.ListInfo;
        if (info == null)
        {
            return false;
        }

        object? whole = ReadLink(target, target.Depth);
        if ((whole == null) || IsReferenceValue(whole))
        {
            return false;
        }

        object? held = field!.Get(whole);
        outList = IsReferenceValue(held) ? held : null;
        outInfo = info;
        return outList != null;
    }

    private ReferenceTypeEntry? FindReferenceType(Type? type)
    {
        if ((m_referenceTypes.Count == 0) || (type == null))
        {
            return null;
        }

        foreach (ReferenceTypeEntry entry in m_referenceTypes)
        {
            if (string.Equals(entry.Name, type.Name, StringComparison.Ordinal))
            {
                return entry;
            }
        }

        return null;
    }

    private CurveTypeEntry? FindCurveType(Type? type)
    {
        if ((m_curveTypes.Count == 0) || (type == null))
        {
            return null;
        }

        foreach (CurveTypeEntry entry in m_curveTypes)
        {
            if (string.Equals(entry.Name, type.Name, StringComparison.Ordinal))
            {
                return entry;
            }
        }

        return null;
    }

    private GradientTypeEntry? FindGradientType(Type? type)
    {
        if ((m_gradientTypes.Count == 0) || (type == null))
        {
            return null;
        }

        foreach (GradientTypeEntry entry in m_gradientTypes)
        {
            if (string.Equals(entry.Name, type.Name, StringComparison.Ordinal))
            {
                return entry;
            }
        }

        return null;
    }
}

/// What ReflectedSource keeps out of the public surface.
internal static class ReflectedSourceDetail
{
    /// Whether `type` is one of the integer widths a reflected value may be.
    public static bool IsIntegerType(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);

        return (type == typeof(sbyte)) || (type == typeof(byte)) || (type == typeof(short))
            || (type == typeof(ushort)) || (type == typeof(int)) || (type == typeof(uint))
            || (type == typeof(long)) || (type == typeof(ulong));
    }

    /// An integer (or an enum's) value as a long, by its own type's width and sign (an enum's
    /// underlying type's).
    public static long ReadInteger(object? value, Type? type)
    {
        if (value == null)
        {
            return 0;
        }

        Type integer = ((type != null) && type.IsEnum) ? Enum.GetUnderlyingType(type) : (type ?? value.GetType());
        object raw = ((type != null) && type.IsEnum)
            ? System.Convert.ChangeType(value, integer, CultureInfo.InvariantCulture)
            : value;
        if (integer == typeof(ulong))
        {
            return unchecked((long)(ulong)raw);
        }

        return System.Convert.ToInt64(raw, CultureInfo.InvariantCulture);
    }

    /// `value` clamped to what an integer of `type` holds: typed or pasted past its range, a value
    /// takes the nearest it can hold (300 into a byte is 255), never the low bits (it was 44).
    public static long ClampInteger(long value, Type? type)
    {
        if (type == null)
        {
            return value;
        }

        if (type == typeof(sbyte))
        {
            return System.Math.Clamp(value, sbyte.MinValue, sbyte.MaxValue);
        }

        if (type == typeof(byte))
        {
            return System.Math.Clamp(value, byte.MinValue, byte.MaxValue);
        }

        if (type == typeof(short))
        {
            return System.Math.Clamp(value, short.MinValue, short.MaxValue);
        }

        if (type == typeof(ushort))
        {
            return System.Math.Clamp(value, ushort.MinValue, ushort.MaxValue);
        }

        if (type == typeof(int))
        {
            return System.Math.Clamp(value, int.MinValue, int.MaxValue);
        }

        if (type == typeof(uint))
        {
            return System.Math.Clamp(value, uint.MinValue, uint.MaxValue);
        }

        if (type == typeof(ulong))
        {
            // A ulong takes no negative; its top half is past long anyway.
            return System.Math.Max(value, 0);
        }

        return value;
    }

    /// `bits` as a value of `type` itself (an integer type, or an enum), so its setter takes it
    /// without a conversion.
    public static object IntegerOf(long bits, Type? type)
    {
        Type integer = ((type != null) && type.IsEnum) ? Enum.GetUnderlyingType(type) : (type ?? typeof(long));
        object boxed;
        if (integer == typeof(sbyte))
        {
            boxed = (sbyte)bits;
        }
        else if (integer == typeof(byte))
        {
            boxed = (byte)bits;
        }
        else if (integer == typeof(short))
        {
            boxed = (short)bits;
        }
        else if (integer == typeof(ushort))
        {
            boxed = (ushort)bits;
        }
        else if (integer == typeof(int))
        {
            boxed = (int)bits;
        }
        else if (integer == typeof(uint))
        {
            boxed = unchecked((uint)bits);
        }
        else if (integer == typeof(ulong))
        {
            boxed = unchecked((ulong)bits);
        }
        else
        {
            boxed = bits;
        }

        return ((type != null) && type.IsEnum) ? Enum.ToObject(type, boxed) : boxed;
    }

    /// A curve's keys either way: their count, then each key's fields.
    public static void SerializeKeys(ISerializer ar, List<CurveKey> keys)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(keys);

        uint count = (uint)keys.Count;
        ar.BeginArray(ref count);
        if (ar.Mode == SerializeMode.Read)
        {
            keys.Clear();
            for (uint i = 0; (i < count) && ar.IsPayloadOk; i++)
            {
                keys.Add(new CurveKey());
            }
        }

        Span<CurveKey> span = CollectionsMarshal.AsSpan(keys);
        for (int i = 0; i < span.Length; i++)
        {
            ar.BeginObject();
            ar.Key("time");
            Serializing.Serialize(ar, ref span[i].Time);
            ar.Key("value");
            Serializing.Serialize(ar, ref span[i].Value);
            ar.Key("tangentIn");
            Serializing.Serialize(ar, ref span[i].TangentIn);
            ar.Key("tangentOut");
            Serializing.Serialize(ar, ref span[i].TangentOut);
            ar.Key("interpolation");
            Serializing.SerializeEnum(ar, ref span[i].Interpolation);
            ar.Key("tangentMode");
            Serializing.SerializeEnum(ar, ref span[i].TangentMode);
            ar.EndObject();
        }

        ar.EndArray();
    }

    /// A gradient either way: its colour stops, its alpha stops, its blend.
    public static void SerializeGradient(ISerializer ar, ColorGradient gradient)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(gradient);

        ar.BeginObject();
        ar.Key("colors");
        uint colors = (uint)gradient.Colors.Count;
        ar.BeginArray(ref colors);
        if (ar.Mode == SerializeMode.Read)
        {
            gradient.Colors.Clear();
            for (uint i = 0; (i < colors) && ar.IsPayloadOk; i++)
            {
                gradient.Colors.Add(new GradientColorStop());
            }
        }

        Span<GradientColorStop> colorSpan = CollectionsMarshal.AsSpan(gradient.Colors);
        for (int i = 0; i < colorSpan.Length; i++)
        {
            ar.BeginObject();
            ar.Key("time");
            Serializing.Serialize(ar, ref colorSpan[i].Time);
            ar.Key("color");
            Serializing.Serialize(ar, ref colorSpan[i].Color);
            ar.EndObject();
        }

        ar.EndArray();
        ar.Key("alphas");
        uint alphas = (uint)gradient.Alphas.Count;
        ar.BeginArray(ref alphas);
        if (ar.Mode == SerializeMode.Read)
        {
            gradient.Alphas.Clear();
            for (uint i = 0; (i < alphas) && ar.IsPayloadOk; i++)
            {
                gradient.Alphas.Add(new GradientAlphaStop());
            }
        }

        Span<GradientAlphaStop> alphaSpan = CollectionsMarshal.AsSpan(gradient.Alphas);
        for (int i = 0; i < alphaSpan.Length; i++)
        {
            ar.BeginObject();
            ar.Key("time");
            Serializing.Serialize(ar, ref alphaSpan[i].Time);
            ar.Key("alpha");
            Serializing.Serialize(ar, ref alphaSpan[i].Alpha);
            ar.EndObject();
        }

        ar.EndArray();
        ar.Key("interpolation");
        Serializing.SerializeEnum(ar, ref gradient.Interpolation);
        ar.EndObject();
    }
}
