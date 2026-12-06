namespace Diligent.VFS;

/// Size and last-write time of one entry.
public struct FileStatInfo
{
    public long Size;

    /// Platform ticks, as Core reports them. Whole seconds cannot distinguish two edits within
    /// the same second, and that is exactly what a sweep is looking for.
    public long ModifiedTicks;
}
