namespace Diligent.Shell.SDL3;

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core.Logging;
using global::SDL3;

/// Native file and folder dialogs.
///
/// ASYNC: every Show returns at once and SDL calls back later. So a caller must not block
/// waiting for a result. SDL calls back on a thread of its own on some platforms (the portal
/// and zenity dialogs on Linux, Windows'), so the result is carried to the main thread and
/// the callback runs there, at the next event pump, like everything else the pump delivers.
public sealed unsafe class SDL3DialogService : IDialogService
{
    private readonly SDL3WindowManager m_windows;

    /// The pending calls, kept alive until SDL is done with them. A dialog outlives the
    /// call that opened it, so neither the callback nor the filter array can be scoped to
    /// that call.
    private readonly List<PendingDialog> m_pending = [];

    public SDL3DialogService(SDL3WindowManager windows) => m_windows = windows;

    public void ShowOpenFile(Action<string[]> callback, ReadOnlySpan<FileFilter> filters,
        string defaultPath, bool allowMultiple, uint parentWindowId)
    {
        PendingDialog pending = Begin(callback, filters, defaultPath);
        SDL.SDL_ShowOpenFileDialog(&Trampoline, pending.UserData,
            ParentHandle(parentWindowId), pending.SdlFilters, pending.FilterCount,
            pending.DefaultPathOrNull, allowMultiple);
    }

    public void ShowSaveFile(Action<string[]> callback, ReadOnlySpan<FileFilter> filters,
        string defaultPath, uint parentWindowId)
    {
        PendingDialog pending = Begin(callback, filters, defaultPath);
        SDL.SDL_ShowSaveFileDialog(&Trampoline, pending.UserData,
            ParentHandle(parentWindowId), pending.SdlFilters, pending.FilterCount,
            pending.DefaultPathOrNull);
    }

    public void ShowOpenFolder(Action<string[]> callback, string defaultPath,
        bool allowMultiple, uint parentWindowId)
    {
        PendingDialog pending = Begin(callback, default, defaultPath);
        SDL.SDL_ShowOpenFolderDialog(&Trampoline, pending.UserData,
            ParentHandle(parentWindowId), pending.DefaultPathOrNull, allowMultiple);
    }

    /// Hands a path to whatever the desktop opens it with.
    public void OpenPath(string path)
    {
        IntPtr owned = Marshal.StringToCoTaskMemUTF8(path);
        try
        {
            SDL.SDL_OpenURL((byte*)owned);
        }
        finally
        {
            Marshal.FreeCoTaskMem(owned);
        }
    }

    private PendingDialog Begin(Action<string[]> callback, ReadOnlySpan<FileFilter> filters,
        string defaultPath)
    {
        PendingDialog pending = new PendingDialog(this, callback, filters, defaultPath);
        m_pending.Add(pending);
        return pending;
    }

    /// Called from the pending dialog once SDL is done with it.
    internal void Retire(PendingDialog pending)
    {
        m_pending.Remove(pending);
        pending.Dispose();
    }

    /// Frees any dialog still pending, which is what a shell going down leaves behind.
    public void Destroy()
    {
        foreach (PendingDialog pending in m_pending)
        {
            pending.Dispose();
        }

        m_pending.Clear();
    }

    private SDL_Window ParentHandle(uint id)
    {
        if (id == 0)
        {
            return default;
        }

        SDL3Window? window = m_windows.Find(id);
        return (window != null) ? window.Handle : default;
    }

    /// SDL hands back a null terminated list of paths, or null when the user cancelled.
    /// Cancelling still calls back, with nothing, so a caller can re-enable its UI.
    ///
    /// `[UnmanagedCallersOnly]` where the Beef cast a `function`: SDL calls this from its own
    /// thread on some platforms, so it has to be a real native entry point. It therefore
    /// cannot throw across the boundary, which is why everything inside is a lookup and a
    /// copy.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Trampoline(void* userData, byte** fileList, int filter)
    {
        PendingDialog? pending = PendingDialog.FromUserData(userData);
        if (pending == null)
        {
            return;
        }

        if (fileList != null)
        {
            byte** cursor = fileList;
            while (*cursor != null)
            {
                pending.Paths.Add(Marshal.PtrToStringUTF8((IntPtr)(*cursor))
                    ?? string.Empty);
                cursor++;
            }
        }

        // The callback touches the caller's state (the editor's pages), which belongs to the
        // main thread: it runs there.
        if (SDL.SDL_IsMainThread())
        {
            pending.Complete();
        }
        else if (!SDL.SDL_RunOnMainThread(&Deliver, userData, false))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Shell: a file dialog's result could not reach the main thread: "
                + $"{SdlError()}");
            pending.Dispose();
        }
    }

    /// Hands the result to the caller, on the main thread.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Deliver(void* userData) =>
        PendingDialog.FromUserData(userData)?.Complete();

    private static string SdlError() =>
        Marshal.PtrToStringUTF8((IntPtr)SDL.SDL_GetError()) ?? string.Empty;
}
