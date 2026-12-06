namespace Diligent.Shell;

/// A file type filter for an open or save dialog.
///
/// Pattern is a semicolon separated list of extensions WITHOUT dots, such as "png;jpg;jpeg", and
/// "*" matches everything. The Beef held both as borrowed StringViews, valid for the Show call; a
/// C# string is immutable and shared, so there is nothing to borrow and no lifetime to mind.
public struct FileFilter
{
    public string Name;
    public string Pattern;

    public FileFilter(string name, string pattern)
    {
        Name = name;
        Pattern = pattern;
    }
}
