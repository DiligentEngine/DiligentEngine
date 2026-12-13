using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Scenes;

namespace Navigation;

/// The last bake's intermediate capture, in ZONE LOCAL space, with the entity that places it.
///
/// An editor's bake deposits this and the overlay draws it. TRANSIENT: it is never serialized,
/// because it describes how one bake ran rather than anything about the scene.
public sealed class NavigationBakeStageCache
{
    public EntityHandle ZoneEntity;

    /// Segment PAIRS.
    public List<Float3> ContourLines { get; } = [];

    /// One point per walkable span top.
    public List<Float3> WalkableSamples { get; } = [];

    public bool IsEmpty => (ContourLines.Count == 0) && (WalkableSamples.Count == 0);

    public void Set(EntityHandle zoneEntity, ReadOnlySpan<Float3> contourLines,
        ReadOnlySpan<Float3> walkableSamples)
    {
        ZoneEntity = zoneEntity;

        ContourLines.Clear();
        ContourLines.AddRange(contourLines);

        WalkableSamples.Clear();
        WalkableSamples.AddRange(walkableSamples);
    }
}
