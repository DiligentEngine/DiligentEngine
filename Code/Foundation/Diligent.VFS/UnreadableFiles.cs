using Diligent.Core;

namespace Diligent.VFS;

/// A file on a mount that could not be read, moved out of the way so what replaces it never
/// writes over it, as Core's SetAsideUnreadable does on the disk.
public static class UnreadableFiles
{
    /// Moves <paramref name="path"/> to "&lt;path&gt;.unreadable", or ".unreadable-2", -3 and on
    /// when that is taken; <paramref name="aside"/> is where it went. An error when it could not
    /// be moved (a mount that cannot write, or a failed move): then nothing may be written over
    /// it.
    public static Result SetAside(IFileSystem fs, string path, out string aside)
    {
        aside = string.Empty;

        if (fs is not IWritableFileSystem writable)
        {
            return ErrorCode.NotSupported;
        }

        string candidate = path + ".unreadable";
        for (int n = 2; fs.Exists(candidate); n++)
        {
            candidate = $"{path}.unreadable-{n}";
        }

        Result moved = writable.Move(path, candidate);
        if (moved.IsError)
        {
            return moved;
        }

        aside = candidate;
        return Result.Ok;
    }
}
