namespace Diligent.Editor.Scene;

using Diligent.Core;
using System.Threading.Tasks;
using Diligent.RHI;
using Diligent.RHI.Capture;

/// A page's viewport capture, the steps every capturing page takes: Request arms it, Record copies
/// the composed colour target once the page's frame is fully drawn (from OnAfterSceneRender), and
/// Complete, called every update, reads the copy back once the GPU has run that frame and writes
/// the PNG off the page's thread. The scene page and the Game page both capture through one of
/// these; State says where the latest request stands.
///
/// NOTHING WAITS ON THE PAGE'S THREAD. A capture once waited for the whole GPU and wrote its PNG
/// inside the update, which held a running game for that long: a loop of screenshots showed a
/// fast emitter's particles bunched up per held frame. The frame's own fence says when its copy
/// is done, and the encoding and the file are a worker's.
public sealed class ViewportCaptureRecorder
{
    private readonly ScreenshotCapture m_screenshot = new ScreenshotCapture();
    private readonly ViewportCapture m_state = new ViewportCapture();

    /// The recorded frame's fence and the value it signals once the GPU has run it; null with
    /// no fence, when the copy is waited for with the whole GPU.
    private IFence? m_fence;
    private ulong m_fenceValue;

    /// The PNG being written, and the request it belongs to: a newer request's state is not the
    /// older write's to settle.
    private Task<Result>? m_writing;
    private Diligent.Image.Image? m_written;
    private ulong m_writingRequest;
    private ulong m_request;

    /// The latest request. BORROWED by callers.
    public ViewportCapture State => m_state;

    /// A request waits for the next rendered frame.
    public bool Armed => m_screenshot.Armed;

    /// A copy is recorded and waits for the GPU to run its frame before it is read back.
    public bool Recorded => m_screenshot.Recorded;

    /// Arms the next Record to write `path`, replacing a pending request.
    public void Request(string path)
    {
        m_request++;
        m_state.State = ViewportCaptureState.Pending;
        m_state.Path = path;
        m_state.Width = 0;
        m_state.Height = 0;
        m_state.RenderWidth = 0;
        m_state.RenderHeight = 0;
        m_screenshot.Request(path);
    }

    /// Records the copy of `target` (in `targetState`, where it is left) when a request is armed; a
    /// failure to record is the request's failure, logged by the capture. The PNG is what was
    /// drawn, never resampled; `renderWidth` x `renderHeight` names the resolution the content
    /// plays at when the view drew it scaled (reported beside the written size). `fence` and
    /// `fenceValue` are what the frame signals once the GPU has run it (FrameContext's).
    public void Record(IDevice? device, ICommandEncoder? encoder, TextureHandle target,
        TextureFormat format, uint width, uint height, ResourceState targetState,
        IFence? fence, ulong fenceValue,
        uint originX = 0, uint originY = 0, uint renderWidth = 0, uint renderHeight = 0)
    {
        // A copy still in flight holds the readback: this request waits for a frame after it.
        if (!m_screenshot.Armed || m_screenshot.Recorded || (device == null) || (encoder == null))
        {
            return;
        }

        bool scaled = (renderWidth > 0) && (renderHeight > 0)
            && ((renderWidth != width) || (renderHeight != height));
        m_state.RenderWidth = scaled ? renderWidth : 0;
        m_state.RenderHeight = scaled ? renderHeight : 0;
        m_fence = fence;
        m_fenceValue = fenceValue;
        if (!m_screenshot.Record(device, encoder, target, format, width, height, targetState,
            originX, originY))
        {
            m_state.State = ViewportCaptureState.Failed;
        }
    }

    /// Called every update: reads a recorded copy back once the GPU has run its frame, hands the
    /// PNG to a worker, and settles the request when the worker is done. Never waits.
    public void Complete(IDevice? device)
    {
        Settle(false);
        if (!m_screenshot.Recorded || (device == null))
        {
            return;
        }

        if (m_fence != null)
        {
            if (m_fence.CompletedValue() < m_fenceValue)
            {
                return; // the GPU is still on that frame: next update
            }
        }
        else
        {
            device.WaitIdle();
        }

        Read(device);
    }

    /// Completes whatever is in flight now, waiting for the GPU and the worker: a page closing,
    /// before its readback buffer goes.
    public void Finish(IDevice? device)
    {
        if (m_screenshot.Recorded && (device != null))
        {
            device.WaitIdle();
            Read(device);
        }

        Settle(true);
    }

    /// Drops the readback buffer; the page calls it on close, after Finish, while the device
    /// lives.
    public void Release(IDevice? device)
    {
        if (device != null)
        {
            m_screenshot.Release(device);
        }
    }

    private void Read(IDevice device)
    {
        Diligent.Image.Image image = new Diligent.Image.Image();
        if (!m_screenshot.ReadPixels(device, image).IsOk)
        {
            m_state.State = ViewportCaptureState.Failed;
            return;
        }

        // One write at a time: a later capture's waits for the earlier one's file.
        Settle(true);
        string path = m_screenshot.Path;
        m_written = image;
        m_writingRequest = m_request;
        m_writing = Task.Run(() => ScreenshotCapture.Save(image, path));
    }

    /// Settles the request a finished write belongs to; `wait` waits for one still writing.
    private void Settle(bool wait)
    {
        if ((m_writing == null) || (!wait && !m_writing.IsCompleted))
        {
            return;
        }

        bool saved = m_writing.Result.IsOk;
        if (m_writingRequest == m_request)
        {
            m_state.State = saved ? ViewportCaptureState.Written : ViewportCaptureState.Failed;
            m_state.Width = m_written!.Width;
            m_state.Height = m_written.Height;
        }

        m_writing = null;
        m_written = null;
    }
}
