using System;
using Diligent.Core;

namespace Particles;

/// One playing effect: it drives every system and routes the sub emitter events between
/// them.
///
/// The effect is BORROWED, not owned.
public sealed class ParticleEffectInstance
{
    public Float3 Position = new Float3(0, 0, 0);

    /// Which way the effect faces, handed to every system with its position.
    public Quaternion Rotation = Quaternion.Identity;
    public bool IsActive = true;

    private readonly ParticleEffect? m_effect;

    // Where a timed sub-emitter's events are gathered, one link at a time.
    private readonly ParticleEvent[] m_timedEvents = new ParticleEvent[ParticleSystem.MaxEventsPerFrame];

    public ParticleEffectInstance(ParticleEffect? effect) => m_effect = effect;

    public ParticleEffect? Effect => m_effect;

    /// True once every system has stopped emitting AND drained, which is when a one shot
    /// effect can be thrown away.
    public bool IsFinished
    {
        get
        {
            if (m_effect == null)
            {
                return true;
            }

            int count = m_effect.SystemCount;
            for (int i = 0; i < count; i++)
            {
                ParticleSystem system = m_effect.GetSystem(i)!;
                if ((system.AliveCount > 0) || system.Emitter.IsEmitting)
                {
                    return false;
                }
            }

            return true;
        }
    }

    public void Update(float deltaTime, Float3 cameraPosition = default)
    {
        if (!IsActive || (m_effect == null))
        {
            return;
        }

        int count = m_effect.SystemCount;
        for (int i = 0; i < count; i++)
        {
            ParticleSystem system = m_effect.GetSystem(i)!;
            system.Position = Position;
            system.Rotation = Rotation;
            system.Update(deltaTime, cameraPosition);
        }

        // After every system has stepped, so a link sees this frame's events from all of
        // them rather than a mixture of this frame's and last.
        RouteSubEmitterEvents();
    }

    /// Stops emission. Live particles still finish their lives, which is what makes a smoke
    /// plume trail off rather than vanish.
    public void Stop()
    {
        if (m_effect == null)
        {
            return;
        }

        for (int i = 0; i < m_effect.SystemCount; i++)
        {
            m_effect.GetSystem(i)!.Emitter.IsEmitting = false;
        }
    }

    /// Resumes emission and un-pauses the instance. A fresh instance already emits; this is
    /// the counterpart to Stop.
    public void Play()
    {
        IsActive = true;
        if (m_effect == null)
        {
            return;
        }

        for (int i = 0; i < m_effect.SystemCount; i++)
        {
            ParticleEmitter emitter = m_effect.GetSystem(i)!.Emitter;
            if (emitter.CycleDone)
            {
                // A finished one-shot plays again from its start.
                emitter.Reset();
            }

            emitter.IsEmitting = true;
        }
    }

    public void Reset()
    {
        if (m_effect == null)
        {
            return;
        }

        for (int i = 0; i < m_effect.SystemCount; i++)
        {
            m_effect.GetSystem(i)!.Reset();
        }
    }

    // Each system's sub-emitters, from its own births or deaths into the system each names.
    private void RouteSubEmitterEvents()
    {
        int systemCount = m_effect!.SystemCount;

        for (int s = 0; s < systemCount; s++)
        {
            ParticleSystem parent = m_effect.GetSystem(s)!;
            foreach (SubEmitterLink link in parent.SubEmitters)
            {
                // Nothing, or itself: a system spawning into itself would feed its own events
                // back and run away.
                if ((link.ChildSystemIndex < 0) || (link.ChildSystemIndex >= systemCount)
                    || (link.ChildSystemIndex == s))
                {
                    continue;
                }

                ParticleSystem child = m_effect.GetSystem(link.ChildSystemIndex)!;
                ReadOnlySpan<ParticleEvent> events = link.Trigger switch
                {
                    ParticleEventType.OnDeath => parent.DeathEvents,
                    ParticleEventType.OnBirth => parent.BirthEvents,
                    _ => m_timedEvents.AsSpan(0, parent.CollectTimedEvents(link, m_timedEvents)),
                };

                foreach (ParticleEvent fired in events)
                {
                    if (link.Probability < 1.0f)
                    {
                        // A spatial hash rather than the generator: the gate has to be
                        // DETERMINISTIC per event, and drawing here would couple the child's
                        // spawns to however many events the parent happened to produce. From
                        // the bits of the position, which BitConverter reads here where the
                        // Beef took the address of a local float.
                        uint x = (uint)BitConverter.SingleToInt32Bits(fired.Position.X);
                        uint y = (uint)BitConverter.SingleToInt32Bits(fired.Position.Y);
                        uint hash = (x * 73856093U) ^ (y * 19349663U);
                        if ((hash % 1000) / 1000.0f > link.Probability)
                        {
                            continue;
                        }
                    }

                    if (link.InheritPosition)
                    {
                        Float3 velocity = link.InheritVelocity
                            ? fired.Velocity * link.VelocityInheritFactor
                            : Float3.Zero;
                        Float4 color = link.InheritColor
                            ? fired.Color
                            : new Float4(1, 1, 1, 1);
                        child.SpawnAt(link.SpawnCount, fired.Position, velocity, color);
                    }
                    else
                    {
                        child.SpawnImmediate(link.SpawnCount);
                    }
                }
            }
        }
    }
}
