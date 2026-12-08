using Diligent.Core;

namespace Diligent.Render;

/// A probe that needs capturing this frame.
///
/// The capture loop renders the six faces into the slot's layers and then marks it captured.
/// The scene is carried because a frame can render several side by side, and a probe must be
/// captured from ITS OWN scene's geometry rather than whichever happens to be current.
public struct ProbeCaptureTask
{
    public uint Slot = 0;
    public Float3 Center = new Float3(0, 0, 0);

    /// Borrowed: the frame owns it.
    public ExtractedScene? Scene = null;

    public ProbeCaptureTask()
    {
    }

    public ProbeCaptureTask(uint slot, Float3 center, ExtractedScene? scene)
    {
        Slot = slot;
        Center = center;
        Scene = scene;
    }
}
