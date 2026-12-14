using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using Path = Diligent.Core.IO.Path;

namespace Diligent.VFS.Tests;

/// The native backend: every capability it claims, the write notifications, and the mapped
/// top-level folder.
public class NativeFileSystemTests
{
    private const string Scratch = "scratch_vfs_native";

    private static void FreshScratch()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
    }

    private static void Write(string path, string text) =>
        Assert.True(WriteFile(Path.Join(Scratch, path), Encoding.UTF8.GetBytes(text)).IsOk);

    [Fact]
    public void ReadsThroughALogicalPath()
    {
        FreshScratch();
        Write("hello.txt", "hello vfs");

        NativeFileSystem fs = new NativeFileSystem(Scratch);
        Assert.True(fs.Exists("hello.txt"));
        Assert.False(fs.Exists("missing.txt"));

        // Scoped, so the file is CLOSED before the directory is removed. Windows refuses to
        // remove a directory holding an open file where POSIX simply unlinks it.
        {
            IStream? stream = fs.Open("hello.txt", FileMode.Read);
            Assert.NotNull(stream);

            Span<byte> buffer = stackalloc byte[9];
            Assert.Equal(9, stream.Read(buffer));
            Assert.Equal("hello vfs", Encoding.UTF8.GetString(buffer));

            (stream as IDisposable)?.Dispose();
        }

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// Opening something that is not there answers null rather than a stream that fails on first
    /// use, so a caller checks once.
    [Fact]
    public void OpeningAMissingFileAnswersNull()
    {
        FreshScratch();

        NativeFileSystem fs = new NativeFileSystem(Scratch);
        Assert.Null(fs.Open("nope.txt", FileMode.Read));

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// A capability is asked for with a type test, so a backend that implements one is found and
    /// one that does not is not.
    [Fact]
    public void CapabilitiesAreOrdinaryInterfaces()
    {
        FreshScratch();

        IFileSystem asFileSystem = new NativeFileSystem(Scratch);
        Assert.True(asFileSystem is IEnumerableFileSystem);
        Assert.True(asFileSystem is IWritableFileSystem);
        Assert.True(asFileSystem is IStatFileSystem);
        Assert.True(asFileSystem is IWatchableFileSystem);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    [Fact]
    public void WritableAndEnumerableRoundTrip()
    {
        FreshScratch();
        NativeFileSystem fs = new NativeFileSystem(Scratch);

        // Parent directories are made on the way, so a nested save needs no setup.
        Assert.True(fs.Save("nested/deep/file.bin", [1, 2, 3]).IsOk);
        Assert.True(fs.Exists("nested/deep/file.bin"));

        List<DirEntry> entries = [];
        Assert.True(fs.Enumerate("nested/deep", entries).IsOk);
        Assert.Single(entries);
        Assert.Equal("file.bin", entries[0].Name);
        Assert.False(entries[0].IsDirectory);

        // An empty folder means the mount root.
        List<DirEntry> atRoot = [];
        Assert.True(fs.Enumerate("", atRoot).IsOk);
        Assert.Single(atRoot);
        Assert.Equal("nested", atRoot[0].Name);
        Assert.True(atRoot[0].IsDirectory);

        Assert.True(fs.Delete("nested/deep/file.bin").IsOk);
        Assert.False(fs.Exists("nested/deep/file.bin"));
        Assert.Equal(ErrorCode.NotFound, fs.Delete("nested/deep/file.bin").Error);

        Assert.Equal(ErrorCode.NotFound, fs.Enumerate("no/such/folder", []).Error);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// Writing a file makes its parents implicitly, so this exists for the one case that does
    /// not: a directory that has to survive while it is still empty.
    [Fact]
    public void CreateDirectoryPersistsAnEmptyDirectory()
    {
        FreshScratch();
        NativeFileSystem fs = new NativeFileSystem(Scratch);

        Assert.True(fs.CreateDirectory("groups/empty").IsOk);
        Assert.True(fs.Exists("groups/empty"));

        List<DirEntry> entries = [];
        Assert.True(fs.Enumerate("groups", entries).IsOk);
        Assert.Single(entries);
        Assert.Equal("empty", entries[0].Name);
        Assert.True(entries[0].IsDirectory);

        // Idempotent, so a rescan does not have to check first.
        Assert.True(fs.CreateDirectory("groups/empty").IsOk);

        Assert.True(fs.DeleteDirectory("groups/empty").IsOk);
        Assert.False(fs.Exists("groups/empty"));

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    [Fact]
    public void MoveRenamesWithinTheMount()
    {
        FreshScratch();
        NativeFileSystem fs = new NativeFileSystem(Scratch);

        Assert.True(fs.Save("a.bin", [9, 9]).IsOk);
        Assert.True(fs.Move("a.bin", "moved/b.bin").IsOk);

        Assert.False(fs.Exists("a.bin"));
        Assert.True(fs.Exists("moved/b.bin")); // the destination's parents were made
        Assert.Equal(ErrorCode.NotFound, fs.Move("a.bin", "c.bin").Error);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    [Fact]
    public void StatReportsSizeAndTime()
    {
        FreshScratch();
        NativeFileSystem fs = new NativeFileSystem(Scratch);

        Assert.True(fs.Save("stat.bin", [0, 0, 0, 0, 0]).IsOk);

        Assert.True(fs.Stat("stat.bin", out FileStatInfo info));
        Assert.Equal(5, info.Size);
        Assert.True(info.ModifiedTicks > 0);

        // A directory is not a regular file, and neither is something absent.
        Assert.False(fs.Stat("", out info));
        Assert.False(fs.Stat("missing.bin", out info));

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// Each write through the mount names the path it touched, after the fact: what lets a
    /// watcher of the folder tell its own process's writes from someone else's.
    [Fact]
    public void EveryWriteNamesThePathItTouched()
    {
        FreshScratch();
        NativeFileSystem fs = new NativeFileSystem(Scratch);

        List<string> heard = [];
        int sizeWhenHeard = -1;
        fs.OnWritten = path =>
        {
            heard.Add(path);

            // Told once the file is as it stays: a stat then sees the whole of it.
            if (path == "a/one.txt" && fs.Stat(path, out FileStatInfo info))
            {
                sizeWhenHeard = (int)info.Size;
            }
        };

        Assert.True(fs.Save("a/one.txt", [1, 2, 3]).IsOk);
        Assert.Equal(3, sizeWhenHeard);
        Assert.True(fs.Move("a/one.txt", "b/two.txt").IsOk);
        Assert.True(fs.Delete("b/two.txt").IsOk);
        Assert.True(fs.CreateDirectory("c").IsOk);
        Assert.True(fs.DeleteDirectory("c").IsOk);

        string[] expected = ["a/one.txt", "a/one.txt", "b/two.txt", "b/two.txt", "c", "c"];
        Assert.Equal(expected, heard);

        // A delete of nothing touches nothing, and says nothing.
        Assert.Equal(ErrorCode.NotFound, fs.Delete("nope.txt").Error);
        Assert.Equal(expected.Length, heard.Count);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// A save replaces the file whole, so a reader that had it open keeps the bytes it opened. A
    /// save truncating in place would leave that reader the new bytes, or nothing at all (a crash
    /// between the truncate and the write leaves the file empty).
    [Fact]
    public void ASaveReplacesTheFileWholeAndAnOpenReaderKeepsTheOldBytes()
    {
        FreshScratch();
        NativeFileSystem fs = new NativeFileSystem(Scratch);

        Assert.True(fs.Save("a.bin", [1, 2, 3, 4]).IsOk);

        {
            IStream? reader = fs.Open("a.bin", FileMode.Read);
            Assert.NotNull(reader);

            Assert.True(fs.Save("a.bin", [9]).IsOk);

            Span<byte> held = stackalloc byte[4];
            Assert.Equal(4, reader.Read(held));
            Assert.Equal(4, held[3]);

            (reader as IDisposable)?.Dispose();
        }

        List<byte> now = [];
        Assert.True(ReadFile(Path.Join(Scratch, "a.bin"), now).IsOk);
        Assert.Single(now);
        Assert.Equal(9, now[0]);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// A mapped top-level folder: a project's Code/ read through its Sources/ mount. A path
    /// starting with the name resolves under the other folder; listing the root shows the mapped
    /// folder in place of a folder of the same name under the root; a watch sweeps into it.
    [Fact]
    public void AMappedTopLevelFolderIsReadFromAnotherFolderOnDisk()
    {
        const string Root = "scratch_vfs_map";
        _ = RemoveDirectoryRecursive(Root);
        Assert.True(CreateDirectory(Root));

        string sources = Path.Join(Root, "Sources");
        string code = Path.Join(Root, "Code");

        NativeFileSystem disk = new NativeFileSystem(".");
        Assert.True(disk.Save("scratch_vfs_map/Sources/Models/a.bin", [1]).IsOk);
        Assert.True(disk.Save("scratch_vfs_map/Code/Weapon.cs", [2, 3]).IsOk);
        Assert.True(disk.Save("scratch_vfs_map/Sources/Code/Old.cs", [9]).IsOk);

        NativeFileSystem project = new NativeFileSystem(sources);
        project.Link("Code", code);

        Assert.True(project.Exists("Models/a.bin"));
        Assert.True(project.Exists("Code/Weapon.cs"));

        // The folder of that name under Sources/ is hidden.
        Assert.False(project.Exists("Code/Old.cs"));

        Assert.Equal(Path.Join(code, "Weapon.cs"), project.FullPath("Code/Weapon.cs"));
        Assert.Equal(code, project.FullPath("Code"));

        // A longer name is not it.
        Assert.Equal(Path.Join(sources, "Codex/x.cs"), project.FullPath("Codex/x.cs"));

        // Writes land in the mapped folder.
        Assert.True(project.Save("Code/Enemies/Enemy.cs", [2, 3]).IsOk);
        Assert.True(disk.Exists("scratch_vfs_map/Code/Enemies/Enemy.cs"));

        // The root lists Code once, and it is the mapped one.
        {
            List<DirEntry> top = [];
            Assert.True(project.Enumerate("", top).IsOk);

            int codes = 0;
            foreach (DirEntry entry in top)
            {
                if (entry.Name == "Code")
                {
                    codes++;
                }
            }

            Assert.Equal(1, codes);

            List<DirEntry> inCode = [];
            Assert.True(project.Enumerate("Code", inCode).IsOk);

            bool hasWeapon = false;
            bool hasOld = false;
            foreach (DirEntry entry in inCode)
            {
                hasWeapon = hasWeapon || entry.Name == "Weapon.cs";
                hasOld = hasOld || entry.Name == "Old.cs";
            }

            Assert.True(hasWeapon);
            Assert.False(hasOld);
        }

        // A watch of the root sees a file added under the mapped folder.
        IChangeSource changes = project.ChangeSource;
        changes.Track("");
        Assert.True(disk.Save("scratch_vfs_map/Code/New.cs", [2, 3]).IsOk);

        List<string> changed = [];
        _ = changes.Poll(changed);
        Assert.Contains("Code/New.cs", changed);

        Assert.True(RemoveDirectoryRecursive(Root));
    }

    /// <paramref name="files"/> written with one byte each under <paramref name="root"/>.
    private static void WriteLinkTree(string root, params string[] files)
    {
        NativeFileSystem disk = new NativeFileSystem(root);
        foreach (string file in files)
        {
            Assert.True(disk.Save(file, [1]).IsOk);
        }
    }

    /// A plugin's content is linked into a project's sources at Plugins/&lt;id&gt;: the mount
    /// reads, lists, writes and renames through the link as through its own folders, shows
    /// Plugins though nothing is on disk for it, and forgets the link's files when it is taken
    /// away.
    [Fact]
    public void ALinkAtANestedPathIsReadListedWrittenAndRenamedThroughAndLeavesWithUnlink()
    {
        const string Root = "scratch_vfs_link";
        _ = RemoveDirectoryRecursive(Root);
        WriteLinkTree("scratch_vfs_link/Sources", "Models/a.bin");
        WriteLinkTree("scratch_vfs_link/Lamp/Content", "Shades/red.xasset");

        NativeFileSystem sources = new NativeFileSystem("scratch_vfs_link/Sources");
        sources.Link("Plugins/lamp", "scratch_vfs_link/Lamp/Content");
        Assert.True(sources.Exists("Plugins"));
        Assert.True(sources.Exists("Plugins/lamp"));
        Assert.True(sources.Exists("Plugins/lamp/Shades/red.xasset"));
        {
            IStream? stream = sources.Open("Plugins/lamp/Shades/red.xasset", FileMode.Read);
            Assert.NotNull(stream);
            (stream as IDisposable)?.Dispose();
        }

        {
            List<DirEntry> top = [];
            Assert.True(sources.Enumerate("", top).IsOk);
            int plugins = 0;
            foreach (DirEntry entry in top)
            {
                plugins += (entry.Name == "Plugins" && entry.IsDirectory) ? 1 : 0;
            }

            Assert.Equal(1, plugins);

            // Nothing is on disk for Plugins itself.
            List<DirEntry> links = [];
            Assert.True(sources.Enumerate("Plugins", links).IsOk);
            Assert.Single(links);
            Assert.Equal("lamp", links[0].Name);
        }

        // Writes and a rename land in the linked folder.
        Assert.True(sources.Save("Plugins/lamp/Shades/blue.xasset", [2, 2]).IsOk);
        Assert.True(FileExists("scratch_vfs_link/Lamp/Content/Shades/blue.xasset"));
        Assert.True(sources.Move("Plugins/lamp/Shades/blue.xasset",
            "Plugins/lamp/Shades/green.xasset").IsOk);
        Assert.True(FileExists("scratch_vfs_link/Lamp/Content/Shades/green.xasset"));
        Assert.False(FileExists("scratch_vfs_link/Sources/Plugins/lamp/Shades/green.xasset"));

        // The link's own folder and the one above it are the link's, not the mount's.
        Assert.Equal(ErrorCode.NotSupported, sources.DeleteDirectory("Plugins/lamp").Error);
        Assert.Equal(ErrorCode.NotSupported, sources.Move("Plugins", "Other").Error);
        Assert.True(sources.CreateDirectory("Plugins").IsOk); // there already: nothing to make

        // A watch of the root sees a file added through the link.
        IChangeSource changes = sources.ChangeSource;
        changes.Track("");
        WriteLinkTree("scratch_vfs_link/Lamp/Content", "Shades/new.xasset");
        List<string> changed = [];
        _ = changes.Poll(changed);
        Assert.Contains("Plugins/lamp/Shades/new.xasset", changed);

        Assert.True(sources.Unlink("Plugins/lamp"));
        Assert.False(sources.Unlink("Plugins/lamp"));
        Assert.False(sources.Exists("Plugins/lamp/Shades/red.xasset"));
        Assert.False(sources.Exists("Plugins"));

        // The files stay where they are.
        Assert.True(FileExists("scratch_vfs_link/Lamp/Content/Shades/red.xasset"));

        Assert.True(RemoveDirectoryRecursive(Root));
    }

    [Fact]
    public void AReadOnlyLinkRefusesEveryWriteThroughItAndReadsAsAnyOther()
    {
        const string Root = "scratch_vfs_readonly";
        _ = RemoveDirectoryRecursive(Root);
        WriteLinkTree("scratch_vfs_readonly/Sources", "Models/a.bin");
        WriteLinkTree("scratch_vfs_readonly/Lamp", "red.xasset");

        NativeFileSystem sources = new NativeFileSystem("scratch_vfs_readonly/Sources");
        sources.Link("Plugins/lamp", "scratch_vfs_readonly/Lamp", true);
        Assert.True(sources.IsReadOnly("Plugins/lamp/red.xasset"));
        Assert.False(sources.IsReadOnly("Models/a.bin"));
        {
            IStream? stream = sources.Open("Plugins/lamp/red.xasset", FileMode.Read);
            Assert.NotNull(stream);
            (stream as IDisposable)?.Dispose();
        }

        Assert.Equal(ErrorCode.ReadOnly, sources.Save("Plugins/lamp/red.xasset", [2, 2]).Error);
        Assert.Equal(ErrorCode.ReadOnly, sources.Save("Plugins/lamp/blue.xasset", [2, 2]).Error);
        Assert.Equal(ErrorCode.ReadOnly, sources.Delete("Plugins/lamp/red.xasset").Error);
        Assert.Equal(ErrorCode.ReadOnly,
            sources.Move("Plugins/lamp/red.xasset", "Models/red.xasset").Error);
        Assert.Equal(ErrorCode.ReadOnly,
            sources.Move("Models/a.bin", "Plugins/lamp/a.bin").Error);
        Assert.Equal(ErrorCode.ReadOnly, sources.CreateDirectory("Plugins/lamp/More").Error);
        Assert.False(FileExists("scratch_vfs_readonly/Lamp/blue.xasset"));
        Assert.True(FileExists("scratch_vfs_readonly/Lamp/red.xasset"));
        Assert.True(FileExists("scratch_vfs_readonly/Sources/Models/a.bin"));

        // The rest of the mount writes as before.
        Assert.True(sources.Save("Models/b.bin", [2, 2]).IsOk);

        Assert.True(RemoveDirectoryRecursive(Root));
    }
}
