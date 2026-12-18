using System;
using Diligent.Core.IO;
using Xunit;
using FileMode = Diligent.Core.IO.FileMode;
using FileStream = Diligent.Core.IO.FileStream;
using Path = Diligent.Core.IO.Path;
using SeekOrigin = System.IO.SeekOrigin;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Core.Tests;

/// Where the Beef let a `scope` stream close itself at the end of a block, these use `using`.
public class FileStreamTests
{
    private const string Scratch = "scratch_filestream";

    [Fact]
    public void WritesThenReadsAFile()
    {
        string path = Path.Join(Scratch, "roundtrip.bin");
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        using (FileStream file = new FileStream(path, FileMode.Write))
        {
            Assert.True(file.IsValid);
            Assert.True(file.WriteValue(0x11223344));
            Assert.True(file.WriteValue(2.5f));
            Assert.Equal(8, file.Size());
        }

        using (FileStream file = new FileStream(path, FileMode.Read))
        {
            Assert.True(file.IsValid);
            Assert.Equal(8, file.Size());

            Assert.True(file.ReadValue(out int a));
            Assert.True(file.ReadValue(out float b));
            Assert.Equal(0x11223344, a);
            Assert.Equal(2.5f, b);
            Assert.Equal(8, file.Tell());

            // Nothing left.
            Assert.False(file.ReadValue(out int _));
        }

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    [Fact]
    public void AnUnopenablePathIsInvalid()
    {
        using FileStream file =
            new FileStream("no_such_directory_at_all/nothing.bin", FileMode.Read);
        Assert.False(file.IsValid);

        // An invalid stream answers rather than throwing, and refuses everything.
        Assert.Equal(-1, file.Size());
        Assert.Equal(-1, file.Tell());
        Assert.Equal(-1, file.Seek(0, SeekOrigin.Begin));
        Span<byte> scratch = stackalloc byte[4];
        Assert.Equal(0, file.Read(scratch));
        Assert.Equal(0, file.Write(scratch));
    }

    /// Write truncates an existing file and Append does not. The two differ only when the file is
    /// already there, which is why the fixture writes twice.
    [Fact]
    public void WriteTruncatesAndAppendDoesNot()
    {
        string path = Path.Join(Scratch, "modes.bin");
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        using (FileStream file = new FileStream(path, FileMode.Write))
        {
            Assert.True(file.WriteValue(1));
            Assert.True(file.WriteValue(2));
        }

        // The first stream closed when it left scope, and both values reached the file.
        using (FileStream check = new FileStream(path, FileMode.Read))
        {
            Assert.Equal(8, check.Size());
        }

        // Write again: the previous contents are gone.
        using (FileStream file = new FileStream(path, FileMode.Write))
        {
            Assert.True(file.IsValid);
            Assert.Equal(0, file.Size());
            Assert.True(file.WriteValue(3));
        }

        // Append: the existing contents stay, and the new value lands after them.
        using (FileStream file = new FileStream(path, FileMode.Append))
        {
            Assert.True(file.IsValid);
            Assert.True(file.WriteValue(4));
        }

        using (FileStream file = new FileStream(path, FileMode.Read))
        {
            Assert.Equal(8, file.Size());
            Assert.True(file.ReadValue(out int first));
            Assert.True(file.ReadValue(out int second));
            Assert.Equal(3, first);
            Assert.Equal(4, second);
        }

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// ReadWrite creates the file if it is missing and keeps it if it is not, which is what
    /// separates it from both Read and Write.
    [Fact]
    public void ReadWriteCreatesThenPreserves()
    {
        string path = Path.Join(Scratch, "readwrite.bin");
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        using (FileStream file = new FileStream(path, FileMode.ReadWrite))
        {
            Assert.True(file.IsValid, "created when missing");
            Assert.True(file.WriteValue(5));
        }

        using (FileStream file = new FileStream(path, FileMode.ReadWrite))
        {
            Assert.True(file.IsValid);
            Assert.Equal(4, file.Size());

            Assert.True(file.ReadValue(out int value));
            Assert.Equal(5, value);
        }

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    [Fact]
    public void SeekOriginsAgreeOnAFile()
    {
        string path = Path.Join(Scratch, "seek.bin");
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        using (FileStream file = new FileStream(path, FileMode.Write))
        {
            for (int i = 0; i < 10; i++)
            {
                Assert.True(file.WriteValue((byte)i));
            }
        }

        using (FileStream file = new FileStream(path, FileMode.Read))
        {
            Assert.Equal(3, file.Seek(3, SeekOrigin.Begin));
            Assert.Equal(5, file.Seek(2, SeekOrigin.Current));
            Assert.Equal(9, file.Seek(-1, SeekOrigin.End));

            Assert.True(file.ReadValue(out byte value));
            Assert.Equal(9, value);
        }

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// Closing invalidates the stream, so a use after it answers rather than reaching a released
    /// platform handle.
    [Fact]
    public void CloseInvalidates()
    {
        string path = Path.Join(Scratch, "close.bin");
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        using FileStream file = new FileStream(path, FileMode.Write);
        Assert.True(file.IsValid);
        Assert.True(file.WriteValue(1));
        file.Close();

        Assert.False(file.IsValid);
        Assert.Equal(-1, file.Size());
        Assert.False(file.WriteValue(2));

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// Two readers of one file at once, which streamed audio needs: each voice of a clip opens
    /// its own stream and they must not share a cursor.
    ///
    /// Only Windows enforces share modes, so this passes on Linux whatever the mode is. It is
    /// here because the contract is the POSIX one the engine is written against, and Windows is
    /// where breaking it shows.
    [Fact]
    public void TwoReadersCanHoldTheSameFile()
    {
        string path = Path.Join(Scratch, "shared.bin");
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        using (FileStream file = new FileStream(path, FileMode.Write))
        {
            Assert.True(file.IsValid);
            Assert.True(file.WriteValue(0x5ED));
        }

        using FileStream first = new FileStream(path, FileMode.Read);
        Assert.True(first.IsValid);

        using FileStream second = new FileStream(path, FileMode.Read);
        Assert.True(second.IsValid, "a second reader must not be refused");

        // INDEPENDENT cursors: reading through one must not move the other.
        Assert.True(first.ReadValue(out int a));
        Assert.Equal(4, first.Tell());
        Assert.Equal(0, second.Tell());

        Assert.True(second.ReadValue(out int b));
        Assert.Equal(a, b);

        first.Close();
        second.Close();
        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// Rewriting a file while a reader still holds it, which an asset regenerated during a live
    /// load does. POSIX allows it; a restrictive share mode makes Windows alone refuse.
    [Fact]
    public void AnOpenReaderDoesNotBlockAWriter()
    {
        string path = Path.Join(Scratch, "rewrite.bin");
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        using (FileStream file = new FileStream(path, FileMode.Write))
        {
            Assert.True(file.IsValid);
            Assert.True(file.WriteValue(1));
        }

        using FileStream reader = new FileStream(path, FileMode.Read);
        Assert.True(reader.IsValid);

        using FileStream writer = new FileStream(path, FileMode.Write);
        Assert.True(writer.IsValid, "an open reader must not block a rewrite");
        Assert.True(writer.WriteValue(2));

        reader.Close();
        writer.Close();
        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// A file lock is held by one handle at a time, even another in this process, and the locked
    /// file's own bytes still read through another handle (what a second tool reads to say who
    /// holds it). Unlocking or closing hands it over.
    [Fact]
    public void AFileLockIsHeldByOneHandleAtATimeAndTheFileStaysReadable()
    {
        string path = Path.Join(Scratch, "lock.tmp");
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));

        using (FileStream file = new FileStream(path, FileMode.Write))
        {
            Assert.True(file.IsValid);
            ReadOnlySpan<byte> text = [(byte)'1', (byte)'2', (byte)'3', (byte)'4', (byte)'\n'];
            Assert.Equal(5, file.Write(text));
        }

        using FileStream first = new FileStream(path, FileMode.ReadWrite);
        using FileStream second = new FileStream(path, FileMode.ReadWrite);
        Assert.True(first.IsValid && second.IsValid);
        Assert.True(first.TryLock());
        Assert.False(second.TryLock(), "another handle, even in this process");

        using (FileStream reader = new FileStream(path, FileMode.Read))
        {
            Assert.True(reader.IsValid);
            Span<byte> buffer = stackalloc byte[8];
            Assert.Equal(5, reader.Read(buffer[..5]));
            Assert.Equal((byte)'1', buffer[0]);
        }

        first.Unlock();
        Assert.True(second.TryLock(), "released: the other takes it");
        Assert.False(first.TryLock());
        second.Close(); // closing releases it too
        Assert.True(first.TryLock());
        first.Close();
        Assert.False(first.TryLock(), "a closed stream takes none");

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// One system read can come back short (a file past 2 GiB: Linux moves at most about 2 GiB a
    /// call), and a short read was returned as the whole, which callers took for failure. A pipe
    /// whose writer pauses between two parts gives the same short read without 2 GiB of disk.
    ///
    /// Linux only, and unexercised on a Windows machine: there is no FIFO to open, and on a phone
    /// none may be made. It uses the framework's Process rather than Core's, which is not ported
    /// yet.
    [Fact]
    public void AReadKeepsGoingPastAShortReadUntilItIsWhole()
    {
        if (!OperatingSystem.IsLinux())
        {
            Assert.Skip("a FIFO is a Linux thing");
        }

        if (RunningSystem.IsAndroid)
        {
            Assert.Skip("a phone's SELinux refuses a FIFO to adb's shell, which runs the suites");
        }

        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        string path = Path.Join(Scratch, "parts.fifo");

        Assert.True(Shell($"mkfifo '{path}'", wait: true));
        Assert.True(Shell($"(printf abc; sleep 0.3; printf def) > '{path}'", wait: false));

        Span<byte> read = stackalloc byte[6];
        using (FileStream file = new FileStream(path, FileMode.Read))
        {
            Assert.True(file.IsValid);
            Assert.Equal(6, file.Read(read));
        }

        Assert.Equal("abcdef", System.Text.Encoding.UTF8.GetString(read));
        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    private static bool Shell(string script, bool wait)
    {
        using System.Diagnostics.Process? process = System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo("/bin/sh", ["-c", script])
            {
                UseShellExecute = false,
            });
        if (process is null)
        {
            return false;
        }

        if (!wait)
        {
            return true;
        }

        process.WaitForExit();
        return process.ExitCode == 0;
    }
}
