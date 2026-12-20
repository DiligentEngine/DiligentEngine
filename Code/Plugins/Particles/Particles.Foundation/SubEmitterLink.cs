using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Particles;

/// A system's sub-emitter: on its particles' births or deaths, every so often while they live or
/// every so far they travel, it spawns into another system of the effect (a spark that leaves
/// smoke, a shell that bursts, a bolt that sheds sparks).
[DisplayName("Sub-emitter")]
[Reflect]
public struct SubEmitterLink
{
    [Description("When this system's particles spawn it: born, dying, every so long, or every so far")]
    public ParticleEventType Trigger = ParticleEventType.OnDeath;

    /// Seconds between spawns for Interval, world units travelled for Distance.
    [Description("Seconds between spawns, or how far a particle travels between them")]
    [VisibleWhen("Trigger=2,3")]
    public float Every = 0.1f;

    /// Which system of the effect to spawn into. Minus one is a link that does nothing.
    [DisplayName("Into")]
    [Description("The system it spawns into (with Emits off, that system shows only what is spawned)")]
    public int ChildSystemIndex = -1;

    [Range(1, 1000, 1)]
    public int SpawnCount = 1;

    /// The chance of firing at all, so a link can be sparse rather than every particle.
    [Description("The chance it spawns at all, for each particle")]
    [Range(0, 1, 0.01f)]
    public float Probability = 1.0f;

    [Description("Where the particle was; off, where the child system emits")]
    public bool InheritPosition = true;

    [VisibleWhen("InheritPosition")]
    public bool InheritVelocity;

    /// How much of the parent's velocity is carried over, since a child rarely wants all of
    /// it: smoke off a spark drifts rather than flying.
    [DisplayName("Of Its Velocity")]
    [Range(0, 1, 0.01f)]
    [VisibleWhen("InheritVelocity")]
    public float VelocityInheritFactor = 0.5f;

    [VisibleWhen("InheritPosition")]
    public bool InheritColor;

    public SubEmitterLink()
    {
    }

    public static SubEmitterLink Default() => new SubEmitterLink();

    /// Whether it fires while a particle lives rather than once at a birth or a death.
    public bool IsTimed =>
        (Trigger == ParticleEventType.Interval) || (Trigger == ParticleEventType.Distance);

    /// In the effect's `layout`: Every from 8 (older links fire only at births and deaths).
    public void Serialize(ISerializer ar, uint layout = ParticleEffectSerialization.Layout)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.Key("trigger");
        SerializeEnum(ar, ref Trigger);
        SerializeValue(ar, "childSystemIndex", ref ChildSystemIndex);
        SerializeValue(ar, "spawnCount", ref SpawnCount);
        SerializeValue(ar, "probability", ref Probability);
        SerializeValue(ar, "inheritPosition", ref InheritPosition);
        SerializeValue(ar, "inheritVelocity", ref InheritVelocity);
        SerializeValue(ar, "velocityInheritFactor", ref VelocityInheritFactor);
        SerializeValue(ar, "inheritColor", ref InheritColor);
        if (layout >= 8)
        {
            SerializeValue(ar, "every", ref Every);
        }
    }
}
