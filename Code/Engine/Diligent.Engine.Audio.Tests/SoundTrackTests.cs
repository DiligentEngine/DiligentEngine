using System;
using System.Collections.Generic;
using Diligent.Audio;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Sequencing;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Audio.Tests;

/// A sequence's sound track on a playing scene: a section entered part way starts its voice there, a
/// voice that wanders is moved back to the playhead and a jump moves it at once, the voice pauses
/// with the play and plays on at a hold, and the play letting go stops it.
[Collection("EngineAudio")]
public sealed class SoundTrackTests
{
    [Fact]
    public void ASectionsVoiceStartsWithItPartWayInWhenEnteredPartWay()
    {
        using SoundStage stage = new SoundStage();
        Sequence sequence = Line(stage.Line, 1.0f);
        Assert.True(Near(sequence.Duration, 3.0f, 1e-4f));
        SequencePlay play = new SequencePlay(stage.Audio.Scene, sequence);
        play.Play();
        stage.Run(play, 0.5f);
        Assert.False(stage.Voice().IsValid, "before the section");

        // A second into the line.
        play.Seek(2.0f);
        Assert.True(stage.Voice().IsValid);
        Assert.True(Near(stage.Cursor(), 1.0f, 0.03f), $"entered at {stage.Cursor()}");
        stage.Run(play, 0.5f);
        Assert.True(Near(stage.Cursor(), 1.5f, 0.075f), $"played on to {stage.Cursor()}");
        play.Stop();
        stage.Audio.Engine.Update(0.05f);
        Assert.False(stage.Voice().IsValid);
    }

    [Fact]
    public void AVoiceThatWandersFromThePlayheadIsMovedBack()
    {
        using SoundStage stage = new SoundStage();
        Sequence sequence = Line(stage.Line, 0.0f);
        SequencePlay play = new SequencePlay(stage.Audio.Scene, sequence);
        play.Play();
        stage.Run(play, 0.5f);
        Assert.True(stage.Voice().IsValid);

        // A second ahead of the playhead.
        stage.Audio.Engine.SeekVoice(stage.Voice(), 1.5f);
        play.Advance(0.05f);
        Assert.True(Near(stage.Cursor(), 0.55f, 0.03f), $"moved back to {stage.Cursor()}");
        play.Stop();
    }

    [Fact]
    public void TheVoicePausesWithThePlayAndPlaysOnAtAHold()
    {
        using SoundStage stage = new SoundStage();
        Sequence sequence = Line(stage.Line, 0.0f);
        sequence.Markers.Add(new SequenceMarker(0.5f, "wait", true));
        SequencePlay play = new SequencePlay(stage.Audio.Scene, sequence);
        play.Play();
        stage.Run(play, 0.25f);
        play.Pause();

        // The declick lands.
        stage.Audio.Engine.Update(0.05f);
        float pausedAt = stage.Cursor();
        stage.Mix(0.5f);
        Assert.True(Near(stage.Cursor(), pausedAt, 0.01f),
            $"paused at {pausedAt}, now {stage.Cursor()}");
        play.Resume();

        // Reaches the hold at 0.5.
        stage.Run(play, 0.5f);
        Assert.True(play.IsHeld);
        float heldAt = stage.Cursor();
        stage.Mix(0.5f);
        Assert.True(stage.Cursor() > heldAt + 0.4f,
            "the line carries on while the game waits");
        play.Stop();
    }

    [Fact]
    public void ASequenceReadsItsSoundSectionsBackByTheirKind()
    {
        AudioSequenceTracks.Register();
        SoundSequenceTrack track = new SoundSequenceTrack
        {
            Binding = 0,
        };
        SoundSection section = new SoundSection();
        Guid clipId = new Guid(0x56, 0x78, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        section.Clip.SetId(clipId);
        section.Start = 0.5f;
        section.Length = 4.0f;
        section.Offset = 0.25f;
        section.Volume = 0.75f;
        section.Bus = AudioBus.Music;
        section.Loop = true;
        track.Sections.Add(section);
        Sequence original = new Sequence();
        original.Bindings.Add(new SequenceBinding("Speaker"));
        original.Tracks.Add(track);

        MemoryStream stream = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            original.Serialize(writer);
            Assert.True(writer.IsOk);
        }

        Assert.Equal(0, stream.Seek(0, System.IO.SeekOrigin.Begin));
        Sequence read = new Sequence();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            read.Serialize(reader);
            Assert.True(reader.IsOk);
        }

        Assert.Single(read.Tracks);
        SoundSequenceTrack? sounds = read.Tracks[0] as SoundSequenceTrack;
        Assert.NotNull(sounds);
        Assert.Single(sounds.Sections);
        SoundSection back = sounds.Sections[0];
        Assert.Equal(clipId, back.Clip.Id);
        Assert.True(Near(back.Start, 0.5f, 1e-4f) && Near(back.Length, 4.0f, 1e-4f)
            && Near(back.Offset, 0.25f, 1e-4f));
        Assert.True(Near(back.Volume, 0.75f, 1e-4f));
        Assert.Equal(AudioBus.Music, back.Bus);
        Assert.True(back.Loop);
        Assert.True(Near(sounds.Duration, 4.5f, 1e-4f));
    }

    [Fact]
    public void AStartTrimmedLaterMovesTheSoundsOffsetWithIt()
    {
        SoundSequenceTrack track = new SoundSequenceTrack();
        Assert.Equal(0, track.AddSection(1.0f));
        track.SetSection(0, 1.25f, 0.75f);
        Assert.True(Near(track.Sections[0].Offset, 0.25f, 1e-4f));
        Assert.True(Near(track.Sections[0].Length, 0.75f, 1e-4f));
        track.RemoveSection(0);
        Assert.Equal(0, track.SectionCount);
    }

    private static bool Near(float a, float b, float epsilon) => Abs(a - b) <= epsilon;

    /// The line from `start` on the timeline, from its own start.
    private static Sequence Line(AudioClip clip, float start)
    {
        SoundSequenceTrack track = new SoundSequenceTrack();
        SoundSection section = new SoundSection();
        section.Clip.SetDirect(clip);
        section.Start = start;
        track.Sections.Add(section);
        Sequence sequence = new Sequence();
        sequence.Tracks.Add(track);
        sequence.Duration = track.Duration;
        return sequence;
    }

    private sealed class SoundStage : IDisposable
    {
        public SoundStage()
        {
            Line = AudioPlayScene.AddClip(2.0f);
            Audio.Start();
        }

        public AudioPlayScene Audio { get; } = new AudioPlayScene();

        /// BORROWED from the fixture.
        public AudioClip Line { get; }

        /// The one voice playing (the track's); invalid when none.
        public VoiceHandle Voice()
        {
            List<VoiceHandle> voices = [];
            Audio.Engine.ActiveVoices(voices);
            return (voices.Count == 1) ? voices[0] : default;
        }

        public float Cursor()
        {
            Assert.True(Audio.Engine.GetVoiceStatus(Voice(), out VoiceStatus status));
            return status.CursorSeconds;
        }

        /// Mixes `seconds` in small steps, as a frame loop would.
        public void Mix(float seconds)
        {
            for (float t = 0.0f; t < seconds - 1.0e-4f; t += 0.05f)
            {
                Audio.Engine.Update(0.05f);
            }
        }

        /// Plays the sequence and the mixer on together.
        public void Run(SequencePlay play, float seconds)
        {
            for (float t = 0.0f; t < seconds - 1.0e-4f; t += 0.05f)
            {
                play.Advance(0.05f);
                Audio.Engine.Update(0.05f);
            }
        }

        public void Dispose() => Audio.Dispose();
    }
}
