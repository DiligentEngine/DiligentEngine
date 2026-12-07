using System;
using System.Globalization;
using Diligent.Core.Reflection;
using Diligent.Json;

namespace Diligent.Mcp.Reflection;

/// The reflection tool contribution: type_list and type_info, registered against an McpServer.
///
/// These let an agent discover the authored surface (types, data members, methods, enum values) so
/// it can write correct scripts and scene edits. Pure queries, with no project or pipeline
/// dependency. A module contributes its own tools, and this is the reflection module's
/// contribution.
///
/// IT DOES NOT REFLECT. Everything it reports comes from the TypeCatalog the descriptor generator
/// filled at compile time, and that is the whole point of the module rather than an
/// implementation detail.
///
/// The Beef read a global, process-wide type table, so Register took nothing and "cannot be
/// pointed at a private registry". Reading .NET's metadata instead would have been the obvious
/// translation and would have been wrong: the player is NativeAOT, where the trimmer removes what
/// no code names, so Assembly.GetTypes answers with the SURVIVORS rather than with what was
/// written. A tool reporting those as the type surface tells an agent a comfortable lie, the
/// agent writes against a surface that does not exist, and the failure looks like the agent being
/// wrong rather than the tool lying. The AOT analyzers refuse the calls outright, which is how
/// this was found. So the catalog is the source, and the Beef's opt-in [Reflect] turns out to have
/// been the right design all along.
///
/// Two consequences of the catalog being generated rather than read:
///
/// - A type is in it because it carries [Reflect]. A type that does not is not described, where
///   the Beef needed the same attribute for the same reason.
/// - The catalog is composed per project, so what these tools see is what the host registered.
///   One host's surface is not another's, which is correct: a plugin's types belong to the hosts
///   that loaded it.
///
/// No `domain` or `inPlayer` key. The Beef had nothing to derive one from. Core's
/// [TypeDomain] could supply it now, so leaving it out is a decision rather than a limitation:
/// the field is not added because no caller has asked for it, and a tool surface grows on demand.
///
/// The `properties` array carries both FIELDS AND PROPERTIES. The Beef carried fields alone and
/// kept the generic key name because "a field is the reflection of a data member"; in C# a type's
/// data members are both, so the name is now literally accurate.
public static class ReflectionTools
{
    /// Registers type_list and type_info against server, over the process wide catalog.
    public static void Register(McpServer server) => Register(server, GlobalTypeCatalog.Current);

    /// Registers type_list and type_info against server, over the catalog given.
    ///
    /// The catalog is read LIVE at call time, as the Beef read its table, so a host that
    /// registers a plugin's types after this call has them described from then on.
    public static void Register(McpServer server, TypeCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(catalog);

        SchemaBuilder listSchema = new SchemaBuilder();
        _ = listSchema.Str("namespace", "only types whose namespace starts with this prefix");
        server.RegisterTool("type_list",
            "List reflected types (name + namespace), optionally filtered by a namespace prefix.",
            listSchema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                TypeList(catalog, arguments, outResult);
                return ToolOutcome.Answered;
            });

        SchemaBuilder infoSchema = new SchemaBuilder();
        _ = infoSchema.Str("type", "the unqualified type name (e.g. \"JsonValue\")", true);
        _ = infoSchema.Str("namespace", "the exact namespace, to disambiguate a duplicated name");
        server.RegisterTool("type_info",
            "Describe a reflected type: its fields and properties, methods (with params/returns),"
            + " and enum values.",
            infoSchema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                TypeInfo(catalog, arguments, outResult, out outError)
                    ? ToolOutcome.Answered
                    : ToolOutcome.Failed);
    }

    // ---- Tools -----------------------------------------------------------------------------

    private static void TypeList(TypeCatalog catalog, JsonValue arguments, JsonValue outResult)
    {
        string filter = ArgString(arguments, "namespace");

        JsonValue types = JsonValue.MakeArray();
        foreach (TypeDescriptor type in catalog.Types)
        {
            if ((filter.Length != 0)
                && !type.Namespace.StartsWith(filter, StringComparison.Ordinal))
            {
                continue;
            }

            JsonValue entry = JsonValue.MakeObject();
            entry.Set("name", JsonValue.MakeString(type.Name));
            entry.Set("namespace", JsonValue.MakeString(type.Namespace));
            types.Add(entry);
        }

        outResult.Set("count", JsonValue.MakeNumber(types.Count));
        outResult.Set("types", types);
    }

    private static bool TypeInfo(TypeCatalog catalog, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        string wantedType = ArgString(arguments, "type");
        TypeDescriptor? found = catalog.FindByName(wantedType,
            ArgString(arguments, "namespace"));

        if (found == null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"unknown type '{wantedType}'");
            return false;
        }

        Describe(found, outResult);
        outError = string.Empty;
        return true;
    }

    // ---- Description -----------------------------------------------------------------------

    private static void Describe(TypeDescriptor type, JsonValue outResult)
    {
        outResult.Set("name", JsonValue.MakeString(type.Name));
        outResult.Set("namespace", JsonValue.MakeString(type.Namespace));

        if (type.BaseName != null)
        {
            outResult.Set("base", JsonValue.MakeString(type.BaseName));
        }

        JsonValue properties = JsonValue.MakeArray();
        foreach (MemberDescriptor member in type.Properties)
        {
            properties.Add(Member(member));
        }

        outResult.Set("properties", properties);

        JsonValue methods = JsonValue.MakeArray();
        foreach (MethodDescriptor method in type.Methods)
        {
            JsonValue entry = JsonValue.MakeObject();
            entry.Set("name", JsonValue.MakeString(method.Name));
            entry.Set("returns", JsonValue.MakeString(method.Returns));

            JsonValue parameters = JsonValue.MakeArray();
            foreach (MemberDescriptor parameter in method.Parameters)
            {
                parameters.Add(Member(parameter));
            }

            entry.Set("params", parameters);
            methods.Add(entry);
        }

        outResult.Set("methods", methods);

        // Only when there is something to say: an empty array would read as "this is an enum with
        // no values".
        if (type.EnumValues.Count == 0)
        {
            return;
        }

        JsonValue values = JsonValue.MakeArray();
        foreach (EnumValueDescriptor value in type.EnumValues)
        {
            JsonValue entry = JsonValue.MakeObject();
            entry.Set("name", JsonValue.MakeString(value.Name));
            entry.Set("value", JsonValue.MakeNumber(value.Value));
            values.Add(entry);
        }

        outResult.Set("enum", values);
    }

    private static JsonValue Member(MemberDescriptor member)
    {
        JsonValue entry = JsonValue.MakeObject();
        entry.Set("name", JsonValue.MakeString(member.Name));
        entry.Set("type", JsonValue.MakeString(member.TypeName));
        return entry;
    }

    /// A string argument, or empty when absent. The schema has already accepted the call, so a
    /// missing optional field is simply not there.
    private static string ArgString(JsonValue arguments, string key)
    {
        JsonValue? value = arguments.Get(key);
        return ((value != null) && value.IsString) ? value.AsString() : string.Empty;
    }
}
