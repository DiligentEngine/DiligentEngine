using System;
using FileMode = Diligent.Core.IO.FileMode;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Core.IO;

/// A read-only <see cref="IStream"/> over part of a file: `size` bytes from `offset`.
///
/// Position 0 is the region's first byte, and reads stop at its end. A file stored inside another
/// (a pak stored in an Android APK, an entry stored in a zip) is read in place this way, never
/// copied out first. Each one holds its own handle on the file, so readers on other threads never
/// share a position.
///
/// It OWNS that handle, so dispose it; the Beef deleted the inner stream from its destructor.
public sealed class FileRegionStream : IStream, IDisposable
{
    private readonly FileStream m_file;
    private readonly ulong m_offset;
    private readonly ulong m_size;
    private ulong m_position;

    public FileRegionStream(string path, ulong offset, ulong size)
    {
        m_file = new FileStream(path, FileMode.Read);
        m_offset = offset;
        m_size = size;
        if (!m_file.IsValid)
        {
            return;
        }

        // A region that lies past the file's end is no region: the stream is invalid.
        ulong fileSize = (ulong)m_file.Size();
        if (size > fileSize ||
            offset > fileSize - size ||
            m_file.Seek((long)offset, SeekOrigin.Begin) != (long)offset)
        {
            m_file.Close();
        }
    }

    public bool IsValid => m_file.IsValid;

    public int Read(Span<byte> destination)
    {
        ulong left = m_size - m_position;
        int wanted = (ulong)destination.Length < left ? destination.Length : (int)left;
        if (wanted == 0 || !IsValid)
        {
            return 0;
        }

        int read = m_file.Read(destination[..wanted]);
        if (read <= 0)
        {
            return 0;
        }

        m_position += (ulong)read;
        return read;
    }

    /// Read-only: nothing is written.
    public int Write(ReadOnlySpan<byte> source) => 0;

    public long Seek(long offset, SeekOrigin origin)
    {
        long target = offset;
        if (origin == SeekOrigin.Current)
        {
            target += (long)m_position;
        }
        else if (origin == SeekOrigin.End)
        {
            target += (long)m_size;
        }

        if (target < 0 || target > (long)m_size || !IsValid)
        {
            return -1;
        }

        if (m_file.Seek((long)m_offset + target, SeekOrigin.Begin) < 0)
        {
            return -1;
        }

        m_position = (ulong)target;
        return target;
    }

    public long Tell() => IsValid ? (long)m_position : -1;

    public long Size() => IsValid ? (long)m_size : -1;

    public void Dispose() => m_file.Dispose();
}
