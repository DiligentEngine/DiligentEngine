using System;
using Xunit;

// Spelled out, so that which Path these are about is never in doubt.
using Path = Diligent.Core.IO.Path;

namespace Diligent.Core.Tests;

public class PathTests
{
    [Fact]
    public void Queries()
    {
        Assert.True(Path.Filename("/a/b/c.txt").SequenceEqual("c.txt"));
        Assert.True(Path.Filename("noslash.dat").SequenceEqual("noslash.dat"));
        Assert.True(Path.Extension("/a/b/c.txt").SequenceEqual(".txt"));
        Assert.True(Path.Extension("/a/b/c").IsEmpty);
        Assert.True(Path.Extension("/a/.hidden").IsEmpty, "a dotfile is all name and no extension");
        Assert.True(Path.Stem("/a/b/c.txt").SequenceEqual("c"));
        Assert.True(Path.Parent("/a/b/c.txt").SequenceEqual("/a/b"));
        Assert.True(Path.Parent("file").IsEmpty);

        Assert.True(Path.IsAbsolute("/etc/hosts"));
        Assert.False(Path.IsAbsolute("relative/path"));
    }

    /// Every query that answers with part of its input returns that part, as a span into it. The
    /// Beef filled a string the caller owned instead, because its empty answer had to be an empty
    /// string: comparing anything to a NULL view is the fragile operation, and whether one equals
    /// an empty string depended on the corlib revision, which is what made these fail on Windows
    /// and pass on Linux.
    ///
    /// A span has no such hazard, which is what this pins: a default span and an empty span are
    /// indistinguishable to IsEmpty, to SequenceEqual and to a length, so an empty answer cannot
    /// be the wrong kind of empty.
    [Fact]
    public void AnEmptyAnswerIsAnEmptySpanWhicheverKindOfEmptyItIs()
    {
        ReadOnlySpan<char> name = Path.Filename("/a/b/");
        Assert.True(name.IsEmpty, "a trailing separator leaves no filename");
        Assert.True(name.SequenceEqual(""));
        Assert.Equal(0, name.Length);

        Assert.True(Path.Extension("/a/b/c").IsEmpty);
        Assert.True(Path.Parent("file").IsEmpty);
        Assert.True(Path.Stem("").IsEmpty);

        // The two kinds of empty span agree with each other and with the answers above.
        ReadOnlySpan<char> missing = default;
        Assert.True(missing.IsEmpty);
        Assert.True(missing.SequenceEqual(""));
        Assert.True(missing.SequenceEqual(ReadOnlySpan<char>.Empty));
        Assert.True(missing.SequenceEqual(Path.Parent("file")));
    }

    /// A trailing separator, both separators, and the degenerate inputs. A filename loop that
    /// stops at the first separator rather than the last passes the simple cases.
    [Fact]
    public void QueryEdgeCases()
    {
        Assert.True(Path.Parent("/a/b/").SequenceEqual("/a/b"));
        Assert.True(Path.Filename("").IsEmpty);
        Assert.True(Path.Parent("").IsEmpty);
        Assert.True(Path.Extension("").IsEmpty);
        Assert.True(Path.Stem("").IsEmpty);

        // Deep paths: the last separator wins, not the first.
        Assert.True(Path.Filename("/one/two/three/four.tar.gz").SequenceEqual("four.tar.gz"));
        Assert.True(
            Path.Extension("/one/two/three/four.tar.gz").SequenceEqual(".gz"), "the last dot wins");
        Assert.True(Path.Stem("/one/two/three/four.tar.gz").SequenceEqual("four.tar"));

        // A backslash counts as a separator whatever the host is. The framework's own answer is
        // platform split and would deny this on Linux, which is why IsSeparator is written out.
        Assert.True(Path.Filename(@"a\b\c.txt").SequenceEqual("c.txt"));
        Assert.True(Path.Parent(@"a\b\c.txt").SequenceEqual(@"a\b"));

        // A dot in a directory name is not the file's extension.
        Assert.True(Path.Extension("/a.b/c").IsEmpty);
        Assert.True(Path.Stem("/a.b/c").SequenceEqual("c"));

        Assert.False(Path.IsAbsolute(""));
        Assert.True(Path.IsSeparator('/'));
        Assert.True(Path.IsSeparator('\\'));
        Assert.False(Path.IsSeparator('.'));
    }

    /// A colon is NOT a separator here, on any platform. The framework's Path splits on a volume
    /// separator, which is ':' on Windows and '/' elsewhere, so delegating these would make
    /// "ns:local" answer "local" on Windows and "ns:local" on Linux. These are logical paths, and
    /// they have to mean one thing everywhere.
    [Fact]
    public void AColonIsNotASeparator()
    {
        Assert.True(Path.Filename("ns:local").SequenceEqual("ns:local"));
        Assert.True(Path.Parent("ns:local").IsEmpty);
        Assert.True(Path.Filename("a/ns:local").SequenceEqual("ns:local"));
    }

    /// A drive qualified root is absolute on every platform, so a path authored on Windows is
    /// read the same way here.
    [Fact]
    public void DriveQualifiedRootsAreAbsoluteEverywhere()
    {
        Assert.True(Path.IsAbsolute(@"C:\Windows"));
        Assert.True(Path.IsAbsolute("C:/Windows"));
        Assert.True(Path.IsAbsolute("c:/windows"));

        // A drive with no separator is drive RELATIVE, not absolute: where it lands depends on a
        // per-drive working directory.
        Assert.False(Path.IsAbsolute("C:Windows"));
        Assert.False(Path.IsAbsolute("C:"));
        Assert.False(Path.IsAbsolute("1:/x"), "not a drive letter");

        // A UNC share, and the POSIX root.
        Assert.True(Path.IsAbsolute(@"\\server\share"));
        Assert.True(Path.IsAbsolute("/etc"));
    }

    [Fact]
    public void Join()
    {
        Assert.Equal("/a/b/c.txt", Path.Join("/a/b", "c.txt"));
        Assert.Equal("/a/b/c.txt", Path.Join("/a/b/", "c.txt"));
        Assert.Equal("c.txt", Path.Join("", "c.txt"));
        Assert.Equal("/absolute", Path.Join("/a/b", "/absolute"));

        // The forward slash on every platform, not the framework's platform separator: these
        // paths are stored and compared.
        Assert.Equal(@"a\b/c", Path.Join(@"a\b", "c"));
        Assert.Equal(@"C:\x", Path.Join("/a/b", @"C:\x"));
    }

    /// The span form and the string form are one rule written twice, so every case goes through
    /// both and they have to agree. TryJoin also has to say no rather than write past the end.
    [Fact]
    public void JoinFillsACallersSpanAndAgreesWithTheStringForm()
    {
        (string A, string B)[] cases =
        [
            ("/a/b", "c.txt"),
            ("/a/b/", "c.txt"),
            ("", "c.txt"),
            ("/a/b", "/absolute"),
            (@"a\b", "c"),
            ("/a/b", @"C:\x"),
            ("", ""),
            ("a", ""),
        ];

        Span<char> destination = stackalloc char[64];
        foreach ((string a, string b) in cases)
        {
            string expected = Path.Join(a, b);
            Assert.True(Path.TryJoin(a, b, destination, out int written), $"'{a}' + '{b}'");
            Assert.Equal(expected, destination[..written].ToString());

            // One char short of the answer, which must be refused rather than truncated.
            if (expected.Length > 0)
            {
                Assert.False(
                    Path.TryJoin(a, b, destination[..(expected.Length - 1)], out _),
                    $"'{a}' + '{b}' into too small a span");
            }
        }
    }

    /// A name or a path read from a file stays inside the folder it is joined to.
    [Fact]
    public void ANameOrAPathReadFromAFileStaysInsideItsFolder()
    {
        Assert.True(Path.IsPlainComponent("web-release"));
        Assert.True(Path.IsPlainComponent("Rock.2"));
        Assert.False(Path.IsPlainComponent(""));
        Assert.False(Path.IsPlainComponent("."));
        Assert.False(Path.IsPlainComponent(".."));
        Assert.False(Path.IsPlainComponent("a/b"));
        Assert.False(Path.IsPlainComponent(@"a\b"));
        Assert.False(Path.IsPlainComponent("C:"));

        Assert.True(Path.StaysInside("textures/shared/x.dds"));
        Assert.True(Path.StaysInside("./x.bin"));
        Assert.False(Path.StaysInside(""));
        Assert.False(Path.StaysInside("/home/u/.bashrc"));
        Assert.False(Path.StaysInside(@"\\server\share\x"));
        Assert.False(Path.StaysInside("C:/x"));
        Assert.False(Path.StaysInside("C:x"));
        Assert.False(Path.StaysInside("a/../../x"));
        Assert.False(Path.StaysInside("a//x"));
        Assert.False(Path.StaysInside("http://x/y"));
    }

    /// The parent of "/file" was empty (a relative nothing) and of "C:\file" "C:" (that drive's
    /// current folder).
    [Fact]
    public void TheParentOfAFileAtARootIsTheRootItsSeparatorKept()
    {
        Assert.True(Path.Parent("/file").SequenceEqual("/"));
        Assert.True(Path.Parent(@"C:\file").SequenceEqual(@"C:\"));
        Assert.True(Path.Parent("C:/file").SequenceEqual("C:/"));
        Assert.True(Path.Parent("/").IsEmpty);
        Assert.True(Path.Parent("/a/b").SequenceEqual("/a"));
    }

    [Fact]
    public void PathsNormalisedByTheirTextAndAFolderContainmentCheck()
    {
        Assert.Equal("/a/b/d", Path.NormalizeLexically("/a/./b//c/../d"));
        Assert.Equal("/x", Path.NormalizeLexically("/a/../../x")); // above the root: dropped
        Assert.Equal("../x", Path.NormalizeLexically("a/../../x"));
        Assert.Equal("a/b", Path.NormalizeLexically(@"a\b"));
        Assert.Equal("/", Path.NormalizeLexically("/"));
        Assert.Equal(".", Path.NormalizeLexically("a/.."));

        Assert.True(Path.IsInside("/proj/Sources/a.png", "/proj"));
        Assert.True(Path.IsInside("/proj", "/proj/"));
        Assert.False(Path.IsInside("/project2/a", "/proj")); // a prefix, not a folder
        Assert.False(Path.IsInside("/proj/../etc/passwd", "/proj"));
        Assert.True(Path.IsInside("/anything", "/"));
    }

    /// Normalising reads a drive prefix on every platform, as IsAbsolute does. The Beef did it
    /// under a Windows conditional, which made "C:/../x" mean one thing there and another on
    /// Linux; a logical path has to mean one thing everywhere, and one behaviour is one thing to
    /// test.
    [Fact]
    public void NormalisingKeepsADrivePrefixOnEveryPlatform()
    {
        Assert.Equal("C:/x", Path.NormalizeLexically("C:/../x"));
        Assert.Equal("C:/a/b", Path.NormalizeLexically(@"C:\a\.\b"));
        Assert.Equal("C:a", Path.NormalizeLexically("C:a/b/.."));
        Assert.Equal("C:", Path.NormalizeLexically("C:a/.."));

        // A UNC root keeps both of its leading separators, and a ".." cannot climb out of it.
        Assert.Equal("//server/share", Path.NormalizeLexically(@"\\server\share"));
        Assert.Equal("//server/x", Path.NormalizeLexically(@"\\server\share\..\x"));
    }

    /// The span form and the string form of normalising are the same rule, and a destination too
    /// small is refused rather than filled part way.
    [Fact]
    public void NormalisingFillsACallersSpanAndAgreesWithTheStringForm()
    {
        string[] cases =
        [
            "/a/./b//c/../d", "/a/../../x", "a/../../x", @"a\b", "/", "a/..", "",
            "C:/../x", @"\\server\share\..\x", "../..", "a/b/c",
        ];

        Span<char> destination = stackalloc char[64];
        foreach (string path in cases)
        {
            string expected = Path.NormalizeLexically(path);
            Assert.True(Path.TryNormalizeLexically(path, destination, out int written), path);
            Assert.Equal(expected, destination[..written].ToString());

            Assert.False(
                Path.TryNormalizeLexically(path, destination[..(expected.Length - 1)], out _),
                $"'{path}' into too small a span");
        }
    }
}
