using Xunit;

namespace Diligent.Json.Tests;

/// Writing, and the round trip through it.
public class JsonWriteTests
{
    [Fact]
    public void ScalarsWrite()
    {
        // A whole number keeps its integer form rather than gaining a decimal point.
        Assert.Equal("42", new JsonValue(42.0).ToJson());
        Assert.Equal("null", new JsonValue().ToJson());
        Assert.Equal("true", new JsonValue(true).ToJson());
        Assert.Equal("0.5", new JsonValue(0.5).ToJson());
    }

    [Fact]
    public void StringsAreEscaped()
    {
        Assert.Equal("\"a\\\"b\\n\"", new JsonValue("a\"b\n").ToJson());
    }

    [Fact]
    public void AControlCharacterBecomesAUnicodeEscape()
    {
        Assert.Equal("\"a\\u0001b\"", new JsonValue("a\u0001b").ToJson());
    }

    [Fact]
    public void NonFiniteNumbersDegradeToNull()
    {
        // JSON cannot represent either, and writing them raw would make the output unparseable.
        Assert.Equal("null", new JsonValue(double.NaN).ToJson());
        Assert.Equal("null", new JsonValue(double.PositiveInfinity).ToJson());
    }

    [Fact]
    public void ADocumentRoundTripsCharacterForCharacter()
    {
        const string Source = "{\"a\":1,\"b\":[true,null,\"x\"],\"c\":{}}";

        Assert.Equal(Source, JsonValue.Parse(Source).ToJson());
    }

    [Fact]
    public void ThePrettyFormReparsesToTheSameDocument()
    {
        const string Source = "{\"a\":1,\"b\":[true,null,\"x\"],\"c\":{}}";

        string pretty = JsonValue.Parse(Source).ToJson(pretty: true);
        Assert.True(pretty.Length > Source.Length);

        Assert.Equal(Source, JsonValue.Parse(pretty).ToJson());
    }

    [Fact]
    public void EmptyContainersWriteCompactInBothForms()
    {
        Assert.Equal("[]", JsonValue.MakeArray().ToJson(pretty: true));
        Assert.Equal("{}", JsonValue.MakeObject().ToJson(pretty: true));
    }
}
