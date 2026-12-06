using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Zip;
using Xunit;
using FileMode = Diligent.Core.IO.FileMode;
using Path = Diligent.Core.IO.Path;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.VFS.Zip.Tests;

/// The files under one folder of a zip, read through the VFS: Data/Tests/Zip's project.zip, whose
/// Game/ holds a stored noise.bin and a deflated Level1.scene.
public class ZipFileSystemTests
{
    private static string Fixture(string name) =>
        Path.Join(DataRoot.FindDataRoot(),
            string.Create(CultureInfo.InvariantCulture, $"Tests/Zip/{name}"));

    private static void ReadAll(IStream stream, List<byte> outBytes)
    {
        outBytes.Clear();
        int size = (int)stream.Size();
        for (int i = 0; i < size; i++)
        {
            outBytes.Add(0);
        }

        if (size > 0)
        {
            Assert.Equal(size, stream.Read(CollectionsMarshal.AsSpan(outBytes)));
        }
    }

    /// The entry's bytes as the zip reader extracts them, to compare with what the VFS reads.
    private static void Extracted(string zipPath, string name, List<byte> outBytes)
    {
        FileStream file = new FileStream(zipPath, FileMode.Read);
        try
        {
            ZipArchive zip = new ZipArchive();
            Assert.True(zip.Open(file, out string error), error);
            foreach (ZipEntry entry in zip.Entries)
            {
                if (string.Equals(entry.Name, name, StringComparison.Ordinal))
                {
                    Assert.True(zip.Read(entry, outBytes, out error), error);
                }
            }
        }
        finally
        {
            file.Dispose();
        }
    }

    private static bool Lists(List<DirEntry> entries, string name, bool isDirectory)
    {
        foreach (DirEntry entry in entries)
        {
            if (string.Equals(entry.Name, name, StringComparison.Ordinal)
                && (entry.IsDirectory == isDirectory))
            {
                return true;
            }
        }

        return false;
    }

    [Fact]
    public void AFolderOfAZipReadsAsAFileSystemStoredFilesInPlaceAndDeflatedOnesInflated()
    {
        string zipPath = Fixture("project.zip");
        using ZipFileSystem fs = new ZipFileSystem(zipPath, "Game");
        Assert.True(fs.IsValid, fs.Error);
        Assert.Equal(4, fs.EntryCount);
        Assert.Equal(zipPath, fs.ArchivePath);
        IFileSystem asFileSystem = fs;
        Assert.IsAssignableFrom<IEnumerableFileSystem>(asFileSystem);
        Assert.False(asFileSystem is IWritableFileSystem);

        Assert.True(fs.Exists("Project.xml"));

        // A folder with a file below it.
        Assert.True(fs.Exists("Scenes"));
        Assert.True(fs.Exists("Scenes/Level1.scene"));

        // Named below the folder, not with it.
        Assert.False(fs.Exists("Game/Project.xml"));
        Assert.False(fs.Exists("Missing.txt"));

        List<DirEntry> top = [];
        Assert.True(fs.Enumerate(string.Empty, top).IsOk);
        Assert.Equal(4, top.Count);
        Assert.True(Lists(top, "Project.xml", false));
        Assert.True(Lists(top, "Empty.txt", false));
        Assert.True(Lists(top, "Audio", true));
        Assert.True(Lists(top, "Scenes", true));

        List<DirEntry> scenes = [];
        Assert.True(fs.Enumerate("Scenes", scenes).IsOk);
        Assert.Single(scenes);
        Assert.True(Lists(scenes, "Level1.scene", false));

        // Stored: read in place, the same bytes the zip reader extracts, and a region to read it
        // by.
        Assert.True(fs.StoredRegion("Audio/noise.bin", out ulong offset, out ulong size));
        Assert.Equal(3000ul, size);
        Assert.True(offset > 0);

        List<byte> expected = [];
        List<byte> read = [];
        IStream? noise = fs.Open("Audio/noise.bin", FileMode.Read);
        Assert.NotNull(noise);
        try
        {
            Assert.IsType<FileRegionStream>(noise);
            Assert.Equal(3000, noise.Size());
            ReadAll(noise, read);
            Extracted(zipPath, "Game/Audio/noise.bin", expected);
            Assert.Equal(expected, read);
            Assert.Equal(2990, noise.Seek(2990, SeekOrigin.Begin));
            byte[] tail = new byte[32];
            Assert.Equal(10, noise.Read(tail));
            Assert.Equal(expected[2999], tail[9]);
        }
        finally
        {
            (noise as IDisposable)?.Dispose();
        }

        // Deflated: inflated whole, and no region to read it in place by.
        Assert.False(fs.StoredRegion("Scenes/Level1.scene", out _, out _));
        IStream? scene = fs.Open("Scenes/Level1.scene", FileMode.Read);
        Assert.NotNull(scene);
        try
        {
            Assert.Equal(8092, scene.Size());
            ReadAll(scene, read);
            Extracted(zipPath, "Game/Scenes/Level1.scene", expected);
            Assert.Equal(expected, read);
        }
        finally
        {
            (scene as IDisposable)?.Dispose();
        }

        Assert.Null(fs.Open("Project.xml", FileMode.Write));
        Assert.Null(fs.Open("Missing.txt", FileMode.Read));

        // The whole archive, with no folder: names keep their own. A trailing slash on a folder
        // names the same folder.
        using ZipFileSystem whole = new ZipFileSystem(zipPath, string.Empty);
        Assert.True(whole.IsValid);
        Assert.True(whole.Exists("Game/Project.xml"));

        using ZipFileSystem slashed = new ZipFileSystem(zipPath, "Game/");
        Assert.True(slashed.Exists("Project.xml"));

        using ZipFileSystem other = new ZipFileSystem(zipPath, "Gam");
        Assert.True(other.IsValid);
        Assert.Equal(0, other.EntryCount);

        using ZipFileSystem missing = new ZipFileSystem("scratch_no_such.zip", "Game");
        Assert.False(missing.IsValid);
        Assert.NotEqual(string.Empty, missing.Error);
        Assert.False(missing.Exists("Project.xml"));
        Assert.Null(missing.Open("Project.xml", FileMode.Read));
        Assert.True(missing.Enumerate(string.Empty, []).TryGetError(out ErrorCode code));
        Assert.Equal(ErrorCode.NotFound, code);
    }

    /// Mounted in a VirtualFileSystem, a zip's folder answers as any other backend does.
    [Fact]
    public void AZipFolderMountsLikeADirectory()
    {
        string zipPath = Fixture("project.zip");
        using ZipFileSystem fs = new ZipFileSystem(zipPath, "Game");
        VirtualFileSystem vfs = new VirtualFileSystem();
        vfs.Mount("game", fs);
        Assert.True(vfs.Exists("game://Project.xml"));
        IStream? stream = vfs.Open("game://Project.xml", FileMode.Read);
        Assert.NotNull(stream);
        try
        {
            List<byte> bytes = [];
            ReadAll(stream, bytes);
            Assert.Equal("<Project name=\"Game\"/>\n",
                Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(bytes)));
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }
}
