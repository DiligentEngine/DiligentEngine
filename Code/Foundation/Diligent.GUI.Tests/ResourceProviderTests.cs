using System;
using System.Text;
using Diligent.Imaging;
using Diligent.VG.SVG;
using Xunit;

namespace Diligent.GUI.Tests;

/// The seam a sheet's assets load through: what counts as an SVG source, the decoding of an SVG
/// written inline as a data: URL, and the parsing of such a one once.
///
/// NOT PORTED FROM A BEEF SUITE. The Beef reaches this through SheetsTests and StyleEngineTests,
/// which build sheets over a scene, and both sit inside the module's cycle. The decoding is where
/// this goes wrong if it does, so it is checked here directly. The non-ASCII case below is the
/// one that fails on a word for word transcription of the Beef: a data: URL's payload is bytes,
/// and a C# string is UTF-16.
public class ResourceProviderTests
{
    /// Enough of a provider to ask Svg: nothing is on disk, and LoadSvg only counts its calls.
    private sealed class CountingProvider : ResourceProvider
    {
        public int SvgLoads { get; private set; }

        public override ImageData? LoadImage(ReadOnlySpan<char> path) => null;

        public override bool LoadText(ReadOnlySpan<char> path, StringBuilder outText) => false;

        public override SVGDocument? LoadSvg(ReadOnlySpan<char> path)
        {
            SvgLoads++;
            return null;
        }
    }

    private static string Decoded(string source)
    {
        StringBuilder text = new StringBuilder();
        Assert.True(ResourceProvider.DecodeSvgDataUrl(source, text));
        return text.ToString();
    }

    [Fact]
    public void ADataUrlIsRecognisedAndAPathIsNot()
    {
        Assert.True(ResourceProvider.IsSvgDataUrl("data:image/svg+xml,<svg></svg>"));
        Assert.True(ResourceProvider.IsSvgDataUrl("data:image/svg+xml;base64,PHN2Zz48L3N2Zz4="));

        // The case of the media type does not matter, and a parameter may follow it.
        Assert.True(ResourceProvider.IsSvgDataUrl("DATA:IMAGE/SVG+XML,<svg></svg>"));
        Assert.True(
            ResourceProvider.IsSvgDataUrl("data:image/svg+xml;charset=utf-8,<svg></svg>"));

        Assert.False(ResourceProvider.IsSvgDataUrl("icons/star.svg"));
        Assert.False(ResourceProvider.IsSvgDataUrl("data:image/png;base64,iVBORw0="));

        // The prefix alone is not one: something has to follow it, and a comma or a semicolon is
        // what may.
        Assert.False(ResourceProvider.IsSvgDataUrl("data:image/svg+xml"));
        Assert.False(ResourceProvider.IsSvgDataUrl("data:image/svg+xmlish,<svg></svg>"));
    }

    [Fact]
    public void AnSvgSourceIsAPathEndingInSvgOrADataUrl()
    {
        Assert.True(ResourceProvider.IsSvgSource("icons/star.svg"));
        Assert.True(ResourceProvider.IsSvgSource("ICONS/STAR.SVG"));
        Assert.True(ResourceProvider.IsSvgSource("data:image/svg+xml,<svg></svg>"));

        Assert.False(ResourceProvider.IsSvgSource("icons/star.png"));
        Assert.False(ResourceProvider.IsSvgSource(".svg"));
        Assert.False(ResourceProvider.IsSvgSource(string.Empty));

        // The Beef accepts those two spellings of the extension and no other, and this is kept as
        // it was rather than quietly widened: what a sheet may write is the sheet language's
        // business.
        Assert.False(ResourceProvider.IsSvgSource("icons/star.Svg"));
    }

    [Fact]
    public void PlainMarkupDecodesAsItIs()
    {
        Assert.Equal(
            "<svg width=\"8\" height=\"8\"></svg>",
            Decoded("data:image/svg+xml,<svg width=\"8\" height=\"8\"></svg>"));
    }

    [Fact]
    public void PercentEscapesDecode()
    {
        Assert.Equal("<svg></svg>", Decoded("data:image/svg+xml,%3Csvg%3E%3C/svg%3E"));

        // A percent that is not an escape is kept as it is, which is what a width in percent
        // depends on.
        Assert.Equal(
            "<svg width=\"100%\"></svg>",
            Decoded("data:image/svg+xml,%3Csvg width=\"100%\"%3E%3C/svg%3E"));
        Assert.Equal("50% and %zz", Decoded("data:image/svg+xml,50% and %zz"));
    }

    [Fact]
    public void NonAsciiMarkupSurvivesTheDecoding()
    {
        // THE DIVERGENCE THAT MATTERS. A payload's escapes name BYTES: e is %C3%A9, two of them,
        // which are one character. The Beef decoded straight into a String, which is UTF-8 there,
        // so this came out right without anything being said about it; a transcription that
        // appended each byte as a C# char would read the two bytes as two Latin-1 characters and
        // mangle the text. Hence the decoding to bytes and the one UTF-8 read at the end.
        Assert.Equal(
            "<svg><text>café</text></svg>",
            Decoded("data:image/svg+xml,%3Csvg%3E%3Ctext%3Ecaf%C3%A9%3C/text%3E%3C/svg%3E"));

        // And a character outside the basic plane, which is a surrogate pair here and four bytes
        // there: a musical G clef.
        Assert.Equal("\U0001D11E", Decoded("data:image/svg+xml,%F0%9D%84%9E"));

        // A character written literally rather than escaped survives too, which is the run at a
        // time encoding doing its work: a surrogate pair stays one character.
        Assert.Equal("café \U0001D11E", Decoded("data:image/svg+xml,café \U0001D11E"));
    }

    [Fact]
    public void Base64MarkupDecodes()
    {
        const string Markup = "<svg width=\"8\" height=\"8\"></svg>";
        const string Base64 = "PHN2ZyB3aWR0aD0iOCIgaGVpZ2h0PSI4Ij48L3N2Zz4=";

        Assert.Equal(Markup, Decoded("data:image/svg+xml;base64," + Base64));

        // The flag is read without regard to case, and a parameter may sit before it.
        Assert.Equal(Markup, Decoded("data:image/svg+xml;BASE64," + Base64));
        Assert.Equal(Markup, Decoded("data:image/svg+xml;charset=utf-8;base64," + Base64));

        // A base64 payload may itself be percent encoded, since its '+', '/' and '=' are all
        // characters a URL escapes, so the escapes come off first either way.
        Assert.Equal(Markup, Decoded("data:image/svg+xml;base64,"
            + Base64.Replace("=", "%3D", StringComparison.Ordinal)));

        // White space and the padding are skipped rather than failing it.
        Assert.Equal(Markup, Decoded("data:image/svg+xml;base64,"
            + Base64.Insert(8, " \n")));
    }

    [Fact]
    public void WhatDoesNotDecodeLeavesTheBufferAsItWas()
    {
        StringBuilder text = new StringBuilder("already here");

        // Not a data: URL at all.
        Assert.False(ResourceProvider.DecodeSvgDataUrl("icons/star.svg", text));

        // A base64 payload with a character that is not in either alphabet.
        Assert.False(ResourceProvider.DecodeSvgDataUrl(
            "data:image/svg+xml;base64,PHN2Zz48!!!", text));

        Assert.Equal("already here", text.ToString());
    }

    [Fact]
    public void AnInlineSvgIsParsedOnceAndKeptAndANamedOneGoesToTheProvider()
    {
        CountingProvider provider = new CountingProvider();

        // A named path is the provider's to answer, and its own to cache: this one is asked twice
        // and reaches it twice.
        Assert.Null(provider.Svg("icons/star.svg"));
        Assert.Null(provider.Svg("icons/star.svg"));
        Assert.Equal(2, provider.SvgLoads);

        // An inline one is parsed here, kept, and handed out as the same document after.
        const string Inline = "data:image/svg+xml,<svg width=\"8\" height=\"8\"></svg>";
        SVGDocument? first = provider.Svg(Inline);
        Assert.NotNull(first);
        Assert.Same(first, provider.Svg(Inline));
        Assert.Equal(2, provider.SvgLoads);

        // One that does not parse is remembered as none, so it is not tried again either.
        const string Broken = "data:image/svg+xml,this is not an svg";
        Assert.Null(provider.Svg(Broken));
        Assert.Null(provider.Svg(Broken));
        Assert.Equal(2, provider.SvgLoads);
    }
}
