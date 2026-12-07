using System;
using System.Collections.Generic;

namespace Diligent.Scenes.Resource;

/// Asking what an instance has changed.
///
/// What an inspector needs to mark a field as overridden, and it asks the same question
/// saving does: is this different from the baseline captured at spawn? Deriving the answer
/// rather than reading a flag is what keeps the inspector and the save file agreeing.
public static class PrefabOverrides
{
    /// The instance <paramref name="entityId"/> is a member of, if it is one at all.
    public static bool FindMember(Scene scene, Guid entityId, out PrefabMemberInfo member)
    {
        ArgumentNullException.ThrowIfNull(scene);

        PrefabMemberInfo found = default;
        bool wasFound = false;

        scene.ForEachPrefabInstance(state =>
        {
            if (wasFound)
            {
                return;
            }

            for (int i = 0; i < state.LiveIds.Count; i++)
            {
                if (state.LiveIds[i] != entityId)
                {
                    continue;
                }

                found = new PrefabMemberInfo(state, i);
                wasFound = true;
                return;
            }
        });

        member = found;
        return wasFound;
    }

    /// The baseline for one member's component, or null when the template never gave it one.
    public static PrefabComponentBaseline? FindBaseline(PrefabInstanceState state, Guid sourceId,
        string typeId)
    {
        ArgumentNullException.ThrowIfNull(state);

        foreach (PrefabComponentBaseline baseline in state.ComponentBaselines)
        {
            if ((baseline.SourceEntity == sourceId)
                && string.Equals(baseline.TypeId, typeId, StringComparison.Ordinal))
            {
                return baseline;
            }
        }

        return null;
    }

    /// Whether a member's component differs from what the template gave it.
    ///
    /// Three ways it can: the bytes changed, it was ADDED where the template had none, or
    /// it was REMOVED where the template had one. All three are overrides, and an inspector
    /// that only noticed the first would show a field as clean after somebody deleted it.
    public static bool IsComponentOverridden(Scene scene, PrefabMemberInfo member,
        ComponentManagerBase manager)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(member.State);

        Guid sourceId = member.State.SourceIds[member.MemberIndex];
        PrefabComponentBaseline? baseline =
            FindBaseline(member.State, sourceId, manager.SerializationTypeId);

        EntityHandle live = scene.FindEntity(member.State.LiveIds[member.MemberIndex]);
        bool has = live.IsAssigned && manager.HasComponent(live);

        if (!has)
        {
            return baseline != null; // removed, if the template had one
        }

        if (baseline == null)
        {
            return true; // added, where the template had none
        }

        List<byte> current = [];
        SceneStreamFormat.ComponentToBlob(manager, live, current);
        return !SceneStreamFormat.BlobsEqual(current, baseline.Blob);
    }

    /// Whether a member's local transform differs from the template's.
    public static bool IsTransformOverridden(Scene scene, PrefabMemberInfo member)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(member.State);

        EntityHandle live = scene.FindEntity(member.State.LiveIds[member.MemberIndex]);
        if (!live.IsAssigned)
        {
            return false;
        }

        if (member.MemberIndex >= member.State.BaselineTransforms.Count)
        {
            return false;
        }

        return !PrefabDeltas.TransformsEqual(scene.GetLocalTransform(live),
            member.State.BaselineTransforms[member.MemberIndex]);
    }
}
