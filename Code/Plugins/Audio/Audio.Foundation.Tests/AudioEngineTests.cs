using System.Collections.Generic;
using Diligent.Core;
using Xunit;

using static Diligent.Audio.Tests.AudioEngineFixture;

namespace Diligent.Audio.Tests;

/// The engine's core state machine, pumped headlessly: handles across slot generations, fade then
/// reap, pause and resume, the voice setters, the buses, and the cursor.
public sealed class AudioEngineTests
{
    /// A fresh engine has no voices, and every degenerate play is refused rather than faulting: a
    /// null clip, an empty one, and one whose bytes decode to nothing.
    ///
    /// Every call on a bogus handle is a no-op too, since a handle outliving its voice is the
    /// NORMAL case rather than a caller's mistake.
    [Fact]
    public void AnEmptyOrInvalidPlayIsRefusedSafely()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        Assert.True(engine.IsHeadless);
        Assert.Equal(0, engine.ActiveVoiceCount);

        Assert.False(engine.Play(null).IsValid);

        using AudioClip empty = new AudioClip();
        Assert.False(engine.Play(empty).IsValid);

        using AudioClip garbage = new AudioClip();
        for (int i = 0; i < 64; i++)
        {
            garbage.EncodedData.Add((byte)i);
        }

        Assert.False(engine.Play(garbage).IsValid);

        VoiceHandle bogus = new VoiceHandle(3, 7);
        Assert.False(engine.IsValidHandle(bogus));
        Assert.False(engine.IsPlaying(bogus));
        engine.Stop(bogus);
        engine.SetPaused(bogus, true);
        engine.SetVoiceVolume(bogus, 0.5f);
        engine.SetVoicePosition(bogus, new Float3(1, 2, 3), new Float3(0, 0, 0));
        engine.Update(0.1f);
    }

    /// One engine's voice names nothing in another, though both sit in the same slot.
    [Fact]
    public void AVoiceOfOneEngineIsNotAnothers()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        using AudioEngine other = new AudioEngine(HeadlessSettings());
        using AudioClip? clip = MakeToneClip(1.0f);
        Assert.NotNull(clip);

        VoiceHandle mine = engine.Play(clip);
        VoiceHandle theirs = other.Play(clip);
        Assert.True(mine.IsValid && theirs.IsValid);
        Assert.Equal(theirs.Index, mine.Index); // the same slot in each engine
        Assert.False(other.IsValidHandle(mine));
        Assert.False(engine.IsValidHandle(theirs));
        other.Stop(mine); // not its voice: its own plays on
        Assert.True(other.IsPlaying(theirs));
    }

    /// A one shot runs out and reaps, and the NEXT play lands in the same slot with a new
    /// generation: the old handle stays dead, which is the whole point of the generation.
    [Fact]
    public void AOneShotReapsAndItsHandleNeverComesBack()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        using AudioClip? clip = MakeToneClip(0.1f);
        Assert.NotNull(clip);

        VoiceHandle first = engine.Play(clip);
        Assert.True(first.IsValid);
        Assert.True(engine.IsPlaying(first));
        Assert.Equal(1, engine.ActiveVoiceCount);

        for (int i = 0; (i < 6) && engine.IsValidHandle(first); i++)
        {
            engine.Update(0.1f);
        }

        Assert.False(engine.IsValidHandle(first));
        Assert.Equal(0, engine.ActiveVoiceCount);

        VoiceHandle second = engine.Play(clip);
        Assert.True(second.IsValid);

        // The freed slot comes back under a new handle: the old one stays dead.
        Assert.Equal(first.Index, second.Index);
        Assert.NotEqual(first, second);
        Assert.False(engine.IsValidHandle(first));
        Assert.True(engine.IsPlaying(second));
    }

    /// Stopping ALWAYS fades, and the voice stays addressable while it does: an instant cut is a
    /// click, and a click is the most audible thing an engine can do.
    [Fact]
    public void StopFadesFirstAndReapsAfterwards()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        using AudioClip? clip = MakeToneClip(0.5f);
        Assert.NotNull(clip);

        AudioPlayParams parameters = new AudioPlayParams { Loop = true };
        VoiceHandle voice = engine.Play(clip, parameters);
        Assert.True(voice.IsValid);
        engine.Update(0.05f);
        Assert.True(engine.IsPlaying(voice));

        engine.Stop(voice);
        Assert.True(engine.GetVoiceStatus(voice, out VoiceStatus status));
        Assert.True(status.Stopping);
        Assert.False(engine.IsPlaying(voice));

        // Still addressable: the fade is in flight, not finished.
        Assert.True(engine.IsValidHandle(voice));

        // A hundred milliseconds is far past the ten the fade takes.
        engine.Update(0.1f);
        Assert.False(engine.IsValidHandle(voice));
        Assert.Equal(0, engine.ActiveVoiceCount);
    }

    /// Pausing fades out but KEEPS the voice and its cursor; resuming fades back in.
    [Fact]
    public void PauseKeepsTheVoiceAndResumeFadesItBack()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        using AudioClip? clip = MakeToneClip(0.3f);
        Assert.NotNull(clip);

        AudioPlayParams parameters = new AudioPlayParams { Loop = true };
        VoiceHandle voice = engine.Play(clip, parameters);
        Assert.True(voice.IsValid);

        engine.SetPaused(voice, true);
        Assert.False(engine.IsPlaying(voice));
        Assert.True(engine.IsValidHandle(voice));

        // A paused voice is never reaped by the passage of time, however long it is left.
        for (int i = 0; i < 10; i++)
        {
            engine.Update(0.1f);
        }

        Assert.True(engine.GetVoiceStatus(voice, out VoiceStatus status));
        Assert.True(status.Paused);

        engine.SetPaused(voice, false);
        Assert.True(engine.IsPlaying(voice));
    }

    /// Pitch and volume ease over a duration and hold while the voice is paused, and a timed stop
    /// fades out over its time: what a game needs to speed its music up as a clock runs down.
    [Fact]
    public void PitchAndVolumeEaseHoldWhilePausedAndATimedStopFadesOverItsTime()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        using AudioClip? clip = MakeToneClip(0.5f);
        Assert.NotNull(clip);

        AudioPlayParams parameters = new AudioPlayParams { Loop = true };
        VoiceHandle voice = engine.Play(clip, parameters);
        Assert.True(voice.IsValid);

        static bool Close(float a, float b) => System.Math.Abs(a - b) < 1e-4f;

        // Eased: unchanged at once, half way at half time (the ease is symmetric), there at the
        // end.
        engine.SetVoicePitch(voice, 2.0f, 1.0f);
        engine.SetVoiceVolume(voice, 0.2f, 1.0f);
        Assert.True(engine.GetVoiceStatus(voice, out VoiceStatus status));
        Assert.True(Close(status.Pitch, 1.0f));

        // Update takes at most a quarter second a step: its hitch clamp.
        engine.Update(0.25f);
        engine.Update(0.25f);
        Assert.True(engine.GetVoiceStatus(voice, out status));
        Assert.True(Close(status.Pitch, 1.5f));
        Assert.True(Close(status.Volume, 0.6f));

        // Paused, the ease holds its place; resumed, it finishes.
        engine.SetPaused(voice, true);
        engine.Update(0.25f);
        Assert.True(engine.GetVoiceStatus(voice, out status));
        Assert.True(Close(status.Pitch, 1.5f));
        engine.SetPaused(voice, false);
        engine.Update(0.25f);
        engine.Update(0.25f);
        engine.Update(0.1f);
        Assert.True(engine.GetVoiceStatus(voice, out status));
        Assert.True(Close(status.Pitch, 2.0f));
        Assert.True(Close(status.Volume, 0.2f));

        // A plain set lands at once and ends any ease; a rate of nought is held off (it would
        // stall the voice).
        engine.SetVoicePitch(voice, 0.5f, 1.0f);
        engine.SetVoicePitch(voice, 0.0f);
        Assert.True(engine.GetVoiceStatus(voice, out status));
        Assert.True(Close(status.Pitch, 0.01f));
        engine.Update(0.25f);
        Assert.True(engine.GetVoiceStatus(voice, out status));
        Assert.True(Close(status.Pitch, 0.01f));

        // A timed stop: fading (no longer playing) for its time, then reaped.
        engine.Stop(voice, 0.5f);
        Assert.False(engine.IsPlaying(voice));
        engine.Update(0.2f);
        Assert.True(engine.IsValidHandle(voice));
        for (int i = 0; i < 6; i++)
        {
            engine.Update(0.1f);
        }

        Assert.False(engine.IsValidHandle(voice));
    }

    /// The setters land on the slot AND on the backend, and un-looping a voice lets it run out: a
    /// live change has to reach the mixer, not just the bookkeeping.
    [Fact]
    public void TheVoiceSettersLand()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        using AudioClip? clip = MakeToneClip(0.5f);
        Assert.NotNull(clip);

        AudioPlayParams parameters = new AudioPlayParams
        {
            Spatial = true,
            Loop = true,
            Pitch = 1.5f,
            Volume = 0.75f,
        };

        VoiceHandle voice = engine.Play(clip, parameters);
        Assert.True(voice.IsValid);
        Assert.True(engine.GetVoiceStatus(voice, out VoiceStatus status));
        Assert.True(Near(status.Pitch, 1.5f));
        Assert.True(Near(status.Volume, 0.75f));
        Assert.True(status.Spatial);

        engine.SetVoicePitch(voice, 0.5f);
        engine.SetVoiceVolume(voice, 0.25f);
        engine.SetVoicePan(voice, -0.5f);
        engine.SetVoicePosition(voice, new Float3(3, 4, 5), new Float3(1, 0, 0));
        Assert.True(engine.GetVoiceStatus(voice, out status));
        Assert.True(Near(status.Pitch, 0.5f));
        Assert.True(Near(status.Volume, 0.25f));
        Assert.True(Near(status.Position.X, 3.0f));
        Assert.True(Near(status.Position.Z, 5.0f));

        engine.SetVoiceLooping(voice, false);
        for (int i = 0; (i < 20) && engine.IsValidHandle(voice); i++)
        {
            engine.Update(0.1f);
        }

        Assert.False(engine.IsValidHandle(voice));
    }

    /// A spatial play of a stereo clip is downmixed and still plays: the mono guard warns once and
    /// fixes the imaging rather than refusing the play.
    [Fact]
    public void ASpatialStereoClipIsDownmixedAndStillPlays()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        using AudioClip? stereo = MakeToneClip(0.2f, 8000, 2);
        Assert.NotNull(stereo);

        AudioPlayParams parameters = new AudioPlayParams { Spatial = true };
        VoiceHandle voice = engine.Play(stereo, parameters);
        Assert.True(voice.IsValid);
        Assert.True(engine.IsPlaying(voice));

        engine.Update(0.05f);
        engine.Stop(voice);
        engine.Update(0.1f);
        Assert.False(engine.IsValidHandle(voice));
    }

    [Fact]
    public void StopAllFadesEveryVoiceOut()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        using AudioClip? clipA = MakeToneClip(1.0f);
        using AudioClip? clipB = MakeToneClip(1.0f, 4000, 1);
        Assert.NotNull(clipA);
        Assert.NotNull(clipB);

        AudioPlayParams parameters = new AudioPlayParams { Loop = true };
        VoiceHandle voiceA = engine.Play(clipA, parameters);
        VoiceHandle voiceB = engine.Play(clipB, parameters);
        Assert.True(voiceA.IsValid);
        Assert.True(voiceB.IsValid);

        engine.StopAll();
        engine.Update(0.2f);
        Assert.Equal(0, engine.ActiveVoiceCount);
        Assert.False(engine.IsValidHandle(voiceA));
        Assert.False(engine.IsValidHandle(voiceB));
    }

    /// The bus knobs are independent, and a mute REMEMBERS the level it will come back to rather
    /// than overwriting it with silence.
    [Fact]
    public void TheBusVolumesAndMutesAreIndependent()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        Assert.True(Near(engine.BusVolume(AudioBus.Master), 1.0f));

        engine.SetBusVolume(AudioBus.Music, 0.3f);
        Assert.True(Near(engine.BusVolume(AudioBus.Music), 0.3f));
        Assert.True(Near(engine.BusVolume(AudioBus.Effects), 1.0f));

        engine.SetBusMuted(AudioBus.Music, true);
        Assert.True(engine.BusMuted(AudioBus.Music));
        Assert.True(Near(engine.BusVolume(AudioBus.Music), 0.3f));

        engine.SetBusMuted(AudioBus.Music, false);
        Assert.False(engine.BusMuted(AudioBus.Music));
        Assert.True(Near(engine.BusVolume(AudioBus.Music), 0.3f));
    }

    /// The master gain clamps at silence but is NOT clamped above one: a boost is a legitimate ask,
    /// whereas a negative gain would invert the phase.
    [Fact]
    public void TheMasterVolumeClampsAtSilenceAndAllowsABoost()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        Assert.True(Near(engine.MasterVolume, 1.0f));

        engine.SetMasterVolume(0.25f);
        Assert.True(Near(engine.MasterVolume, 0.25f));

        engine.SetMasterVolume(-3.0f);
        Assert.True(Near(engine.MasterVolume, 0.0f));

        engine.SetMasterVolume(2.0f);
        Assert.True(Near(engine.MasterVolume, 2.0f));
    }

    /// The reported cursor is the voice's TRUE one: it advances with the data the mixer consumed
    /// rather than with wall time, holds still while paused, and wraps on a loop.
    [Fact]
    public void TheCursorFollowsTheMixerAndWrapsOnALoop()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        using AudioClip? clip = MakeToneClip(1.0f);
        Assert.NotNull(clip);

        AudioPlayParams parameters = new AudioPlayParams { AllowDedupe = false };
        VoiceHandle voice = engine.Play(clip, parameters);
        Assert.True(voice.IsValid);

        Assert.True(engine.GetVoiceStatus(voice, out VoiceStatus status));
        float start = status.CursorSeconds;
        Assert.True(start >= 0.0f);
        Assert.True(start < 0.05f);

        // About three hundred milliseconds of mixing.
        for (int i = 0; i < 18; i++)
        {
            engine.Update(1.0f / 60.0f);
        }

        Assert.True(engine.GetVoiceStatus(voice, out status));
        Assert.True(status.CursorSeconds > (start + 0.2f), $"at {status.CursorSeconds}");
        Assert.True(status.CursorSeconds < 0.6f);
        float mid = status.CursorSeconds;

        engine.SetPaused(voice, true);
        for (int i = 0; i < 12; i++)
        {
            engine.Update(1.0f / 60.0f);
        }

        Assert.True(engine.GetVoiceStatus(voice, out status));
        Assert.True(Near(status.CursorSeconds, mid, 0.02f));
        engine.SetPaused(voice, false);

        // A quarter second loop pumped for six tenths reads back INSIDE the clip.
        using AudioClip? shortClip = MakeToneClip(0.25f, 8000, 1);
        Assert.NotNull(shortClip);

        AudioPlayParams loopParams = new AudioPlayParams { Loop = true, AllowDedupe = false };
        VoiceHandle looping = engine.Play(shortClip, loopParams);
        Assert.True(looping.IsValid);
        for (int i = 0; i < 36; i++)
        {
            engine.Update(1.0f / 60.0f);
        }

        Assert.True(engine.GetVoiceStatus(looping, out status));
        Assert.True(engine.IsPlaying(looping));
        Assert.True(status.CursorSeconds >= 0.0f);
        Assert.True(status.CursorSeconds < 0.26f, $"wrapped to {status.CursorSeconds}");
    }

    /// Suspended for the background, the voices stay where they are.
    [Fact]
    public void SuspendedForTheBackgroundTheVoicesStayWhereTheyAre()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        using AudioClip? clip = MakeToneClip(0.3f);
        Assert.NotNull(clip);

        AudioPlayParams parameters = new AudioPlayParams { Loop = true };
        VoiceHandle voice = engine.Play(clip, parameters);
        Assert.True(voice.IsValid);
        Assert.False(engine.IsSuspended);

        engine.Suspend();
        Assert.True(engine.IsSuspended);
        engine.Suspend(); // once is enough; a second changes nothing
        Assert.True(engine.IsSuspended);
        Assert.True(engine.IsValidHandle(voice), "the output stops, not the voices");
        Assert.True(engine.IsPlaying(voice));

        engine.Resume();
        Assert.False(engine.IsSuspended);
        Assert.True(engine.IsPlaying(voice));
        engine.Stop(voice);
        engine.Update(0.1f);
    }

    /// A voice starts part way into its clip when asked, and a seek moves its cursor; it plays on
    /// from there. The active voices list it.
    [Fact]
    public void AVoiceStartsPartWayIntoItsClipAndASeekMovesItsCursor()
    {
        using AudioEngine engine = new AudioEngine(HeadlessSettings());
        using AudioClip? clip = MakeToneClip(2.0f);
        Assert.NotNull(clip);

        AudioPlayParams parameters = new AudioPlayParams
        {
            AllowDedupe = false,
            StartSeconds = 1.0f,
        };
        VoiceHandle voice = engine.Play(clip, parameters);
        Assert.True(voice.IsValid);
        Assert.True(engine.GetVoiceStatus(voice, out VoiceStatus status));
        Assert.True(System.Math.Abs(status.CursorSeconds - 1.0f) < 0.03f,
            $"started at {status.CursorSeconds}");

        List<VoiceHandle> active = [];
        engine.ActiveVoices(active);
        Assert.Single(active);
        Assert.Equal(voice, active[0]);

        engine.Update(0.1f);
        engine.SeekVoice(voice, 0.25f);
        Assert.True(engine.GetVoiceStatus(voice, out status));
        Assert.True(System.Math.Abs(status.CursorSeconds - 0.25f) < 0.02f,
            $"sought to {status.CursorSeconds}");
        engine.Update(0.1f);
        Assert.True(engine.GetVoiceStatus(voice, out status));
        Assert.True((status.CursorSeconds > 0.3f) && (status.CursorSeconds < 0.45f),
            $"played on to {status.CursorSeconds}");
    }
}
