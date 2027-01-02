namespace Diligent.Editor.App;

using System;
using System.Collections.Generic;
using Diligent.RHI;
using Diligent.RHI.Capture;

public enum WindowCaptureState
{
    /// Requested; the window has not drawn and written it yet.
    Pending,

    /// The PNG is at Path, Width by Height.
    Written,

    /// The copy or the write failed, or the window closed first (the log says why).
    Failed,
}

/// One window to capture: the shell window's id, whether it is the main window, the PNG.
public readonly struct WindowShotRequest
{
    public WindowShotRequest(uint window, bool main, string path)
    {
        Window = window;
        Main = main;
        Path = path;
    }

    public uint Window { get; }

    public bool Main { get; }

    public string Path { get; }
}

/// Where one requested capture stands.
public sealed class WindowShot
{
    public uint Window;

    public bool Main;

    public string Path = string.Empty;

    public WindowCaptureState State = WindowCaptureState.Pending;

    public uint Width;

    public uint Height;
}

/// Screenshots of the editor's windows, each as the user sees it, UI included: the --screenshot
/// flag, the editor_screenshot tool and View &gt; Screenshot Editor.
///
/// One capture per window id, kept across requests so its readback buffer is made once. The
/// application arms a request, records the copy in each armed window's frame after its UI has drawn,
/// and writes the PNGs on the next update once the GPU has run the copies.
public sealed class EditorWindowCapture
{
    private readonly List<Slot> m_slots = [];

    /// The latest request's slots, in the order it asked for them. Borrowed from m_slots.
    private readonly List<Slot> m_requested = [];

    /// Some requested capture still waits for its window.
    public bool Busy
    {
        get
        {
            foreach (Slot slot in m_requested)
            {
                if (slot.Shot.State == WindowCaptureState.Pending)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// Arms one capture per request, replacing any earlier request.
    public void Request(ReadOnlySpan<WindowShotRequest> requests)
    {
        m_requested.Clear();
        foreach (WindowShotRequest request in requests)
        {
            Slot slot = SlotFor(request.Window);
            slot.Shot.Window = request.Window;
            slot.Shot.Main = request.Main;
            slot.Shot.Path = request.Path;
            slot.Shot.State = WindowCaptureState.Pending;
            slot.Shot.Width = 0;
            slot.Shot.Height = 0;
            slot.Capture.Request(request.Path);
            m_requested.Add(slot);
        }
    }

    /// The latest request's captures, in the order they were requested. Borrowed until the next
    /// request.
    public void Shots(List<WindowShot> outShots)
    {
        ArgumentNullException.ThrowIfNull(outShots);
        outShots.Clear();
        foreach (Slot slot in m_requested)
        {
            outShots.Add(slot.Shot);
        }
    }

    /// From window `windowId`'s frame, after its UI has drawn: records the copy of its backbuffer
    /// when a capture of it is armed.
    public void Record(IDevice device, ICommandEncoder encoder, uint windowId,
        TextureHandle backbuffer, TextureFormat format, uint width, uint height)
    {
        foreach (Slot slot in m_requested)
        {
            if ((slot.Window != windowId) || !slot.Capture.Armed)
            {
                continue;
            }

            if (!slot.Capture.Record(device, encoder, backbuffer, format, width, height))
            {
                // Logged by the capture.
                slot.Shot.State = WindowCaptureState.Failed;
            }
        }
    }

    /// The next update: writes the copies recorded last frame. A one-off, so it waits for the whole
    /// GPU once, then maps and writes each.
    public void Complete(IDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        bool waited = false;
        foreach (Slot slot in m_requested)
        {
            if (!slot.Capture.Recorded)
            {
                continue;
            }

            if (!waited)
            {
                device.WaitIdle();
                waited = true;
            }

            Diligent.Image.Image written = new Diligent.Image.Image();
            bool saved = slot.Capture.Complete(device, written).IsOk;
            slot.Shot.State = saved ? WindowCaptureState.Written : WindowCaptureState.Failed;
            slot.Shot.Width = written.Width;
            slot.Shot.Height = written.Height;
        }
    }

    /// A requested window that is no longer open never draws: its capture fails.
    public void FailMissing(ReadOnlySpan<uint> openWindows)
    {
        foreach (Slot slot in m_requested)
        {
            if (slot.Shot.State != WindowCaptureState.Pending)
            {
                continue;
            }

            bool open = false;
            foreach (uint id in openWindows)
            {
                open |= id == slot.Window;
            }

            if (!open)
            {
                slot.Shot.State = WindowCaptureState.Failed;
            }
        }
    }

    /// Drops the readback buffers, while the device lives (the application's shutdown).
    public void Release(IDevice device)
    {
        foreach (Slot slot in m_slots)
        {
            slot.Capture.Release(device);
        }
    }

    private Slot SlotFor(uint windowId)
    {
        foreach (Slot slot in m_slots)
        {
            if (slot.Window == windowId)
            {
                return slot;
            }
        }

        Slot made = new Slot { Window = windowId };
        m_slots.Add(made);
        return made;
    }

    private sealed class Slot
    {
        public uint Window;

        public WindowShot Shot { get; } = new WindowShot();

        public ScreenshotCapture Capture { get; } = new ScreenshotCapture();
    }
}
