using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Animation;

/// One effect a clip event plays: the event by name, the prefab it spawns, and where.
[Reflect]
public sealed class AnimationEffect : ISerializable
{
    [Description("The clip event that plays it, by name.")]
    public string Event = string.Empty;

    [Description("The prefab it spawns. Give it a Transient component so it goes once it has played.")]
    public Ref<PrefabResource> Prefab = new Ref<PrefabResource>(Guid.Empty);

    [BoneName]
    [Description("The bone it plays at; empty plays it at this entity.")]
    public string Bone = string.Empty;

    [Description("Where it plays from the bone (or this entity), in the bone's space.")]
    public Float3 Offset;

    [Description("On: it moves with the bone (or this entity); off: it stays where it started.")]
    public bool Follow;

    /// Whether a bone it could not find has been reported, so a missing bone warns once.
    [Hidden]
    public bool Warned;

    public AnimationEffect()
    {
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        Serializing.Serialize(ar, "event", ref Event);
        SerializeValue(ar, "prefab", ref Prefab.Id);
        Serializing.Serialize(ar, "bone", ref Bone);
        SerializeValue(ar, "offset", ref Offset);
        SerializeValue(ar, "follow", ref Follow);
    }
}

/// The effects an animated entity's clip events play, as data: event "Hit" spawns the hit's
/// prefab at the hand's bone, with no game code. On the entity whose animator plays the clips (the
/// one that hears "animationEvent"). The clip names the moment; the entity says what it looks like,
/// so one clip serves creatures whose effects and bones differ.
[SerializableComponent("animation_effects")]
[Reflect]
[DisplayName("Animation Effects")]
[Category("Animation")]
[Description("Plays effect prefabs when this entity's clips pass their events, at a bone or at the entity, with no game code.")]
public struct AnimationEffectsComponent : ISerializable, IComponentResources
{
    /// Made and cleared by the manager.
    [Description("Each an effect a clip event plays.")]
    public List<AnimationEffect>? Effects = null;

    public AnimationEffectsComponent()
    {
    }

    public void ResolveResources(ResourceManager manager)
    {
        if (Effects == null)
        {
            return;
        }

        foreach (AnimationEffect effect in Effects)
        {
            effect.Prefab.Bind(manager);
        }
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        Effects ??= [];
        ar.Key("effects");
        SerializeObjectList(ar, Effects);
    }
}

/// Spawns the prefabs clip events play (AnimationEffectsComponent), through the scene's runtime
/// spawn system, as the animation subsystem hands it the frame's events.
///
/// An effect that follows a bone spawns under a pivot that follows it (a bone attachment), so its
/// offset holds in the bone's space; the pivot goes once what it holds has gone. One that stays
/// spawns at the scene's root where the bone stood.
///
/// SIMULATION GATED: clips pass events only while the scene runs.
public sealed class AnimationEffectsComponentManager
    : ResourceBindingComponentManager<AnimationEffectsComponent>
{
    private readonly List<EntityHandle> m_pivots = [];

    public override bool IsSimulationOnly => true;

    /// Plays the effects these clip events name, each on the entity whose clip passed it.
    public void Play(List<ClipEventFired> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        if (Scene == null)
        {
            return;
        }

        foreach (ClipEventFired fired in events)
        {
            if (!Has(fired.Entity))
            {
                continue;
            }

            // The list, not the pool's slot: a spawn may add to this pool and move it.
            List<AnimationEffect>? effects = Get(fired.Entity).Effects;
            if (effects == null)
            {
                continue;
            }

            foreach (AnimationEffect effect in effects)
            {
                if (string.Equals(effect.Event, fired.Name, StringComparison.Ordinal))
                {
                    Spawn(fired.Entity, effect);
                }
            }
        }
    }

    /// The pivots of the effects that follow a bone, while they hold one.
    public int PivotCount => m_pivots.Count;

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if ((phase != ScenePhase.PostUpdate) || (Scene == null))
        {
            return;
        }

        // A pivot whose effect has gone (removed by its transient, or never spawned) goes too.
        for (int i = m_pivots.Count - 1; i >= 0; i--)
        {
            EntityHandle pivot = m_pivots[i];
            if (Scene.IsValid(pivot) && Scene.IsValid(Scene.GetFirstChild(pivot)))
            {
                continue;
            }

            Scene.DestroyEntity(pivot);
            m_pivots.RemoveAt(i);
        }
    }

    protected override void OnComponentCreated(ref AnimationEffectsComponent component,
        EntityHandle entity) =>
        component.Effects = [];

    protected override void OnComponentDestroyed(ref AnimationEffectsComponent component,
        EntityHandle entity) =>
        component.Effects = null;

    private void Spawn(EntityHandle owner, AnimationEffect effect)
    {
        PrefabSpawnSystem? spawner = Scene!.GetSystem<PrefabSpawnSystem>();
        if ((spawner == null) || (effect.Prefab.Id == Guid.Empty))
        {
            return;
        }

        Float4x4 at = Scene.ComposeWorldMatrix(owner);
        bool atBone = false;
        if (effect.Bone.Length != 0)
        {
            BoneAttachmentComponentManager? bones =
                Scene.GetSystem<BoneAttachmentComponentManager>();
            atBone = (bones != null) && bones.TryGetBoneWorld(owner, effect.Bone, out at);
            if (!atBone && !effect.Warned)
            {
                effect.Warned = true;
                GlobalLogger.Log(LogLevel.Warning,
                    $"Animation: effect for '{effect.Event}' on '{Scene.GetEntityName(owner)}' "
                    + $"plays at the entity: no bone '{effect.Bone}' posed");
            }

            if (!atBone)
            {
                at = Scene.ComposeWorldMatrix(owner);
            }
        }

        if (!effect.Follow)
        {
            Transform placed = Transform.FromMatrix(Float4x4.Translation(effect.Offset) * at);
            _ = spawner.Spawn(effect.Prefab, placed.Position, placed.Rotation);
            return;
        }

        if (!atBone)
        {
            _ = spawner.Spawn(effect.Prefab, effect.Offset, owner);
            return;
        }

        // A pivot on the bone, standing there already: its attachment moves it from the next
        // update on.
        EntityHandle pivot = Scene.CreateEntity(effect.Bone);
        Scene.SetParent(pivot, owner);
        Scene.SetLocalTransform(pivot,
            Transform.FromMatrix(at * Inverse(Scene.ComposeWorldMatrix(owner))));
        Scene.GetSystem<BoneAttachmentComponentManager>()!.Add(pivot).Bone = effect.Bone;
        m_pivots.Add(pivot);
        _ = spawner.Spawn(effect.Prefab, effect.Offset, pivot);
    }
}
