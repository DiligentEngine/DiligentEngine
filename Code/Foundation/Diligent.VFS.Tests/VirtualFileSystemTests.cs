using System;
using System.Text;
using Diligent.Core.IO;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using Path = Diligent.Core.IO.Path;

namespace Diligent.VFS.Tests;

/// The mount table: what a scheme routes to, what a schemeless path does, and what the router
/// deliberately does not claim to be.
public class VirtualFileSystemTests
{
    private const string RootA = "scratch_vfs_a";
    private const string RootB = "scratch_vfs_b";

    private static void Seed(string root, string name, string text)
    {
        _ = RemoveDirectoryRecursive(root);
        Assert.True(CreateDirectory(root));
        Assert.True(WriteFile(Path.Join(root, name), Encoding.UTF8.GetBytes(text)).IsOk);
    }

    private static string ReadAll(IStream stream)
    {
        Span<byte> buffer = stackalloc byte[64];
        int read = stream.Read(buffer);
        return Encoding.UTF8.GetString(buffer[..read]);
    }

    [Fact]
    public void SchemesRouteToTheirMounts()
    {
        Seed(RootA, "file.txt", "from A");
        Seed(RootB, "file.txt", "from B");

        NativeFileSystem fsA = new NativeFileSystem(RootA);
        NativeFileSystem fsB = new NativeFileSystem(RootB);
        VirtualFileSystem vfs = new VirtualFileSystem();
        vfs.Mount("a", fsA);
        vfs.Mount("b", fsB);

        Assert.True(vfs.Exists("a://file.txt"));
        Assert.True(vfs.Exists("b://file.txt"));
        Assert.False(vfs.Exists("a://missing.txt"));

        {
            IStream? stream = vfs.Open("a://file.txt", FileMode.Read);
            Assert.NotNull(stream);
            Assert.Equal("from A", ReadAll(stream));
            (stream as IDisposable)?.Dispose();
        }

        {
            // The same locator resolves per scheme.
            IStream? stream = vfs.Open("b://file.txt", FileMode.Read);
            Assert.NotNull(stream);
            Assert.Equal("from B", ReadAll(stream));
            (stream as IDisposable)?.Dispose();
        }

        Assert.True(RemoveDirectoryRecursive(RootA));
        Assert.True(RemoveDirectoryRecursive(RootB));
    }

    /// A path with no scheme names no mount. Guessing one would route it somewhere arbitrary, so
    /// it is refused at the call that made it.
    [Fact]
    public void SchemelessPathsAreRefused()
    {
        Seed(RootA, "file.txt", "x");

        NativeFileSystem fsA = new NativeFileSystem(RootA);
        VirtualFileSystem vfs = new VirtualFileSystem();
        vfs.Mount("a", fsA);

        Assert.False(vfs.Exists("file.txt"));
        Assert.Null(vfs.Open("file.txt", FileMode.Read));
        Assert.False(vfs.Exists("a:/file.txt")); // one slash is not the separator
        Assert.False(vfs.Exists("nosuchscheme://file.txt"));

        Assert.True(RemoveDirectoryRecursive(RootA));
    }

    [Fact]
    public void SchemeSplitting()
    {
        Assert.True(VirtualFileSystem.SplitScheme("data://Assets/a.png", out string scheme,
            out string locator));
        Assert.Equal("data", scheme);
        Assert.Equal("Assets/a.png", locator);

        // An empty locator is legitimate: it names the mount root.
        Assert.True(VirtualFileSystem.SplitScheme("data://", out scheme, out locator));
        Assert.Equal("data", scheme);
        Assert.Equal(string.Empty, locator);

        Assert.False(VirtualFileSystem.SplitScheme("no-scheme/here", out scheme, out locator));
        Assert.False(VirtualFileSystem.SplitScheme("", out scheme, out locator));

        // The FIRST separator splits, so a locator may contain one itself.
        Assert.True(VirtualFileSystem.SplitScheme("a://b://c", out scheme, out locator));
        Assert.Equal("a", scheme);
        Assert.Equal("b://c", locator);
    }

    /// The router advertises no capabilities of its own: a caller resolves the mount and asks
    /// that. A router that claimed to be writable would have to guess which mount a write meant.
    [Fact]
    public void TheRouterAdvertisesNoCapabilities()
    {
        VirtualFileSystem vfs = new VirtualFileSystem();
        IFileSystem asFileSystem = vfs;
        Assert.False(asFileSystem is IWritableFileSystem);
        Assert.False(asFileSystem is IEnumerableFileSystem);
        Assert.False(asFileSystem is IStatFileSystem);
    }

    [Fact]
    public void MountsResolveAndReplace()
    {
        Seed(RootA, "file.txt", "from A");
        Seed(RootB, "file.txt", "from B");

        NativeFileSystem fsA = new NativeFileSystem(RootA);
        NativeFileSystem fsB = new NativeFileSystem(RootB);
        VirtualFileSystem vfs = new VirtualFileSystem();

        Assert.Null(vfs.GetMount("data"));
        vfs.Mount("data", fsA);
        Assert.Same(fsA, vfs.GetMount("data"));
        Assert.Equal(1, vfs.MountCount);

        // Mounting the same scheme swaps the backend rather than shadowing it.
        vfs.Mount("data", fsB);
        Assert.Same(fsB, vfs.GetMount("data"));
        Assert.Equal(1, vfs.MountCount);

        IStream? stream = vfs.Open("data://file.txt", FileMode.Read);
        Assert.NotNull(stream);
        Assert.Equal("from B", ReadAll(stream));
        (stream as IDisposable)?.Dispose();

        Assert.True(vfs.Unmount("data"));
        Assert.Equal(0, vfs.MountCount);
        Assert.False(vfs.Exists("data://file.txt"));
        Assert.False(vfs.Unmount("data"));

        Assert.True(RemoveDirectoryRecursive(RootA));
        Assert.True(RemoveDirectoryRecursive(RootB));
    }

    /// A mount is reached through the router but is still the same object, so its capabilities
    /// are the ones it actually has.
    [Fact]
    public void AResolvedMountKeepsItsCapabilities()
    {
        Seed(RootA, "file.txt", "x");

        NativeFileSystem fsA = new NativeFileSystem(RootA);
        VirtualFileSystem vfs = new VirtualFileSystem();
        vfs.Mount("a", fsA);

        IFileSystem? resolved = vfs.GetMount("a");
        Assert.NotNull(resolved);

        IWritableFileSystem? writable = resolved as IWritableFileSystem;
        Assert.NotNull(writable);

        Assert.True(writable.Save("written.bin", [7]).IsOk);
        Assert.True(vfs.Exists("a://written.bin"));

        Assert.True(RemoveDirectoryRecursive(RootA));
    }
}
