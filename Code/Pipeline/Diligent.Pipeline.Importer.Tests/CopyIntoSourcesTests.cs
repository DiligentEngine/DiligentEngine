using System.Collections.Generic;
using Diligent.Core;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using Path = Diligent.Core.IO.Path;

namespace Diligent.Pipeline.Importer.Tests;

/// The copy into the project's sources tree that every file importer starts with.
public sealed class CopyIntoSourcesTests
{
    private const string Root = "scratch_importer_test_project";
    private const string Loose = "scratch_importer_loose.bin";

    [Fact]
    public void TheBytesLandUnderSourcesAndARepeatIsQuiet()
    {
        string sourcesRoot = Path.Join(Root, "Sources");
        _ = RemoveDirectoryRecursive(Root);
        Assert.True(CreateDirectory(sourcesRoot));
        try
        {
            // PROJECT FREE: copying into sources needs a directory and nothing else, which is the
            // whole point of the pipeline being drivable headless.
            List<byte> payload = [9, 8, 7, 6];
            Assert.True(WriteFile(Loose,
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(payload)).IsOk);
            try
            {
                ImportContext context = new ImportContext(new NativeFileSystem(sourcesRoot));
                Result<string> name = ImportPaths.CopyIntoSources(context, Loose);
                Assert.True(name.IsOk);
                Assert.Equal(Loose, name.Value);

                List<byte> bytes = [];
                Assert.True(ReadFile(Path.Join(sourcesRoot, name.Value), bytes).IsOk);
                Assert.Equal(4, bytes.Count);
                Assert.Equal(9, bytes[0]);

                // Importing the same file again reuses the copy rather than failing, and the
                // identical bytes mean nothing downstream re-cooks.
                Assert.True(ImportPaths.CopyIntoSources(context, Loose).IsOk);

                // And a source that is not there is a clean failure rather than a crash.
                Assert.False(
                    ImportPaths.CopyIntoSources(context, "scratch_importer_missing.bin").IsOk);
            }
            finally
            {
                _ = DeleteFile(Loose);
            }
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    [Fact]
    public void ChangedBytesOverwriteTheStaleCopy()
    {
        string sourcesRoot = Path.Join(Root, "Sources");
        _ = RemoveDirectoryRecursive(Root);
        Assert.True(CreateDirectory(sourcesRoot));
        try
        {
            ImportContext context = new ImportContext(new NativeFileSystem(sourcesRoot));
            List<byte> first = [1, 2, 3];
            Assert.True(WriteFile(Loose,
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(first)).IsOk);
            try
            {
                Assert.True(ImportPaths.CopyIntoSources(context, Loose).IsOk);

                // The user edits the file and re-imports. The copy MUST follow: the older skip if
                // present behaviour kept a stale source forever and cooked it.
                List<byte> second = [4, 5, 6, 7];
                Assert.True(WriteFile(Loose,
                    System.Runtime.InteropServices.CollectionsMarshal.AsSpan(second)).IsOk);
                Result<string> name = ImportPaths.CopyIntoSources(context, Loose);
                Assert.True(name.IsOk);

                List<byte> bytes = [];
                Assert.True(ReadFile(Path.Join(sourcesRoot, name.Value), bytes).IsOk);
                Assert.Equal(4, bytes.Count);
                Assert.Equal(4, bytes[0]);
            }
            finally
            {
                _ = DeleteFile(Loose);
            }
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }
}
