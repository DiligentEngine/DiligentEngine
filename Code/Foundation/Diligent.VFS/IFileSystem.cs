using Diligent.Core.IO;

namespace Diligent.VFS;

/// The minimum a filesystem has to do: hand back bytes for a logical path.
///
/// Capabilities beyond this are separate interfaces a backend implements only if it can, so a
/// caller writes
///
///     if (fs is IWritableFileSystem writable)
///
/// and there is no family of virtual AsEnumerable/AsWritable/AsStat queries to keep in step, nor
/// a rule that the capability interfaces must not derive from this one.
public interface IFileSystem
{
    /// Opens a stream for a logical path, or null if it cannot be opened. The CALLER disposes
    /// the stream that comes back.
    IStream? Open(string path, FileMode mode);

    bool Exists(string path);
}
