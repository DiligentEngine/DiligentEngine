using Diligent.Core;

namespace Particles;

/// One recorded point along a particle's trail.
public struct TrailPoint
{
    public Float3 Position = new Float3(0, 0, 0);
    public float Width;
    public Float4 Color = new Float4(1, 1, 1, 1);

    /// The system's own time when this was recorded, which is what the fade is measured from.
    public float RecordTime;

    public TrailPoint()
    {
    }
}
