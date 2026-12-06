using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Diligent.Json;

/// A JSON document node: null, bool, number, string, array or object.
///
/// The Beef said a value OWNS its children, that Add and Set TAKE OWNERSHIP, and that At and Get
/// hand back a BORROWED reference. Only the last of those survives here, and it is no longer a
/// caution: the collector owns every node, so Add and Set simply hold what they are handed, and
/// a child a caller keeps a reference to goes on working after its parent is forgotten. Clone
/// stays, because an INDEPENDENT copy is still a thing a caller wants: one it can edit without
/// editing the original.
///
/// A missing element or member is NULL rather than a null-typed value, so an absent member and a
/// member that is present and null are distinguishable, and nothing shares a mutable sentinel.
///
/// Numbers are doubles, which is JSON's own model. Objects keep INSERTION ORDER, in parallel key
/// and value lists, because a wire protocol wants a deterministic byte output; lookup is linear,
/// which is right for wire sized objects and wrong for a large one.
public sealed class JsonValue
{
    private JsonType m_type = JsonType.Null;
    private bool m_bool;
    private double m_number;
    private string? m_string;

    /// Array elements, or an object's values, parallel to the keys.
    private List<JsonValue?>? m_items;

    /// Object member names. Null unless this is an object.
    private List<string>? m_keys;

    public JsonValue()
    {
    }

    public JsonValue(bool value)
    {
        m_type = JsonType.Bool;
        m_bool = value;
    }

    public JsonValue(double value)
    {
        m_type = JsonType.Number;
        m_number = value;
    }

    public JsonValue(ReadOnlySpan<char> value)
    {
        m_type = JsonType.String;
        m_string = value.ToString();
    }

    public static JsonValue MakeNull() => new JsonValue();

    public static JsonValue MakeBool(bool value) => new JsonValue(value);

    public static JsonValue MakeNumber(double value) => new JsonValue(value);

    public static JsonValue MakeString(ReadOnlySpan<char> value) => new JsonValue(value);

    public static JsonValue MakeArray()
    {
        JsonValue value = new JsonValue();
        value.m_type = JsonType.Array;
        return value;
    }

    public static JsonValue MakeObject()
    {
        JsonValue value = new JsonValue();
        value.m_type = JsonType.Object;
        return value;
    }

    public JsonType Type => m_type;

    public bool IsNull => m_type == JsonType.Null;

    public bool IsBool => m_type == JsonType.Bool;

    public bool IsNumber => m_type == JsonType.Number;

    public bool IsString => m_type == JsonType.String;

    public bool IsArray => m_type == JsonType.Array;

    public bool IsObject => m_type == JsonType.Object;

    /// The fallbacks are what make a wire read total: a field of the wrong type reads as the
    /// default rather than failing the whole message.
    public bool AsBool(bool fallback = false) => m_type == JsonType.Bool ? m_bool : fallback;

    public double AsNumber(double fallback = 0.0) =>
        m_type == JsonType.Number ? m_number : fallback;

    public long AsInt(long fallback = 0) => m_type == JsonType.Number ? (long)m_number : fallback;

    /// Empty when this is not a string. The Beef handed back a BORROWED StringView into the
    /// node's own buffer; a C# string is immutable and shared, so there is nothing to borrow.
    public string AsString() => m_type == JsonType.String ? m_string ?? string.Empty : string.Empty;

    /// The element count of an array, or the member count of an object. Nought for anything else.
    public int Count => m_items?.Count ?? 0;

    /// The element at an index, or null when this is not an array or the index names nothing.
    public JsonValue? At(int index)
    {
        if (m_type != JsonType.Array || m_items is null || index < 0 || index >= m_items.Count)
        {
            return null;
        }

        return m_items[index];
    }

    /// Appends. A value that is not an array becomes an empty one first, which is what lets a
    /// fresh value be built up without being declared an array.
    public void Add(JsonValue? value)
    {
        if (m_type != JsonType.Array)
        {
            ReleaseContents();
            m_type = JsonType.Array;
        }

        m_items ??= [];
        m_items.Add(value);
    }

    public bool Has(ReadOnlySpan<char> key) => m_type == JsonType.Object && IndexOfKey(key) >= 0;

    /// The member, or null when this is not an object or has no such member.
    public JsonValue? Get(ReadOnlySpan<char> key)
    {
        if (m_type != JsonType.Object)
        {
            return null;
        }

        int index = IndexOfKey(key);
        return index >= 0 ? m_items![index] : null;
    }

    /// Sets a member. Overwriting KEEPS THE POSITION, so the object's order is its insertion
    /// order whatever is written over it.
    public void Set(ReadOnlySpan<char> key, JsonValue? value)
    {
        if (m_type != JsonType.Object)
        {
            ReleaseContents();
            m_type = JsonType.Object;
        }

        m_items ??= [];
        m_keys ??= [];

        int index = IndexOfKey(key);
        if (index < 0)
        {
            m_keys.Add(key.ToString());
            m_items.Add(value);
        }
        else
        {
            m_items[index] = value;
        }
    }

    /// Removes a member. False when there was none.
    public bool Remove(ReadOnlySpan<char> key)
    {
        if (m_type != JsonType.Object)
        {
            return false;
        }

        int index = IndexOfKey(key);
        if (index < 0)
        {
            return false;
        }

        m_keys!.RemoveAt(index);
        m_items!.RemoveAt(index);
        return true;
    }

    /// The member names in insertion order, and empty unless this is an object. A view of the
    /// list's own storage, so the next Set may move it: read it, do not keep it.
    public ReadOnlySpan<string> Keys =>
        m_keys is not null ? CollectionsMarshal.AsSpan(m_keys) : ReadOnlySpan<string>.Empty;

    /// The member name at an index, or empty when the index names nothing.
    public ReadOnlySpan<char> KeyAt(int index)
    {
        if (m_type != JsonType.Object || m_keys is null || index < 0 || index >= m_keys.Count)
        {
            return default;
        }

        return m_keys[index];
    }

    /// An INDEPENDENT copy: one the caller can edit without editing this.
    public JsonValue Clone()
    {
        JsonValue copy = new JsonValue
        {
            m_type = m_type,
            m_bool = m_bool,
            m_number = m_number,
            m_string = m_string,
        };

        if (m_items is not null)
        {
            copy.m_items = [];
            foreach (JsonValue? item in m_items)
            {
                copy.m_items.Add(item?.Clone());
            }
        }

        if (m_keys is not null)
        {
            copy.m_keys = [.. m_keys];
        }

        return copy;
    }

    /// The JSON text for this value, appended to the caller's builder.
    ///
    /// The Beef appended into a caller's String and called it ToString, which is how Beef writes
    /// text without allocating. A StringBuilder is the counterpart; the name is Write, because an
    /// overload of ToString that takes arguments reads as the framework's formatting and is not.
    public void Write(StringBuilder outText, bool pretty = false) =>
        JsonWriter.Write(this, outText, pretty);

    /// The JSON text as a string, for a caller that wants just the one.
    public string ToJson(bool pretty = false)
    {
        StringBuilder text = new StringBuilder();
        Write(text, pretty);
        return text.ToString();
    }

    public override string ToString() => ToJson();

    /// The parse's value, or a Null value on any error, so a caller that does not care why never
    /// sees a half built document. JsonParser.Parse is the erroring path.
    public static JsonValue Parse(ReadOnlySpan<char> text)
    {
        JsonParseResult result = new JsonParseResult();
        JsonParser.Parse(text, result);
        return result.TakeValue();
    }

    private int IndexOfKey(ReadOnlySpan<char> key)
    {
        if (m_keys is null)
        {
            return -1;
        }

        for (int i = 0; i < m_keys.Count; i++)
        {
            if (key.SequenceEqual(m_keys[i]))
            {
                return i;
            }
        }

        return -1;
    }

    /// Empties this value back to Null. The Beef deleted what it held here; the collector does
    /// that now, so this drops the references and nothing else.
    private void ReleaseContents()
    {
        m_string = null;
        m_items = null;
        m_keys = null;
        m_type = JsonType.Null;
        m_bool = false;
        m_number = 0.0;
    }
}
