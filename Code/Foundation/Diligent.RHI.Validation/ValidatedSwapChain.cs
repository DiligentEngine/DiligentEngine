using Diligent.Core;

namespace Diligent.RHI.Validation;

/// Watches the acquire, present and resize cycle, which has a strict order that backends enforce
/// with a hang rather than an error.
public sealed class ValidatedSwapChain : ISwapChain
{
    private readonly ISwapChain m_inner;
    private bool m_acquired;

    /// The acquired image's frame went through Queue.SubmitFrame.
    private bool m_frameSubmitted;

    public ValidatedSwapChain(ISwapChain inner) => m_inner = inner;

    public ISwapChain Inner => m_inner;

    public TextureFormat Format => m_inner.Format;

    public uint Width => m_inner.Width;

    public uint Height => m_inner.Height;

    public uint BufferCount => m_inner.BufferCount;

    public uint CurrentImageIndex => m_inner.CurrentImageIndex;

    public TextureHandle CurrentTexture => m_inner.CurrentTexture;

    public TextureViewHandle CurrentTextureView => m_inner.CurrentTextureView;

    public TextureFormat AlternateViewFormat => m_inner.AlternateViewFormat;

    public ContentRotation PreRotation => m_inner.PreRotation;

    public TextureViewHandle CurrentAlternateTextureView => m_inner.CurrentAlternateTextureView;

    /// Acquiring twice without presenting exhausts the chain and blocks, which reads as a hang
    /// rather than a mistake.
    public Result AcquireNextImage()
    {
        if (m_acquired)
        {
            ValidationLog.Warn("SwapChain.AcquireNextImage: an image is already acquired");
        }

        Result result = m_inner.AcquireNextImage();
        if (result.IsOk)
        {
            m_acquired = true;
            m_frameSubmitted = false;
        }

        return result;
    }

    /// Queue.SubmitFrame says the acquired image's frame was submitted; false when no image is
    /// acquired (a frame for an image not acquired).
    public bool NoteFrameSubmitted()
    {
        if (!m_acquired)
        {
            return false;
        }

        m_frameSubmitted = true;
        return true;
    }

    /// Presenting without an acquired image presents whatever was there last.
    public Result Present(IQueue queue)
    {
        if (!m_acquired)
        {
            ValidationLog.Warn("SwapChain.Present: no image has been acquired");
        }
        else if (!m_frameSubmitted)
        {
            // Nothing waited on its acquire or signalled its present.
            ValidationLog.Error(
                "SwapChain.Present: the image's frame was not submitted with Queue.SubmitFrame");
        }

        // UNWRAPPED before forwarding: the inner swap chain casts the queue to its own backend
        // type, and a wrapper fails that cast. Presentation would then silently do nothing, and
        // the next acquire would block forever on an image that was never released.
        Result result = m_inner.Present(Unwrap(queue));
        m_acquired = false;
        return result;
    }

    /// Resizing destroys the back buffers, so doing it while one is held leaves the caller
    /// pointing at freed images. An ERROR rather than a warning: the result is a use after free,
    /// not merely an odd frame.
    public Result Resize(uint width, uint height)
    {
        if (m_acquired)
        {
            ValidationLog.Error("SwapChain.Resize: cannot resize while an image is acquired");
            return ErrorCode.Unknown;
        }

        if ((width == 0) || (height == 0))
        {
            ValidationLog.Error("SwapChain.Resize: dimensions are zero");
            return ErrorCode.Unknown;
        }

        return m_inner.Resize(width, height);
    }

    private static IQueue Unwrap(IQueue queue) =>
        (queue is ValidatedQueue validated) ? validated.Inner : queue;
}
