using Diligent.Core;

namespace Particles;

/// One particle's place in its trail ring buffer.
public struct ParticleTrailState
{
    /// Where the newest point sits. Writes advance it.
    public int Head;

    public int Count;
    public float LastRecordTime;
    public Float3 LastPosition = new Float3(0, 0, 0);

    public ParticleTrailState()
    {
    }

    public void Clear()
    {
        Head = 0;
        Count = 0;
        LastRecordTime = 0.0f;
        LastPosition = Float3.Zero;
    }
}
