using System;
using System.Collections.Generic;

namespace Diligent.Scenes.Resource;

/// Prefabs that contain instances of other prefabs.
///
/// A nested instance carries TWO layers of customisation, and keeping them apart is the
/// whole difficulty.
///
/// The OWNER's layer is what the person editing the outer prefab changed about the inner
/// one. It travels in the owner's payload as a nested record, and once applied it becomes
/// the nested instance's BASELINE. That is what makes an edit to the outer template
/// propagate: it is not an override, so nothing pins it.
///
/// The SCENE's layer is what somebody changed about this particular placement. It sits on
/// top as ordinary overrides, and it is the only layer a scene file records.
public static class PrefabNesting
{
    /// The prefab instances living INSIDE <paramref name="root"/>'s subtree, and every entity
    /// they own.
    ///
    /// Those entities are excluded when the subtree is captured: a contained instance
    /// persists as a RECORD, so the link survives. Flattening it into plain entities would
    /// quietly turn an instance into a copy, and an edit to the inner prefab would stop
    /// reaching it.
    public static void CollectContained(Scene scene, EntityHandle root,
        List<PrefabInstanceState> outStates, HashSet<Guid> outMembers)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outStates);
        ArgumentNullException.ThrowIfNull(outMembers);

        scene.ForEachPrefabInstance(state =>
        {
            EntityHandle entity = scene.FindEntity(state.RootEntityId);
            if (!entity.IsAssigned || (entity == root))
            {
                return;
            }

            bool inside = false;
            EntityHandle parent = scene.GetParent(entity);
            while (parent.IsAssigned)
            {
                if (parent == root)
                {
                    inside = true;
                    break;
                }

                parent = scene.GetParent(parent);
            }

            if (!inside)
            {
                return;
            }

            outStates.Add(state);
            foreach (Guid live in state.LiveIds)
            {
                _ = outMembers.Add(live);
            }
        });
    }

    /// Re-reads an instance's baselines from what it currently is.
    ///
    /// Run after the OWNER's deltas are applied to a nested instance, which is what turns
    /// the owner's customisation into the baseline. Without it, everything the outer prefab
    /// says about the inner one would read as a scene override: the scene file would record
    /// it, and editing the outer template afterwards would never reach it again.
    public static void RecaptureBaselines(Scene scene, PrefabInstanceState state)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(state);

        state.ComponentBaselines.Clear();

        for (int i = 0; i < state.SourceIds.Count; i++)
        {
            EntityHandle live = scene.FindEntity(state.LiveIds[i]);
            if (!live.IsAssigned)
            {
                continue;
            }

            if (i < state.BaselineTransforms.Count)
            {
                state.BaselineTransforms[i] = scene.GetLocalTransform(live);
            }

            Guid sourceId = state.SourceIds[i];
            scene.ForEachManager(manager =>
            {
                if (!manager.IsSerializable || !manager.HasComponent(live))
                {
                    return;
                }

                PrefabComponentBaseline baseline = new PrefabComponentBaseline
                {
                    SourceEntity = sourceId,
                    TypeId = manager.SerializationTypeId,
                };
                SceneStreamFormat.ComponentToBlob(manager, live, baseline.Blob);
                state.ComponentBaselines.Add(baseline);
            });
        }
    }
}
