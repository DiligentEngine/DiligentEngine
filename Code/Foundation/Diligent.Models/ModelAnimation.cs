using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Models;

/// One animation clip: a set of channels and how long they run for.
public sealed class ModelAnimation
{
    /// OWNED. A clip is meaningless without its channels, so it holds them.
    private readonly List<AnimationChannel> m_channels = [];

    public string Name = string.Empty;

    /// The clip's length in seconds.
    public float Duration;

    public ReadOnlySpan<AnimationChannel> Channels => CollectionsMarshal.AsSpan(m_channels);

    public int ChannelCount => m_channels.Count;

    /// Adds a channel and TAKES OWNERSHIP of it.
    public void AddChannel(AnimationChannel channel) => m_channels.Add(channel);

    /// Recomputes the duration as the latest keyframe in any channel.
    ///
    /// Derived rather than trusted from the file, so a clip whose declared length disagrees with
    /// its own keys plays all of them.
    public void CalculateDuration()
    {
        Duration = 0.0f;
        foreach (AnimationChannel channel in m_channels)
        {
            foreach (AnimationKeyframe keyframe in channel.Keyframes)
            {
                if (keyframe.Time > Duration)
                {
                    Duration = keyframe.Time;
                }
            }
        }
    }
}
