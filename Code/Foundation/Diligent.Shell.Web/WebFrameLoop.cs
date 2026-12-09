using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Shell.Web;

/// The browser's frame cadence, handed to requestAnimationFrame.
///
/// THE CADENCE POLICY IS NOT HERE. What a frame does, and when the run ends, belongs to
/// `Runtime.Web`'s WebRunner, exactly as the blocking wall clock loop belongs to the desktop
/// runtime rather than to `Shell.SDL3`; WebShell's own comment says so. What is here is only
/// typed access to the two emscripten entry points that cadence is built from, which live beside
/// the shell's other twenty three imports because that is where the header is bound.
///
/// So there is ONE declaration of them rather than a copy per host, and a host that wants frames
/// without the full runtime (the WebTriangle sample) can take them directly.
///
/// The Beef sample reached `EmscriptenHtml5` directly, which is public there. Here that class is
/// internal, because a host has no business with twenty five raw entry points; it gets these two.
public static unsafe class WebFrameLoop
{
    /// The callback the browser drives, kept alive for as long as the loop runs. A collected
    /// delegate would leave the browser calling freed code.
    private static Action? s_frame;

    private static GCHandle s_handle;

    /// Hands `frame` to the browser, which calls it once per animation frame until Cancel.
    ///
    /// Returns at once: the browser owns the cadence, so nothing after this runs until the next
    /// frame. A host's Main therefore ENDS here rather than looping.
    ///
    /// Replaces any previous loop. Off browser it does nothing and answers false, so a desktop
    /// host is not left believing frames are coming.
    public static bool Run(Action frame)
    {
        ArgumentNullException.ThrowIfNull(frame);

        if (!OperatingSystem.IsBrowser())
        {
            return false;
        }

        Cancel();
        s_frame = frame;
        s_handle = GCHandle.Alloc(frame);
        EmscriptenHtml5.SetMainLoopArg(&OnFrame, null, 0, 0);
        return true;
    }

    /// Stops the loop. Safe to call when none is running, and safe to call FROM the frame, which
    /// is how a host exits: the browser finishes the current callback either way.
    public static void Cancel()
    {
        if (OperatingSystem.IsBrowser() && (s_frame != null))
        {
            EmscriptenHtml5.CancelMainLoop();
        }

        s_frame = null;
        if (s_handle.IsAllocated)
        {
            s_handle.Free();
        }
    }

    /// The userData is unused: one loop at a time, so the delegate is held in a static rather
    /// than round tripped through a handle. Keeping the signature emscripten expects anyway,
    /// because that is what the registration takes.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnFrame(void* userData) => s_frame?.Invoke();
}
