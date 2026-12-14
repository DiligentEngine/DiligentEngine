using System.Collections.Generic;
using Diligent.Core;
using Xunit;

using static Diligent.Audio.Tests.AudioEngineFixture;

namespace Diligent.Audio.Tests;

/// What a FULL pool does: who is stolen, how the victim's tail is let down, and when a repeat of
/// one clip folds into the voice already going.
public sealed class AudioEngineStealTests
{
    /// Free slot, then the lowest priority strictly below the newcomer, then the farthest of equal
    /// priority; a pool of strictly higher priorities REFUSES the play.
    ///
    /// The steal is faded: the victim's handle dies at once and its slot is reused, but its sound
    /// keeps mixing on the dying list, so the two overlap briefly rather than clicking.
    [Fact]
    public void TheLowestPriorityBelowTheNewcomerIsStolen()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings(2, 0));
        using AudioClip? clipA = MakeToneClip(2.0f);
        using AudioClip? clipB = MakeToneClip(2.0f, 8000, 1);
        using AudioClip? clipC = MakeToneClip(2.0f, 4000, 1);
        using AudioClip? clipD = MakeToneClip(2.0f, 16000, 1);
        Assert.NotNull(clipA);
        Assert.NotNull(clipB);
        Assert.NotNull(clipC);
        Assert.NotNull(clipD);

        AudioPlayParams low = new AudioPlayParams { Priority = 10, Loop = true };
        VoiceHandle voiceA = engine.Play(clipA, low);
        low.Priority = 20;
        VoiceHandle voiceB = engine.Play(clipB, low);
        Assert.True(voiceA.IsValid);
        Assert.True(voiceB.IsValid);
        Assert.Equal(2, engine.ActiveVoiceCount);

        AudioPlayParams high = new AudioPlayParams { Priority = 30, Loop = true };
        VoiceHandle voiceC = engine.Play(clipC, high);
        Assert.True(voiceC.IsValid);
        Assert.False(engine.IsValidHandle(voiceA));
        Assert.True(engine.IsValidHandle(voiceB));

        // Addressable voices only: A's tail is mixing but no longer reachable.
        Assert.Equal(2, engine.ActiveVoiceCount);
        Assert.Equal(1, engine.DyingVoiceCount);

        for (int i = 0; i < 10; i++)
        {
            engine.Update(0.05f);
        }

        Assert.Equal(0, engine.DyingVoiceCount);

        AudioPlayParams lowest = new AudioPlayParams { Priority = 5 };
        Assert.False(engine.Play(clipD, lowest).IsValid);
        Assert.True(engine.IsValidHandle(voiceB));
        Assert.True(engine.IsValidHandle(voiceC));
    }

    /// With nothing below it to take, the newcomer takes the FARTHEST voice of its own priority:
    /// the loss of the most distant of several equally important sounds is the least audible one.
    [Fact]
    public void EqualPriorityStealsTheFarthestVoice()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings(2, 0));
        engine.SetListenerTransform(new Float3(0, 0, 0), new Float3(0, 0, -1),
            new Float3(0, 1, 0), new Float3(0, 0, 0));

        using AudioClip? clipNear = MakeToneClip(2.0f);
        using AudioClip? clipFar = MakeToneClip(2.0f, 8000, 1);
        using AudioClip? clipNew = MakeToneClip(2.0f, 4000, 1);
        Assert.NotNull(clipNear);
        Assert.NotNull(clipFar);
        Assert.NotNull(clipNew);

        AudioPlayParams spatial = new AudioPlayParams
        {
            Loop = true,
            Spatial = true,
            Priority = 50,
            Position = new Float3(1.0f, 0.0f, 0.0f),
        };
        VoiceHandle nearVoice = engine.Play(clipNear, spatial);
        spatial.Position = new Float3(60.0f, 0.0f, 0.0f);
        VoiceHandle farVoice = engine.Play(clipFar, spatial);
        Assert.True(nearVoice.IsValid);
        Assert.True(farVoice.IsValid);

        spatial.Position = new Float3(2.0f, 0.0f, 0.0f);
        VoiceHandle newVoice = engine.Play(clipNew, spatial);
        Assert.True(newVoice.IsValid);
        Assert.True(engine.IsValidHandle(nearVoice));
        Assert.False(engine.IsValidHandle(farVoice));
        Assert.Equal(1, engine.DyingVoiceCount);
    }

    /// The dying list is BOUNDED: its oldest tail is hard cut on overflow, a silent victim never
    /// joins it at all, and a capacity of nothing is the plain immediate cut.
    [Fact]
    public void TheDyingListIsBoundedAndSkipsSilentVictims()
    {
        AudioEngineSettings settings = new AudioEngineSettings
        {
            Headless = true,
            VoiceCount = 1,
            StreamVoiceCount = 0,
            DedupeWindowSeconds = 0.0f,
            DyingVoiceCapacity = 2,
        };
        using AudioEngine engine = new AudioEngine(settings);

        List<AudioClip> clips =
        [
            MakeToneClip(1.0f)!,
            MakeToneClip(1.0f, 4000, 1)!,
            MakeToneClip(1.0f, 16000, 1)!,
            MakeToneClip(1.0f, 12000, 1)!,
        ];

        try
        {
            // Four plays through a pool of one: each steals the incumbent, and the list holds at
            // most two tails.
            AudioPlayParams parameters = new AudioPlayParams
            {
                Loop = true,
                AllowDedupe = false,
            };
            VoiceHandle last = new VoiceHandle();
            foreach (AudioClip clip in clips)
            {
                last = engine.Play(clip, parameters);
                Assert.True(last.IsValid);
            }

            Assert.Equal(1, engine.ActiveVoiceCount);
            Assert.Equal(2, engine.DyingVoiceCount);

            for (int i = 0; i < 10; i++)
            {
                engine.Update(0.05f);
            }

            Assert.Equal(0, engine.DyingVoiceCount);
            Assert.True(engine.IsPlaying(last));

            // A paused victim is already silent, so stealing it never busies the list.
            engine.SetPaused(last, true);
            VoiceHandle successor = engine.Play(clips[0], parameters);
            Assert.True(successor.IsValid);
            Assert.False(engine.IsValidHandle(last));
            Assert.Equal(0, engine.DyingVoiceCount);

            AudioEngineSettings immediate = new AudioEngineSettings
            {
                Headless = true,
                VoiceCount = 1,
                StreamVoiceCount = 0,
                DedupeWindowSeconds = 0.0f,
                DyingVoiceCapacity = 0,
            };
            using AudioEngine hardEngine = new AudioEngine(immediate);
            Assert.True(hardEngine.Play(clips[0], parameters).IsValid);
            Assert.True(hardEngine.Play(clips[1], parameters).IsValid);
            Assert.Equal(0, hardEngine.DyingVoiceCount);
            Assert.Equal(1, hardEngine.ActiveVoiceCount);
        }
        finally
        {
            foreach (AudioClip clip in clips)
            {
                clip.Dispose();
            }
        }
    }

    /// A repeat inside the window answers the voice already going rather than stacking a second
    /// one, which is what keeps a shotgun's pellets from becoming one loud crack.
    [Fact]
    public void ARepeatInsideTheWindowMergesIntoTheVoiceAlreadyGoing()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings(8, 2, 1.0f / 30.0f));
        using AudioClip? clip = MakeToneClip(1.0f);
        Assert.NotNull(clip);

        AudioPlayParams parameters = new AudioPlayParams { Loop = true };

        VoiceHandle first = engine.Play(clip, parameters);
        VoiceHandle merged = engine.Play(clip, parameters);
        Assert.True(first.IsValid);
        Assert.Equal(first, merged);
        Assert.Equal(1, engine.ActiveVoiceCount);

        engine.Update(0.1f);
        VoiceHandle second = engine.Play(clip, parameters);
        Assert.True(second.IsValid);
        Assert.NotEqual(first, second);
        Assert.Equal(2, engine.ActiveVoiceCount);
    }

    /// A persistent source opts OUT of merging, and opting out must not ARM the window either:
    /// several authored emitters sharing one clip are distinct voices at distinct places, and a
    /// later one shot must not fold into any of them.
    [Fact]
    public void OptingOutNeitherMergesNorArmsTheWindow()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings(8, 2, 1.0f / 30.0f));
        using AudioClip? clip = MakeToneClip(1.0f);
        Assert.NotNull(clip);

        AudioPlayParams parameters = new AudioPlayParams
        {
            Loop = true,
            Spatial = true,
            AllowDedupe = false,
        };

        VoiceHandle[] voices = new VoiceHandle[4];
        for (int i = 0; i < 4; i++)
        {
            parameters.Position = new Float3(i * 10.0f, 0.0f, 0.0f);
            voices[i] = engine.Play(clip, parameters);
            Assert.True(voices[i].IsValid);
        }

        Assert.Equal(4, engine.ActiveVoiceCount);
        for (int i = 1; i < 4; i++)
        {
            Assert.NotEqual(voices[0], voices[i]);
        }

        VoiceHandle shot = engine.Play(clip, new AudioPlayParams());
        Assert.True(shot.IsValid);
        for (int i = 0; i < 4; i++)
        {
            Assert.NotEqual(voices[i], shot);
        }

        Assert.Equal(5, engine.ActiveVoiceCount);
    }

    /// 2D voices are all at distance 0 from the listener, so every tie went to the first slot:
    /// with the pool full, each new sound took the one just started there.
    [Fact]
    public void AmongTwoDimensionalVoicesOfOnePriorityTheOldestIsTaken()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings(2, 0));
        using AudioClip? clip = MakeToneClip(2.0f);
        Assert.NotNull(clip);

        AudioPlayParams flat = new AudioPlayParams { Loop = true, Priority = 50 };
        VoiceHandle first = engine.Play(clip, flat);
        VoiceHandle second = engine.Play(clip, flat);
        Assert.True(first.IsValid && second.IsValid);

        VoiceHandle third = engine.Play(clip, flat); // takes the oldest: first
        Assert.True(third.IsValid);
        Assert.False(engine.IsValidHandle(first), "the oldest was taken");
        Assert.True(engine.IsValidHandle(second));

        VoiceHandle fourth = engine.Play(clip, flat); // the oldest now is second, not third
        Assert.True(fourth.IsValid);
        Assert.False(engine.IsValidHandle(second), "then the next oldest");
        Assert.True(engine.IsValidHandle(third), "not the one just started");
        Assert.False(engine.HasFreeVoice());

        engine.Stop(third);
        for (int i = 0; i < 10; i++)
        {
            engine.Update(0.05f);
        }

        Assert.True(engine.HasFreeVoice());
    }
}
