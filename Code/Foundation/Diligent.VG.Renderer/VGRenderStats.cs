namespace Diligent.VG.Renderer;

/// What one Render DID with the commands it was handed: how many dispatched, and how many were
/// SKIPPED because the pipeline the command needed was never built.
///
/// A skip is not a failure but a deliberate refusal: a stale batch's winding fans, or a box
/// shadow's quadrant quads, would both draw as flat colour under a substitute pipeline, so not
/// drawing them is the correct outcome. Counting them is what makes that decision testable
/// without looking at pixels.
public struct VGRenderStats
{
    public int Drawn = 0;
    public int Skipped = 0;

    /// Under a clip that leaves nothing of the target: not drawn.
    public int ClippedOut = 0;

    /// Scissors set: one only where the clip is not the one already set.
    public int Scissors = 0;

    /// Offscreen layers drawn (RenderLayers).
    public int Layers = 0;

    public VGRenderStats()
    {
    }
}
