using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using Path = Diligent.Core.IO.Path;

namespace Diligent.Pipeline.Importer.Tests;

/// The import ledger and the copy into the sources tree (the clash rule's file half): a second file
/// of the same name from another folder never overwrites the first's copy, it takes "a.2.png"; the
/// first file imported again (changed) overwrites its own copy; the same bytes again are shared,
/// untouched. Without a ledger, the caller's say decides.
public sealed class ImportLedgerTests
{
    private const string Root = "scratch_importer_ledger";

    [Fact]
    public void ACopyNeverOverwritesAnotherFilesAReimportOverwritesItsOwn()
    {
        _ = RemoveDirectoryRecursive(Root);
        try
        {
            string sources = Path.Join(Root, "Sources");
            string one = Path.Join(Root, "one");
            string two = Path.Join(Root, "two");
            foreach (string folder in new[] { sources, one, two })
            {
                Assert.True(CreateDirectory(folder));
            }

            NativeFileSystem sourcesMount = new NativeFileSystem(sources);
            ImportContext context = new ImportContext(sourcesMount)
            {
                LedgerPath = ImportPaths.ImportLedgerPath(Path.Join(Root, ".cache")),
            };

            string first = Write(one, "a.png", "first");
            Result<string> a = ImportPaths.CopyIntoSources(context, first, false);
            Assert.True(a.IsOk);
            Assert.Equal("a.png", a.Value);
            Assert.Equal(first, ImportPaths.ImportOriginOf(context.LedgerPath, "a.png"));

            // Another folder's a.png: beside it, the first's copy untouched.
            string second = Write(two, "a.png", "second");

            // Even when the caller would allow it.
            Result<string> b = ImportPaths.CopyIntoSources(context, second, true);
            Assert.True(b.IsOk);
            Assert.Equal("a.2.png", b.Value);
            Assert.Equal("first", Read(sources, "a.png"));
            Assert.Equal("second", Read(sources, "a.2.png"));

            // The first, changed, imported again: its own copy overwritten.
            _ = Write(one, "a.png", "first, edited");
            Result<string> again = ImportPaths.CopyIntoSources(context, first, false);
            Assert.True(again.IsOk);
            Assert.Equal("a.png", again.Value);
            Assert.Equal("first, edited", Read(sources, "a.png"));

            // The second again, unchanged: the same copy.
            Result<string> same = ImportPaths.CopyIntoSources(context, second, false);
            Assert.True(same.IsOk);
            Assert.Equal("a.2.png", same.Value);

            // Named without copying (a deferred write's), from the ledger alone.
            Assert.Equal("a.2.png", ImportPaths.SourcesNameFor(context, second, false));

            // No ledger: a copy there of unknown origin is overwritten only when the caller allows
            // it.
            ImportContext bare = new ImportContext(sourcesMount);
            string third = Path.Join(Root, "third.png");
            Assert.True(WriteFile(third, new byte[] { (byte)'x' }).IsOk);

            // third.png, new.
            Assert.True(ImportPaths.CopyIntoSources(bare, third).IsOk);
            Assert.True(WriteFile(third, new byte[] { (byte)'y' }).IsOk);
            Result<string> refused = ImportPaths.CopyIntoSources(bare, third, false);
            Assert.True(refused.IsOk);
            Assert.Equal("third.2.png", refused.Value);
            Result<string> allowed = ImportPaths.CopyIntoSources(bare, third, true);
            Assert.True(allowed.IsOk);
            Assert.Equal("third.png", allowed.Value);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    [Fact]
    public void TheLedgerKeepsOneLinePerFileTheLastOrigin()
    {
        const string root = "scratch_importer_ledger_lines";
        _ = RemoveDirectoryRecursive(root);
        try
        {
            string ledger = Path.Join(root, ".cache/imports.txt");
            Assert.Equal(string.Empty, ImportPaths.ImportOriginOf(ledger, "a.png"));
            Assert.True(CreateDirectory(root));
            ImportPaths.RecordImportOrigin(ledger, "a.png", "/one/a.png");
            ImportPaths.RecordImportOrigin(ledger, "b.png", "/one/b.png");
            ImportPaths.RecordImportOrigin(ledger, "a.png", "/two/a.png");
            Assert.Equal("/two/a.png", ImportPaths.ImportOriginOf(ledger, "a.png"));
            Assert.Equal("/one/b.png", ImportPaths.ImportOriginOf(ledger, "b.png"));
            List<byte> bytes = [];
            Assert.True(ReadFile(ledger, bytes).IsOk);
            int lines = 0;
            foreach (byte c in bytes)
            {
                if (c == (byte)'\n')
                {
                    lines++;
                }
            }

            Assert.Equal(2, lines);

            // No ledger: says nothing.
            Assert.Equal(string.Empty, ImportPaths.ImportOriginOf(string.Empty, "a.png"));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    private static string Write(string folder, string name, string text)
    {
        string path = Path.Join(folder, name);
        Assert.True(WriteFile(path, Encoding.UTF8.GetBytes(text)).IsOk);
        return path;
    }

    private static string Read(string sources, string name)
    {
        List<byte> bytes = [];
        Assert.True(ReadFile(Path.Join(sources, name), bytes).IsOk);
        return Encoding.UTF8.GetString(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bytes));
    }
}
