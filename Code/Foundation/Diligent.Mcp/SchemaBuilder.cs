using System;
using System.Collections.Generic;
using Diligent.Json;

namespace Diligent.Mcp;

/// A fluent builder for the JSON Schema SUBSET this layer emits and validates.
///
/// Deliberately small: objects of scalars, arrays and enums, with descriptions and a required
/// list. Writing schemas as strings by hand is how they drift from the code that reads them, and a
/// general schema engine is far more than a tool argument list needs.
///
/// The builder accumulates until Build, which hands back a fresh value, so it can be built more
/// than once.
public sealed class SchemaBuilder
{
    private readonly JsonValue m_properties = JsonValue.MakeObject();
    private readonly JsonValue m_required = JsonValue.MakeArray();
    private bool m_open;

    public SchemaBuilder Str(string name, string description = "", bool required = false) =>
        Scalar(name, "string", description, required);

    public SchemaBuilder Number(string name, string description = "", bool required = false) =>
        Scalar(name, "number", description, required);

    /// An integer is a number on the wire: JSON has no separate integer type, so this differs from
    /// Number only in what it tells a reader.
    public SchemaBuilder Integer(string name, string description = "", bool required = false) =>
        Scalar(name, "integer", description, required);

    public SchemaBuilder Boolean(string name, string description = "", bool required = false) =>
        Scalar(name, "boolean", description, required);

    /// A string constrained to a fixed set.
    public SchemaBuilder Enum(string name, IReadOnlyList<string> values, string description = "",
        bool required = false)
    {
        ArgumentNullException.ThrowIfNull(values);

        JsonValue property = JsonValue.MakeObject();
        property.Set("type", JsonValue.MakeString("string"));
        if (description.Length != 0)
        {
            property.Set("description", JsonValue.MakeString(description));
        }

        JsonValue choices = JsonValue.MakeArray();
        foreach (string value in values)
        {
            choices.Add(JsonValue.MakeString(value));
        }

        property.Set("enum", choices);

        return Add(name, property, required);
    }

    /// An array whose elements are one scalar type.
    public SchemaBuilder Arr(string name, string itemType, string description = "",
        bool required = false)
    {
        JsonValue property = JsonValue.MakeObject();
        property.Set("type", JsonValue.MakeString("array"));
        if (description.Length != 0)
        {
            property.Set("description", JsonValue.MakeString(description));
        }

        JsonValue items = JsonValue.MakeObject();
        items.Set("type", JsonValue.MakeString(itemType));
        property.Set("items", items);

        return Add(name, property, required);
    }

    /// A nested object with its own fields, held to them as the arguments are to theirs.
    public SchemaBuilder Obj(string name, SchemaBuilder fields, string description = "",
        bool required = false)
    {
        ArgumentNullException.ThrowIfNull(fields);

        JsonValue property = fields.Build();
        if (description.Length != 0)
        {
            property.Set("description", JsonValue.MakeString(description));
        }

        return Add(name, property, required);
    }

    /// An array whose elements are objects of one shape, each held to fields.
    public SchemaBuilder ObjectArr(string name, SchemaBuilder fields, string description = "",
        bool required = false)
    {
        ArgumentNullException.ThrowIfNull(fields);

        JsonValue property = JsonValue.MakeObject();
        property.Set("type", JsonValue.MakeString("array"));
        if (description.Length != 0)
        {
            property.Set("description", JsonValue.MakeString(description));
        }

        property.Set("items", fields.Build());
        return Add(name, property, required);
    }

    /// An object keyed by names the tool resolves itself (an importer's toggles, a behaviour's
    /// properties): any key is taken here, and the tool refuses one it does not know.
    public SchemaBuilder Map(string name, string description = "", bool required = false)
    {
        JsonValue property = JsonValue.MakeObject();
        property.Set("type", JsonValue.MakeString("object"));
        if (description.Length != 0)
        {
            property.Set("description", JsonValue.MakeString(description));
        }

        property.Set("additionalProperties", JsonValue.MakeBool(true));
        return Add(name, property, required);
    }

    /// A field of any type: a value whose shape depends on another argument (component_set's
    /// `value`, shaped by the field it sets).
    public SchemaBuilder Any(string name, string description = "", bool required = false)
    {
        JsonValue property = JsonValue.MakeObject();
        if (description.Length != 0)
        {
            property.Set("description", JsonValue.MakeString(description));
        }

        return Add(name, property, required);
    }

    /// Takes fields beyond those declared (additionalProperties): a tool whose arguments are open
    /// ended. Every other schema refuses a field it does not declare.
    public SchemaBuilder AnyFields()
    {
        m_open = true;
        return this;
    }

    /// The escape hatch: a fully formed property schema, for a nested object or array.
    public SchemaBuilder Property(string name, JsonValue propertySchema,
        bool required = false) => Add(name, propertySchema, required);

    /// The finished object schema. The builder keeps its own copy so it can be built more than
    /// once.
    public JsonValue Build()
    {
        JsonValue schema = JsonValue.MakeObject();
        schema.Set("type", JsonValue.MakeString("object"));
        schema.Set("properties", m_properties.Clone());
        schema.Set("required", m_required.Clone());
        if (m_open)
        {
            schema.Set("additionalProperties", JsonValue.MakeBool(true));
        }

        return schema;
    }

    private SchemaBuilder Scalar(string name, string type, string description, bool required)
    {
        JsonValue property = JsonValue.MakeObject();
        property.Set("type", JsonValue.MakeString(type));
        if (description.Length != 0)
        {
            property.Set("description", JsonValue.MakeString(description));
        }

        return Add(name, property, required);
    }

    private SchemaBuilder Add(string name, JsonValue property, bool required)
    {
        if (required)
        {
            m_required.Add(JsonValue.MakeString(name));
        }

        m_properties.Set(name, property);
        return this;
    }
}
