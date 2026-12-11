using System;
using System.Collections.Generic;
using Diligent.Scenes;
using Diligent.Sequencing.Resource;

namespace Diligent.Engine.Sequencing;

/// The sequence components of a scene: starts and stops their plays in the scene's SequenceSystem,
/// just before it steps them.
public sealed class SequenceComponentManager : ResourceBindingComponentManager<SequenceComponent>
{
    /// Just before the SequenceSystem (-99), so a play started here steps this frame; with the
    /// first gameplay systems after the behaviors (-110).
    public const int SequenceComponentUpdateOrder = -100;

    public override int UpdateOrder => SequenceComponentUpdateOrder;

    public override bool IsSimulationOnly => true;

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A sequence drives its targets by reflection by design; see open question 6.")]
    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if ((phase != ScenePhase.Update) || (Scene == null))
        {
            return;
        }

        SequenceSystem? system = Scene.GetSystem<SequenceSystem>();
        ForEach((ref SequenceComponent component, EntityHandle owner) =>
        {
            if (!Scene.IsEffectivelyActive(owner))
            {
                return;
            }

            // A play that has ended leaves the system; forget it here too.
            if ((component.PlayId != 0)
                && ((system == null) || (system.Find(component.PlayId) == null)))
            {
                component.PlayId = 0;
            }

            if (component.StopPending)
            {
                component.StopPending = false;
                StopPlay(ref component);
            }

            if (component.StartPending || (component.Autoplay && !component.Autoplayed))
            {
                component.StartPending = false;
                component.Autoplayed = true;
                Start(ref component, owner);
            }
        });
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A sequence drives its targets by reflection by design; see open question 6.")]
    public override void OnEntityDestroyed(EntityHandle entity)
    {
        if (Has(entity))
        {
            StopPlay(ref Get(entity));
        }

        base.OnEntityDestroyed(entity);
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A sequence drives its targets by reflection by design; see open question 6.")]
    public override void OnEntityActiveChanged(EntityHandle entity, bool active)
    {
        if (active)
        {
            return;
        }

        if (Has(entity))
        {
            StopPlay(ref Get(entity));
        }
    }

    public override void OnSceneStopped() =>

        // The system stops every play itself; the components only forget theirs, so the next run
        // autoplays again.
        ForEach((ref SequenceComponent component, EntityHandle owner) =>
        {
            component.PlayId = 0;
            component.StartPending = false;
            component.StopPending = false;
            component.Autoplayed = false;
        });

    protected override void OnComponentCreated(ref SequenceComponent component,
        EntityHandle entity) => component.Cast = [];

    protected override void OnComponentDestroyed(ref SequenceComponent component,
        EntityHandle entity) => component.Cast = null;

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A sequence drives its targets by reflection by design; see open question 6.")]
    private void Start(ref SequenceComponent component, EntityHandle owner)
    {
        StopPlay(ref component);
        SequenceSystem? system = Scene!.GetSystem<SequenceSystem>();
        SequenceResource? resource = component.Sequence.Get;
        if ((system == null) || (resource == null))
        {
            return;
        }

        Scene scene = Scene;
        float speed = component.Speed;
        bool loop = component.Loop;
        List<SequenceCastEntry> cast = component.Cast ?? [];
        component.PlayId = system.Play(resource, component.Sequence.Id, component.Finish, owner,
            component.Sequence.Handle,
            play =>
            {
                play.Speed = MathF.Max(0.0f, speed);
                play.Loop = loop;
                foreach (SequenceCastEntry entry in cast)
                {
                    _ = play.Bind(entry.Name,
                        entry.Self ? owner : scene.FindEntity(entry.Entity.Id));
                }
            });
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A sequence drives its targets by reflection by design; see open question 6.")]
    private void StopPlay(ref SequenceComponent component)
    {
        if (component.PlayId == 0)
        {
            return;
        }

        Scene!.GetSystem<SequenceSystem>()?.Stop(component.PlayId);
        component.PlayId = 0;
    }
}
