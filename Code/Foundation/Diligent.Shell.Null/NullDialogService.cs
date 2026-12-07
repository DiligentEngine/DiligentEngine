using System;

namespace Diligent.Shell.Null;

/// Dialogs that cancel immediately.
///
/// The callback still fires, with nothing, so a caller drives the whole dialog path headless
/// without a backend check. Not firing at all would leave that caller waiting for a result it will
/// never get, which is a far worse headless failure than a cancel.
public sealed class NullDialogService : IDialogService
{
    public void ShowOpenFile(Action<string[]> callback, ReadOnlySpan<FileFilter> filters,
        string defaultPath, bool allowMultiple, uint parentWindowId) => Cancel(callback);

    public void ShowSaveFile(Action<string[]> callback, ReadOnlySpan<FileFilter> filters,
        string defaultPath, uint parentWindowId) => Cancel(callback);

    public void ShowOpenFolder(Action<string[]> callback, string defaultPath, bool allowMultiple,
        uint parentWindowId) => Cancel(callback);

    /// Nothing to open a path with.
    public void OpenPath(string path)
    {
    }

    /// The Beef CONSUMED the callback here, deleting it once the dialog closed, as the SDL service
    /// does. The collector owns it in C#, so there is nothing to consume.
    private static void Cancel(Action<string[]> callback) => callback?.Invoke([]);
}
