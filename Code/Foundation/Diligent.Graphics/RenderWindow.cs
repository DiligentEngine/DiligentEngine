using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Profiling;
using Diligent.RHI;
using Diligent.Shell;

namespace Diligent.Graphics;

/// One window's presentation target: its surface, its swap chain, and a per frame ring of command
/// pools and fences.
///
/// Created and destroyed at runtime through the GraphicsDevice that made it, which is what makes a
/// detachable window possible. The main window is simply the first one.
public sealed class RenderWindow : IDisposable
{
    private readonly GraphicsDevice m_device;
    private readonly IWindow m_window;

    /// One per frame in flight, all owned.
    private readonly List<ICommandPool?> m_pools = [];
    private readonly List<IFence?> m_fences = [];
    private readonly List<ulong> m_fenceValues = [];

    private ISurface? m_surface;
    private ISwapChain? m_swapChain;

    /// What the swap chain is made as, again after Suspend.
    private RenderWindowDesc m_desc;

    private uint m_width;
    private uint m_height;

    /// Out of date, or its rebuild failed: the swap chain is made again before the next acquire.
    private bool m_rebuild;

    private IRenderWindowData? m_data;

    /// Takes ownership of the RHI objects handed in. Built only by
    /// GraphicsDevice.CreateRenderWindow, which is what sizes the rings.
    public RenderWindow(GraphicsDevice device, IWindow window, RenderWindowDesc desc,
        ISurface? surface, ISwapChain? swapChain, List<ICommandPool> pools, List<IFence> fences)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(pools);
        ArgumentNullException.ThrowIfNull(fences);

        m_device = device;
        m_window = window;
        m_desc = desc;
        m_surface = surface;
        m_swapChain = swapChain;
        m_pools.AddRange(pools);
        m_fences.AddRange(fences);
        for (int i = 0; i < m_fences.Count; i++)
        {
            m_fenceValues.Add(0);
        }

        m_width = window.PixelWidth;
        m_height = window.PixelHeight;
    }

    public IWindow Window => m_window;

    /// Null while suspended.
    public ISwapChain? Swap => m_swapChain;

    public bool IsSuspended => m_swapChain == null;

    /// The present mode its swap chain is made in (vsync, or uncapped with or without tearing).
    public PresentMode PresentMode => m_desc.PresentMode;

    /// The typed payload, OWNED: setting a second one disposes the first, and the window disposes
    /// what it holds.
    public IRenderWindowData? Data
    {
        get => m_data;

        set
        {
            if (ReferenceEquals(m_data, value))
            {
                return;
            }

            (m_data as IDisposable)?.Dispose();
            m_data = value;
        }
    }

    /// Lets go of the surface and swap chain, once the GPU is done with them: the app is going to
    /// the background, where a phone's platform takes the window's surface away. The next frame
    /// makes them again from the window's native handle as it is then, or, while the window has
    /// none, is skipped, and so on until it has one.
    public void Suspend()
    {
        IDevice? device = m_device.Raw;
        if ((device == null) || (m_swapChain == null))
        {
            return;
        }

        device.WaitIdle();
        device.DestroySwapChain(ref m_swapChain);
        if (m_surface != null)
        {
            device.DestroySurface(ref m_surface);
        }
    }

    /// Makes the swap chain again in mode, at once, so a preference applies without a restart.
    /// False when the device would not make one in it (a surface without the mode, a driver
    /// without tearing): the window goes on in the mode it had. A suspended or zero-sized window
    /// takes the mode when its swap chain is next made.
    public bool SetPresentMode(PresentMode mode)
    {
        if (mode == m_desc.PresentMode)
        {
            return true;
        }

        PresentMode previous = m_desc.PresentMode;
        m_desc.PresentMode = mode;

        // Suspended, or a window with no pixels (minimized) that no swap chain can be made for:
        // the next frame makes it in the new mode when it can.
        if ((m_swapChain == null) || (m_window.PixelWidth == 0) || (m_window.PixelHeight == 0))
        {
            Suspend();
            return true;
        }

        // Waits for the GPU, then lets the old chain and its surface go.
        Suspend();
        if (m_device.MakePresentation(m_window, m_desc, out m_surface, out m_swapChain))
        {
            m_width = m_window.PixelWidth;
            m_height = m_window.PixelHeight;
            m_rebuild = false;
            return true;
        }

        // Refused: made again in the mode it had. Should that fail too, the window is left
        // suspended and the next frame tries again, as after the app returns to view.
        m_desc.PresentMode = previous;
        if (m_device.MakePresentation(m_window, m_desc, out m_surface, out m_swapChain))
        {
            m_width = m_window.PixelWidth;
            m_height = m_window.PixelHeight;
            m_rebuild = false;
        }

        return false;
    }

    /// Polls the window's size and rebuilds the swap chain when it changed, or when it went out of
    /// date at the same size, returning whether it did. A rebuild that fails keeps the old chain
    /// and its size, and is tried again at the next frame.
    ///
    /// POLLED rather than event driven, so a host needs no event handler and a window manager that
    /// resizes without telling anyone still works.
    public bool SyncSize()
    {
        // Suspended: BeginFrame makes the swap chain at the window's size.
        if (m_swapChain == null)
        {
            return false;
        }

        uint width = m_window.PixelWidth;
        uint height = m_window.PixelHeight;
        if ((width == 0) || (height == 0))
        {
            return false;
        }

        if ((width == m_width) && (height == m_height) && !m_rebuild)
        {
            return false;
        }

        // The old back buffers may still be in flight, and resizing frees them.
        m_device.Raw!.WaitIdle();
        m_rebuild = m_swapChain.Resize(width, height).IsError;
        if (m_rebuild)
        {
            return false;
        }

        m_width = width;
        m_height = height;
        return true;
    }

    /// Waits this ring slot free, acquires the back buffer, and opens an encoder on the slot's
    /// pool.
    ///
    /// An INVALID frame comes back when there is nothing to render into, and the caller simply
    /// skips the window rather than treating it as a failure.
    public FrameContext BeginFrame()
    {
        if (m_window.IsMinimized || (m_window.Width == 0) || (m_window.Height == 0))
        {
            return FrameContext.Skipped();
        }

        // Suspended: make the surface and swap chain again once the window has a native handle. A
        // phone's window has none from when the platform takes its surface until it gives a new
        // one, around when the app comes back.
        if (m_swapChain == null)
        {
            IDevice? raw = m_device.Raw;
            if ((raw == null) || raw.IsLost() || (m_window.Native.Window == 0)
                || !m_device.MakePresentation(m_window, m_desc, out m_surface, out m_swapChain))
            {
                return FrameContext.Skipped();
            }

            m_width = m_window.PixelWidth;
            m_height = m_window.PixelHeight;

            // A new chain, made for the surface as it is now.
            m_rebuild = false;
        }

        // After device loss, stop. Continuing spins through failing acquires and submits, floods
        // the log and stalls the machine. Loss is STICKY, so the window stays dark until the host
        // builds a new device.
        IDevice? device = m_device.Raw;
        if ((device == null) || device.IsLost())
        {
            return FrameContext.Skipped();
        }

        uint frameIndex = m_device.CurrentFrame;

        // Timed apart, as their causes differ: the fence is the GPU still on the frame that last
        // used this slot (ours to fix); the image is the compositor not yet giving one back
        // (vsync, or the display stalled).
        using (GlobalProfiler.ProfileScope("Render.Acquire.Fence"))
        {
            // Guard reuse of this slot: its pool and its back buffer are still the GPU's until the
            // fence this window signalled at this slot has been reached.
            if (m_fenceValues[(int)frameIndex] > 0)
            {
                m_fences[(int)frameIndex]!.Wait(m_fenceValues[(int)frameIndex]);
            }
        }

        // Out of date at the same size (a surface lost, a display change) is told apart from a
        // size change, which SyncSize sees: the chain is made again before the next frame.
        if (m_rebuild)
        {
            _ = SyncSize();
            if (m_rebuild)
            {
                return FrameContext.Skipped();
            }
        }

        using (GlobalProfiler.ProfileScope("Render.Acquire.Image"))
        {
            Result acquired = m_swapChain!.AcquireNextImage();
            if (acquired.TryGetError(out ErrorCode error))
            {
                m_rebuild = error == ErrorCode.OutOfDate;
                return FrameContext.Skipped();
            }
        }

        m_pools[(int)frameIndex]!.Reset();
        if (!m_pools[(int)frameIndex]!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
        {
            return FrameContext.Skipped();
        }

        // The host owns the back buffer's state, so the transition into it happens here rather
        // than in whatever records the contents.
        encoder.TransitionTexture(m_swapChain.CurrentTexture, ResourceState.Undefined,
            ResourceState.RenderTarget);

        FrameContext frame = FrameContext.Skipped();
        frame.Valid = true;
        frame.Window = this;
        frame.FrameIndex = frameIndex;
        frame.Width = m_swapChain.Width;
        frame.Height = m_swapChain.Height;
        frame.PreRotation = m_swapChain.PreRotation;
        bool swaps = ContentFit.TurnSwapsSides(frame.PreRotation);
        frame.WindowWidth = swaps ? frame.Height : frame.Width;
        frame.WindowHeight = swaps ? frame.Width : frame.Height;
        frame.Encoder = encoder;
        frame.Pool = m_pools[(int)frameIndex];

        // EndFrame signals the slot's next value.
        frame.Fence = m_fences[(int)frameIndex];
        frame.FenceValue = m_fenceValues[(int)frameIndex] + 1;
        frame.Backbuffer = m_swapChain.CurrentTexture;
        frame.BackbufferView = m_swapChain.CurrentTextureView;
        frame.BackbufferAlternateView = m_swapChain.CurrentAlternateTextureView;
        return frame;
    }

    /// Transitions the back buffer to Present, submits against this slot's fence, and presents. A
    /// no op for an invalid frame, so a caller need not branch.
    public void EndFrame(ref FrameContext frame)
    {
        if (!frame.Valid || (m_swapChain == null) || (frame.Encoder == null))
        {
            return;
        }

        uint frameIndex = frame.FrameIndex;
        frame.Encoder.TransitionTexture(m_swapChain.CurrentTexture, ResourceState.RenderTarget,
            ResourceState.Present);

        ICommandBuffer commandBuffer = frame.Encoder.Finish();
        m_fenceValues[(int)frameIndex]++;
        ICommandBuffer[] buffers = [commandBuffer];
        m_device.GraphicsQueue.SubmitFrame(buffers, m_swapChain, m_fences[(int)frameIndex]!,
            m_fenceValues[(int)frameIndex]);

        Result presented = m_swapChain.Present(m_device.GraphicsQueue);
        if (presented.TryGetError(out ErrorCode error) && (error == ErrorCode.OutOfDate))
        {
            // Made again before the next acquire.
            m_rebuild = true;
        }

        ICommandEncoder? encoder = frame.Encoder;
        m_pools[(int)frameIndex]!.DestroyEncoder(ref encoder);
        frame.Encoder = null;
    }

    public void Dispose()
    {
        IDevice? device = m_device.Raw;
        if (device != null)
        {
            // Everything below is still referenced by whatever the GPU has in flight.
            device.WaitIdle();

            for (int i = 0; i < m_pools.Count; i++)
            {
                ICommandPool? pool = m_pools[i];
                if (pool != null)
                {
                    device.DestroyCommandPool(ref pool);
                    m_pools[i] = pool;
                }
            }

            for (int i = 0; i < m_fences.Count; i++)
            {
                IFence? fence = m_fences[i];
                if (fence != null)
                {
                    device.DestroyFence(ref fence);
                    m_fences[i] = fence;
                }
            }

            if (m_swapChain != null)
            {
                device.DestroySwapChain(ref m_swapChain);
            }

            if (m_surface != null)
            {
                device.DestroySurface(ref m_surface);
            }
        }

        (m_data as IDisposable)?.Dispose();
        m_data = null;
    }
}
