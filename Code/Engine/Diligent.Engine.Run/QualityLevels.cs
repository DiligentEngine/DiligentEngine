using System;
using System.Collections.Generic;

namespace Diligent.Engine.Run;

/// A run's quality levels, reached by a game as `RenderQuality`: what an options menu's graphics
/// setting lists, the level the game plays at, and a switch.
///
/// The host fills it and decides what choosing does (the player plays at the level and keeps the
/// choice in the user's settings; a Game tab plays at it for the session). It holds each level's id
/// and label, in the project's order; the host resolves the values. A run that offers none counts
/// none, reads an empty label and refuses a set.
public sealed class QualityLevels
{
    private readonly List<Offered> m_levels = [];

    /// The level played at; nil: the engine's own.
    private Guid m_current;

    /// Plays at the level chosen and keeps the choice; Current is the level's when it runs.
    private Action<Guid>? m_onChoose;

    // === The host's ===

    /// The level the game plays at; nil: the engine's own.
    public Guid CurrentId
    {
        get => m_current;
        set => m_current = value;
    }

    /// Offers no levels.
    public void Clear()
    {
        m_levels.Clear();
        m_current = Guid.Empty;
    }

    /// Offers a level, after those offered already.
    public void Add(Guid id, string label) => m_levels.Add(new Offered(id, label));

    /// The id of the level labelled `label`; nil when none is.
    public Guid Find(string label)
    {
        foreach (Offered level in m_levels)
        {
            if (string.Equals(level.Label, label, StringComparison.Ordinal))
            {
                return level.Id;
            }
        }

        return Guid.Empty;
    }

    /// Whether `id` is one of the levels offered.
    public bool Offers(Guid id)
    {
        foreach (Offered level in m_levels)
        {
            if (level.Id == id)
            {
                return true;
            }
        }

        return false;
    }

    /// What choosing a level does. Replaces any earlier one.
    public void SetOnChoose(Action<Guid>? onChoose) => m_onChoose = onChoose;

    // === A game's ===

    /// How many levels the game offers.
    public int Count() => m_levels.Count;

    /// The label of the level at `index`, in the project's order; empty past the end.
    public string Label(int index) =>
        ((index >= 0) && (index < m_levels.Count)) ? m_levels[index].Label : string.Empty;

    /// The label of the level the game plays at (empty: the engine's own).
    public string Current()
    {
        foreach (Offered level in m_levels)
        {
            if (level.Id == m_current)
            {
                return level.Label;
            }
        }

        return string.Empty;
    }

    /// Plays at the level labelled `label` now and keeps the choice; false, and nothing changes,
    /// for a label the game does not offer.
    public bool Set(string label)
    {
        foreach (Offered level in m_levels)
        {
            if (!string.Equals(level.Label, label, StringComparison.Ordinal))
            {
                continue;
            }

            m_current = level.Id;
            m_onChoose?.Invoke(level.Id);
            return true;
        }

        return false;
    }

    private readonly struct Offered
    {
        public Offered(Guid id, string label)
        {
            Id = id;
            Label = label;
        }

        public Guid Id { get; }

        public string Label { get; }
    }
}
