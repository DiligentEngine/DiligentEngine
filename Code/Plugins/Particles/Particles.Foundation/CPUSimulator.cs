using System;
using System.Collections.Generic;

namespace Particles;

/// Behaviours in declaration order, on this thread. ORDER MATTERS: drag applied before a
/// force is not the same as after it.
public sealed class CPUSimulator : ParticleSimulator
{
    public override void Simulate(ParticleStreamContainer streams,
        List<ParticleBehavior> behaviors, ref ParticleUpdateContext context)
    {
        ArgumentNullException.ThrowIfNull(behaviors);

        foreach (ParticleBehavior behavior in behaviors)
        {
            behavior.Update(streams, ref context);
        }
    }

    public override int CompactDead(ParticleStreamContainer streams)
    {
        ArgumentNullException.ThrowIfNull(streams);

        return streams.CompactDead();
    }
}
