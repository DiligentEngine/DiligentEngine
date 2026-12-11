using Xunit;

namespace Diligent.ModelImporter.Tests;

/// Reading an authored level of detail suffix off a mesh name.
[Collection("ModelImporter")]
public sealed class LodSuffixTests
{
    [Fact]
    public void ASuffixNamesItsLevelAndItsBaseWhateverTheCase()
    {
        Assert.Equal(1u, LodSuffix.Parse("Foo_LOD1", out string @base));
        Assert.Equal("Foo", @base);
        Assert.Equal(2u, LodSuffix.Parse("Rock_lod2", out @base));
        Assert.Equal("Rock", @base);
        Assert.Equal(12u, LodSuffix.Parse("Wall_Lod12", out @base));
        Assert.Equal("Wall", @base);
    }

    /// NOUGHT means a plain mesh. Level nought spelled out is one too: the base of a chain spells
    /// itself plainly, so "Foo_LOD0" IS a base rather than a level of some other "Foo" that may not
    /// even exist.
    [Fact]
    public void AnythingElseIsAPlainName()
    {
        Assert.Equal(0u, LodSuffix.Parse("Foo", out _));
        Assert.Equal(0u, LodSuffix.Parse("Foo_LOD0", out _));
        Assert.Equal(0u, LodSuffix.Parse("Foo_LOD", out _));
        Assert.Equal(0u, LodSuffix.Parse("LOD1", out _));
        Assert.Equal(0u, LodSuffix.Parse("Foo_MOD1", out _));
    }
}
