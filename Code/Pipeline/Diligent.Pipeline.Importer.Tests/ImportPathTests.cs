using Xunit;

namespace Diligent.Pipeline.Importer.Tests;

/// The path work every importer builds on: the lowercase extension routing keys on, and the name
/// and stem an instance is called after.
public sealed class ImportPathTests
{
    [Fact]
    public void TheExtensionIsLowercasedAndDotless()
    {
        Assert.Equal("png", ImportPaths.ExtensionLower("/a/b/Foo.PNG"));
        Assert.Equal("jpeg", ImportPaths.ExtensionLower("C:\\art\\thing.Jpeg"));
        Assert.Equal(string.Empty, ImportPaths.ExtensionLower("noext"));

        // The dot is in a DIRECTORY, not the file, so there is still no extension.
        Assert.Equal(string.Empty, ImportPaths.ExtensionLower("/dotted.dir/noext"));
    }

    [Fact]
    public void TheFileNameAndStemHandleBothSeparators()
    {
        Assert.Equal("foo.png", ImportPaths.FileNameOf("/a/b/foo.png").ToString());
        Assert.Equal("b.png", ImportPaths.FileNameOf("C:\\a\\b.png").ToString());
        Assert.Equal("bare.png", ImportPaths.FileNameOf("bare.png").ToString());

        Assert.Equal("foo", ImportPaths.StemOf("foo.png").ToString());
        Assert.Equal("foo", ImportPaths.StemOf("foo").ToString());
    }
}
