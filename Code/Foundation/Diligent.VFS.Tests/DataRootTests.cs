using System;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.VFS.DataRoot;
using Path = Diligent.Core.IO.Path;

namespace Diligent.VFS.Tests;

/// Finding the data root: the walk, the marker, the override and the log that says what failed.
public class DataRootTests
{
    private const string Scratch = "scratch_vfs_dataroot";

    [Fact]
    public void DiscoveryFindsTheMarkedDirectory()
    {
        _ = RemoveDirectoryRecursive(Scratch);

        // <scratch>/Bin/App is the "executable" directory; the root is <scratch>/Data.
        string binDir = Path.Join(Scratch, "Bin/App");
        Assert.True(CreateDirectory(Path.Join(Scratch, "Bin")));
        Assert.True(CreateDirectory(binDir));

        string dataDir = Path.Join(Scratch, "Data");
        Assert.True(CreateDirectory(dataDir));

        // A Data directory without the marker is not a root.
        Assert.Equal(string.Empty, FindDataRootFrom(binDir));

        // The marker is what makes it one.
        Assert.True(WriteFile(Path.Join(dataDir, DataRootMarker), ReadOnlySpan<byte>.Empty).IsOk);
        Assert.True(IsDataRoot(dataDir));

        string found = FindDataRootFrom(binDir);
        Assert.NotEqual(string.Empty, found); // walked up from the executable directory
        Assert.EndsWith("Data", found, StringComparison.Ordinal);
        Assert.True(IsDataRoot(found));

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// The first iteration covers "&lt;start&gt;/Data", which is the relocated distribution where
    /// Data sits beside the executable rather than above it.
    [Fact]
    public void DataBesideTheExecutableIsFound()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        string dataDir = Path.Join(Scratch, "Data");
        Assert.True(CreateDirectory(dataDir));
        Assert.True(WriteFile(Path.Join(dataDir, DataRootMarker), ReadOnlySpan<byte>.Empty).IsOk);

        string found = FindDataRootFrom(Scratch);
        Assert.NotEqual(string.Empty, found);
        Assert.True(IsDataRoot(found));

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// A miss is empty rather than a guess. The caller decides what to do about it, and
    /// FindDataRoot says so in the log rather than leaving unexplained missing assets.
    [Fact]
    public void AMissIsEmpty()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        Assert.Equal(string.Empty, FindDataRootFrom(Scratch));
        Assert.False(IsDataRoot(Scratch));
        Assert.False(IsDataRoot("no_such_directory_anywhere"));

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// An empty root gives the relative path back unchanged, so a caller can pass FindDataRoot
    /// straight through and keep a fallback for the empty case.
    [Fact]
    public void DataPathJoinsOrPassesThrough()
    {
        Assert.Equal("/opt/game/Data/Assets/a.png", DataPath("/opt/game/Data", "Assets/a.png"));
        Assert.Equal("Assets/a.png", DataPath("", "Assets/a.png"));
    }

    /// Mounting the discovered root is the whole point, and it is two lines.
    [Fact]
    public void TheRootMountsAsAScheme()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        string dataDir = Path.Join(Scratch, "Data");
        Assert.True(CreateDirectory(dataDir));
        Assert.True(WriteFile(Path.Join(dataDir, DataRootMarker), ReadOnlySpan<byte>.Empty).IsOk);
        Assert.True(WriteFile(Path.Join(dataDir, "asset.txt"), "payload"u8).IsOk);

        string root = FindDataRootFrom(Scratch);
        Assert.NotEqual(string.Empty, root);

        NativeFileSystem dataFs = new NativeFileSystem(root);
        VirtualFileSystem vfs = new VirtualFileSystem();
        vfs.Mount("data", dataFs);

        Assert.True(vfs.Exists("data://asset.txt"));

        Diligent.Core.IO.IStream? stream = vfs.Open("data://asset.txt",
            Diligent.Core.IO.FileMode.Read);
        Assert.NotNull(stream);
        (stream as IDisposable)?.Dispose();

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// A valid override wins verbatim, and one without the marker is REFUSED rather than silently
    /// used: a mistyped path that becomes the root fails later and further away, on the first
    /// asset that is not where it should be.
    [Fact]
    public void AnOverrideIsValidatedBeforeItIsBelieved()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        string dataDir = Path.Join(Scratch, "Data");
        Assert.True(CreateDirectory(dataDir));
        Assert.True(WriteFile(Path.Join(dataDir, DataRootMarker), ReadOnlySpan<byte>.Empty).IsOk);

        Assert.Equal(dataDir, ResolveDataRoot(dataDir));
        Assert.Equal(string.Empty, ResolveDataRoot(Scratch)); // no marker inside it
        Assert.Equal(string.Empty, ResolveDataRoot("no_such_directory_anywhere"));

        // No override falls through to the walk, which from a test binary under the build output
        // finds the repository's own Data.
        string discovered = ResolveDataRoot(string.Empty);
        Assert.NotEqual(string.Empty, discovered);
        Assert.True(IsDataRoot(discovered));
        Assert.Equal(FindDataRoot(), discovered);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// Both spellings of the flag, a missing one, and one left dangling with no value.
    [Fact]
    public void TheOverrideIsReadFromEitherSpelling()
    {
        Assert.Equal("some/Data", DataRootFromArguments(["--data-root", "some/Data"]));
        Assert.Equal("other/Data", DataRootFromArguments(["--vk", "--data-root=other/Data"]));
        Assert.Equal(string.Empty, DataRootFromArguments(["--vk"]));

        // Dangling, so there is nothing to take.
        Assert.Equal(string.Empty, DataRootFromArguments(["--data-root"]));
        Assert.Equal(string.Empty, DataRootFromArguments([]));
    }
}
