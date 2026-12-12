using System;
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Diligent.Core;
using Diligent.Json;
using Diligent.Resource;
using Diligent.Scenes;

namespace Diligent.Editor.Mcp;

/// A reflected value's fields as JSON, and a JSON value as what a field takes: what the field
/// property source reads and writes through, and what entity_inspect reads and component_set writes
/// (a list whole, from an array). Everything goes through RUN TIME field reflection, never a per
/// type ladder:
///
/// - a leaf by its type: numbers, booleans, strings, guids, vectors, quaternions, colours;
/// - a resource reference (a Ref&lt;T&gt;) as its asset guid, through ReferenceShape;
/// - an enum by its case's name;
/// - an entity reference as its guid;
/// - a list as an array of its elements, through IList;
/// - a reflected object (a list's element) by its fields;
/// - a nested structure with reflected fields, recursed into;
/// - anything else named as unreadable, so the agent knows something is there.
///
/// Shown fields are the inspector's: public, instance, not [Hidden].
///
/// THE BEEF READ AND WROTE THROUGH RAW ADDRESSES, a `void*` plus the type that describes it, which
/// is how a component lives in its pool; its `RawFieldAccess` existed for exactly that and is gone.
/// A C# component is read out of its pool as a BOX, every field goes through `FieldInfo` on that
/// box, and a value level is written back into the level that holds it, innermost first, which is
/// what `PrefabEntityRefs` and the property animation binder already do.
public static class FieldJson
{
    public static bool IsShown(FieldInfo field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.IsPublic && !field.IsStatic
            && (field.GetCustomAttribute<HiddenAttribute>() == null);
    }

    /// The shown fields of `value`, by name, in declaration order.
    [RequiresUnreferencedCode("Walks a value's fields by reflection; see open question 6.")]
    public static JsonValue FieldsJson(Type type, object? value)
    {
        ArgumentNullException.ThrowIfNull(type);
        JsonValue json = JsonValue.MakeObject();
        foreach (FieldInfo field in type.GetFields())
        {
            if (IsShown(field))
            {
                json.Set(field.Name,
                    ValueJson(field.FieldType, (value != null) ? field.GetValue(value) : null));
            }
        }

        return json;
    }

    [RequiresUnreferencedCode("Walks a value's fields by reflection; see open question 6.")]
    public static JsonValue ValueJson(Type type, object? value)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (ReferenceShape.Is(type))
        {
            if (ReferenceShape.Id(value).TryGetValue(out Guid referenced)
                && (referenced != Guid.Empty))
            {
                return GuidJson(referenced);
            }

            return JsonValue.MakeNull();
        }

        // An entity reference is its id, alone or a list's element, before the struct's own fields.
        if (type == typeof(EntityRef))
        {
            Guid id = (value is EntityRef reference) ? reference.Id : Guid.Empty;
            return (id != Guid.Empty) ? GuidJson(id) : JsonValue.MakeNull();
        }

        if (type.IsEnum)
        {
            return JsonValue.MakeString((value != null) ? value.ToString() ?? string.Empty
                : string.Empty);
        }

        if (value == null)
        {
            return JsonValue.MakeNull();
        }

        switch (value)
        {
            case bool flag:
                return JsonValue.MakeBool(flag);
            case float number:
                return JsonValue.MakeNumber(number);
            case double number:
                return JsonValue.MakeNumber(number);
            case sbyte number:
                return JsonValue.MakeNumber(number);
            case byte number:
                return JsonValue.MakeNumber(number);
            case short number:
                return JsonValue.MakeNumber(number);
            case ushort number:
                return JsonValue.MakeNumber(number);
            case int number:
                return JsonValue.MakeNumber(number);
            case uint number:
                return JsonValue.MakeNumber(number);
            case long number:
                return JsonValue.MakeNumber(number);
            case ulong number:
                return JsonValue.MakeNumber(number);
            case Guid id:
                return GuidJson(id);
            case string text:
                return JsonValue.MakeString(text);
            case Float2 v:
                return Numbers(v.X, v.Y);
            case Float3 v:
                return Numbers(v.X, v.Y, v.Z);
            case Float4 v:
                return Numbers(v.X, v.Y, v.Z, v.W);
            case Quaternion q:
                return Numbers(q.X, q.Y, q.Z, q.W);
            case Color c:
                return Numbers(c.R, c.G, c.B, c.A);
            default:
                break;
        }

        // A list as an array of its elements, through IList where the Beef used IReflectedList.
        if (value is IList list)
        {
            Type element = ListElement(type) ?? typeof(object);
            JsonValue items = JsonValue.MakeArray();
            for (int i = 0; i < list.Count; i++)
            {
                items.Add(ValueJson(element, list[i]));
            }

            return items;
        }

        // A reflected object (a list's element: an IK leg, a vegetation layer) or a nested structure
        // by its fields.
        Type actual = value.GetType();
        if ((actual != typeof(string)) && HasShownFields(actual))
        {
            return FieldsJson(actual, value);
        }

        // A type this reader has no spelling for: its name, so the agent knows there is something
        // here it cannot read yet.
        JsonValue unreadable = JsonValue.MakeObject();
        unreadable.Set("unreadable", JsonValue.MakeString(type.FullName ?? type.Name));
        return unreadable;
    }

    /// What a field that component_set does not write is, for its refusal: "list", "structure" or
    /// "object"; empty when component_set writes it or it is none of those.
    [RequiresUnreferencedCode("Reads a reference's shape by reflection; see open question 6.")]
    public static string NestedKind(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (ReferenceShape.Is(type) || (type == typeof(EntityRef)) || type.IsEnum
            || (Shape(type) != null))
        {
            return string.Empty;
        }

        if (ListElement(type) != null)
        {
            return "list";
        }

        if (type.IsValueType)
        {
            return "structure";
        }

        return type.IsClass ? "object" : string.Empty;
    }

    /// The element type of a List&lt;T&gt; field; null for anything else.
    public static Type? ListElement(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (type.IsGenericType
            && (type.GetGenericTypeDefinition() == typeof(System.Collections.Generic.List<>)))
        {
            return type.GetGenericArguments()[0];
        }

        return null;
    }

    /// What component_set writes a list of, element by element: references, entity references, enums
    /// and the plain leaves. Not strings or structures, whose elements a list grows as nulls or
    /// nested fields (scene_write edits those).
    [RequiresUnreferencedCode("Reads a reference's shape by reflection; see open question 6.")]
    public static bool IsWritableElement(Type element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return ReferenceShape.Is(element) || (element == typeof(EntityRef)) || element.IsEnum
            || ((Shape(element) != null) && (element != typeof(string)));
    }

    /// Whether component_set replaces a list of this element whole from objects naming their fields:
    /// a reflected class, made by reflection (component_set refuses one that cannot be).
    [RequiresUnreferencedCode("Walks a type's fields by reflection; see open question 6.")]
    public static bool IsObjectElement(Type element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.IsClass && !element.IsAbstract && (element != typeof(string))
            && HasShownFields(element);
    }

    /// The JSON shape a leaf field takes, for a refusal that teaches; null when it is no leaf.
    public static string? Shape(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (type == typeof(bool))
        {
            return "a boolean";
        }

        if (type == typeof(string))
        {
            return "a string";
        }

        if (type == typeof(Guid))
        {
            return "a guid string";
        }

        if (type == typeof(Float2))
        {
            return "[x, y]";
        }

        if (type == typeof(Float3))
        {
            return "[x, y, z]";
        }

        if ((type == typeof(Float4)) || (type == typeof(Quaternion)))
        {
            return "[x, y, z, w]";
        }

        if (type == typeof(Color))
        {
            return "[r, g, b, a]";
        }

        if ((type == typeof(float)) || (type == typeof(double)) || (type == typeof(sbyte))
            || (type == typeof(byte)) || (type == typeof(short)) || (type == typeof(ushort))
            || (type == typeof(int)) || (type == typeof(uint)) || (type == typeof(long))
            || (type == typeof(ulong)))
        {
            return "a number";
        }

        return null;
    }

    /// A JSON value as the BOXED value a leaf field of `type` takes; false when the JSON has the
    /// wrong shape (the refusal names the shape).
    ///
    /// The Beef answered a `Variant`, its own boxed value, and left a string to the caller to set in
    /// place; a C# box covers the string too.
    public static bool TryLeafValue(Type type, JsonValue? value, out object? leaf)
    {
        ArgumentNullException.ThrowIfNull(type);
        leaf = null;
        if (value == null)
        {
            return false;
        }

        if (type == typeof(bool))
        {
            return value.IsBool && Take(value.AsBool(), out leaf);
        }

        if (type == typeof(string))
        {
            return value.IsString && Take(value.AsString(), out leaf);
        }

        if (type == typeof(Guid))
        {
            if (value.IsString && Guid.TryParse(value.AsString(), out Guid id))
            {
                return Take(id, out leaf);
            }

            return false;
        }

        if (!value.IsNumber)
        {
            // The vectors and the colour are arrays; everything else below is a number.
            float[] parts = new float[4];
            if (type == typeof(Float2))
            {
                return Numbers(value, 2, parts) && Take(new Float2(parts[0], parts[1]), out leaf);
            }

            if (type == typeof(Float3))
            {
                return Numbers(value, 3, parts)
                    && Take(new Float3(parts[0], parts[1], parts[2]), out leaf);
            }

            if (type == typeof(Float4))
            {
                return Numbers(value, 4, parts)
                    && Take(new Float4(parts[0], parts[1], parts[2], parts[3]), out leaf);
            }

            if (type == typeof(Quaternion))
            {
                return Numbers(value, 4, parts)
                    && Take(new Quaternion(parts[0], parts[1], parts[2], parts[3]), out leaf);
            }

            if (type == typeof(Color))
            {
                return Numbers(value, 4, parts)
                    && Take(new Color(parts[0], parts[1], parts[2], parts[3]), out leaf);
            }

            return false;
        }

        double number = value.AsNumber();
        if (type == typeof(float))
        {
            return Take((float)number, out leaf);
        }

        if (type == typeof(double))
        {
            return Take(number, out leaf);
        }

        if (type == typeof(sbyte))
        {
            return Take((sbyte)number, out leaf);
        }

        if (type == typeof(byte))
        {
            return Take((byte)number, out leaf);
        }

        if (type == typeof(short))
        {
            return Take((short)number, out leaf);
        }

        if (type == typeof(ushort))
        {
            return Take((ushort)number, out leaf);
        }

        if (type == typeof(int))
        {
            return Take((int)number, out leaf);
        }

        if (type == typeof(uint))
        {
            return Take((uint)number, out leaf);
        }

        if (type == typeof(long))
        {
            return Take((long)number, out leaf);
        }

        if (type == typeof(ulong))
        {
            return Take((ulong)number, out leaf);
        }

        return false;
    }

    /// An enum case by name or by number; false when neither names one.
    public static bool EnumValueOf(Type type, JsonValue? value, out long outValue)
    {
        ArgumentNullException.ThrowIfNull(type);
        outValue = 0;
        if (value == null)
        {
            return false;
        }

        string[] names = type.GetEnumNames();
        Array values = type.GetEnumValuesAsUnderlyingType();
        for (int i = 0; i < names.Length; i++)
        {
            long data = Convert.ToInt64(values.GetValue(i), CultureInfo.InvariantCulture);
            if ((value.IsString && (value.AsString() == names[i]))
                || (value.IsNumber && ((long)value.AsNumber() == data)))
            {
                outValue = data;
                return true;
            }
        }

        return false;
    }

    public static string EnumNames(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return string.Join(", ", type.GetEnumNames());
    }

    public static JsonValue GuidJson(Guid id) =>
        JsonValue.MakeString(id.ToString("D", CultureInfo.InvariantCulture));

    /// Whether `type` has a field the inspector shows.
    [RequiresUnreferencedCode("Walks a type's fields by reflection; see open question 6.")]
    public static bool HasShownFields(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        foreach (FieldInfo field in type.GetFields())
        {
            if (IsShown(field))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Take<T>(T value, out object? leaf)
        where T : notnull
    {
        leaf = value;
        return true;
    }

    private static JsonValue Numbers(params float[] values)
    {
        JsonValue json = JsonValue.MakeArray();
        foreach (float v in values)
        {
            json.Add(JsonValue.MakeNumber(v));
        }

        return json;
    }

    private static bool Numbers(JsonValue value, int count, float[] outValues)
    {
        if (!value.IsArray || (value.Count != count))
        {
            return false;
        }

        for (int i = 0; i < count; i++)
        {
            JsonValue? item = value.At(i);
            if ((item == null) || !item.IsNumber)
            {
                return false;
            }

            outValues[i] = (float)item.AsNumber();
        }

        return true;
    }
}
