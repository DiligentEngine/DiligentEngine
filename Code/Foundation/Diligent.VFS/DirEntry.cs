namespace Diligent.VFS;

/// One entry returned by enumeration.
///
/// Name is a single path component relative to the folder that was enumerated, not a full path.
///
/// The Beef's entry OWNED its name and was IDisposable, so a list of them was disposed rather
/// than cleared; a C# string is collected, so this is a plain readonly struct and a caller just
/// clears the list.
public readonly struct DirEntry
{
    public DirEntry(string name, bool isDirectory)
    {
        Name = name;
        IsDirectory = isDirectory;
    }

    public string Name { get; }

    public bool IsDirectory { get; }
}
