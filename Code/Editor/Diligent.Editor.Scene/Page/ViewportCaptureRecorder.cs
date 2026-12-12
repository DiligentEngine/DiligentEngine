using Diligent.RHI;
using Diligent.RHI.Capture;

namespace Diligent.Editor.Scene;

/// A page's viewport capture, the three steps every capturing page takes: Request arms it, Record
/// copies the composed colour target once the page's frame is fully drawn (from
/// OnAfterSceneRender), and Complete writes the PNG on the next update, once the GPU has run the
/// copy. The scene page and the Game page both capture through one of these; State says where the
/// latest request stands.
public sealed class ViewportCaptureRecorder
{
    private readonly ScreenshotCapture m_screenshot = new ScreenshotCapture();
    private readonly ViewportCapture m_state = new ViewportCapture();

    /// The latest request. BORROWED by callers.
    public ViewportCapture State => m_state;

    /// A request waits for the next rendered frame.
    public bool Armed => m_screenshot.Armed;

    /// Arms the next Record to write `path`, replacing a pending request.
    public void Request(string path)
    {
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
    /// plays at when the view drew it scaled (reported beside the written size).
    public void Record(IDevice? device, ICommandEncoder? encoder, TextureHandle target,
        TextureFormat format, uint width, uint height, ResourceState targetState,
        uint originX = 0, uint originY = 0, uint renderWidth = 0, uint renderHeight = 0)
    {
        if (!m_screenshot.Armed || (device == null) || (encoder == null))
        {
            return;
        }

        bool scaled = (renderWidth > 0) && (renderHeight > 0)
            && ((renderWidth != width) || (renderHeight != height));
        m_state.RenderWidth = scaled ? renderWidth : 0;
        m_state.RenderHeight = scaled ? renderHeight : 0;
        if (!m_screenshot.Record(device, encoder, target, format, width, height, targetState,
            originX, originY))
        {
            m_state.State = ViewportCaptureState.Failed;
        }
    }

    /// Writes the PNG of a copy recorded last frame. A one off, so it waits for the whole GPU, then
    /// maps and writes.
    public void Complete(IDevice? device)
    {
        if (!m_screenshot.Recorded || (device == null))
        {
            return;
        }

        device.WaitIdle();

        Imaging.Image written = new Imaging.Image();
        m_state.State = m_screenshot.Complete(device, written).IsOk
            ? ViewportCaptureState.Written
            : ViewportCaptureState.Failed;
        m_state.Width = written.Width;
        m_state.Height = written.Height;
    }

    /// Drops the readback buffer; the page calls it on close, while the device lives.
    public void Release(IDevice? device)
    {
        if (device != null)
        {
            m_screenshot.Release(device);
        }
    }
}
