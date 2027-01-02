namespace Diligent.Core.IO;

using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using SeekOrigin = System.IO.SeekOrigin;
using Math = Diligent.Core.Math;

/// An <see cref="IStream"/> over a file.
///
/// Wraps <see cref="System.IO.FileStream"/>, which is the platform calls one layer down. What
/// Core owns is the contract above it: four file modes, transferred counts rather than exceptions,
/// and a seek that answers with the new absolute position.
///
/// DISPOSE IT, or call <see cref="Close"/>. The Beef freed its handle when the stream was
/// deleted, which is what its `scope` streams relied on; here that is <see cref="Dispose"/>'s
/// job. The handle's own SafeFileHandle would eventually close it, but "eventually" is not when a
/// file has to be readable again.
///
/// The path is a `string` where the Beef took a StringView, because every framework file API
/// takes one: accepting a span would mean a hidden `ToString` per open. Taking a string makes
/// that allocation the caller's, where it can be hoisted or avoided.
public sealed partial class FileStream : IStream, IDisposable
{
    /// The most one read or write asks of the system: Linux moves at most about 2 GiB in a call,
    /// so a request for a file that size came back short, which callers read as failure.
    private const int Chunk = 1024 * 1024 * 1024;

    private readonly System.IO.FileStream? m_file;
    private bool m_isValid;

    public FileStream(string path, FileMode mode)
    {
        System.IO.FileMode fileMode;
        FileAccess access;
        switch (mode)
        {
            case FileMode.Read:
                fileMode = System.IO.FileMode.Open;
                access = FileAccess.Read;
                break;
            case FileMode.Write:
                fileMode = System.IO.FileMode.Create;
                access = FileAccess.Write;
                break;
            case FileMode.ReadWrite:
                fileMode = System.IO.FileMode.OpenOrCreate;
                access = FileAccess.ReadWrite;
                break;
            case FileMode.Append:
                fileMode = System.IO.FileMode.Append;
                access = FileAccess.Write;
                break;
            default:
                // Not one of the four. The Beef's switch was exhaustive because Beef insists on
                // it; C# admits a value that is none of them, and the stream is invalid rather
                // than opened in a mode nobody asked for.
                return;
        }

        try
        {
            // Shares EVERYTHING, which is what matches the POSIX semantics the rest of the engine
            // is written against: there an open reader never stops a file being rewritten,
            // replaced or unlinked. The default of no sharing makes Windows alone refuse a second
            // open, so two voices of one streamed clip, or regenerating an asset while its own
            // payload stream is open, fail there and pass on Linux.
            //
            // This is not a lock and never was one: it only ever blocked other openers, and only
            // while a handle happened to be alive. Code needing exclusive access must take a real
            // lock, which is TryLock below.
            m_file = new System.IO.FileStream(
                path, fileMode, access, FileShare.ReadWrite | FileShare.Delete);
            m_isValid = true;
        }
        catch (Exception e) when (
            e is IOException or UnauthorizedAccessException or ArgumentException
                or NotSupportedException or System.Security.SecurityException)
        {
            // The Beef's Open answered with a Result and this constructor cannot, so a file that
            // will not open is a stream that is not valid. Every member below says so.
            m_file = null;
        }
    }

    public bool IsValid => m_isValid;

    /// Reads until <paramref name="destination"/> is full, the file ends or a read fails, in
    /// chunks: one call can come back short (a file past 2 GiB, a pipe), and a short read is not
    /// the end.
    public int Read(Span<byte> destination)
    {
        if (!m_isValid || m_file is null)
        {
            return 0;
        }

        int total = 0;
        while (total < destination.Length)
        {
            int wanted = Math.Min(destination.Length - total, Chunk);
            int read;
            try
            {
                read = m_file.Read(destination.Slice(total, wanted));
            }
            catch (Exception e) when (e is IOException or NotSupportedException
                or ObjectDisposedException)
            {
                break;
            }

            if (read <= 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    /// Writes all of <paramref name="source"/> unless a write fails, in chunks as
    /// <see cref="Read"/> reads.
    ///
    /// The framework's Write has no short-write return: it writes everything it was given or
    /// throws. So the chunk loop is what reports a partial transfer at all, counting the chunks
    /// that went before the throw, which is the honest lower bound and all a caller needs to know
    /// it failed.
    public int Write(ReadOnlySpan<byte> source)
    {
        if (!m_isValid || m_file is null)
        {
            return 0;
        }

        int total = 0;
        while (total < source.Length)
        {
            int wanted = Math.Min(source.Length - total, Chunk);
            try
            {
                m_file.Write(source.Slice(total, wanted));
            }
            catch (Exception e) when (e is IOException or NotSupportedException
                or ObjectDisposedException)
            {
                break;
            }

            total += wanted;
        }

        return total;
    }

    public long Seek(long offset, SeekOrigin origin)
    {
        if (!m_isValid || m_file is null)
        {
            return -1;
        }

        try
        {
            return m_file.Seek(offset, origin);
        }
        catch (Exception e) when (e is IOException or ArgumentException
            or NotSupportedException or ObjectDisposedException)
        {
            return -1;
        }
    }

    public long Tell() => m_isValid && m_file is not null ? m_file.Position : -1;

    public long Size() => m_isValid && m_file is not null ? m_file.Length : -1;

    /// Pushes anything the framework is holding out to the file.
    public void Flush()
    {
        if (!m_isValid || m_file is null)
        {
            return;
        }

        try
        {
            m_file.Flush();
        }
        catch (IOException)
        {
            // Nothing a caller can do, and Sync is the call that reports.
        }
    }

    /// Pushes what was written out to the device itself (fsync; FlushFileBuffers on Windows), so
    /// a rename after it publishes a whole file even across a power loss. False when the stream is
    /// invalid or the platform refuses.
    ///
    /// The Beef called those two by hand. `Flush(flushToDisk: true)` is the framework's name for
    /// exactly them, so the two platform imports are gone.
    public bool Sync()
    {
        if (!m_isValid || m_file is null)
        {
            return false;
        }

        try
        {
            m_file.Flush(flushToDisk: true);
            return true;
        }
        catch (Exception e) when (e is IOException or NotSupportedException)
        {
            return false;
        }
    }

    /// Makes the open file readable and writable by its owner alone (0600), for a secret such as
    /// a token. On Windows a file takes its folder's access list, and the user-data folders are
    /// the user's own, so there is nothing to change.
    ///
    /// `File.SetUnixFileMode` is the framework's fchmod, so that import is gone too.
    public bool RestrictToOwner()
    {
        if (!m_isValid || m_file is null)
        {
            return false;
        }

        if (OperatingSystem.IsWindows())
        {
            return true;
        }

        try
        {
            File.SetUnixFileMode(
                m_file.SafeFileHandle, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
            or PlatformNotSupportedException)
        {
            return false;
        }
    }

    /// Closes the file. The stream is invalid afterwards.
    public void Close()
    {
        if (m_isValid && m_file is not null)
        {
            m_file.Dispose();
            m_isValid = false;
        }
    }

    public void Dispose() => Close();

    /// An exclusive lock on the open file, without waiting: true when taken, false when another
    /// handle holds it, in this process or another. It lasts until <see cref="Unlock"/>, the
    /// close, or the process's end (a crash included), so a lock is never left behind, as a lock
    /// file with a process id is when its holder crashes. Advisory: it stops other lockers, not
    /// readers or writers. For one-writer files (a tool's library).
    ///
    /// The framework's own FileStream.Lock is Windows only, so this stays the platform call the
    /// Beef made.
    public bool TryLock()
    {
        if (!m_isValid || m_file is null)
        {
            return false;
        }

        if (OperatingSystem.IsWindows())
        {
            Overlapped range = LockRange();
            return LockFileEx(
                m_file.SafeFileHandle,
                LockFileExclusiveLock | LockFileFailImmediately,
                0,
                1,
                0,
                ref range) != 0;
        }

        if (OperatingSystem.IsLinux() || RunningSystem.IsAndroid)
        {
            // An open file description lock, NOT flock. Both belong to the open file description,
            // so a second open conflicts, in this process or another, and the lock goes with the
            // last descriptor of this one. But the runtime takes flock itself, on Linux, for every
            // FileStream: a shared one on an open that shares, to emulate Windows sharing. So an
            // exclusive flock failed the moment any second handle to the file was open, and a
            // holder's flock made another .NET tool's plain open of the file throw. These locks
            // are a separate kind the runtime never touches. The byte is Windows' own, far past
            // any content.
            OfdLock range = OfdRange(LockWrite);
            return FcntlLock(FileDescriptor(m_file), SetOfdLock, ref range) == 0;
        }

        // Elsewhere (macOS) the Beef's flock, with the runtime's emulation still in its way.
        return Flock(FileDescriptor(m_file), LockExclusive | LockNonBlocking) == 0;
    }

    /// Lets go of the lock <see cref="TryLock"/> took; nothing when there is none.
    public void Unlock()
    {
        if (!m_isValid || m_file is null)
        {
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            Overlapped range = LockRange();
            _ = UnlockFileEx(m_file.SafeFileHandle, 0, 1, 0, ref range);
            return;
        }

        if (OperatingSystem.IsLinux() || RunningSystem.IsAndroid)
        {
            OfdLock range = OfdRange(LockUnlockRange);
            _ = FcntlLock(FileDescriptor(m_file), SetOfdLock, ref range);
            return;
        }

        _ = Flock(FileDescriptor(m_file), LockUnlock);
    }

    /// Linux's struct flock over the byte <see cref="LockRange"/> names. An open file description
    /// lock wants l_pid zero.
    private static OfdLock OfdRange(short type)
    {
        OfdLock range = default;
        range.Type = type;
        range.Whence = 0; // SEEK_SET
        range.Start = (0x7FFFFFFFL << 32) | 0xFFFFFFFEL;
        range.Length = 1;
        return range;
    }

    /// struct flock as Linux lays it out on its 64 bit targets: two shorts, then the 64 bit start
    /// and length at their natural alignment, then the pid. 32 bytes.
    [StructLayout(LayoutKind.Sequential)]
    private struct OfdLock
    {
        public short Type;
        public short Whence;
        public long Start;
        public long Length;
        public int Pid;
    }

    /// The byte the lock covers: far past any content, since a Win32 range lock is mandatory (it
    /// would stop other handles reading the bytes it covers), and locking past the end of a file
    /// is allowed.
    private static Overlapped LockRange()
    {
        Overlapped range = default;
        range.Offset = 0xFFFFFFFE;
        range.OffsetHigh = 0x7FFFFFFF;
        return range;
    }

    /// OVERLAPPED, as the Beef declared it too. Not System.Threading.NativeOverlapped, whose
    /// fields are annotated Windows-only and whose handle-typed ones the interop generator will
    /// not marshal unless runtime marshalling is turned off for the whole assembly. All that is
    /// wanted of it here is a byte range, and this is blittable.
    [StructLayout(LayoutKind.Sequential)]
    private struct Overlapped
    {
        public nuint Internal;
        public nuint InternalHigh;
        public uint Offset;
        public uint OffsetHigh;
        public nint Event;
    }

    /// flock wants the descriptor itself, which is what a Unix SafeFileHandle holds. The handle
    /// is alive for the length of the call because the stream that owns it is.
    private static int FileDescriptor(System.IO.FileStream file) =>
        (int)file.SafeFileHandle.DangerousGetHandle();

    private const uint LockFileFailImmediately = 0x1;
    private const uint LockFileExclusiveLock = 0x2;

    private const int LockExclusive = 2;
    private const int LockNonBlocking = 4;
    private const int LockUnlock = 8;

    private const int SetOfdLock = 37; // F_OFD_SETLK
    private const short LockWrite = 1; // F_WRLCK
    private const short LockUnlockRange = 2; // F_UNLCK

    [LibraryImport("kernel32", EntryPoint = "LockFileEx", SetLastError = true)]
    private static partial int LockFileEx(
        SafeFileHandle file,
        uint flags,
        uint reserved,
        uint bytesLow,
        uint bytesHigh,
        ref Overlapped overlapped);

    [LibraryImport("kernel32", EntryPoint = "UnlockFileEx", SetLastError = true)]
    private static partial int UnlockFileEx(
        SafeFileHandle file,
        uint reserved,
        uint bytesLow,
        uint bytesHigh,
        ref Overlapped overlapped);

    // fcntl is variadic; its third argument here is a pointer, which the 64 bit Linux calling
    // conventions pass exactly as a fixed argument.
    [LibraryImport("libc", EntryPoint = "fcntl", SetLastError = true)]
    private static partial int FcntlLock(int fd, int command, ref OfdLock range);

    [LibraryImport("libc", EntryPoint = "flock", SetLastError = true)]
    private static partial int Flock(int fd, int operation);
}
