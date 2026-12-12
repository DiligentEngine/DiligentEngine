using System;
using System.Collections.Generic;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Sequencing;
using SequenceData = Diligent.Sequencing.Sequence;

namespace Diligent.Editor.Sequence;

/// Poses the scene with a sequence at a time, through the same play the game runs
/// (SequencePlay.Pose: no events, no sounds), so what the panel shows is what plays. Its play
/// finishes by restoring, so stopping the preview puts back every value it wrote and lets go of what
/// it holds (the fade, a camera cut, a clip's overlay). None of it becomes a step in the scene's
/// history or touches its unsaved mark. The cast is the preview's own (a name and an entity of the
/// scene for each binding), since a sequence names its cast and the game fills it.
///
/// It plays a copy of the sequence of its own, taken when a play begins: the document replaces its
/// tracks on every change, and a play's runners hold the tracks they began on until it stops.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "A play begins, evaluates and releases tracks, which reflect over their "
        + "targets, as the game's own play does; the editor is not trimmed.")]
public sealed class SequencePreview
{
    /// BORROWED, both.
    private readonly Scene m_scene;
    private readonly ResourceManager? m_resources;

    private readonly List<CastEntry> m_cast = [];

    private SequencePlay? m_play;

    /// What m_play plays: the preview's own copy.
    private SequenceData? m_played;

    /// The sequence and version the copy was taken from; compared, never read.
    private SequenceData? m_source;

    private ulong m_version;

    /// `resources`, when given, binds what the copy's tracks refer to (a clip, a sound).
    public SequencePreview(Scene scene, ResourceManager? resources = null)
    {
        ArgumentNullException.ThrowIfNull(scene);

        m_scene = scene;
        m_resources = resources;
    }

    public bool IsPosing => m_play != null;

    /// Fills the binding `name` with the scene's entity `entity` (nil empties it). A preview posing
    /// begins again with it.
    public void Bind(string name, Guid entity)
    {
        for (int i = 0; i < m_cast.Count; i++)
        {
            if (m_cast[i].Name != name)
            {
                continue;
            }

            if (m_cast[i].Entity == entity)
            {
                return;
            }

            // What the old entity showed goes back first.
            Stop();
            if (entity == Guid.Empty)
            {
                m_cast.RemoveAt(i);
            }
            else
            {
                m_cast[i].Entity = entity;
            }

            return;
        }

        if (entity == Guid.Empty)
        {
            return;
        }

        Stop();
        m_cast.Add(new CastEntry
        {
            Name = name,
            Entity = entity,
        });
    }

    /// The entity filling `name`; nil when none.
    public Guid BoundEntity(string name)
    {
        foreach (CastEntry entry in m_cast)
        {
            if (entry.Name == name)
            {
                return entry.Entity;
            }
        }

        return Guid.Empty;
    }

    /// Empties every binding.
    public void ClearCast()
    {
        Stop();
        m_cast.Clear();
    }

    /// Poses the scene with `sequence` at `time`. A different sequence, or another `version` of it
    /// (its tracks rebuilt), begins the play again, after restoring what the last one wrote.
    public void Pose(SequenceData sequence, ulong version, float time)
    {
        ArgumentNullException.ThrowIfNull(sequence);

        if ((m_play != null)
            && (!ReferenceEquals(m_source, sequence) || (m_version != version)))
        {
            Stop();
        }

        if (m_play == null)
        {
            m_played = SequenceBytes.Copy(sequence, m_resources);
            m_play = new SequencePlay(m_scene, m_played)
            {
                Finish = SequenceFinish.Restore,
            };

            foreach (CastEntry entry in m_cast)
            {
                EntityHandle entity = m_scene.FindEntity(entry.Entity);
                if (entity.IsAssigned)
                {
                    _ = m_play.Bind(entry.Name, entity);
                }
            }

            m_source = sequence;
            m_version = version;
        }

        m_play.Pose(time);
    }

    /// Restores what the preview wrote and ends it.
    public void Stop()
    {
        if (m_play == null)
        {
            return;
        }

        // The Restore finish puts every written value back, then the play is let go with its copy.
        m_play.Stop();
        m_play = null;
        m_played = null;
        m_source = null;
    }

    private sealed class CastEntry
    {
        public string Name { get; set; } = string.Empty;

        public Guid Entity { get; set; }
    }
}
