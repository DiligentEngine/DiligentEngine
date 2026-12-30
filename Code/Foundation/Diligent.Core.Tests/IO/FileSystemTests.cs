using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Xunit;
using FileMode = Diligent.Core.IO.FileMode;
using FileStream = Diligent.Core.IO.FileStream;
using Path = Diligent.Core.IO.Path;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Core.Tests;

public class FileSystemTests
{
    private const string Scratch = "scratch_filesystem";

    [Fact]
    public void ReadFileWriteFileRoundTrip()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        string path = Path.Join(Scratch, "payload.bin");

        ReadOnlySpan<byte> payload = [1, 2, 3, 4, 5];
        Assert.True(WriteFile(path, payload).IsOk);
        Assert.True(FileExists(path));

        List<byte> readBack = [];
        Assert.True(ReadFile(path, readBack).IsOk);
        Assert.Equal(5, readBack.Count);
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal(payload[i], readBack[i]);
        }

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// An empty file is a file, not a failure, and reading one empties the output rather than
    /// leaving it alone.
    [Fact]
    public void AnEmptyFileRoundTrips()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        string path = Path.Join(Scratch, "empty.bin");

        Assert.True(WriteFile(path, ReadOnlySpan<byte>.Empty).IsOk);
        Assert.True(FileExists(path));

        List<byte> readBack = [0xFF];
        Assert.True(ReadFile(path, readBack).IsOk);
        Assert.Empty(readBack);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    [Fact]
    public void ReadingAMissingFileReportsNotFound()
    {
        List<byte> readBack = [0xFF];
        Result result = ReadFile("no_such_file_anywhere.bin", readBack);

        Assert.True(result.TryGetError(out ErrorCode code), "reading a missing file must fail");
        Assert.Equal(ErrorCode.NotFound, code);
        Assert.Empty(readBack);
    }

    [Fact]
    public void WritingToAMissingDirectoryFails()
    {
        Assert.True(WriteFile("no_such_directory_at_all/x.bin", [1]).IsError);
    }

    /// A whole-file write lands entire, a shorter file over a longer one included, and leaves no
    /// temporary behind; one that cannot happen fails and touches nothing.
    [Fact]
    public void WriteFileAtomicReplacesAFileWholeAndLeavesNoTemporaryBehind()
    {
        const string Folder = "scratch_filesystem_atomic";
        _ = RemoveDirectoryRecursive(Folder);
        Assert.True(CreateDirectory(Folder));
        string path = Path.Join(Folder, "save.bin");

        // A new file, then a shorter one over it: the second write is the whole file, not a
        // prefix over the first's tail.
        Assert.True(WriteFileAtomic(path, [1, 2, 3, 4, 5]).IsOk);
        Assert.True(WriteFileAtomic(path, [9, 8]).IsOk);
        List<byte> readBack = [];
        Assert.True(ReadFile(path, readBack).IsOk);
        Assert.Equal(2, readBack.Count);
        Assert.Equal(9, readBack[0]);
        Assert.Equal(8, readBack[1]);

        // No temporary is left beside it: the folder holds the file alone.
        int entries = 0;
        Assert.True(ListDirectory(Folder, (name, isDirectory) => entries++));
        Assert.Equal(1, entries);

        // A write that cannot happen (its directory does not exist) fails and makes nothing.
        string nowhere = Path.Join(Folder, "no_such_dir/save.bin");
        Assert.True(WriteFileAtomic(nowhere, [1, 2, 3, 4, 5]).IsError);
        Assert.False(DirectoryExists(Path.Join(Folder, "no_such_dir")));

        Assert.True(RemoveDirectoryRecursive(Folder));
    }

    /// The streamed form: what the writer puts in, a patch at the start included, is the file; a
    /// writer that answers false leaves the file as it was and no temporary beside it.
    [Fact]
    public void AStreamedAtomicWriteIsTheFileWholeOrNothing()
    {
        const string Folder = "scratch_filesystem_streamed";
        _ = RemoveDirectoryRecursive(Folder);
        Assert.True(CreateDirectory(Folder));
        string path = Path.Join(Folder, "pack.bin");

        Assert.True(WriteFileAtomic(path, file =>
            (file.Write([0, 0, 3, 4]) == 4)
            && (file.Seek(0, System.IO.SeekOrigin.Begin) == 0)
            && (file.Write([1, 2]) == 2)).IsOk);
        List<byte> readBack = [];
        Assert.True(ReadFile(path, readBack).IsOk);
        Assert.Equal([1, 2, 3, 4], readBack);

        Assert.True(WriteFileAtomic(path, file => (file.Write([9]) == 1) && false).IsError);
        readBack.Clear();
        Assert.True(ReadFile(path, readBack).IsOk);
        Assert.Equal([1, 2, 3, 4], readBack);
        int entries = 0;
        Assert.True(ListDirectory(Folder, (name, isDirectory) => entries++));
        Assert.Equal(1, entries);

        Assert.True(RemoveDirectoryRecursive(Folder));
    }

    /// A save over a file a reader holds open replaces it, and the reader keeps the file it
    /// opened. On Windows a rename refused to replace a file another handle had open, so every
    /// save over a file a reader held failed.
    [Fact]
    public void ASaveReplacesAFileAReaderHasOpen()
    {
        const string Folder = "scratch_filesystem_reader";
        _ = RemoveDirectoryRecursive(Folder);
        Assert.True(CreateDirectory(Folder));
        string path = Path.Join(Folder, "save.bin");
        Assert.True(WriteFileAtomic(path, [1, 2, 3]).IsOk);

        using (FileStream reader = new FileStream(path, FileMode.Read))
        {
            Assert.True(reader.IsValid);
            Assert.True(WriteFileAtomic(path, [9, 8]).IsOk);

            Span<byte> held = stackalloc byte[3];
            Assert.Equal(3, reader.Read(held));

            // The file it opened.
            Assert.Equal(1, held[0]);
            Assert.Equal(3, held[2]);
        }

        List<byte> readBack = [];
        Assert.True(ReadFile(path, readBack).IsOk);
        Assert.Equal(2, readBack.Count);
        Assert.Equal(9, readBack[0]);
        Assert.True(RemoveDirectoryRecursive(Folder));
    }

    /// An unreadable file is moved out of the way under a free name, its bytes kept.
    [Fact]
    public void AnUnreadableFileIsSetAsideUnderAFreeNameItsBytesKept()
    {
        const string Folder = "scratch_filesystem_aside";
        _ = RemoveDirectoryRecursive(Folder);
        Assert.True(CreateDirectory(Folder));
        string path = Path.Join(Folder, "damaged.xml");
        Assert.True(WriteFile(path, [(byte)'x']).IsOk);

        Assert.True(SetAsideUnreadable(path, out string first).IsOk);
        Assert.Equal(path + ".unreadable", first);
        Assert.False(FileExists(path));

        Assert.True(WriteFile(path, [(byte)'x']).IsOk);
        Assert.True(SetAsideUnreadable(path, out string second).IsOk);
        Assert.Equal(path + ".unreadable-2", second);
        Assert.True(FileExists(first));

        List<byte> kept = [];
        Assert.True(ReadFile(second, kept).IsOk);
        Assert.Equal((byte)'x', Assert.Single(kept));

        Assert.True(
            SetAsideUnreadable(Path.Join(Folder, "no_such_file.xml"), out string _).IsError);
        Assert.True(RemoveDirectoryRecursive(Folder));
    }

    /// Two writers of one file never share a temporary, and a watcher skips it by its ending.
    [Fact]
    public void AWholeFileWritesTemporaryIsUniqueToTheWriteAndEndsInTmp()
    {
        string a = TemporaryPathFor("dir/save.bin");
        string b = TemporaryPathFor("dir/save.bin");
        Assert.NotEqual(a, b);
        Assert.StartsWith("dir/save.bin.", a, StringComparison.Ordinal);
        Assert.EndsWith(".tmp", a, StringComparison.Ordinal);
    }

    /// A secret written owner-only is its owner's alone, over a file written shared.
    ///
    /// Linux only, and unexercised on a Windows machine, where a file takes its folder's access
    /// list and RestrictToOwner has nothing to do. The Beef read the bits by running `stat`;
    /// `File.GetUnixFileMode` is the framework's answer for the same question.
    [Fact]
    public void ASecretWrittenOwnerOnlyIsItsOwnersAloneOverAFileThatWasNot()
    {
        if (!OperatingSystem.IsLinux())
        {
            Assert.Skip("owner-only is a Unix permission");
            return;
        }

        const string Folder = "scratch_filesystem_secret";
        _ = RemoveDirectoryRecursive(Folder);
        Assert.True(CreateDirectory(Folder));
        string path = Path.Join(Folder, "secret.txt");
        Assert.True(WriteFileAtomic(path, [(byte)'o']).IsOk);
        Assert.True(WriteFileAtomic(path, [(byte)'s'], FileAccessRule.OwnerOnly).IsOk);

        Assert.Equal(
            System.IO.UnixFileMode.UserRead | System.IO.UnixFileMode.UserWrite,
            System.IO.File.GetUnixFileMode(path));

        List<byte> readBack = [];
        Assert.True(ReadFile(path, readBack).IsOk);
        Assert.Equal((byte)'s', Assert.Single(readBack));
        Assert.True(RemoveDirectoryRecursive(Folder));
    }

    [Fact]
    public void DirectoryCreateExistsRemove()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.False(DirectoryExists(Scratch));

        Assert.True(CreateDirectory(Scratch));
        Assert.True(DirectoryExists(Scratch));

        Assert.True(RemoveDirectory(Scratch));
        Assert.False(DirectoryExists(Scratch));
    }

    /// The raw primitive is rmdir, which only removes an EMPTY directory and fails quietly
    /// otherwise. That quiet failure is how stale scratch directories accumulate, so the
    /// difference between the two is worth pinning.
    [Fact]
    public void RemoveDirectoryRecursiveDeletesAPopulatedTree()
    {
        _ = RemoveDirectoryRecursive(Scratch);

        string sub = Path.Join(Scratch, "sub");
        string inner = Path.Join(sub, "inner");

        Assert.True(CreateDirectory(Scratch));
        Assert.True(CreateDirectory(sub));
        Assert.True(CreateDirectory(inner));

        ReadOnlySpan<byte> payload = [1, 2, 3];
        Assert.True(WriteFile(Path.Join(Scratch, "top.bin"), payload).IsOk);
        Assert.True(WriteFile(Path.Join(sub, "mid.bin"), payload).IsOk);
        Assert.True(WriteFile(Path.Join(inner, "leaf.bin"), payload).IsOk);

        // The raw primitive cannot touch a populated directory.
        Assert.False(RemoveDirectory(Scratch));
        Assert.True(DirectoryExists(Scratch));

        // The recursive helper takes the whole tree, and is idempotent afterwards.
        Assert.True(RemoveDirectoryRecursive(Scratch));
        Assert.False(DirectoryExists(Scratch));
        Assert.True(RemoveDirectoryRecursive(Scratch), "a directory already gone counts as gone");
    }

    [Fact]
    public void DeleteFileRemovesAFile()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        string path = Path.Join(Scratch, "doomed.bin");
        Assert.True(WriteFile(path, [9]).IsOk);
        Assert.True(FileExists(path));

        Assert.True(DeleteFile(path));
        Assert.False(FileExists(path));

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    [Fact]
    public void ListDirectoryYieldsImmediateChildren()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        string sub = Path.Join(Scratch, "sub");
        Assert.True(CreateDirectory(sub));

        ReadOnlySpan<byte> payload = [1, 2];
        Assert.True(WriteFile(Path.Join(Scratch, "a.bin"), payload).IsOk);
        Assert.True(WriteFile(Path.Join(Scratch, "b.bin"), payload).IsOk);

        // A grandchild, to prove enumeration does not recurse.
        Assert.True(WriteFile(Path.Join(sub, "deep.bin"), payload).IsOk);

        List<string> names = [];
        int directories = 0;
        Assert.True(ListDirectory(Scratch, (name, isDirectory) =>
        {
            names.Add(name.ToString());
            if (isDirectory)
            {
                directories++;
            }
        }));

        Assert.Equal(3, names.Count);
        Assert.Equal(1, directories);

        Assert.Contains("a.bin", names);
        Assert.Contains("b.bin", names);
        Assert.Contains("sub", names);
        Assert.DoesNotContain("deep.bin", names);

        // The self and parent links are not children. The framework leaves them out where the
        // Beef had to skip them by name.
        Assert.DoesNotContain(".", names);
        Assert.DoesNotContain("..", names);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// A dotfile is a child like any other. On Linux the framework counts a leading dot as
    /// hidden and its default listing skips it, which left a folder holding only `.dataroot`
    /// impossible to remove recursively.
    [Fact]
    public void ADotfileIsListedAndRemovedWithItsFolder()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        Assert.True(WriteFile(Path.Join(Scratch, ".marker"), ReadOnlySpan<byte>.Empty).IsOk);

        List<string> names = [];
        Assert.True(ListDirectory(Scratch, (name, isDirectory) => names.Add(name.ToString())));
        Assert.Equal([".marker"], names);

        Assert.True(RemoveDirectoryRecursive(Scratch));
        Assert.False(DirectoryExists(Scratch));
    }

    [Fact]
    public void ListDirectoryOfAMissingDirectoryFails()
    {
        Assert.False(ListDirectory("no_such_directory_at_all", (name, isDirectory) => { }));
    }

    [Fact]
    public void StatReportsSizeAndTime()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        string path = Path.Join(Scratch, "stat.bin");

        Assert.True(WriteFile(path, new byte[7]).IsOk);

        Assert.True(TryStat(path, out long size, out long modified));
        Assert.Equal(7, size);
        Assert.True(modified > 0, "a real timestamp, not a zero placeholder");

        // A directory is not a regular file, and neither is something absent.
        Assert.False(TryStat(Scratch, out long _, out long _));
        Assert.False(TryStat(Path.Join(Scratch, "missing.bin"), out long _, out long _));

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// The size has to follow the file, or a stat-sweep watcher would never see a rewrite.
    [Fact]
    public void StatFollowsARewrite()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        string path = Path.Join(Scratch, "rewrite.bin");

        Assert.True(WriteFile(path, new byte[4]).IsOk);
        Assert.True(TryStat(path, out long first, out long _));

        Assert.True(WriteFile(path, new byte[9]).IsOk);
        Assert.True(TryStat(path, out long second, out long _));

        Assert.Equal(4, first);
        Assert.Equal(9, second);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    [Fact]
    public void MoveFileMovesIt()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        string from = Path.Join(Scratch, "from.bin");
        string to = Path.Join(Scratch, "to.bin");

        Assert.True(WriteFile(from, [7, 8, 9]).IsOk);
        Assert.True(MoveFile(from, to));
        Assert.False(FileExists(from));
        Assert.True(FileExists(to));

        List<byte> readBack = [];
        Assert.True(ReadFile(to, readBack).IsOk);
        Assert.Equal(3, readBack.Count);
        Assert.Equal(7, readBack[0]);
        Assert.Equal(9, readBack[2]);

        Assert.False(MoveFile(Path.Join(Scratch, "absent.bin"), to));

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// A DIRECTORY moves too, which is what the Beef's one-line File.Move did: it was the platform
    /// rename, and both move a directory. .NET's File.Move refuses one, so this is the case that
    /// would otherwise silently fail a caller renaming a folder (a content group's rename).
    [Fact]
    public void MoveFileMovesADirectoryWithWhatIsInIt()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        string from = Path.Join(Scratch, "before");
        string to = Path.Join(Scratch, "after");
        Assert.True(CreateDirectory(from));
        Assert.True(WriteFile(Path.Join(from, "inside.bin"), [1, 2]).IsOk);

        Assert.True(MoveFile(from, to));
        Assert.False(DirectoryExists(from));
        Assert.True(DirectoryExists(to));
        Assert.True(FileExists(Path.Join(to, "inside.bin")));

        List<byte> readBack = [];
        Assert.True(ReadFile(Path.Join(to, "inside.bin"), readBack).IsOk);
        Assert.Equal(2, readBack.Count);

        // And a directory that is not there is still false rather than a throw.
        Assert.False(MoveFile(Path.Join(Scratch, "absent"), Path.Join(Scratch, "elsewhere")));

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// Discovery anchors at the executable, so it has to name a directory that exists.
    [Fact]
    public void TheExecutableAndWorkingDirectoriesResolve()
    {
        string exeDir = ExecutableDirectory;
        Assert.NotEmpty(exeDir);
        Assert.True(DirectoryExists(exeDir), $"executable directory '{exeDir}'");

        string cwd = CurrentDirectory;
        Assert.NotEmpty(cwd);
        Assert.True(DirectoryExists(cwd), $"working directory '{cwd}'");
    }

    /// A recursive delete removes a link, never what it points to: a folder outside the tree,
    /// reached through a link inside it and through a link as the root.
    [Fact]
    public void ARecursiveDeleteRemovesALinkNeverWhatItPointsTo()
    {
        _ = RemoveDirectoryRecursive("scratch_rml_outside");
        _ = RemoveDirectoryRecursive("scratch_rml_tree");
        _ = RemoveDirectoryRecursive("scratch_rml_root");
        Assert.True(CreateDirectory("scratch_rml_outside"));
        Assert.True(WriteFile("scratch_rml_outside/keep.bin", [7]).IsOk);
        Assert.True(CreateDirectory("scratch_rml_tree"));

        string outside = Path.Join(CurrentDirectory, "scratch_rml_outside");
        if (!CreateSymbolicLink(outside, "scratch_rml_tree/inside", true) ||
            !CreateSymbolicLink(outside, "scratch_rml_root", true))
        {
            // This platform refuses symbolic links here (Windows without developer mode).
            _ = RemoveDirectoryRecursive("scratch_rml_tree");
            _ = RemoveDirectoryRecursive("scratch_rml_outside");
            Assert.Skip("this platform refuses to make a symbolic link");
        }

        Assert.True(IsSymbolicLink("scratch_rml_root"));
        Assert.False(IsSymbolicLink("scratch_rml_outside"));

        Assert.True(RemoveDirectoryRecursive("scratch_rml_tree"), "a link inside the tree");
        Assert.False(DirectoryExists("scratch_rml_tree"));
        Assert.True(FileExists("scratch_rml_outside/keep.bin"));

        Assert.True(RemoveDirectoryRecursive("scratch_rml_root"), "the root itself a link");
        Assert.False(IsSymbolicLink("scratch_rml_root"));
        Assert.True(FileExists("scratch_rml_outside/keep.bin"));
        Assert.True(RemoveDirectoryRecursive("scratch_rml_outside"));
    }

    /// How a host finds an install whose command on PATH is a link into it (a snap's tools): the
    /// link followed to what it names, absolute; nothing for a path that is not there.
    [Fact]
    public void ResolveLinksFollowsASymbolicLinkToWhatItNames()
    {
        const string Folder = "scratch_resolve_links";
        _ = RemoveDirectoryRecursive(Folder);
        Assert.True(CreateDirectory(Folder));
        Assert.True(CreateDirectory(Folder + "/real"));
        Assert.True(WriteFile(Folder + "/real/tool", [7]).IsOk);

        string target = Path.Join(CurrentDirectory, Folder + "/real/tool");
        if (!CreateSymbolicLink(target, Folder + "/link", false))
        {
            // This platform refuses symbolic links here (Windows without developer mode).
            _ = RemoveDirectoryRecursive(Folder);
            Assert.Skip("this platform refuses to make a symbolic link");
        }

        bool followed = TryResolveLinks(Folder + "/link", out string? resolved);
        Assert.True(followed);
        Assert.NotNull(resolved);
        string forward = resolved.Replace('\\', '/');
        Assert.EndsWith(Folder + "/real/tool", forward, StringComparison.Ordinal);
        Assert.True(Path.IsAbsolute(forward), forward);

        bool nothing = TryResolveLinks(Folder + "/nothing", out string? missing);
        Assert.False(nothing);
        Assert.Null(missing);
        Assert.True(RemoveDirectoryRecursive(Folder));
    }
}
