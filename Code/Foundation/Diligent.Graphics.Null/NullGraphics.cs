using System;
using Diligent.Core;
using Diligent.RHI;
using Diligent.RHI.Null;

namespace Diligent.Graphics.Null;

/// A headless GraphicsDevice over the null RHI.
///
/// A SEPARATE project from the GPU factory so a headless consumer, CI, a server, the tests, links
/// no backend at all. It is also the reference for what a real backend has to provide.
public static class NullGraphics
{
    public static Result<GraphicsDevice> CreateDevice(uint framesInFlight = 2)
    {
        IBackend backend = NullRhi.CreateBackend();

        // Nothing wraps it, so the backend and the inner backend are the same object.
        return GraphicsDevice.FromBackend(backend, backend, framesInFlight);
    }

    /// For a test: the turn a null graphics device's display presents at, as a phone's surface
    /// reports one held away from its natural orientation. A window that asks to pre-rotate
    /// (RenderWindowDesc.PreRotate) and is made after this takes it.
    public static void SetDisplayTurn(GraphicsDevice device, ContentRotation turn)
    {
        ArgumentNullException.ThrowIfNull(device);
        ((NullDevice)device.Raw!).DisplayTurn = turn;
    }
}
