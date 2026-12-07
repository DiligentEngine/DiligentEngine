using System;
using System.Collections.Generic;
using System.Threading;

using static Diligent.Core.Math;

namespace Diligent.Audio;

/// ONE TRIGGER, one of several clips, weighted, with per trigger jitter.
///
/// The cue is pure DATA, and resolving one is a pure function: the caller owns the play state,
/// which is the last pick and the sequential cursor, and the generator. That is what makes a pick
/// reproducible under test, and it keeps the engine clip based, a resolved pick playing through
/// the ordinary voice path like anything else.
public sealed class SoundCue
{
    /// The most variants a cue resolves over. A wheel of this size is walked on the stack.
    public const int MaxVariants = 64;

    private static long s_nextInstanceId;

    public List<SoundCueVariant> Variants { get; } = [];

    public SoundCueMode Mode { get; set; } = SoundCueMode.RandomNoRepeat;

    /// The jitter applied per trigger, on top of the play parameters.
    public float PitchMin { get; set; } = 1.0f;

    public float PitchMax { get; set; } = 1.0f;

    public float VolumeMin { get; set; } = 1.0f;

    public float VolumeMax { get; set; } = 1.0f;

    /// Unique per cue object: what a player keys a cue's state by, so a cue made later at a freed
    /// one's address inherits nothing.
    internal ulong InstanceId { get; } = (ulong)Interlocked.Increment(ref s_nextInstanceId);

    /// Resolves one trigger.
    ///
    /// The last index is the caller's PREVIOUS pick, minus one for none, which is what the no
    /// repeat mode avoids; the cursor advances in sequential mode. Both belong to the caller, one
    /// per component or per cue identity, so two things triggering the same cue do not share a
    /// sequence.
    public static SoundCuePick Resolve(SoundCue cue, ref Diligent.Core.Random rng, int lastVariantIndex,
        ref uint sequentialCursor)
    {
        ArgumentNullException.ThrowIfNull(cue);

        SoundCuePick pick = new SoundCuePick();

        // The eligible set: a slot with a clip and a positive weight.
        Span<int> eligible = stackalloc int[MaxVariants];
        int eligibleCount = 0;
        float totalWeight = 0.0f;

        int slotCount = System.Math.Min(cue.Variants.Count, MaxVariants);
        for (int i = 0; i < slotCount; i++)
        {
            SoundCueVariant variant = cue.Variants[i];
            if ((variant.Clip is null) || (variant.Weight <= 0.0f))
            {
                continue;
            }

            eligible[eligibleCount++] = i;
            totalWeight += variant.Weight;
        }

        if (eligibleCount == 0)
        {
            return pick;
        }

        if (cue.Mode == SoundCueMode.Sequential)
        {
            pick.VariantIndex = eligible[(int)(sequentialCursor % (uint)eligibleCount)];
            sequentialCursor++;
        }
        else
        {
            // No repeat with more than one choice: cut the previous pick out of the wheel rather
            // than rolling again until it differs, which has no bound.
            bool avoidLast = (cue.Mode == SoundCueMode.RandomNoRepeat) && (eligibleCount > 1)
                && (lastVariantIndex >= 0);

            float wheelWeight = totalWeight;
            if (avoidLast)
            {
                for (int i = 0; i < eligibleCount; i++)
                {
                    if (eligible[i] == lastVariantIndex)
                    {
                        wheelWeight -= cue.Variants[lastVariantIndex].Weight;
                        break;
                    }
                }
            }

            float roll = rng.NextFloat(0.0f, wheelWeight);
            for (int i = 0; i < eligibleCount; i++)
            {
                int index = eligible[i];
                if (avoidLast && (index == lastVariantIndex))
                {
                    continue;
                }

                // Assigned before the test, so numeric drift lands on the last VALID candidate
                // rather than on nothing at all.
                pick.VariantIndex = index;

                float weight = cue.Variants[index].Weight;
                if (roll < weight)
                {
                    break;
                }

                roll -= weight;
            }
        }

        pick.Pitch = rng.NextFloat(Min(cue.PitchMin, cue.PitchMax), Max(cue.PitchMin, cue.PitchMax));
        pick.Volume = rng.NextFloat(Min(cue.VolumeMin, cue.VolumeMax),
            Max(cue.VolumeMin, cue.VolumeMax));
        return pick;
    }
}
