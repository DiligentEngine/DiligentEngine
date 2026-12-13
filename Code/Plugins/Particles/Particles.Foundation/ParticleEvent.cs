using Diligent.Core;

namespace Particles;

/// What a particle was doing when it triggered a sub emitter, so the child can inherit it.
public struct ParticleEvent
{
    public Float3 Position = new Float3(0, 0, 0);
    public Float3 Velocity = new Float3(0, 0, 0);
    public Float4 Color = new Float4(1, 1, 1, 1);

    public ParticleEvent()
    {
    }
}
