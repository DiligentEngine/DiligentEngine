using System.Collections.Generic;
using Diligent.Core.Reflection;

namespace Particles;

/// The asset: a set of systems, each with its sub-emitter links into the others.
///
/// An effect holds the DEFINITION and, today, the running state too, since a system carries
/// its own streams. An instance drives one effect.
[Reflect]
public sealed class ParticleEffect
{
    private readonly List<ParticleSystem> m_systems = [];

    public string Name;

    public ParticleEffect(string name = "Effect") => Name = name;

    public int SystemCount => m_systems.Count;

    /// Creates and OWNS a system. The caller gets it back to configure.
    public ParticleSystem AddSystem(int maxParticles, ulong seed = 0x9E3779B97F4A7C15UL)
    {
        ParticleSystem system = new ParticleSystem(maxParticles, seed);
        m_systems.Add(system);
        return system;
    }

    /// The systems' sub-emitters follow: one into the removed system does nothing (-1), one into
    /// a system after it names that system's new place.
    public void RemoveSystem(int index)
    {
        if ((index < 0) || (index >= SystemCount))
        {
            return;
        }

        m_systems.RemoveAt(index);
        foreach (ParticleSystem other in m_systems)
        {
            for (int i = 0; i < other.SubEmitters.Count; i++)
            {
                SubEmitterLink link = other.SubEmitters[i];
                if (link.ChildSystemIndex == index)
                {
                    link.ChildSystemIndex = -1;
                }
                else if (link.ChildSystemIndex > index)
                {
                    link.ChildSystemIndex--;
                }

                other.SubEmitters[i] = link;
            }
        }
    }

    /// Drops everything, which is what a reload rebuilds onto.
    public void Clear() => m_systems.Clear();

    public ParticleSystem? GetSystem(int index) =>
        ((index >= 0) && (index < SystemCount)) ? m_systems[index] : null;
}
