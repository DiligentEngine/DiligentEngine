namespace Particles;

using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

/// Attaches a particle effect to an entity.
///
/// TWO ways in. Code hands over an effect it owns, which is what a sample or a test does.
/// Authoring binds a cooked one by id, and the component then CLONES it: two entities running
/// the same effect must not share live particle state, and a clone is what keeps their
/// emitters independent.
///
/// The instance, the clone and the caches are the MANAGER'S to make and drop, as they were when
/// a component could not own heap data at all: the manager is still where an attach and a
/// destroy happen.
[SerializableComponent("particle_effect", 4, 1)]
[DisplayName("Particle Effect")]
[Category("Effects")]
[Description("Plays a particle effect at the entity: billboards, trails, meshes or lights.")]
public struct ParticleEffectComponent : ISerializable, IComponentResources
{
    /// BORROWED on the code path, and the clone below on the authored one. Code only.
    [Hidden]
    public ParticleEffect? Effect;

    /// The runtime simulation, created when an effect attaches.
    [Hidden]
    public ParticleEffectInstance? Instance;

    /// The billboard atlas, BORROWED. Invalid draws the renderer's soft dot.
    [Hidden]
    public TextureViewHandle Texture = TextureViewHandle.Invalid;

    /// A mesh mode system draws this per particle through the instanced mesh path. The
    /// COMPONENT's mesh wins over the effect's, which is what makes it a per placement
    /// override.
    public Ref<StaticMesh> Mesh = new Ref<StaticMesh>(Guid.Empty);

    public Ref<Material> Material = new Ref<Material>(Guid.Empty);

    public float MeshScale = 1.0f;

    /// How large this placement draws its particles against the effect's own sizes: one hit
    /// effect, scaled up on a large target and down on a small one, without a second asset.
    /// Billboards, mesh particles and trail widths alike; where they go is the emitter's.
    [Description("How large this placement draws its particles, against the effect's own sizes.")]
    public float SizeScale = 1.0f;

    /// A light mode system adds a point light per particle, capped, so particles illuminate
    /// what is around them. The intensity scales with the particle's alpha, so a light fades
    /// out with the particle rather than snapping off; the range is per emitter.
    public float LightIntensity = 4.0f;

    public float LightRange = 4.0f;

    public bool Visible = true;

    /// Billboards and trails drawn AFTER tonemap, in their authored colours, sorted among the Post
    /// Tonemap sprites: a board's effects over pictures that keep their painted colours. Still
    /// hidden behind the scene. Mesh systems keep their material's pass, and a distorting system
    /// its own.
    [DisplayName("Post Tonemap")]
    [Description("Draws the billboards and trails after tone mapping, in their authored colours, sorted with the Post Tonemap sprites. Still hidden behind the scene.")]
    public bool PostTonemap;

    /// Emits as soon as the effect attaches. Off, it waits for Play: an attack's effect that
    /// starts idle.
    [Description("Emits as soon as the effect loads. Off, it waits for Play.")]
    public bool AutoPlay = true;

    /// What Play, Stop or Restart last asked for. Kept so that a call made before the effect
    /// attaches (from a behaviour's start) or across a re-attach (a reload) still holds.
    [Hidden]
    public ParticlePlayRequest PlayRequest;

    // ---- the cooked path ----

    public Ref<ParticleEffectResource> EffectAsset = new Ref<ParticleEffectResource>(Guid.Empty);

    /// This component's OWN clone, which the instance simulates.
    [Hidden]
    public ParticleEffect? OwnedEffect;

    /// What the clone was made from, compared by reference so a pick or a reload re attaches.
    [Hidden]
    public ParticleEffectResource? AttachedResource;

    /// Keeps AttachedResource loaded while it is attached from EffectAsset (the extract reads it
    /// every frame), whatever EffectAsset names meanwhile; null when attached otherwise.
    [Hidden]
    public ResourceHold? AttachedHold;

    /// Runtime scratch, never serialized: the resolved per system materials, refreshed at
    /// extract so a mesh system's render data can borrow a stable per submesh array for the
    /// frame. This mirrors the mesh component's own material cache, and for the same reason: a
    /// late cook heals rather than staying null until the scene is reopened.
    [Hidden]
    public List<List<Material?>>? EffectMaterialCache;

    public ParticleEffectComponent()
    {
    }

    public void ResolveResources(ResourceManager manager)
    {
        EffectAsset.Bind(manager);
        Mesh.Bind(manager);
        Material.Bind(manager);
    }

    /// The references and the tunables persist. The live instance, the clone and the raw view
    /// are runtime only.
    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "effect", ref EffectAsset.Id);
        SerializeValue(ar, "mesh", ref Mesh.Id);
        SerializeValue(ar, "material", ref Material.Id);
        SerializeValue(ar, "meshScale", ref MeshScale);
        SerializeValue(ar, "lightIntensity", ref LightIntensity);
        SerializeValue(ar, "lightRange", ref LightRange);
        SerializeValue(ar, "visible", ref Visible);

        // Data version 2: autoPlay; a version 1 record reads as playing.
        if ((ar.Mode == SerializeMode.Write) || (ar.Version >= 2))
        {
            SerializeValue(ar, "autoPlay", ref AutoPlay);
        }

        // Data version 3: sizeScale; an earlier record draws the effect's own sizes.
        if ((ar.Mode == SerializeMode.Write) || (ar.Version >= 3))
        {
            SerializeValue(ar, "sizeScale", ref SizeScale);
        }

        // Data version 4: postTonemap; an earlier record draws before the tone map.
        if ((ar.Mode == SerializeMode.Write) || (ar.Version >= 4))
        {
            SerializeValue(ar, "postTonemap", ref PostTonemap);
        }
    }
}

/// What a particle effect's player last asked of it.
public enum ParticlePlayRequest : byte
{
    /// Nothing yet: the component's AutoPlay decides.
    None,
    Play,
    Stop,
}
