using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Diligent.PropertyAnimation;
using Diligent.Scenes;

namespace Diligent.Editor.PropertyAnimation;

/// A clip previewed on an entity of a scene: what Add Track offers on it, its targets read, and the
/// entity posed by the clip at a time, what it held first kept and put back when the preview ends.
/// Nothing it writes is anyone's step or unsaved edit: the writes are transient.
[UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "Resolves, reads and writes a property path by reflection, which is what the "
        + "runtime's own track targets do; the editor is not trimmed.")]
public sealed class ClipPreview
{
    /// The entity's own transform, animated by this name (it is the scene's, not a component).
    public const string TransformName = TrackTargets.Transform;

    /// Borrowed: the scene outlives it.
    private readonly Scene m_scene;

    /// Each target as it was before the preview.
    private readonly List<PreviewSnapshotEntry> m_kept = [];

    /// The tracks it was kept for ("component|path" each).
    private readonly List<string> m_tracks = [];

    private bool m_posing;
    private Guid m_entity = Guid.Empty;

    public ClipPreview(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        m_scene = scene;
    }

    public bool IsPosing => m_posing;

    public Guid PosedEntity => m_entity;

    /// What Add Track offers on `entity`: its transform's, then each component's, then what any
    /// other source that needs an entity offers on it; appended.
    [RequiresUnreferencedCode("Walks a component type's fields by reflection.")]
    public void TrackSeeds(Guid entity, List<AnimatablePropertyInfo> outSeeds)
    {
        ArgumentNullException.ThrowIfNull(outSeeds);

        EntityHandle handle = m_scene.FindEntity(entity);
        if (!handle.IsAssigned)
        {
            return;
        }

        // Every entity has a transform (the scene's, not a reflected component): its TRS first.
        string component = PropertyTargetSources.Component;
        outSeeds.Add(new AnimatablePropertyInfo(component, TransformName, "Position",
            TrackValueKind.Float3));
        outSeeds.Add(new AnimatablePropertyInfo(component, TransformName, "Rotation",
            TrackValueKind.Quat));
        outSeeds.Add(new AnimatablePropertyInfo(component, TransformName, "Scale",
            TrackValueKind.Float3));

        m_scene.ForEachManager(manager =>
        {
            if (manager.HasComponent(handle) && (manager.ComponentType != null))
            {
                AnimatableProperties.Collect(manager.ComponentType, outSeeds);
            }
        });

        CollectFromSources(true, handle, outSeeds);
    }

    /// What Add Track offers on the scene itself, from every source that needs no entity (the
    /// scene's settings); appended.
    [RequiresUnreferencedCode("Walks a target type's fields by reflection.")]
    public void SceneSeeds(List<AnimatablePropertyInfo> outSeeds) =>
        CollectFromSources(false, EntityHandle.Invalid, outSeeds);

    /// A track target's value as the scene shows it now (on `entity`, for a source that needs one;
    /// empty: no such entity, target or property).
    public PropertyValue Read(Guid entity, string source, string target, string propertyPath)
    {
        TrackTarget resolved = new TrackTarget();
        TrackTargets.Resolve(m_scene, source, target, propertyPath, resolved);
        if (!resolved.IsResolved)
        {
            return PropertyValue.Empty;
        }

        EntityHandle handle = (entity == Guid.Empty)
            ? EntityHandle.Invalid
            : m_scene.FindEntity(entity);
        if (resolved.Source!.NeedsEntity && !handle.IsAssigned)
        {
            return PropertyValue.Empty;
        }

        return resolved.Source.ReadShown(m_scene, resolved, handle);
    }

    /// `entity` posed by `clip` at `time` (what it held first kept, to be put back).
    public void Pose(Guid entity, PropertyAnimationClip clip, float time)
    {
        ArgumentNullException.ThrowIfNull(clip);

        EntityHandle handle = m_scene.FindEntity(entity);
        if (!handle.IsAssigned)
        {
            Stop();
            return;
        }

        // Kept again when the entity or the tracks changed: what was kept may name targets gone.
        List<string> tracks = [];
        foreach (PropertyTrack track in clip.Tracks)
        {
            tracks.Add(string.Create(CultureInfo.InvariantCulture,
                $"{track.Source}|{track.Target}|{track.PropertyPath}"));
        }

        bool same = m_posing && (m_entity == entity) && (tracks.Count == m_tracks.Count);
        for (int i = 0; same && (i < tracks.Count); i++)
        {
            same = tracks[i] == m_tracks[i];
        }

        if (!same)
        {
            Stop();
            foreach (PropertyTrack track in clip.Tracks)
            {
                PropertyValue value = ReadTarget(handle, track.Source, track.Target,
                    track.PropertyPath);
                if (!value.HasValue)
                {
                    continue;
                }

                PreviewSnapshotEntry kept = new PreviewSnapshotEntry
                {
                    Source = track.Source,
                    Target = track.Target,
                    PropertyPath = track.PropertyPath,
                    Value = value,
                };

                m_kept.Add(kept);

                // After the value is kept: a scene's settings on a profile take its values as their
                // own here.
                TrackTarget resolved = new TrackTarget();
                TrackTargets.Resolve(m_scene, track.Source, track.Target, track.PropertyPath,
                    resolved);
                if (resolved.IsResolved)
                {
                    kept.Writes = resolved.Source!.BeginWrites(m_scene, resolved);
                }
            }

            m_tracks.AddRange(tracks);
            m_entity = entity;
            m_posing = true;
        }

        foreach (PropertyTrack track in clip.Tracks)
        {
            // A channel with no keys keeps what the entity has (an X-only track leaves Y and Z
            // be).
            PropertyValue current = ReadTarget(handle, track.Source, track.Target,
                track.PropertyPath);
            WriteTarget(handle, track.Source, track.Target, track.PropertyPath,
                track.SampleMerged(time, current));
        }
    }

    /// What the preview wrote put back; it ends.
    public void Stop()
    {
        if (!m_posing)
        {
            return;
        }

        EntityHandle handle = m_scene.FindEntity(m_entity);

        // Last first, so a target two tracks wrote ends as it was before both, and a profile given
        // back after every value of its system.
        for (int i = m_kept.Count - 1; i >= 0; i--)
        {
            PreviewSnapshotEntry kept = m_kept[i];
            PropertyTargetSource? source = PropertyTargetSources.Find(kept.Source);
            if (handle.IsAssigned || ((source != null) && !source.NeedsEntity))
            {
                WriteTarget(handle, kept.Source, kept.Target, kept.PropertyPath, kept.Value);
            }

            kept.Writes?.Restored();
        }

        m_kept.Clear();
        m_tracks.Clear();
        m_entity = Guid.Empty;
        m_posing = false;
    }

    /// The seeds of every source that needs an entity (`entity`'s), or of every one that needs
    /// none; the components are offered above, the transform first.
    [RequiresUnreferencedCode("Walks a target type's fields by reflection.")]
    private void CollectFromSources(bool needsEntity, EntityHandle entity,
        List<AnimatablePropertyInfo> outSeeds)
    {
        List<PropertyTargetSource> sources = [];
        PropertyTargetSources.All(sources);

        List<PropertyTargetInfo> targets = [];
        foreach (PropertyTargetSource source in sources)
        {
            if ((source.NeedsEntity != needsEntity)
                || (source.Id == PropertyTargetSources.Component))
            {
                continue;
            }

            targets.Clear();
            source.Targets(m_scene, entity, targets);
            foreach (PropertyTargetInfo target in targets)
            {
                if (target.Type != null)
                {
                    AnimatableProperties.Collect(source.Id, target.Name, target.Type, outSeeds);
                }
            }
        }
    }

    private PropertyValue ReadTarget(EntityHandle entity, string source, string target,
        string propertyPath)
    {
        TrackTarget resolved = new TrackTarget();
        TrackTargets.Resolve(m_scene, source, target, propertyPath, resolved);
        return TrackTargets.Read(m_scene, resolved, entity);
    }

    private void WriteTarget(EntityHandle entity, string source, string target,
        string propertyPath, PropertyValue value)
    {
        TrackTarget resolved = new TrackTarget();
        TrackTargets.Resolve(m_scene, source, target, propertyPath, resolved);
        _ = TrackTargets.Write(m_scene, resolved, entity, value);
    }
}

/// The transport's clock over a clip's length.
public sealed class ClipTransport
{
    private float m_time;
    private bool m_playing;
    private bool m_paused;

    /// As a new animator loops.
    private bool m_looping = true;

    public float Time => m_time;

    public bool IsPlaying => m_playing && !m_paused;

    public bool IsPaused => m_playing && m_paused;

    public bool IsLooping => m_looping;

    /// From where it stands (from the start when it stands at the end).
    public void Play(float length)
    {
        if (m_time >= (length - 1e-4f))
        {
            m_time = 0.0f;
        }

        m_playing = true;
        m_paused = false;
    }

    public void Pause()
    {
        if (m_playing)
        {
            m_paused = true;
        }
    }

    /// Stopped, back at the start.
    public void Stop()
    {
        m_playing = false;
        m_paused = false;
        m_time = 0.0f;
    }

    /// A scrub: the time set where it is shown, playing or not.
    public void SetTime(float time) => m_time = System.Math.Max(0.0f, time);

    public void SetLooping(bool looping) => m_looping = looping;

    /// Moves on by `dt` while playing; true when the time moved. At the end it wraps when looping,
    /// else stops there.
    public bool Advance(float dt, float length)
    {
        if (!m_playing || m_paused || (dt <= 0.0f))
        {
            return false;
        }

        float span = System.Math.Max(length, 1e-3f);
        m_time += dt;
        if (m_time >= span)
        {
            if (m_looping)
            {
                while (m_time >= span)
                {
                    m_time -= span;
                }
            }
            else
            {
                m_time = span;
                m_playing = false;
            }
        }

        return true;
    }
}
