using System;
using Diligent.Core.IO;
using Xunit;
using FileMode = Diligent.Core.IO.FileMode;
using FileStream = Diligent.Core.IO.FileStream;
using Path = Diligent.Core.IO.Path;
using SeekOrigin = System.IO.SeekOrigin;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Core.Tests;

/// Part of a file read as a stream of its own: positions are the region's, reads stop at its end
/// rather than the file's, and a region running past the file is refused.
public class FileRegionStreamTests
{
    private const string Scratch = "scratch_fileregion";

    /// Writes the bytes 0..99 to a fresh file in the scratch folder.
    private static string WriteHundredBytes()
    {
        string path = Path.Join(Scratch, "region.bin");
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        using FileStream file = new FileStream(path, FileMode.Write);
        for (int i = 0; i < 100; i++)
        {
            Assert.True(file.WriteValue((byte)i));
        }

        return path;
    }

    [Fact]
    public void ARegionReadsItsOwnBytesAndStopsAtItsEnd()
    {
        string path = WriteHundredBytes();
        using (FileRegionStream region = new FileRegionStream(path, 40, 20))
        {
            Assert.True(region.IsValid);
            Assert.Equal(20, region.Size());
            Assert.Equal(0, region.Tell());

            Assert.True(region.ReadValue(out byte first));
            Assert.Equal(40, first);

            // Asked for more than is left: the region's end, not the file's.
            Span<byte> rest = stackalloc byte[32];
            Assert.Equal(19, region.Read(rest));
            Assert.Equal(59, rest[18]);
            Assert.Equal(0, region.Read(rest));

            Assert.Equal(15, region.Seek(-5, SeekOrigin.End));
            Assert.True(region.ReadValue(out first));
            Assert.Equal(55, first);
            Assert.Equal(13, region.Seek(-3, SeekOrigin.Current));
            Assert.True(region.ReadValue(out first));
            Assert.Equal(53, first);
            Assert.Equal(20, region.Seek(20, SeekOrigin.Begin));
            Assert.Equal(-1, region.Seek(21, SeekOrigin.Begin));
            Assert.Equal(-1, region.Seek(-1, SeekOrigin.Begin));

            Assert.Equal(0, region.Write(rest[..4]));
        }

        // The whole file is a region too, and so is its last byte.
        using (FileRegionStream whole = new FileRegionStream(path, 0, 100))
        {
            Assert.True(whole.IsValid);
        }

        using (FileRegionStream last = new FileRegionStream(path, 99, 1))
        {
            Assert.True(last.IsValid);
        }

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    [Fact]
    public void ARegionPastTheFileIsInvalid()
    {
        string path = WriteHundredBytes();
        using (FileRegionStream pastEnd = new FileRegionStream(path, 90, 11))
        {
            Assert.False(pastEnd.IsValid);
            Assert.Equal(-1, pastEnd.Size());
            Assert.False(pastEnd.ReadValue(out byte _));
        }

        using (FileRegionStream beyond = new FileRegionStream(path, 101, 0))
        {
            Assert.False(beyond.IsValid);
        }

        // An offset and size whose sum wraps around is past the end too.
        using (FileRegionStream wraps = new FileRegionStream(path, 50, ulong.MaxValue - 10))
        {
            Assert.False(wraps.IsValid);
        }

        using (FileRegionStream missing =
            new FileRegionStream(Path.Join(Scratch, "missing.bin"), 0, 0))
        {
            Assert.False(missing.IsValid);
        }

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }
}
