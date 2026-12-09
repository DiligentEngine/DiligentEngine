using System;

namespace Diligent.Shell.Web;

/// The web shell's file dialogs, which CANCEL rather than pretend.
///
/// The browser equivalents are a hidden input type=file for open and an anchor download for save,
/// and both are asynchronous in a way the native ones are not. Until that is wired a caller gets
/// the same answer a dismissed dialog gives, which is a path every caller already handles. Kept
/// as the web shell's own service so that wiring has a home rather than arriving as a new type
/// later.
internal sealed class WebDialogService : IDialogService
{
    public void ShowOpenFile(Action<string[]> callback, ReadOnlySpan<FileFilter> filters,
        string defaultPath, bool allowMultiple, uint parentWindowId) => Cancel(callback);

    public void ShowSaveFile(Action<string[]> callback, ReadOnlySpan<FileFilter> filters,
        string defaultPath, uint parentWindowId) => Cancel(callback);

    public void ShowOpenFolder(Action<string[]> callback, string defaultPath, bool allowMultiple,
        uint parentWindowId) => Cancel(callback);

    /// A browser has no OS file manager to hand a path to.
    public void OpenPath(string path)
    {
    }

    private static void Cancel(Action<string[]> callback) => callback?.Invoke([]);
}
