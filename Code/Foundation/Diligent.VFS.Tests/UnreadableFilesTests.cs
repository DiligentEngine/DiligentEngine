using Diligent.Core;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.VFS.Tests;

/// Setting a file aside: the Beef shipped this untested, and it is the one thing standing between
/// a file that could not be read and whatever would otherwise be written over it.
public class UnreadableFilesTests
{
    private const string Scratch = "scratch_vfs_unreadable";

    [Fact]
    public void TheFirstFreeNameIsUsed()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        NativeFileSystem fs = new NativeFileSystem(Scratch);

        Assert.True(fs.Save("broken.asset", [1]).IsOk);
        Assert.True(UnreadableFiles.SetAside(fs, "broken.asset", out string aside).IsOk);
        Assert.Equal("broken.asset.unreadable", aside);
        Assert.False(fs.Exists("broken.asset"));
        Assert.True(fs.Exists(aside));

        // The next one steps past the name that is taken rather than writing over it.
        Assert.True(fs.Save("broken.asset", [2]).IsOk);
        Assert.True(UnreadableFiles.SetAside(fs, "broken.asset", out aside).IsOk);
        Assert.Equal("broken.asset.unreadable-2", aside);

        Assert.True(fs.Save("broken.asset", [3]).IsOk);
        Assert.True(UnreadableFiles.SetAside(fs, "broken.asset", out aside).IsOk);
        Assert.Equal("broken.asset.unreadable-3", aside);

        // All three are still there, each with its own bytes.
        Assert.True(fs.Exists("broken.asset.unreadable"));
        Assert.True(fs.Exists("broken.asset.unreadable-2"));
        Assert.True(fs.Exists("broken.asset.unreadable-3"));

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// A mount that cannot write cannot set anything aside, and says so: then nothing may be
    /// written over the file either.
    [Fact]
    public void AReadOnlyMountRefuses()
    {
        ReadOnlyFileSystem fs = new ReadOnlyFileSystem();
        Assert.Equal(ErrorCode.NotSupported,
            UnreadableFiles.SetAside(fs, "a.asset", out string aside).Error);
        Assert.Equal(string.Empty, aside);
    }

    /// A failed move leaves the destination unreported, so a caller cannot mistake it for a file
    /// that is now safely out of the way.
    [Fact]
    public void AFailedMoveReportsNoDestination()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        NativeFileSystem fs = new NativeFileSystem(Scratch);

        // Nothing there to move.
        Assert.True(UnreadableFiles.SetAside(fs, "absent.asset", out string aside).IsError);
        Assert.Equal(string.Empty, aside);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// Reads, and nothing else: the capability interfaces are what a backend opts into, so this
    /// is all it takes to be one that cannot write.
    private sealed class ReadOnlyFileSystem : IFileSystem
    {
        public Diligent.Core.IO.IStream? Open(string path, Diligent.Core.IO.FileMode mode) => null;

        public bool Exists(string path) => false;
    }
}
