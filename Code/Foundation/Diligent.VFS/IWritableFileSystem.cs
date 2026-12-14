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

    /// Whether a write to <paramref name="path"/> is refused for the place it is in (a read-only
    /// link): what changes several files asks first, so it refuses before changing any. Default:
    /// none is.
    bool IsReadOnly(string path) => false;

    /// Whether the folder <paramref name="path"/> is one the mount keeps where it is (a link's own
    /// folder, or one on the way to a link): it cannot be moved or deleted, so nothing under it may
    /// be emptied out for a delete either. Default: none is.
    bool IsFixed(string path) => false;

    /// Whether the folder <paramref name="path"/> is a link: another folder on disk shown at that
    /// path (a plugin's content). Default: none is.
    bool IsLink(string path) => false;
}
