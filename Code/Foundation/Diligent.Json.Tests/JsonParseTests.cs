using System.Text;
using Xunit;

namespace Diligent.Json.Tests;

/// Parsing: scalars, escapes, containers, and what a malformed document produces.
public class JsonParseTests
{
    private static bool Near(double a, double b, double epsilon = 0.0001) =>
        a - b <= epsilon && b - a <= epsilon;

    [Fact]
    public void ScalarsParse()
    {
        JsonParseResult result = new JsonParseResult();

        JsonParser.Parse("null", result);
        Assert.True(result.Ok && result.Value.IsNull);

        JsonParser.Parse("true", result);
        Assert.True(result.Ok && result.Value.IsBool);
        Assert.True(result.Value.AsBool());

        JsonParser.Parse("false", result);
        Assert.False(result.Value.AsBool());

        // Leading and trailing whitespace, a sign and an exponent.
        JsonParser.Parse("  -12.5e2 ", result);
        Assert.True(result.Ok && result.Value.IsNumber);
        Assert.True(Near(result.Value.AsNumber(), -1250.0));

        JsonParser.Parse("42", result);
        Assert.Equal(42, result.Value.AsInt());

        JsonParser.Parse("\"hi\"", result);
        Assert.True(result.Ok && result.Value.IsString);
        Assert.Equal("hi", result.Value.AsString());
    }

    [Fact]
    public void TheSimpleEscapesDecode()
    {
        JsonParseResult result = new JsonParseResult();

        JsonParser.Parse("\"a\\nb\"", result);
        Assert.Equal("a\nb", result.Value.AsString());

        JsonParser.Parse("\"tab\\tend\"", result);
        Assert.Equal("tab\tend", result.Value.AsString());

        JsonParser.Parse("\"q\\\"q\"", result);
        Assert.Equal("q\"q", result.Value.AsString());

        // A solidus may be escaped, and decodes to itself.
        JsonParser.Parse("\"sl\\/sl\"", result);
        Assert.Equal("sl/sl", result.Value.AsString());
    }

    /// The Beef's case was called ABmpEscapeDecodesToUtf8 and counted the two UTF-8 bytes of
    /// U+00E9, because a Beef String IS UTF-8. A C# string is UTF-16, so the codepoint is one
    /// char here; the byte count is checked as well, so what the Beef was pinning down is still
    /// pinned down.
    [Fact]
    public void ABmpEscapeDecodesToItsCodepoint()
    {
        JsonParseResult result = new JsonParseResult();
        JsonParser.Parse("\"\\u00e9\"", result);
        Assert.True(result.Ok);

        string text = result.Value.AsString();
        Assert.Single(text);
        Assert.Equal('\u00e9', text[0]);
        Assert.Equal(2, Encoding.UTF8.GetByteCount(text));
    }

    /// U+1F600 only fits in JSON as a surrogate pair. It is two chars in UTF-16 and four bytes in
    /// UTF-8, where the Beef counted the four.
    [Fact]
    public void ASurrogatePairDecodesToOneCodepoint()
    {
        JsonParseResult result = new JsonParseResult();
        JsonParser.Parse("\"\\ud83d\\ude00\"", result);
        Assert.True(result.Ok);

        string text = result.Value.AsString();
        Assert.Equal(2, text.Length);
        Assert.Equal(0x1F600, char.ConvertToUtf32(text, 0));
        Assert.Equal(4, Encoding.UTF8.GetByteCount(text));
    }

    [Fact]
    public void ALoneSurrogateIsRejected()
    {
        JsonParseResult result = new JsonParseResult();

        JsonParser.Parse("\"\\ud83d\"", result);
        Assert.False(result.Ok);

        JsonParser.Parse("\"\\ude00\"", result);
        Assert.False(result.Ok);
    }

    [Fact]
    public void ArraysParseAndNest()
    {
        JsonParseResult result = new JsonParseResult();
        JsonParser.Parse("[1, 2, [3, 4], null]", result);

        Assert.True(result.Ok && result.Value.IsArray);
        Assert.Equal(4, result.Value.Count);
        Assert.True(Near(result.Value.At(0)!.AsNumber(), 1.0));
        Assert.True(result.Value.At(2)!.IsArray);
        Assert.Equal(4, result.Value.At(2)!.At(1)!.AsInt());
        Assert.True(result.Value.At(3)!.IsNull);

        // Out of range is null rather than a crash.
        Assert.Null(result.Value.At(99));
    }

    [Fact]
    public void ObjectsParseAndKeepTheirOrder()
    {
        JsonParseResult result = new JsonParseResult();
        JsonParser.Parse("{\"name\":\"diligent\",\"n\":3,\"nested\":{\"ok\":true}}", result);

        Assert.True(result.Ok && result.Value.IsObject);
        Assert.Equal(3, result.Value.Count);
        Assert.True(result.Value.Has("name"));
        Assert.Equal("diligent", result.Value.Get("name")!.AsString());
        Assert.Equal(3, result.Value.Get("n")!.AsInt());
        Assert.True(result.Value.Get("nested")!.Get("ok")!.AsBool());

        // Absent is null, which is distinguishable from a member that IS null.
        Assert.Null(result.Value.Get("missing"));
        Assert.Equal("name", result.Value.KeyAt(0).ToString());
        Assert.Equal("nested", result.Value.KeyAt(2).ToString());
    }

    [Fact]
    public void EmptyContainersParse()
    {
        JsonParseResult result = new JsonParseResult();

        JsonParser.Parse("[]", result);
        Assert.True(result.Ok && result.Value.IsArray && result.Value.Count == 0);

        JsonParser.Parse("{}", result);
        Assert.True(result.Ok && result.Value.IsObject && result.Value.Count == 0);
    }

    [Fact]
    public void MalformedInputGivesACleanNullAndAMessage()
    {
        string[] bad =
        [
            "", "{", "[1,]", "{\"a\":}", "nul", "\"open", "[1 2]", "{a:1}", "1 2",
            "\"bad\\x\"", "-", "01", "[", "}",
        ];

        JsonParseResult result = new JsonParseResult();
        foreach (string text in bad)
        {
            JsonParser.Parse(text, result);
            Assert.False(result.Ok, text);

            // Never a half built document.
            Assert.True(result.Value.IsNull, text);
            Assert.False(string.IsNullOrEmpty(result.Error), text);
        }
    }

    [Fact]
    public void TheFirstErrorIsTheOneReported()
    {
        JsonParseResult result = new JsonParseResult();

        // The inner failure is what explains the document; everything after it is the unwind.
        JsonParser.Parse("[[[\"unterminated]]]", result);
        Assert.False(result.Ok);
        Assert.Equal("unterminated string", result.Error);
    }

    [Fact]
    public void DeepNestingIsRefusedRatherThanRunningOffTheStack()
    {
        StringBuilder deep = new StringBuilder();
        for (int i = 0; i < 5000; i++)
        {
            _ = deep.Append('[');
        }

        JsonParseResult result = new JsonParseResult();
        JsonParser.Parse(deep.ToString(), result);
        Assert.False(result.Ok);
        Assert.Equal("maximum nesting depth exceeded", result.Error);
    }

    /// RFC 8259: a number may not carry a leading zero. The malformed list above catches the bare
    /// case, but not a nested one, and not the half that actually bites.
    ///
    /// That half is the legitimate zero forms. A leading-zero rule written one character too wide
    /// rejects `0`, `-0`, `0.5` and `0e2`, all of which are valid JSON, and the failure then looks
    /// like arithmetic going wrong rather than parsing.
    [Fact]
    public void ALeadingZeroIsNotANumberButZeroItselfIs()
    {
        JsonParseResult result = new JsonParseResult();

        // Nested as well as bare: a scanner that only checks the first token misses these.
        foreach (string text in (string[])["01", "-01", "[1, 007]", "{\"a\": 00}"])
        {
            JsonParser.Parse(text, result);
            Assert.False(result.Ok, $"{text} is not a number");
        }

        foreach (string text in (string[])["0", "-0", "0e2", "[0, 10, 100]"])
        {
            JsonParser.Parse(text, result);
            Assert.True(result.Ok, $"{text} is valid JSON");
        }

        JsonParser.Parse("0.5", result);
        Assert.True(result.Ok && Near(result.Value.AsNumber(), 0.5));
    }
}
