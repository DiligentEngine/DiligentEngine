using System;
using System.Globalization;
using System.Text;
using Diligent.Json;

namespace Diligent.Mcp;

/// Validation against the schema subset SchemaBuilder emits.
public static class McpSchema
{
    /// Whether a value matches a subset type tag.
    ///
    /// An unknown or absent tag ACCEPTS, because a schema this validator does not understand
    /// should not turn a valid call into an error.
    public static bool MatchesType(JsonValue? value, ReadOnlySpan<char> type)
    {
        if (value == null)
        {
            return false;
        }

        // The wire has no integer type, so both number tags accept any number.
        return type switch
        {
            "string" => value.IsString,
            "number" or "integer" => value.IsNumber,
            "boolean" => value.IsBool,
            "array" => value.IsArray,
            "object" => value.IsObject,
            _ => true,
        };
    }

    /// Checks arguments against an object schema.
    ///
    /// True when valid. Otherwise outError NAMES THE OFFENDING FIELD, by its path at any depth
    /// (`until.op`, `probes[0].field`), because that message travels to an agent as an
    /// invalid-params response and is the only thing it can act on.
    ///
    /// An undeclared field is REFUSED, naming the ones the schema declares: a misspelt argument
    /// silently ignored is a call that does something other than what was asked (pie_run given
    /// `timeline` for `input` ran with no input at all; a probe given `field` for `fields` read
    /// worldPosition). The check reaches into a nested object that declares its `properties` and
    /// into each element of an array whose `items` does. A schema with additionalProperties true
    /// takes any field, and a nested object declaring no properties is a free map.
    public static bool ValidateArgs(JsonValue? arguments, JsonValue? schema, out string outError)
    {
        if ((arguments == null) || !arguments.IsObject)
        {
            outError = "arguments must be a JSON object";
            return false;
        }

        if (schema == null)
        {
            outError = string.Empty;
            return true;
        }

        StringBuilder error = new StringBuilder();
        if (ValidateObject(arguments, schema, string.Empty, error))
        {
            outError = string.Empty;
            return true;
        }

        outError = error.ToString();
        return false;
    }

    /// An object against its schema; path is where it sits, empty at the top level.
    private static bool ValidateObject(JsonValue value, JsonValue schema, string path,
        StringBuilder outError)
    {
        JsonValue? required = schema.Get("required");
        if (required != null)
        {
            for (int i = 0; i < required.Count; i++)
            {
                string key = required.At(i)?.AsString() ?? string.Empty;
                if (!value.Has(key))
                {
                    _ = outError.Append("missing required field '");
                    AppendPath(outError, path, key);
                    _ = outError.Append('\'');
                    return false;
                }
            }
        }

        JsonValue? properties = schema.Get("properties");
        JsonValue? openArg = schema.Get("additionalProperties");
        bool open = (openArg != null) && openArg.IsBool && openArg.AsBool();

        for (int i = 0; i < value.Count; i++)
        {
            string key = value.KeyAt(i).ToString();
            JsonValue? property = properties?.Get(key);
            if (property == null)
            {
                if (open)
                {
                    continue;
                }

                if (path.Length == 0)
                {
                    _ = outError.Append(CultureInfo.InvariantCulture,
                        $"no argument '{key}' (it takes");
                }
                else
                {
                    _ = outError.Append("no field '");
                    AppendPath(outError, path, key);
                    _ = outError.Append("' (it takes");
                }

                if ((properties == null) || (properties.Count == 0))
                {
                    _ = outError.Append(" none)");
                }
                else
                {
                    _ = outError.Append(": ");
                    for (int j = 0; j < properties.Count; j++)
                    {
                        if (j > 0)
                        {
                            _ = outError.Append(", ");
                        }

                        _ = outError.Append(properties.KeyAt(j));
                    }

                    _ = outError.Append(')');
                }

                return false;
            }

            StringBuilder fieldPath = new StringBuilder();
            AppendPath(fieldPath, path, key);
            if (!ValidateValue(value.Get(key), property, fieldPath.ToString(), outError))
            {
                return false;
            }
        }

        return true;
    }

    /// One value against its property schema: its type, its enum, and what it holds.
    private static bool ValidateValue(JsonValue? value, JsonValue property, string path,
        StringBuilder outError)
    {
        string type = property.Get("type")?.AsString() ?? string.Empty;
        if (!MatchesType(value, type))
        {
            _ = outError.Append(CultureInfo.InvariantCulture,
                $"field '{path}' must be of type {type}");
            return false;
        }

        if (value == null)
        {
            return true;
        }

        JsonValue? choices = property.Get("enum");
        if ((choices != null) && choices.IsArray)
        {
            bool allowed = false;
            for (int j = 0; j < choices.Count; j++)
            {
                if (string.Equals(choices.At(j)?.AsString(), value.AsString(),
                    StringComparison.Ordinal))
                {
                    allowed = true;
                    break;
                }
            }

            if (!allowed)
            {
                _ = outError.Append(CultureInfo.InvariantCulture,
                    $"field '{path}' is not one of the allowed values");
                return false;
            }
        }

        // A nested object declaring its fields is held to them; one declaring none is a map.
        if (value.IsObject && (property.Get("properties") != null))
        {
            return ValidateObject(value, property, path, outError);
        }

        if (value.IsArray)
        {
            JsonValue? items = property.Get("items");
            if ((items != null) && items.IsObject)
            {
                for (int i = 0; i < value.Count; i++)
                {
                    string itemPath = string.Create(CultureInfo.InvariantCulture,
                        $"{path}[{i}]");
                    if (!ValidateValue(value.At(i), items, itemPath, outError))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    private static void AppendPath(StringBuilder outPath, string path, string key)
    {
        if (path.Length != 0)
        {
            _ = outPath.Append(path).Append('.');
        }

        _ = outPath.Append(key);
    }
}
