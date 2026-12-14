using Diligent.Core;

namespace Diligent.Engine.GUI;

/// Where a billboard shows in a view: the point it hangs from (its bottom centre), in the view's
/// pixels, and its scale (its distance scale, times the view's fit to its reference resolution
/// when it scales with the view). Not shown when the point is behind the camera.
public struct GuiBillboardPlacement
{
    public bool Shown = false;

    public Float2 Anchor = new Float2(0.0f, 0.0f);

    public float Scale = 1.0f;

    public GuiBillboardPlacement()
    {
    }
}
