using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core.IO;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using FileMode = Diligent.Core.IO.FileMode;
using Path = Diligent.Core.IO.Path;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Zip.Tests;

/// Zip archives made by the system's tools (Data/Tests/Zip, from make-fixtures.sh): Info-ZIP's zip
/// with deflated, stored and empty files and folders; one stored outright; Python's zipfile for a
/// name outside the folder, a damaged entry, a comment and Unix modes. Read, checked and extracted,
/// modes kept; also the CRC-32 against its known values and which entry names are safe.
public class ZipTests
{
    private static string Fixture(string name) =>
        Path.Join(DataRoot.FindDataRoot(),
            string.Create(CultureInfo.InvariantCulture, $"Tests/Zip/{name}"));

    private static string Text(List<byte> bytes) =>
        Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(bytes));

    private static ZipEntry? Named(ZipArchive zip, string name)
    {
        foreach (ZipEntry e in zip.Entries)
        {
            if (string.Equals(e.Name, name, StringComparison.Ordinal))
            {
                return e;
            }
        }

        return null;
    }

    private static string Scene()
    {
        StringBuilder text = new StringBuilder();
        for (int i = 1; i <= 200; i++)
        {
            _ = text.Append(CultureInfo.InvariantCulture,
                $"line {i} of a scene that compresses well\n");
        }

        return text.ToString();
    }

    [Fact]
    public void Crc32OfKnownStrings()
    {
        Assert.Equal(0u, Zip.Crc32(""u8));
        Assert.Equal(0xCBF43926u, Zip.Crc32("123456789"u8));
        Assert.Equal(0x414FA339u,
            Zip.Crc32("The quick brown fox jumps over the lazy dog"u8));

        // In two parts, as one.
        uint first = Zip.Crc32("1234"u8);
        Assert.Equal(0xCBF43926u, Zip.Crc32("56789"u8, first));
    }

    [Fact]
    public void EntryNamesThatStayInTheirFolder()
    {
        Assert.True(Zip.IsSafeEntryName("Game/Project.xml"));
        Assert.True(Zip.IsSafeEntryName("Game/"));
        Assert.True(Zip.IsSafeEntryName("a..b/c"));
        Assert.False(Zip.IsSafeEntryName(string.Empty));
        Assert.False(Zip.IsSafeEntryName("../outside.txt"));
        Assert.False(Zip.IsSafeEntryName("Game/../../x"));
        Assert.False(Zip.IsSafeEntryName("Game\\..\\..\\x"));
        Assert.False(Zip.IsSafeEntryName("/etc/passwd"));
        Assert.False(Zip.IsSafeEntryName("C:/Windows/x"));
        Assert.False(Zip.IsSafeEntryName(".."));
    }

    [Fact]
    public void AProjectZippedByZipReadsEachEntryInflatedOrStoredAndChecked()
    {
        FileStream file = new FileStream(Fixture("project.zip"), FileMode.Read);
        try
        {
            Assert.True(file.IsValid);
            ZipArchive zip = new ZipArchive();
            Assert.True(zip.Open(file, out string error), error);
            Assert.Equal(7, zip.Entries.Count);

            ZipEntry? scene = Named(zip, "Game/Scenes/Level1.scene");
            ZipEntry? noise = Named(zip, "Game/Audio/noise.bin");
            ZipEntry? empty = Named(zip, "Game/Empty.txt");
            ZipEntry? folder = Named(zip, "Game/Scenes/");
            Assert.NotNull(scene);
            Assert.NotNull(noise);
            Assert.NotNull(empty);
            Assert.NotNull(folder);
            Assert.Equal(8, scene.Method);
            Assert.Equal(0, noise.Method);
            Assert.True(folder.Directory);
            Assert.Equal(scene.Size + noise.Size + 23, zip.TotalSize);

            List<byte> bytes = [];
            Assert.True(zip.Read(scene, bytes, out error), error);
            Assert.Equal(Scene(), Text(bytes));
            Assert.True(zip.Read(noise, bytes, out error), error);
            Assert.Equal(3000, bytes.Count);
            Assert.True(zip.Read(empty, bytes, out error), error);
            Assert.Empty(bytes);
            Assert.True(zip.Read(Named(zip, "Game/Project.xml")!, bytes, out error), error);
            Assert.Equal("<Project name=\"Game\"/>\n", Text(bytes));
        }
        finally
        {
            file.Dispose();
        }
    }

    /// A stored entry's bytes lie in the archive where DataOffset says, past its local header.
    [Fact]
    public void AStoredEntrysDataLiesWhereItsOffsetSays()
    {
        FileStream file = new FileStream(Fixture("project.zip"), FileMode.Read);
        try
        {
            ZipArchive zip = new ZipArchive();
            Assert.True(zip.Open(file, out string error), error);
            ZipEntry noise = Named(zip, "Game/Audio/noise.bin")!;
            Assert.Equal(0, noise.Method);
            Assert.True(zip.DataOffset(noise, out ulong offset, out error), error);
            Assert.True(offset > noise.LocalHeader + 30);

            List<byte> extracted = [];
            Assert.True(zip.Read(noise, extracted, out error), error);

            byte[] inPlace = new byte[3000];
            Assert.Equal((long)offset, file.Seek((long)offset, SeekOrigin.Begin));
            Assert.Equal(3000, file.Read(inPlace));
            Assert.Equal(3000, extracted.Count);
            for (int i = 0; i < 3000; i++)
            {
                Assert.Equal(extracted[i], inPlace[i]);
            }

            // No archive open: no offset.
            ZipArchive closed = new ZipArchive();
            Assert.False(closed.DataOffset(noise, out ulong none, out error));
            Assert.Equal(0ul, none);
            Assert.Contains("local header", error, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            file.Dispose();
        }
    }

    [Fact]
    public void ExtractingWritesEveryFileUnderTheFolderAndReportsItsProgress()
    {
        string into = "scratch_zip_extract";
        _ = RemoveDirectoryRecursive(into);
        FileStream file = new FileStream(Fixture("project.zip"), FileMode.Read);
        try
        {
            ZipArchive zip = new ZipArchive();
            Assert.True(zip.Open(file, out string error), error);
            ulong last = 0;
            ulong total = 0;
            int calls = 0;
            Assert.True(zip.ExtractAll(into, out error, (done, all) =>
            {
                Assert.True(done >= last);
                last = done;
                total = all;
                calls++;
            }), error);

            // The four files; folders say nothing.
            Assert.Equal(4, calls);
            Assert.Equal(total, last);
            Assert.Equal(zip.TotalSize, total);

            List<byte> scene = [];
            Assert.True(ReadFile(Path.Join(into, "Game/Scenes/Level1.scene"), scene).IsOk);
            Assert.Equal(Scene(), Text(scene));
            Assert.True(FileExists(Path.Join(into, "Game/Empty.txt")));
            Assert.True(DirectoryExists(Path.Join(into, "Game/Audio")));

            // A stored archive (zip -0) extracts the same files.
            FileStream stored = new FileStream(Fixture("stored.zip"), FileMode.Read);
            try
            {
                ZipArchive plain = new ZipArchive();
                Assert.True(plain.Open(stored, out error), error);
                foreach (ZipEntry e in plain.Entries)
                {
                    Assert.Equal(0, e.Method);
                }

                List<byte> bytes = [];
                Assert.True(plain.Read(Named(plain, "Game/Scenes/Level1.scene")!, bytes,
                    out error), error);
                Assert.Equal(Scene(), Text(bytes));
            }
            finally
            {
                stored.Dispose();
            }
        }
        finally
        {
            file.Dispose();
            _ = RemoveDirectoryRecursive(into);
        }
    }

    [Fact]
    public void ANameOutsideTheFolderRefusesTheArchiveBeforeAnythingIsWritten()
    {
        string outer = "scratch_zip_escape";
        string into = Path.Join(outer, "inner");
        _ = RemoveDirectoryRecursive(outer);
        FileStream file = new FileStream(Fixture("escape.zip"), FileMode.Read);
        try
        {
            ZipArchive zip = new ZipArchive();
            Assert.True(zip.Open(file, out string error), error);
            Assert.False(zip.ExtractAll(into, out error));
            Assert.Contains("../outside.txt", error, StringComparison.OrdinalIgnoreCase);
            Assert.False(DirectoryExists(into));
            Assert.False(FileExists(Path.Join(outer, "outside.txt")));
        }
        finally
        {
            file.Dispose();
            _ = RemoveDirectoryRecursive(outer);
        }
    }

    /// Python's zipfile keeps each file's Unix mode in its entry: an executable (0755) and a plain
    /// file (0644) from a Unix host, read as such, and the executable extracted runnable; an entry
    /// from a DOS host carries 0755 in its attributes too, which says nothing there, and extracts
    /// with a new file's default.
    [Fact]
    public void AnEntrysUnixModeIsKeptOnExtract()
    {
        string into = "scratch_zip_modes";
        _ = RemoveDirectoryRecursive(into);
        FileStream file = new FileStream(Fixture("modes.zip"), FileMode.Read);
        try
        {
            ZipArchive zip = new ZipArchive();
            Assert.True(zip.Open(file, out string error), error);
            Assert.Equal(3, zip.Entries.Count);
            Assert.Equal(0x1EDu, Named(zip, "bin/tool")!.Mode);
            Assert.Equal(0x1A4u, Named(zip, "readme.txt")!.Mode);
            Assert.Equal(0u, Named(zip, "dos.txt")!.Mode);

            Assert.True(zip.ExtractAll(into, out error), error);
            List<byte> bytes = [];
            Assert.True(ReadFile(Path.Join(into, "bin/tool"), bytes).IsOk);
            Assert.Equal("#!/bin/sh\necho tool\n", Text(bytes));
            if (!OperatingSystem.IsWindows())
            {
                const System.IO.UnixFileMode Executable = System.IO.UnixFileMode.UserExecute;
                Assert.Equal(Executable,
                    System.IO.File.GetUnixFileMode(Path.Join(into, "bin/tool")) & Executable);
                Assert.Equal((System.IO.UnixFileMode)0x1A4,
                    System.IO.File.GetUnixFileMode(Path.Join(into, "readme.txt")));

                // The DOS entry's 0755 was not taken.
                Assert.Equal((System.IO.UnixFileMode)0,
                    System.IO.File.GetUnixFileMode(Path.Join(into, "dos.txt")) & Executable);
            }
        }
        finally
        {
            file.Dispose();
            _ = RemoveDirectoryRecursive(into);
        }
    }

    [Fact]
    public void ADamagedEntryACommentAndWhatIsNotAZip()
    {
        FileStream damagedFile = new FileStream(Fixture("damaged.zip"), FileMode.Read);
        try
        {
            ZipArchive zip = new ZipArchive();
            Assert.True(zip.Open(damagedFile, out string error), error);
            List<byte> bytes = [];
            Assert.False(zip.Read(zip.Entries[0], bytes, out error));
            Assert.Contains("damaged", error, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(bytes);
        }
        finally
        {
            damagedFile.Dispose();
        }

        // The end record found behind a 1000-byte comment.
        FileStream commentedFile = new FileStream(Fixture("commented.zip"), FileMode.Read);
        try
        {
            ZipArchive zip = new ZipArchive();
            Assert.True(zip.Open(commentedFile, out string error), error);
            List<byte> bytes = [];
            Assert.True(zip.Read(zip.Entries[0], bytes, out error), error);
            Assert.Equal("after a comment", Text(bytes));
        }
        finally
        {
            commentedFile.Dispose();
        }

        MemoryStream junk = new MemoryStream();
        _ = junk.Write("this is a text file, long enough to look for an end record in it"u8);
        ZipArchive notAZip = new ZipArchive();
        Assert.False(notAZip.Open(junk, out string junkError));
        Assert.Contains("not a zip", junkError, StringComparison.OrdinalIgnoreCase);
    }
}
