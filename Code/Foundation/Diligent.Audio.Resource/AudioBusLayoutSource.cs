using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

using static Diligent.Core.Math;

namespace Diligent.Audio.Resource;

/// The cooked WIRE for a mixer layout: FLAT PARALLEL ARRAYS, so the serializer never nests.
///
/// The fixed four come first, in bus order, then the named buses; both index runs of ONE shared
/// effect pool. The wire stays generic even though today's editor authors a flat chain, because a
/// richer chain editor later then needs no change to the format.
///
/// 2: the named custom bus section joined the fixed four.
[Serialized(2)]
public sealed partial class AudioBusLayoutSource
{
    // The fixed four, in bus order.
    public List<float> BusVolume = [];
    public List<bool> BusMuted = [];
    public List<uint> BusEffectStart = [];
    public List<uint> BusEffectCount = [];

    // The named buses, additive on top of the four.
    public List<string> CustomName = [];
    public List<string> CustomParent = [];
    public List<float> CustomVolume = [];
    public List<bool> CustomMuted = [];
    public List<uint> CustomEffectStart = [];
    public List<uint> CustomEffectCount = [];

    // The shared effect pool, which the runs above index.
    public List<byte> EffectKind = [];
    public List<float> EffectFrequencyHz = [];
    public List<float> EffectDelaySeconds = [];
    public List<float> EffectDelayDecay = [];
    public List<float> EffectRoomSize = [];
    public List<float> EffectDamping = [];
    public List<float> EffectWetLevel = [];

    /// Flattens a layout into the wire, which is the cooking half.
    public static void FromLayout(AudioBusLayout layout, AudioBusLayoutSource outSource)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(outSource);

        outSource.BusVolume.Clear();
        outSource.BusMuted.Clear();
        outSource.BusEffectStart.Clear();
        outSource.BusEffectCount.Clear();
        outSource.CustomName.Clear();
        outSource.CustomParent.Clear();
        outSource.CustomVolume.Clear();
        outSource.CustomMuted.Clear();
        outSource.CustomEffectStart.Clear();
        outSource.CustomEffectCount.Clear();
        outSource.EffectKind.Clear();
        outSource.EffectFrequencyHz.Clear();
        outSource.EffectDelaySeconds.Clear();
        outSource.EffectDelayDecay.Clear();
        outSource.EffectRoomSize.Clear();
        outSource.EffectDamping.Clear();
        outSource.EffectWetLevel.Clear();

        for (int bus = 0; bus < AudioBusCount.Count; bus++)
        {
            AudioBusSettings settings = layout.Buses[bus];
            outSource.BusVolume.Add(settings.Volume);
            outSource.BusMuted.Add(settings.Muted);
            outSource.BusEffectStart.Add((uint)outSource.EffectKind.Count);
            outSource.BusEffectCount.Add((uint)settings.Effects.Count);
            AppendEffects(outSource, settings.Effects);
        }

        foreach (AudioNamedBus named in layout.CustomBuses)
        {
            outSource.CustomName.Add(named.Name);
            outSource.CustomParent.Add(named.Parent);
            outSource.CustomVolume.Add(named.Settings.Volume);
            outSource.CustomMuted.Add(named.Settings.Muted);
            outSource.CustomEffectStart.Add((uint)outSource.EffectKind.Count);
            outSource.CustomEffectCount.Add((uint)named.Settings.Effects.Count);
            AppendEffects(outSource, named.Settings.Effects);
        }
    }

    /// Rebuilds a layout from the wire.
    ///
    /// Every run is BOUNDED against the pool it reads from and every parallel array against the
    /// shortest of its siblings, so a malformed record yields a partial layout rather than a read
    /// past the end of an array.
    public void FillLayout(AudioBusLayout outLayout)
    {
        ArgumentNullException.ThrowIfNull(outLayout);

        int buses = Min(AudioBusCount.Count,
            Min(Min(BusVolume.Count, BusMuted.Count),
                Min(BusEffectStart.Count, BusEffectCount.Count)));
        for (int bus = 0; bus < buses; bus++)
        {
            AudioBusSettings settings = outLayout.Buses[bus];
            settings.Volume = BusVolume[bus];
            settings.Muted = BusMuted[bus];
            settings.Effects.Clear();
            ReadEffects(BusEffectStart[bus], BusEffectCount[bus], settings.Effects);
        }

        outLayout.CustomBuses.Clear();
        int customs = Min(Min(CustomName.Count, CustomParent.Count),
            Min(Min(CustomVolume.Count, CustomMuted.Count),
                Min(CustomEffectStart.Count, CustomEffectCount.Count)));
        for (int i = 0; i < customs; i++)
        {
            AudioNamedBus named = new AudioNamedBus
            {
                Name = CustomName[i],
                Parent = CustomParent[i],
            };
            named.Settings.Volume = CustomVolume[i];
            named.Settings.Muted = CustomMuted[i];
            ReadEffects(CustomEffectStart[i], CustomEffectCount[i], named.Settings.Effects);
            outLayout.CustomBuses.Add(named);
        }
    }

    private static void AppendEffects(AudioBusLayoutSource outSource,
        List<AudioBusEffectDesc> effects)
    {
        foreach (AudioBusEffectDesc effect in effects)
        {
            outSource.EffectKind.Add((byte)effect.Kind);
            outSource.EffectFrequencyHz.Add(effect.FrequencyHz);
            outSource.EffectDelaySeconds.Add(effect.DelaySeconds);
            outSource.EffectDelayDecay.Add(effect.DelayDecay);
            outSource.EffectRoomSize.Add(effect.RoomSize);
            outSource.EffectDamping.Add(effect.Damping);
            outSource.EffectWetLevel.Add(effect.WetLevel);
        }
    }

    private void ReadEffects(uint start, uint count, List<AudioBusEffectDesc> outEffects)
    {
        int pool = Min(EffectKind.Count,
            Min(Min(EffectFrequencyHz.Count, EffectDelaySeconds.Count),
                Min(Min(EffectDelayDecay.Count, EffectRoomSize.Count),
                    Min(EffectDamping.Count, EffectWetLevel.Count))));

        int from = Min((int)start, pool);
        int to = Min(from + (int)count, pool);
        for (int i = from; i < to; i++)
        {
            AudioBusEffectDesc effect = new AudioBusEffectDesc
            {
                Kind = (AudioBusEffectKind)EffectKind[i],
                FrequencyHz = EffectFrequencyHz[i],
                DelaySeconds = EffectDelaySeconds[i],
                DelayDecay = EffectDelayDecay[i],
                RoomSize = EffectRoomSize[i],
                Damping = EffectDamping[i],
                WetLevel = EffectWetLevel[i],
            };
            outEffects.Add(effect);
        }
    }
}
