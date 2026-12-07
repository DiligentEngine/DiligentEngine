using System;
using System.Collections.Generic;

namespace Diligent.Audio;

/// One bus's tuning: its level, whether it is silenced, and its chain.
public sealed class AudioBusSettings
{
    public float Volume { get; set; } = 1.0f;

    public bool Muted { get; set; }

    /// Applied IN ORDER between the bus and its parent. A link of no kind is skipped.
    public List<AudioBusEffectDesc> Effects { get; } = [];

    public void CopyFrom(AudioBusSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Volume = other.Volume;
        Muted = other.Muted;
        Effects.Clear();
        foreach (AudioBusEffectDesc effect in other.Effects)
        {
            Effects.Add(effect);
        }
    }
}
