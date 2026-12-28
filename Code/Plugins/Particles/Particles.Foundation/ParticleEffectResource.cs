using System;
using Diligent.Core.Serialization;
using Diligent.Materials;
using Diligent.Resource;

namespace Particles;

/// The cooked effect, which is BOTH the record and the runtime product: there is no GPU
/// transform to do, so what is stored is what is played. A component makes its own instance
/// over this effect.
///
/// Describes ITSELF rather than carrying [Serialized]: the effect is a graph of systems
/// holding polymorphic module lists, which is not a field walk, and the systems' bound
/// references are runtime state that must not reach the record.
public sealed class ParticleEffectResource : ISerializable
{
    public static readonly ulong TypeId =
        Diligent.Core.Serialization.TypeId.Of("Particles.ParticleEffectResource");

    /// One: curves of Core's keys and gradients, and size over lifetime as size, separateAxes
    /// and sizeY. Two (2026-10-29): each system its sub-emitters, no effect-level links. Three:
    /// each system its stretch scale. Four: each emitter its start delay. Five: each system its
    /// offset. Six: each system its depth bias. Seven: the lifetime colour curves scale the start
    /// colour. Eight: a flipbook's random start. Nine: a sub-emitter's Every. Ten: a trail's
    /// texture mode. Eleven: each system its distortion settings. A product from before is refused rather than misread, and cooked again (the
    /// builder's version moved).
    public const uint DataVersion = 11;

    public ParticleEffect Effect { get; } = new ParticleEffect();

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        // A read APPENDS, so a reused resource is emptied first.
        if (ar.Mode == SerializeMode.Read)
        {
            Effect.Clear();
        }

        VersionedPayload.Begin(ar, TypeId, DataVersion);
        if (ar.IsPayloadOk)
        {
            ParticleEffectSerialization.SerializeEffect(ar, Effect);
        }

        VersionedPayload.End(ar);
    }

    /// Binds each system's texture, mesh and materials through `manager`.
    ///
    /// Shared by the cooked factory and by an editor preview, which binds an in-memory resource
    /// built from the authored effect, so a preview draws what a cooked load would. Each bind
    /// RECORDS a dependency edge, which is what makes re-cooking a referenced asset reload this
    /// effect; the reference follows it.
    public void ResolveReferences(ResourceManager manager)
    {
        for (int s = 0; s < Effect.SystemCount; s++)
        {
            ParticleSystem system = Effect.GetSystem(s)!;
            system.TextureRef.Bind(manager);
            system.MeshRef.Bind(manager);

            // A nil slot stays unbound rather than being dropped, so the list keeps lining up
            // with the submesh indices.
            for (int m = 0; m < system.MaterialRefs.Count; m++)
            {
                Ref<Material> material = system.MaterialRefs[m];
                material.Bind(manager);
                system.MaterialRefs[m] = material;
            }
        }
    }
}
