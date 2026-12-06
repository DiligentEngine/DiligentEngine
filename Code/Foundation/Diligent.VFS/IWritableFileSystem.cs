using System;
using Diligent.Core;

namespace Diligent.VFS;

/// Capability: change what is on the mount.
///
/// Save and Delete are the whole contract; the rest have defaults that report NotSupported,
/// since an archive or a read-only backend can honestly do neither.
public interface IWritableFileSystem
{
    Result Save(string path, ReadOnlySpan<byte> data);

    Result Delete(string path);

    /// Creates a directory and any missing ancestors, idempotently.
    ///
    /// Writing a file makes its parents implicitly, so this exists for the one case that does
    /// not: persisting a directory that is still empty.
    Result CreateDirectory(string path) => ErrorCode.NotSupported;

    /// Renames a file or directory within the mount.
    Result Move(string from, string to) => ErrorCode.NotSupported;

    /// Removes an EMPTY directory. Emptying it first is the caller's business: deleting a tree is
    /// a policy decision, and policy does not belong under the mount.
    Result DeleteDirectory(string path) => ErrorCode.NotSupported;
}
