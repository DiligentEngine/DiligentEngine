using System;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.VFS.Tests;

/// The normalization contract, the accessors, and the wire shape stored asset data depends on.
public class SourcePathTests
{
    private static void Check(string raw, string expected)
    {
        SourcePath path = new SourcePath(raw);
        Assert.Equal(expected, path.Value);
    }

    [Fact]
    public void NormalizationTable()
    {
        Check("Fonts/Roboto.ttf", "Fonts/Roboto.ttf");

        // A Windows-authored path heals rather than breaking every other platform.
        Check(@"Fonts\Roboto.ttf", "Fonts/Roboto.ttf");
        Check(@"a\b\c/d", "a/b/c/d");

        // Redundant structure is dropped.
        Check("a//b", "a/b");
        Check("./a/./b", "a/b");
        Check("a/", "a");
        Check("", "");

        // Violations normalize to EMPTY: a missing reference, never a wrong one.
        Check("/absolute/path", "");
        Check("../escape", "");
        Check("a/../b", "");
        Check("C:/volume", "");
        Check("scheme://locator", "");
    }

    /// ".." is rejected wherever it appears, not only at the front. A normalizer that collapses
    /// "a/../b" to "b" would let a reference climb out of its mount and back into somewhere it
    /// was never allowed.
    [Fact]
    public void DotDotIsRejectedRatherThanResolved()
    {
        Check("a/../b", "");
        Check("a/b/../c", "");
        Check("a/..", "");
        Check("..", "");

        // A name that merely begins with dots is a normal name.
        Check("..hidden/file.txt", "..hidden/file.txt");
        Check(".dataroot", ".dataroot");
    }

    [Fact]
    public void Accessors()
    {
        SourcePath path = new SourcePath("Fonts/Sub/Roboto.ttf");
        Assert.Equal("Roboto.ttf", path.FileName.ToString());
        Assert.Equal("Roboto", path.Stem.ToString());
        Assert.Equal("Fonts/Sub", path.Directory.ToString());
        Assert.Equal("ttf", path.GetExtension());

        SourcePath bare = new SourcePath("Roboto.ttf");
        Assert.Equal("Roboto.ttf", bare.FileName.ToString());
        Assert.Equal("Roboto", bare.Stem.ToString());
        Assert.Equal(string.Empty, bare.Directory.ToString()); // a bare filename has none

        SourcePath noExtension = new SourcePath("Fonts/README");
        Assert.Equal("README", noExtension.Stem.ToString());
        Assert.Equal(string.Empty, noExtension.GetExtension());

        SourcePath empty = new SourcePath("");
        Assert.True(empty.IsEmpty);
        Assert.Equal(string.Empty, empty.FileName.ToString());
    }

    /// The extension selects an importer, so it must not depend on how the file happened to be
    /// named.
    [Fact]
    public void TheExtensionIsLowercased()
    {
        Assert.Equal("ttf", new SourcePath("A/B.TTF").GetExtension());
        Assert.Equal("png", new SourcePath("A/B.PnG").GetExtension());

        // A trailing dot is not an extension.
        Assert.Equal(string.Empty, new SourcePath("A/B.").GetExtension());
    }

    /// An empty accessor result is a zero length SLICE of the value, never a null one, so a
    /// caller can compare or slice it without knowing whether there was anything there.
    ///
    /// The Beef asserted on StringView.Ptr being non-null, which is what a null view would have
    /// broken. A C# span over a string is not nullable that way, so what is left to state is the
    /// property the Beef was protecting: it is empty, and it equals "".
    [Fact]
    public void AnEmptyAccessorIsAnEmptySliceNotANullOne()
    {
        SourcePath bare = new SourcePath("Roboto.ttf");
        ReadOnlySpan<char> directory = bare.Directory;
        Assert.True(directory.IsEmpty);
        Assert.True(directory.SequenceEqual(string.Empty));
        Assert.Equal(string.Empty, directory.ToString());
    }

    /// Case sensitive on every platform. One rule everywhere means a Windows-authored mismatch
    /// fails a test rather than a user on Linux.
    [Fact]
    public void ComparisonIsCaseSensitive()
    {
        SourcePath lower = new SourcePath("fonts/roboto.ttf");
        SourcePath upper = new SourcePath("Fonts/Roboto.ttf");
        Assert.False(lower.Equals(upper));
        Assert.True(lower.Equals(new SourcePath("fonts/roboto.ttf")));
        Assert.True(lower.Equals("fonts/roboto.ttf"));

        // And the operators agree with Equals, which C# makes a separate thing to get wrong.
        Assert.True(lower != upper);
        Assert.True(lower == new SourcePath("fonts/roboto.ttf"));
    }

    /// The wire shape is a plain string, identical to the string field this replaces, so data
    /// written before the type existed still loads.
    [Fact]
    public void TheWireShapeIsAPlainString()
    {
        MemoryStream stream = new MemoryStream();
        {
            // Written the way an older build would have: a bare string.
            BinaryWriter writer = new BinaryWriter(stream);
            Assert.True(writer.WriteString(@"Fonts\Roboto.ttf"));
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));

        SourcePath loaded = new SourcePath();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            loaded.Serialize(reader);
            Assert.True(reader.IsOk);
        }

        // And it healed on the way in, with no version bump anywhere.
        Assert.Equal("Fonts/Roboto.ttf", loaded.Value);
    }

    [Fact]
    public void RoundTrips()
    {
        MemoryStream stream = new MemoryStream();
        {
            SourcePath source = new SourcePath("Textures/Ground/Albedo.png");
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            source.Serialize(writer);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));

        SourcePath target = new SourcePath();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            target.Serialize(reader);
        }

        Assert.Equal("Textures/Ground/Albedo.png", target.Value);
    }

    /// Code/ names the project's code folder: the rest after it, a longer name not it, and a path
    /// starting Code/ found under the code folder while every other is under the sources.
    [Fact]
    public void ACodePathIsAFileInTheCodeFolder()
    {
        Assert.True(SourcePath.AfterFolder("Code/Weapons/Gun.cs", SourcePath.CodeFolder,
            out ReadOnlySpan<char> rest));
        Assert.Equal("Weapons/Gun.cs", rest.ToString());

        Assert.True(SourcePath.AfterFolder("Code", "Code", out rest));
        Assert.True(rest.IsEmpty);

        Assert.False(SourcePath.AfterFolder("Codex/Gun.cs", "Code", out rest));
        Assert.False(SourcePath.AfterFolder("Models/Code/Gun.cs", "Code", out rest));
        Assert.False(SourcePath.AfterFolder("Code/Gun.cs", "", out rest));

        Assert.Equal("/p/Code/Gun.cs",
            SourcePath.FileOnDisk("/p/Sources", "/p/Code", "Code/Gun.cs"));
        Assert.Equal("/p/Code", SourcePath.FileOnDisk("/p/Sources", "/p/Code", "Code"));
        Assert.Equal("/p/Sources/Codex/Gun.cs",
            SourcePath.FileOnDisk("/p/Sources", "/p/Code", "Codex/Gun.cs"));
        Assert.Equal("/p/Sources/Models/a.png",
            SourcePath.FileOnDisk("/p/Sources", "/p/Code", "Models/a.png"));

        // No code folder given: such a name is a folder under the sources.
        Assert.Equal("/p/Sources/Code/Gun.cs",
            SourcePath.FileOnDisk("/p/Sources", "", "Code/Gun.cs"));
    }
}
