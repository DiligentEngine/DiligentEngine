namespace Diligent.RenderGraph;

/// What kind of work a pass does, which decides the queue it can run on and the encoder it is
/// given.
public enum RGPassType : byte
{
    Render,
    Compute,
    Copy,
}
