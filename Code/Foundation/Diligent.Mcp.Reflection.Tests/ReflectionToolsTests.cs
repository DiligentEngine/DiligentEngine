using System;
using Diligent.Core.Reflection;
using Diligent.Json;
using Xunit;

namespace Diligent.Mcp.Reflection.Tests;

/// The reflection tools, driven through the real JSON-RPC path rather than by calling the
/// handlers directly: what an agent sees is the wire format, so that is what is asserted.
///
/// The catalog these run against is GENERATED from the fixtures beside them, by an ordinary
/// project reference to the generator. So these cases are also the end to end check that
/// [Reflect], the generator and TypeCatalog work together in a real build, which the generator's
/// own tests cannot show because they run it in process.
public class ReflectionToolsTests
{
    private const string Alpha = "Diligent.Mcp.Reflection.Tests.Alpha";
    private const string Beta = "Diligent.Mcp.Reflection.Tests.Beta";

    [Fact]
    public void TypeListSurfacesReflectedTypes()
    {
        McpServer server = Serving();

        JsonValue listing = CallOk(server, "type_list", JsonValue.MakeObject());

        Assert.True(listing.Get("count")?.AsInt() > 0);
        Assert.Equal(listing.Get("types")?.Count, (int?)listing.Get("count")?.AsInt());
        Assert.True(HasTypeNamed(listing, "Widget", Alpha));
        Assert.True(HasTypeNamed(listing, "Widget", Beta));
        Assert.True(HasTypeNamed(listing, "Mode", Alpha));
        Assert.True(HasTypeNamed(listing, "Gadget", Alpha));
    }

    [Fact]
    public void TheNamespaceFilterIsAPrefix()
    {
        McpServer server = Serving();

        JsonValue alpha = CallOk(server, "type_list", Arg("namespace", Alpha));
        Assert.True(HasTypeNamed(alpha, "Widget", Alpha));

        // The Beta twin is excluded, which is the whole point of filtering.
        Assert.False(HasTypeNamed(alpha, "Widget", Beta));

        // A PREFIX, not an exact match: the parent namespace takes in both.
        JsonValue both = CallOk(server, "type_list",
            Arg("namespace", "Diligent.Mcp.Reflection.Tests"));
        Assert.True(HasTypeNamed(both, "Widget", Alpha));
        Assert.True(HasTypeNamed(both, "Widget", Beta));

        // A prefix nothing matches is empty rather than an error.
        JsonValue none = CallOk(server, "type_list", Arg("namespace", "No.Such.Namespace"));
        Assert.Equal(0, none.Get("count")?.AsInt());
    }

    /// The Beef's equivalent case asserted that no pointer, array or boxed wrapper appeared in the
    /// listing, because its global table accumulated one of each for everything it ever built. A
    /// generated catalog cannot contain them: a description exists because a DECLARATION carries
    /// [Reflect], and nobody declares a pointer. So this asserts the stronger thing the generator
    /// makes true, which is that the listing is exactly what was asked for.
    [Fact]
    public void TheListingIsExactlyWhatCarriesTheAttribute()
    {
        TypeCatalog catalog = Catalog();
        Assert.Equal(4, catalog.Count);

        McpServer server = Serving(catalog);
        JsonValue listing = CallOk(server, "type_list", JsonValue.MakeObject());
        Assert.Equal(4, listing.Get("count")?.AsInt());

        JsonValue? types = listing.Get("types");
        Assert.NotNull(types);
        for (int i = 0; i < types.Count; i++)
        {
            string name = types.At(i)?.Get("name")?.AsString() ?? string.Empty;
            Assert.DoesNotContain('*', name);
            Assert.DoesNotContain('[', name);
            Assert.DoesNotContain('(', name);
            Assert.DoesNotContain('`', name);
        }
    }

    [Fact]
    public void TypeInfoDescribesDataMembersAndMethods()
    {
        McpServer server = Serving();

        JsonValue info = CallOk(server, "type_info", Arg("type", "Gadget"));

        Assert.Equal("Gadget", info.Get("name")?.AsString());
        Assert.Equal(Alpha, info.Get("namespace")?.AsString());

        // The base is reported unqualified, which is how an agent refers to it.
        Assert.Equal("Widget", info.Get("base")?.AsString());

        JsonValue? enabled = Named(info.Get("properties"), "Enabled");
        Assert.NotNull(enabled);
        Assert.Equal("bool", enabled.Get("type")?.AsString());
    }

    [Fact]
    public void AMethodCarriesItsParamsAndReturnType()
    {
        McpServer server = Serving();

        JsonValue info = CallOk(server, "type_info", Arg("type", "Widget"));

        JsonValue? area = Named(info.Get("methods"), "Area");
        Assert.NotNull(area);

        // The Beef asserted `int32`, the runtime's own spelling. The name is the one an agent is
        // about to WRITE, so it is C#'s.
        Assert.Equal("int", area.Get("returns")?.AsString());
        Assert.Equal(0, area.Get("params")?.Count);

        JsonValue? resize = Named(info.Get("methods"), "Resize");
        Assert.NotNull(resize);

        // A void return is spelled out rather than omitted, so an agent never has to infer it.
        Assert.Equal("void", resize.Get("returns")?.AsString());
        Assert.Equal(2, resize.Get("params")?.Count);
        Assert.Equal("width", resize.Get("params")?.At(0)?.Get("name")?.AsString());
        Assert.Equal("int", resize.Get("params")?.At(0)?.Get("type")?.AsString());
        Assert.Equal("height", resize.Get("params")?.At(1)?.Get("name")?.AsString());
    }

    [Fact]
    public void AnEnumReportsItsValues()
    {
        McpServer server = Serving();

        JsonValue info = CallOk(server, "type_info", Arg("type", "Mode"));

        JsonValue? values = info.Get("enum");
        Assert.NotNull(values);
        Assert.Equal(3, values.Count);

        // The VALUE matters as much as the name: an agent writing a scene edit emits the number.
        Assert.Equal(3, Named(values, "Idle")?.Get("value")?.AsInt());
        Assert.Equal(7, Named(values, "Running")?.Get("value")?.AsInt());

        // The cases do not also turn up as data members, which is what they are underneath.
        Assert.Null(Named(info.Get("properties"), "Idle"));
    }

    [Fact]
    public void ANonEnumHasNoEnumKey()
    {
        McpServer server = Serving();

        JsonValue info = CallOk(server, "type_info", Arg("type", "Widget"));

        // Absent rather than empty: an empty array would read as "an enum with no values".
        Assert.Null(info.Get("enum"));
    }

    [Fact]
    public void TheNamespaceArgumentDisambiguatesADuplicatedName()
    {
        McpServer server = Serving();

        JsonValue arguments = JsonValue.MakeObject();
        arguments.Set("type", JsonValue.MakeString("Widget"));
        arguments.Set("namespace", JsonValue.MakeString(Beta));

        JsonValue info = CallOk(server, "type_info", arguments);

        Assert.Equal(Beta, info.Get("namespace")?.AsString());

        // The Beta twin's own member, which the Alpha one does not have.
        Assert.NotNull(Named(info.Get("properties"), "Depth"));
        Assert.Null(Named(info.Get("properties"), "Width"));
    }

    [Fact]
    public void AnUnknownTypeIsAToolErrorNotAProtocolFault()
    {
        McpServer server = Serving();

        JsonValue response = CallResponse(server, "type_info", Arg("type", "NoSuchType"));

        // A type that does not exist is the agent's mistake to correct, not a broken request, so
        // it travels as a successful response carrying error content.
        Assert.Null(response.Get("error"));
        Assert.True(response.Get("result")?.Get("isError")?.AsBool());
        string? text = response.Get("result")?.Get("content")?.At(0)?.Get("text")?.AsString();
        Assert.NotNull(text);
        Assert.Contains("NoSuchType", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TypeInfoWithoutATypeIsRefusedBySchema()
    {
        McpServer server = Serving();

        JsonValue response = CallResponse(server, "type_info", JsonValue.MakeObject());

        // 'type' is required, so this never reaches the tool at all.
        Assert.Equal((long)RpcError.InvalidParams,
            response.Get("error")?.Get("code")?.AsInt());
    }

    /// A type with no [Reflect] is not described, which is the opt-in the player depends on.
    [Fact]
    public void ATypeWithoutTheAttributeIsNotDescribed()
    {
        McpServer server = Serving();

        // This very test class is an ordinary public type in the same assembly, and it carries no
        // attribute. Under runtime reflection it would be listed; here it cannot be.
        JsonValue response = CallResponse(server, "type_info",
            Arg("type", nameof(ReflectionToolsTests)));
        Assert.True(response.Get("result")?.Get("isError")?.AsBool());

        JsonValue listing = CallOk(server, "type_list", JsonValue.MakeObject());
        Assert.False(HasTypeNamed(listing, nameof(ReflectionToolsTests),
            "Diligent.Mcp.Reflection.Tests"));
    }

    /// The fixtures' catalog, built fresh so a case can assert an exact count without whatever
    /// else the process registered.
    private static TypeCatalog Catalog()
    {
        TypeCatalog catalog = new TypeCatalog();
        FixtureCatalog.RegisterAll(catalog);
        return catalog;
    }

    private static McpServer Serving(TypeCatalog? catalog = null)
    {
        McpServer server = new McpServer();
        ReflectionTools.Register(server, catalog ?? Catalog());
        return server;
    }

    /// Builds and sends a tools/call, returning the parsed response.
    private static JsonValue CallResponse(McpServer server, string tool, JsonValue arguments)
    {
        JsonValue parameters = JsonValue.MakeObject();
        parameters.Set("name", JsonValue.MakeString(tool));
        parameters.Set("arguments", arguments);

        JsonValue request = JsonValue.MakeObject();
        request.Set("jsonrpc", JsonValue.MakeString("2.0"));
        request.Set("id", JsonValue.MakeNumber(1));
        request.Set("method", JsonValue.MakeString("tools/call"));
        request.Set("params", parameters);

        Assert.Equal(LineState.Answered,
            server.HandleLine(request.ToString(), out string line));
        return JsonValue.Parse(line);
    }

    /// The tool's own payload: result.content[0].text, re-parsed. Asserts the call succeeded.
    private static JsonValue CallOk(McpServer server, string tool, JsonValue arguments)
    {
        JsonValue response = CallResponse(server, tool, arguments);
        Assert.Null(response.Get("error"));
        Assert.False(response.Get("result")?.Get("isError")?.AsBool());
        string? text = response.Get("result")?.Get("content")?.At(0)?.Get("text")?.AsString();
        Assert.NotNull(text);
        return JsonValue.Parse(text);
    }

    /// A one-field arguments object.
    private static JsonValue Arg(string key, string value)
    {
        JsonValue arguments = JsonValue.MakeObject();
        arguments.Set(key, JsonValue.MakeString(value));
        return arguments;
    }

    private static bool HasTypeNamed(JsonValue listing, string name, string namespaceName)
    {
        JsonValue? types = listing.Get("types");
        if (types == null)
        {
            return false;
        }

        for (int i = 0; i < types.Count; i++)
        {
            if (string.Equals(types.At(i)?.Get("name")?.AsString(), name,
                    StringComparison.Ordinal)
                && string.Equals(types.At(i)?.Get("namespace")?.AsString(), namespaceName,
                    StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// The named entry of an array of objects, or null.
    private static JsonValue? Named(JsonValue? entries, string name)
    {
        if (entries == null)
        {
            return null;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            if (string.Equals(entries.At(i)?.Get("name")?.AsString(), name,
                StringComparison.Ordinal))
            {
                return entries.At(i);
            }
        }

        return null;
    }
}
