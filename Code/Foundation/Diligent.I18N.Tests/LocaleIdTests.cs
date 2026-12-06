using System;
using Xunit;

namespace Diligent.I18N.Tests;

/// Locale ids: their parents, their normal form, and their shape.
public class LocaleIdTests
{
    [Fact]
    public void ALocalesParentIsTheIdOneSubtagShorter()
    {
        Assert.True(LocaleId.Parent("pt-BR").SequenceEqual("pt"));
        Assert.True(LocaleId.Parent("zh-Hans-CN").SequenceEqual("zh-Hans"));
        Assert.True(LocaleId.Parent("en_US").SequenceEqual("en"));
        Assert.True(LocaleId.Parent("en").IsEmpty);
    }

    [Fact]
    public void IdsCompareByTheirNormalForm()
    {
        Assert.Equal("en-us", LocaleId.Normalize("EN_us"));
        Assert.Equal("pt-BR", LocaleId.Normalize("pt-BR"));
        Assert.True(LocaleId.Same("en-US", "en_us"));
        Assert.False(LocaleId.Same("en-US", "en-GB"));
    }

    /// The shape, never whether it exists.
    [Theory]
    [InlineData("en")]
    [InlineData("fil")]
    [InlineData("pt-BR")]
    [InlineData("zh-Hans")]
    [InlineData("zh-Hans-CN")]
    [InlineData("es-419")]
    [InlineData("xx")]
    public void AnIdWithALocalesShapeIsShaped(string shaped) =>
        Assert.True(LocaleId.IsShaped(shaped), shaped);

    [Theory]
    [InlineData("")]
    [InlineData("e")]
    [InlineData("english")]
    [InlineData("en-")]
    [InlineData("en-USA1")]
    [InlineData("en-US-x")]
    [InlineData("12")]
    public void AnIdWithoutOneIsNot(string unshaped) =>
        Assert.False(LocaleId.IsShaped(unshaped), unshaped);
}
