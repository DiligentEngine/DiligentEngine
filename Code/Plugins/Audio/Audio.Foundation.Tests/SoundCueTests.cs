using Diligent.Core;
using Xunit;

using static Diligent.Audio.Tests.AudioEngineFixture;

namespace Diligent.Audio.Tests;

/// Resolving a cue: which variant, and this trigger's jitter.
public sealed class SoundCueTests
{
    /// With two eligible slots, no repeat has to ALTERNATE: there is nowhere else to go.
    [Fact]
    public void NoRepeatNeverPicksTheSameSlotTwiceRunning()
    {
        using AudioClip a = new AudioClip();
        using AudioClip b = new AudioClip();
        SoundCue cue = new SoundCue { PitchMin = 0.9f, PitchMax = 1.1f };
        cue.Variants.Add(new SoundCueVariant(a, 1.0f));
        cue.Variants.Add(new SoundCueVariant(null, 5.0f));
        cue.Variants.Add(new SoundCueVariant(b, 0.0f));
        cue.Variants.Add(new SoundCueVariant(b, 3.0f));

        Random rng = new Random(42);
        uint cursor = 0;
        int last = -1;

        for (int i = 0; i < 50; i++)
        {
            SoundCuePick pick = SoundCue.Resolve(cue, ref rng, last, ref cursor);
            Assert.True((pick.VariantIndex == 0) || (pick.VariantIndex == 3));
            if (last >= 0)
            {
                Assert.NotEqual(last, pick.VariantIndex);
            }

            Assert.True(pick.Pitch >= 0.9f);
            Assert.True(pick.Pitch <= 1.1f);
            Assert.True(Near(pick.Volume, 1.0f));

            last = pick.VariantIndex;
        }
    }

    /// The weights bias the wheel: a slot weighted three to one is picked about three times as
    /// often. The floor is generous, this being a statistical claim.
    [Fact]
    public void TheWeightsBiasTheWheel()
    {
        using AudioClip a = new AudioClip();
        using AudioClip b = new AudioClip();
        SoundCue cue = new SoundCue { Mode = SoundCueMode.Random };
        cue.Variants.Add(new SoundCueVariant(a, 1.0f));
        cue.Variants.Add(new SoundCueVariant(b, 3.0f));

        Random rng = new Random(42);
        uint cursor = 0;
        int light = 0;
        int heavy = 0;

        for (int i = 0; i < 400; i++)
        {
            SoundCuePick pick = SoundCue.Resolve(cue, ref rng, -1, ref cursor);
            if (pick.VariantIndex == 0)
            {
                light++;
            }

            if (pick.VariantIndex == 1)
            {
                heavy++;
            }
        }

        Assert.Equal(400, light + heavy);
        Assert.True(heavy > (light * 2), $"{heavy} heavy against {light} light");
    }

    /// Sequential walks the ELIGIBLE set in slot order, skipping the slots that are not playable
    /// rather than stalling on them.
    [Fact]
    public void SequentialWalksTheEligibleSlotsInOrder()
    {
        using AudioClip a = new AudioClip();
        using AudioClip b = new AudioClip();
        SoundCue cue = new SoundCue { Mode = SoundCueMode.Sequential };
        cue.Variants.Add(new SoundCueVariant(a, 1.0f));
        cue.Variants.Add(new SoundCueVariant(null, 5.0f));
        cue.Variants.Add(new SoundCueVariant(b, 0.0f));
        cue.Variants.Add(new SoundCueVariant(b, 3.0f));

        Random rng = new Random(1);
        uint cursor = 0;

        Assert.Equal(0, SoundCue.Resolve(cue, ref rng, -1, ref cursor).VariantIndex);
        Assert.Equal(3, SoundCue.Resolve(cue, ref rng, -1, ref cursor).VariantIndex);
        Assert.Equal(0, SoundCue.Resolve(cue, ref rng, -1, ref cursor).VariantIndex);
    }

    /// A cue with nothing playable answers no variant, rather than the first slot regardless.
    [Fact]
    public void ACueWithNothingPlayableAnswersNothing()
    {
        SoundCue cue = new SoundCue();
        cue.Variants.Add(new SoundCueVariant(null, 1.0f));

        Random rng = new Random(1);
        uint cursor = 0;

        SoundCuePick pick = SoundCue.Resolve(cue, ref rng, -1, ref cursor);
        Assert.Equal(-1, pick.VariantIndex);
        Assert.False(pick.IsValid);
    }

    /// A cue with ONE eligible slot cannot alternate, so no repeat picks it every time rather than
    /// answering nothing.
    [Fact]
    public void OneEligibleSlotIsPickedEveryTime()
    {
        using AudioClip a = new AudioClip();
        SoundCue cue = new SoundCue();
        cue.Variants.Add(new SoundCueVariant(a, 1.0f));

        Random rng = new Random(7);
        uint cursor = 0;
        int last = -1;

        for (int i = 0; i < 10; i++)
        {
            SoundCuePick pick = SoundCue.Resolve(cue, ref rng, last, ref cursor);
            Assert.Equal(0, pick.VariantIndex);
            last = pick.VariantIndex;
        }
    }

    /// The jitter is a MULTIPLIER, and a range given backwards is still read as a range rather
    /// than producing nothing.
    [Fact]
    public void TheJitterRangeIsReadEitherWayRound()
    {
        using AudioClip a = new AudioClip();
        SoundCue cue = new SoundCue
        {
            PitchMin = 1.5f,
            PitchMax = 0.5f,
            VolumeMin = 0.25f,
            VolumeMax = 0.75f,
        };
        cue.Variants.Add(new SoundCueVariant(a, 1.0f));

        Random rng = new Random(3);
        uint cursor = 0;

        for (int i = 0; i < 20; i++)
        {
            SoundCuePick pick = SoundCue.Resolve(cue, ref rng, -1, ref cursor);
            Assert.True(pick.Pitch >= 0.5f);
            Assert.True(pick.Pitch <= 1.5f);
            Assert.True(pick.Volume >= 0.25f);
            Assert.True(pick.Volume <= 0.75f);
        }
    }

    /// The cursor belongs to the CALLER, so two things triggering one cue keep their own place in
    /// the sequence rather than advancing each other's.
    [Fact]
    public void TwoCallersKeepTheirOwnPlaceInTheSequence()
    {
        using AudioClip a = new AudioClip();
        using AudioClip b = new AudioClip();
        SoundCue cue = new SoundCue { Mode = SoundCueMode.Sequential };
        cue.Variants.Add(new SoundCueVariant(a, 1.0f));
        cue.Variants.Add(new SoundCueVariant(b, 1.0f));

        Random rng = new Random(1);
        uint first = 0;
        uint second = 0;

        Assert.Equal(0, SoundCue.Resolve(cue, ref rng, -1, ref first).VariantIndex);
        Assert.Equal(1, SoundCue.Resolve(cue, ref rng, -1, ref first).VariantIndex);

        // The second caller starts where IT left off, which is the beginning.
        Assert.Equal(0, SoundCue.Resolve(cue, ref rng, -1, ref second).VariantIndex);
    }
}
