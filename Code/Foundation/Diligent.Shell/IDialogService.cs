using System;

namespace Diligent.Shell;

/// Native file and folder dialogs.
///
/// Every Show returns IMMEDIATELY and calls back later, exactly once, on the main thread during
/// the event pump. That is why these carry a callback where the rest of the shell is pull based: a
/// native dialog runs its own loop and there is no frame to poll it on.
///
/// A headless backend calls back at once with nothing, which reads as a cancel, so a caller never
/// has to check whether dialogs exist.
///
/// The Beef handed the callback a `Span&lt;String&gt;` valid for the call and CONSUMED the
/// callback, deleting it once the dialog answered. Neither survives: a span cannot be a delegate's
/// type argument, because it is a ref struct, so the paths arrive as an array the callback may
/// keep; and the collector owns the callback, so there is nothing to consume.
public interface IDialogService
{
    /// Shows an open dialog. Empty means cancelled or failed.
    void ShowOpenFile(Action<string[]> callback, ReadOnlySpan<FileFilter> filters,
        string defaultPath, bool allowMultiple, uint parentWindowId);

    void ShowSaveFile(Action<string[]> callback, ReadOnlySpan<FileFilter> filters,
        string defaultPath, uint parentWindowId);

    void ShowOpenFolder(Action<string[]> callback, string defaultPath, bool allowMultiple,
        uint parentWindowId);

    /// Opens a path with the OS default handler: a folder in the file manager, a file in its
    /// associated application. Fire and forget, and a no-op when headless.
    void OpenPath(string path);
}
