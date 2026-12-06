using System;
using System.Text;
using Xunit;

namespace Diligent.Xml.Tests;

/// The result codes themselves: their two predicates, their texts, and the FourCC that makes a
/// value read as itself in a log.
public class XmlResultTests
{
    [Fact]
    public void OkAndError()
    {
        Assert.True(XmlResult.Ok.IsOk());
        Assert.False(XmlResult.Ok.IsError());

        Assert.False(XmlResult.TagMismatch.IsOk());
        Assert.True(XmlResult.TagMismatch.IsError());
    }

    /// Every member the enum declares has its own text. The Beef's switch covered them all and
    /// had no fallback; C# needs one, so this is what keeps a member added later from quietly
    /// describing itself as unknown.
    [Fact]
    public void EveryMemberHasItsOwnDescription()
    {
        XmlResult[] all = Enum.GetValues<XmlResult>();
        Assert.Equal(40, all.Length);

        foreach (XmlResult result in all)
        {
            string text = result.Describe();
            Assert.NotEqual("Unknown result", text);
            Assert.NotEqual(string.Empty, text);
        }

        // And a value the enum does not name reaches the fallback rather than throwing.
        Assert.Equal("Unknown result", ((XmlResult)0x12345678).Describe());
    }

    /// Each code is the four characters of its name's abbreviation, so a value seen in a log or a
    /// debugger reads as itself rather than as a number nobody can place.
    [Fact]
    public void TheCodesAreReadableFourCCs()
    {
        Assert.Equal("SYNT", FourCC(XmlResult.SyntaxError));
        Assert.Equal("TAMS", FourCC(XmlResult.TagMismatch));
        Assert.Equal("NEST", FourCC(XmlResult.NestingTooDeep));
        Assert.Equal(0u, (uint)XmlResult.Ok); // except Ok, which is zero

        foreach (XmlResult result in Enum.GetValues<XmlResult>())
        {
            if (result == XmlResult.Ok)
            {
                continue;
            }

            string code = FourCC(result);
            Assert.Equal(4, code.Length);

            foreach (char c in code)
            {
                Assert.True(char.IsAsciiLetterOrDigit(c), $"{result} has the code '{code}'");
            }
        }
    }

    private static string FourCC(XmlResult result)
    {
        uint value = (uint)result;
        StringBuilder text = new StringBuilder(4);
        _ = text.Append((char)((value >> 24) & 0xFF));
        _ = text.Append((char)((value >> 16) & 0xFF));
        _ = text.Append((char)((value >> 8) & 0xFF));
        _ = text.Append((char)(value & 0xFF));
        return text.ToString();
    }
}
