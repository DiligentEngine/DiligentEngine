namespace Diligent.Shell.SDL3;

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using global::SDL3;

/// One dialog SDL has been asked to show, and everything it must outlive the call for.
///
/// A dialog is asynchronous, so the callback, the filter strings and the default path all
/// have to survive past the Show that started it. This owns them and frees them once SDL
/// has called back.
public sealed unsafe class PendingDialog : IDisposable
{
    private readonly SDL3DialogService m_owner;
    private readonly Action<string[]> m_callback;

    /// The unmanaged strings SDL keeps pointers into, and the filter array itself.
    private readonly List<IntPtr> m_strings = [];
    private IntPtr m_filters;
    private readonly int m_filterCount;
    private IntPtr m_defaultPath;

    /// The result, carried to the main thread.
    private readonly List<string> m_paths = [];

    /// What SDL's `void* userdata` actually is: a handle to this object. The Beef passed the
    /// object pointer itself, which a managed heap does not allow here, so a pinned handle
    /// stands in and the trampoline resolves it back.
    private GCHandle m_self;

    public PendingDialog(SDL3DialogService owner, Action<string[]> callback,
        ReadOnlySpan<FileFilter> filters, string defaultPath)
    {
        m_owner = owner;
        m_callback = callback;
        m_defaultPath = string.IsNullOrEmpty(defaultPath)
            ? IntPtr.Zero
            : Marshal.StringToCoTaskMemUTF8(defaultPath);

        m_filterCount = filters.Length;
        if (m_filterCount > 0)
        {
            // SDL keeps the pointers rather than copying, so the strings live here for as
            // long as the dialog does.
            m_filters = Marshal.AllocCoTaskMem(m_filterCount * sizeof(SDL_DialogFileFilter));
            SDL_DialogFileFilter* slots = (SDL_DialogFileFilter*)m_filters;
            for (int i = 0; i < m_filterCount; i++)
            {
                IntPtr name = Marshal.StringToCoTaskMemUTF8(filters[i].Name ?? string.Empty);
                IntPtr pattern =
                    Marshal.StringToCoTaskMemUTF8(filters[i].Pattern ?? string.Empty);
                m_strings.Add(name);
                m_strings.Add(pattern);
                slots[i].name = (byte*)name;
                slots[i].pattern = (byte*)pattern;
            }
        }

        m_self = GCHandle.Alloc(this);
    }

    public SDL_DialogFileFilter* SdlFilters => (SDL_DialogFileFilter*)m_filters;

    public int FilterCount => m_filterCount;

    /// What SDL is handed as its user data, and what the trampoline turns back into this.
    public void* UserData => (void*)GCHandle.ToIntPtr(m_self);

    /// Null rather than an empty string, which is how SDL spells "no preference".
    public byte* DefaultPathOrNull => (byte*)m_defaultPath;

    /// What the user chose; empty when they cancelled. Filled where SDL calls back.
    public List<string> Paths => m_paths;

    /// The pending dialog a user data pointer names.
    public static PendingDialog? FromUserData(void* userData) =>
        (userData == null)
            ? null
            : GCHandle.FromIntPtr((IntPtr)userData).Target as PendingDialog;

    /// Runs the callback and retires, on the main thread: SDL is finished with this dialog
    /// either way, whether the user chose something or cancelled.
    public void Complete()
    {
        m_callback?.Invoke([.. m_paths]);
        m_owner.Retire(this);
    }

    public void Dispose()
    {
        foreach (IntPtr text in m_strings)
        {
            Marshal.FreeCoTaskMem(text);
        }

        m_strings.Clear();

        if (m_filters != IntPtr.Zero)
        {
            Marshal.FreeCoTaskMem(m_filters);
            m_filters = IntPtr.Zero;
        }

        if (m_defaultPath != IntPtr.Zero)
        {
            Marshal.FreeCoTaskMem(m_defaultPath);
            m_defaultPath = IntPtr.Zero;
        }

        if (m_self.IsAllocated)
        {
            m_self.Free();
        }
    }
}
