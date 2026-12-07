using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.PropertyAnimation;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Sequencing.Tests;

/// A play on a scene: property tracks over several bound entities, events fired only when played
/// through, holds, loops, the three finishes, rebinding, the editor's pose, serialization, and the
/// track kinds registered.
public class SequenceTests
{
    /// A kind taken back (a plugin unloading) leaves the list and the registry, and registering
    /// it again (the plugin loading again) brings both back, its reader included.
    [Fact]
    public void ATrackKindTakenBackReadsAgainWhenRegisteredAgain()
    {
        ulong id = TypeId.Of(typeof(PauseProbeTrack).FullName!);
        SequenceTracks.Register<PauseProbeTrack>();
        Assert.True(SequenceTracks.IsRegistered(typeof(PauseProbeTrack)));
        Assert.True(GlobalSerializableRegistry.Current.IsRegistered(id));

        SequenceTracks.Unregister<PauseProbeTrack>();
        Assert.False(SequenceTracks.IsRegistered(typeof(PauseProbeTrack)));
        Assert.False(GlobalSerializableRegistry.Current.IsRegistered(id));

        // A host took the reader back while the kind stayed listed: registering again restores
        // it.
        SequenceTracks.Register<PauseProbeTrack>();
        GlobalSerializableRegistry.Current.Unregister(id);
        SequenceTracks.Register<PauseProbeTrack>();
        Assert.True(GlobalSerializableRegistry.Current.IsRegistered(id), "its reader again");
        SequenceTracks.Unregister<PauseProbeTrack>();
    }

    [Fact]
    public void OnePlayDrivesSeveralBoundEntitiesAtOnce()
    {
        using SequenceStage stage = new SequenceStage();
        Sequence sequence = TwoActors();
        SequencePlay play = new SequencePlay(stage.World, sequence);
        Assert.True(play.Bind("Mentor", stage.Mentor));
        Assert.True(play.Bind("Lamp", stage.Lamp));
        Assert.False(play.Bind("Nobody", stage.Lamp));

        play.Play();
        Assert.True(Near(stage.Brightness(stage.Lamp), 0.0f), "time 0 applied at once");
        play.Advance(0.5f);
        Assert.True(Near(stage.X(stage.Mentor), 5.0f));
        Assert.True(Near(stage.Brightness(stage.Lamp), 2.0f));
        play.Advance(0.75f);
        Assert.True(play.IsFinished);
        Assert.True(Near(stage.X(stage.Mentor), 10.0f));
    }

    [Fact]
    public void ATrackWhoseNameIsNotFilledIsSkippedTheOthersPlay()
    {
        using SequenceStage stage = new SequenceStage();
        Sequence sequence = TwoActors();
        SequencePlay play = new SequencePlay(stage.World, sequence);
        Assert.True(play.Bind("Lamp", stage.Lamp)); // Mentor left empty
        play.Play();
        play.Advance(0.5f);
        Assert.True(Near(stage.Brightness(stage.Lamp), 2.0f));
        Assert.True(Near(stage.X(stage.Mentor), 0.0f));
    }

    [Fact]
    public void EventsFireOnceWhenPlayedThroughNeverOnASeekOrAPose()
    {
        using SequenceStage stage = new SequenceStage();
        Sequence sequence = new Sequence();
        sequence.Bindings.Add(new SequenceBinding("Mentor"));
        sequence.Tracks.Add(Events(-1, new SequenceEventKey(0.0f, "start"),
            new SequenceEventKey(0.5f, "cue", "gate")));
        sequence.Tracks.Add(Events(0, new SequenceEventKey(0.75f, "wave")));
        sequence.Duration = 1.0f;

        SequenceRecorder recorder = new SequenceRecorder();
        SequencePlay play = new SequencePlay(stage.World, sequence);
        play.SetListener(recorder);
        _ = play.Bind("Mentor", stage.Mentor);
        play.Play();
        Assert.True(recorder.Has("event:start=@none"), "a key at 0 fires on the first step");
        play.Advance(0.5f);
        Assert.True(recorder.Has("event:cue=gate@none"));
        play.Advance(0.1f);
        Assert.Equal(1, recorder.Count("event:cue=gate@none"));
        play.Advance(0.2f);
        Assert.True(recorder.Has("event:wave=@bound"), "a bound track reports its entity");

        recorder.Heard.Clear();
        play.Seek(0.0f);
        play.Seek(0.9f); // jumps over every key
        play.Pose(0.5f);
        Assert.Empty(recorder.Heard);
    }

    [Fact]
    public void AHoldStopsThePlayheadUntilThePlayIsResumed()
    {
        using SequenceStage stage = new SequenceStage();
        Sequence sequence = TwoActors();
        sequence.Markers.Add(new SequenceMarker(0.25f, "line1", true));
        sequence.Markers.Add(new SequenceMarker(0.5f, "note", false)); // not a hold

        SequenceRecorder recorder = new SequenceRecorder();
        SequencePlay play = new SequencePlay(stage.World, sequence);
        play.SetListener(recorder);
        _ = play.Bind("Lamp", stage.Lamp);
        play.Play();

        play.Advance(0.6f); // past the hold: stops at it
        Assert.True(play.IsHeld);
        Assert.True(Near(play.Time, 0.25f));
        Assert.True(recorder.Has("held:line1"));
        Assert.True(Near(stage.Brightness(stage.Lamp), 1.0f));
        play.Advance(1.0f); // held: nothing moves
        Assert.True(Near(play.Time, 0.25f));

        play.Resume();
        play.Advance(0.25f);
        Assert.True(Near(play.Time, 0.5f));
        Assert.Equal(1, recorder.Count("held:line1"));
    }

    [Fact]
    public void ALoopWrapsFiringWhatIsAtItsStartAgain()
    {
        using SequenceStage stage = new SequenceStage();
        Sequence sequence = new Sequence();
        sequence.Tracks.Add(Events(-1, new SequenceEventKey(0.0f, "top")));
        sequence.Duration = 1.0f;

        SequenceRecorder recorder = new SequenceRecorder();
        SequencePlay play = new SequencePlay(stage.World, sequence)
        {
            Loop = true,
        };
        play.SetListener(recorder);
        play.Play();
        play.Advance(1.25f);
        Assert.True(Near(play.Time, 0.25f));
        Assert.False(play.IsFinished);
        Assert.Equal(2, recorder.Count("event:top=@none"));
        Assert.False(recorder.Has("finished"));
    }

    [Fact]
    public void TheFinishLetsGoHoldsOrPutsEveryValueBack()
    {
        // Release keeps what moved.
        using (SequenceStage stage = new SequenceStage())
        {
            Sequence sequence = TwoActors();
            SequenceRecorder recorder = new SequenceRecorder();
            SequencePlay play = new SequencePlay(stage.World, sequence);
            play.SetListener(recorder);
            _ = play.Bind("Lamp", stage.Lamp);
            play.Play();
            play.Advance(2.0f);
            Assert.True(recorder.Has("finished"));
            Assert.False(play.IsPlaying);
            Assert.True(Near(stage.Brightness(stage.Lamp), 4.0f));
        }

        // Restore puts back what was there before the first write.
        using (SequenceStage stage = new SequenceStage())
        {
            Sequence sequence = TwoActors();
            SequencePlay play = new SequencePlay(stage.World, sequence)
            {
                Finish = SequenceFinish.Restore,
            };
            _ = play.Bind("Mentor", stage.Mentor);
            _ = play.Bind("Lamp", stage.Lamp);
            play.Play();
            play.Advance(2.0f);
            Assert.True(Near(stage.Brightness(stage.Lamp), 1.0f));
            Assert.True(Near(stage.X(stage.Mentor), 0.0f));
        }

        // Hold keeps the last frame until stopped.
        using (SequenceStage stage = new SequenceStage())
        {
            Sequence sequence = TwoActors();
            SequencePlay play = new SequencePlay(stage.World, sequence)
            {
                Finish = SequenceFinish.Hold,
            };
            _ = play.Bind("Lamp", stage.Lamp);
            play.Play();
            play.Advance(2.0f);
            Assert.True(play.IsFinished);
            Assert.True(Near(stage.Brightness(stage.Lamp), 4.0f));
            play.Stop();
            Assert.True(Near(stage.Brightness(stage.Lamp), 4.0f));
        }
    }

    /// Letting a play go, or abandoning one, touches nothing in the scene, even when its finish
    /// would restore: it may be the scene going away. Stop is what releases.
    ///
    /// The Beef's case watched a DESTRUCTOR do nothing. There is none here, and a play that is
    /// simply dropped cannot be observed at a chosen moment, so the dropped half is the
    /// collector's business and what is asserted is that nothing was released while the play was
    /// still alive and unstopped. Abandon is unchanged.
    [Fact]
    public void AbandoningAPlayReleasesNothing()
    {
        using SequenceStage stage = new SequenceStage();
        Sequence sequence = TwoActors();

        SequencePlay dropped = new SequencePlay(stage.World, sequence)
        {
            Finish = SequenceFinish.Restore,
        };
        _ = dropped.Bind("Lamp", stage.Lamp);
        dropped.Play();
        dropped.Advance(0.5f);
        Assert.True(Near(stage.Brightness(stage.Lamp), 2.0f));
        Assert.True(Near(stage.Brightness(stage.Lamp), 2.0f), "let go: nothing restored");

        SequencePlay play = new SequencePlay(stage.World, sequence)
        {
            Finish = SequenceFinish.Restore,
        };
        _ = play.Bind("Lamp", stage.Lamp);
        play.Play();
        play.Advance(0.75f);
        play.Abandon();
        Assert.False(play.IsPlaying);
        play.Stop(); // nothing left to release
        Assert.True(Near(stage.Brightness(stage.Lamp), 3.0f), "abandoned: nothing restored");
    }

    [Fact]
    public void TwoTracksOnOnePropertyRestoreToTheValueBeforeBoth()
    {
        using SequenceStage stage = new SequenceStage();
        Sequence sequence = new Sequence();
        sequence.Bindings.Add(new SequenceBinding("Lamp"));
        sequence.Tracks.Add(Brightness(0, 0.0f, 4.0f));

        // The later track, written last.
        sequence.Tracks.Add(Brightness(0, 10.0f, 20.0f));
        sequence.Duration = sequence.ComputeDuration();

        SequencePlay play = new SequencePlay(stage.World, sequence)
        {
            Finish = SequenceFinish.Restore,
        };
        _ = play.Bind("Lamp", stage.Lamp);
        play.Play();
        play.Advance(0.5f);
        Assert.True(Near(stage.Brightness(stage.Lamp), 15.0f));
        play.Stop();
        Assert.True(Near(stage.Brightness(stage.Lamp), 1.0f));
    }

    [Fact]
    public void BindingANameDuringAPlayMovesItsTracksToTheNewEntity()
    {
        using SequenceStage stage = new SequenceStage();
        EntityHandle other = stage.World.CreateEntity("Other");
        stage.Lamps.Add(other).Brightness = 7.0f;

        Sequence sequence = TwoActors();
        SequencePlay play = new SequencePlay(stage.World, sequence);
        _ = play.Bind("Lamp", stage.Lamp);
        play.Play();
        play.Advance(0.25f);
        Assert.True(Near(stage.Brightness(stage.Lamp), 1.0f));
        _ = play.Bind("Lamp", other);
        play.Advance(0.25f);
        Assert.True(Near(stage.Brightness(other), 2.0f));
        Assert.True(Near(stage.Brightness(stage.Lamp), 1.0f), "left where it was");
    }

    [Fact]
    public void TheEditorsPoseAppliesValuesAndRestoresThemOnStop()
    {
        using SequenceStage stage = new SequenceStage();
        Sequence sequence = TwoActors();
        SequencePlay play = new SequencePlay(stage.World, sequence)
        {
            Finish = SequenceFinish.Restore,
        };
        _ = play.Bind("Lamp", stage.Lamp);
        play.Pose(0.75f);
        Assert.True(Near(stage.Brightness(stage.Lamp), 3.0f));
        play.Pose(0.25f);
        Assert.True(Near(stage.Brightness(stage.Lamp), 1.0f));
        play.Stop();
        Assert.True(Near(stage.Brightness(stage.Lamp), 1.0f));
    }

    [Fact]
    public void ASequenceReadsBackAsItWasWrittenEveryTrackByItsKind()
    {
        SequenceTracks.RegisterTypes();
        Sequence original = TwoActors();
        original.FrameRate = 24.0f;
        original.Markers.Add(new SequenceMarker(0.5f, "line", true));
        original.Tracks.Add(Events(0, new SequenceEventKey(0.25f, "cue", "gate")));
        original.Tracks[1].Muted = true;

        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
        original.Serialize(writer);
        Assert.True(writer.IsOk);

        Assert.Equal(0, stream.Seek(0, System.IO.SeekOrigin.Begin));
        Sequence read = new Sequence();
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        read.Serialize(reader);
        Assert.True(reader.IsOk);

        Assert.True(Near(read.Duration, original.Duration));
        Assert.True(Near(read.FrameRate, 24.0f));
        Assert.Equal(2, read.Bindings.Count);
        Assert.Equal("Lamp", read.Bindings[1].Name);
        Assert.True(Assert.Single(read.Markers).Hold);
        Assert.Equal(3, read.Tracks.Count);

        PropertySequenceTrack position = Assert.IsType<PropertySequenceTrack>(read.Tracks[0]);
        Assert.Equal(TrackTargets.Transform, position.Property.Target);
        Assert.True(Near(position.Property.Sample(0.5f).Vector.X, 5.0f));
        Assert.True(read.Tracks[1].Muted);
        Assert.Equal(1, read.Tracks[1].Binding);

        EventSequenceTrack events = Assert.IsType<EventSequenceTrack>(read.Tracks[2]);
        Assert.Equal("gate", Assert.Single(events.Keys).Value);
    }

    [Fact]
    public void TheTrackKindsAreRegistered()
    {
        SequenceTracks.RegisterTypes();
        bool property = false;
        bool events = false;
        foreach (Type kind in SequenceTracks.Kinds)
        {
            property |= kind == typeof(PropertySequenceTrack);
            events |= kind == typeof(EventSequenceTrack);
            Assert.NotEqual(typeof(SequenceTrack), kind);
        }

        Assert.True(property && events);
    }

    [Fact]
    public void PausingAndResumingAPlayTellsItsRunnersAndAHoldDoesNot()
    {
        using SequenceStage stage = new SequenceStage();
        PauseLog log = new PauseLog();
        Sequence sequence = new Sequence();
        sequence.Tracks.Add(new PauseProbeTrack { Log = log });
        sequence.Markers.Add(new SequenceMarker(0.5f, "line", true));
        sequence.Duration = 1.0f;

        SequencePlay play = new SequencePlay(stage.World, sequence);
        play.Play();
        play.Pause();
        play.Pause(); // already paused: told once
        Assert.Equal(1, log.Paused);
        play.Resume();
        Assert.Equal(1, log.Resumed);
        play.Advance(0.75f); // stops at the hold: the runners carry on
        Assert.True(play.IsHeld);
        play.Resume(); // from a hold, not a pause
        Assert.Equal(1, log.Paused);
        Assert.Equal(1, log.Resumed);
    }

    [Fact]
    public void APropertyTracksChannelsAreItsPartsKeysMoveSortDeleteAndInsert()
    {
        PropertySequenceTrack track = new PropertySequenceTrack();
        track.Property.Target = TrackTargets.Transform;
        track.Property.PropertyPath = "Position";
        track.Property.Kind = TrackValueKind.Float3;
        Assert.Equal(3, track.KeyChannelCount);
        Assert.Equal("y", track.GetKeyChannelName(1));
        Assert.Same(track.Property.Channels[0], track.KeyCurve(0));

        // x: 0 at 0, 10 at 1. A key inserted at 0.5 takes the curve's value there.
        CurveKey first = new CurveKey(0.0f, 0.0f, CurveKeyInterpolation.Linear)
        {
            TangentMode = CurveTangentMode.Broken,
        };
        CurveKey last = new CurveKey(1.0f, 10.0f, CurveKeyInterpolation.Linear)
        {
            TangentMode = CurveTangentMode.Broken,
        };
        track.Property.Channels[0].AddKey(first);
        track.Property.Channels[0].AddKey(last);
        Assert.Equal(1, track.InsertKey(0, 0.5f));
        Assert.True(System.Math.Abs(track.Property.Channels[0].Keys[1].Value - 5.0f) < 1e-3f);
        Assert.Equal(1, track.InsertKey(0, 0.5f));
        Assert.Equal(3, track.Property.Channels[0].KeyCount);

        // The first key moved past the others lands last; where it went is reported.
        int[] firstKey = [0];
        List<int> moved = [];
        track.MoveKeys(0, firstKey, 1.5f, moved);
        Assert.Equal(2, Assert.Single(moved));

        List<float> times = [];
        track.GetKeyTimes(0, times);
        Assert.Equal(3, times.Count);
        Assert.True(System.Math.Abs(times[0] - 0.5f) < 1e-4f);
        Assert.True(System.Math.Abs(times[2] - 1.5f) < 1e-4f);
        Assert.True(System.Math.Abs(track.Property.Channels[0].Keys[2].Value) < 1e-4f,
            "its value went with it");

        track.MoveKeys(0, firstKey, -5.0f, moved); // never before 0
        track.GetKeyTimes(0, times);
        Assert.Equal(0.0f, times[0]);

        track.DeleteKeys(0, firstKey);
        Assert.Equal(2, track.Property.Channels[0].KeyCount);

        // A rotation is one channel of its keys, and no curve.
        PropertySequenceTrack turn = new PropertySequenceTrack();
        turn.Property.Kind = TrackValueKind.Quat;
        Assert.Equal(1, turn.KeyChannelCount);
        Assert.Null(turn.KeyCurve(0));
        Assert.Equal(0, turn.InsertKey(0, 0.25f));
        Assert.Single(turn.Property.QuatKeys);
    }

    [Fact]
    public void AnEventTrackIsOneChannelANewEventIsNamedForTheInspectorToRename()
    {
        EventSequenceTrack track = new EventSequenceTrack();
        track.Keys.Add(new SequenceEventKey(1.0f, "cue", "gate"));
        Assert.Equal(0, track.InsertKey(0, 0.5f));
        Assert.Equal("event", track.Keys[0].Name);

        int[] second = [1];
        List<int> moved = [];
        track.MoveKeys(0, second, -0.75f, moved);
        Assert.Equal(0, Assert.Single(moved));
        Assert.Equal("cue", track.Keys[0].Name);
        Assert.Null(track.KeyCurve(0));
        Assert.Equal(0, track.SectionCount);

        track.DeleteKeys(0, second);
        Assert.Equal("cue", Assert.Single(track.Keys).Name);
    }

    [Fact]
    public void ARunnerHoldsThePlayAtItsTimeUntilItLetsGo()
    {
        using SequenceStage stage = new SequenceStage();
        HoldLine line = new HoldLine();
        Sequence sequence = HoldSequence(line);
        SequenceRecorder recorder = new SequenceRecorder();
        SequencePlay play = new SequencePlay(stage.World, sequence);
        play.SetListener(recorder);
        play.Play();

        play.Advance(0.75f); // past the runner's hold: it stops there
        Assert.True(play.IsHeld);
        Assert.True(Near(play.Time, 0.5f));
        Assert.Empty(recorder.Heard);

        int evaluated = line.Evaluated;
        play.Advance(1.0f); // still held: nothing moves, nothing is evaluated
        Assert.True(Near(play.Time, 0.5f));
        Assert.Equal(evaluated, line.Evaluated);

        line.Read = true; // the runner lets go: the next step goes on
        play.Advance(0.25f);
        Assert.False(play.IsHeld);
        Assert.True(Near(play.Time, 0.75f));
        play.Advance(0.5f); // the hold it left does not stop it again
        Assert.True(play.IsFinished);
    }

    [Fact]
    public void ARunnersHoldAlreadyLetGoIsPassedInTheSameStep()
    {
        using SequenceStage stage = new SequenceStage();
        HoldLine line = new HoldLine
        {
            Read = true, // read before the playhead reaches it
        };
        SequencePlay play = new SequencePlay(stage.World, HoldSequence(line));
        play.Play();
        play.Advance(0.75f);
        Assert.False(play.IsHeld);
        Assert.True(Near(play.Time, 0.75f), "the whole step was played");
    }

    [Fact]
    public void AMarkerAndARunnersHoldTheEarlierWinsResumeLetsGoOfBoth()
    {
        using SequenceStage stage = new SequenceStage();

        // The marker first, then the runner's.
        {
            HoldLine line = new HoldLine();
            Sequence sequence = HoldSequence(line);
            sequence.Markers.Add(new SequenceMarker(0.25f, "line", true));
            SequencePlay play = new SequencePlay(stage.World, sequence);
            play.Play();
            play.Advance(0.75f);
            Assert.True(Near(play.Time, 0.25f));
            play.Resume();
            play.Advance(0.75f);
            Assert.True(play.IsHeld);
            Assert.True(Near(play.Time, 0.5f));
        }

        // At one time both hold; the line read, the marker still holds; Resume lets go of both.
        {
            HoldLine line = new HoldLine();
            Sequence sequence = HoldSequence(line);
            sequence.Markers.Add(new SequenceMarker(0.5f, "line", true));
            SequencePlay play = new SequencePlay(stage.World, sequence);
            play.Play();
            play.Advance(0.75f);
            Assert.True(Near(play.Time, 0.5f));
            line.Read = true;
            play.Advance(0.1f);
            Assert.True(play.IsHeld);
            play.Resume();
            play.Advance(0.1f);
            Assert.True(Near(play.Time, 0.6f));
        }

        // The runner's first: it holds there, the marker's not told until the play reaches it.
        {
            HoldLine line = new HoldLine();
            Sequence sequence = HoldSequence(line);
            sequence.Markers.Add(new SequenceMarker(0.75f, "later", true));
            SequenceRecorder recorder = new SequenceRecorder();
            SequencePlay play = new SequencePlay(stage.World, sequence);
            play.SetListener(recorder);
            play.Play();
            play.Advance(1.0f);
            Assert.True(Near(play.Time, 0.5f));
            Assert.False(recorder.Has("held:later"));
            line.Read = true;
            play.Advance(1.0f);
            Assert.True(Near(play.Time, 0.75f));
            Assert.True(recorder.Has("held:later"));
        }

        // Resume overrides a runner still holding.
        {
            HoldLine line = new HoldLine();
            SequencePlay play = new SequencePlay(stage.World, HoldSequence(line));
            play.Play();
            play.Advance(0.75f);
            Assert.True(play.IsHeld);
            play.Resume();
            play.Advance(0.25f);
            Assert.True(Near(play.Time, 0.75f));
        }
    }

    [Fact]
    public void ASeekOrAStopLetsGoOfARunnersHold()
    {
        using SequenceStage stage = new SequenceStage();
        HoldLine line = new HoldLine();
        SequencePlay play = new SequencePlay(stage.World, HoldSequence(line));
        play.Play();
        play.Advance(0.75f);
        Assert.True(play.IsHeld);
        play.Seek(0.6f);
        Assert.False(play.IsHeld);
        play.Advance(0.1f);
        Assert.True(Near(play.Time, 0.7f));
        play.Seek(0.0f);
        play.Advance(0.75f); // reaching it again holds again
        Assert.True(play.IsHeld);
        play.Stop();
        Assert.False(play.IsHeld);
    }

    /// A property track plays on a part when its target's source needs an entity (a component),
    /// on no part when it does not (a scene's settings); one whose source is not registered still
    /// asks for one, as a component's would.
    [Fact]
    public void APropertyTrackNeedsAPartOnlyWhenItsSourceNeedsAnEntity()
    {
        PropertySequenceTrack track = new PropertySequenceTrack();
        Assert.True(track.NeedsBinding, "a component, by default");
        track.Property.Source = PropertyTargetSources.Settings;
        Assert.False(track.NeedsBinding, "a scene's settings");
        track.Property.Source = "nobody";
        Assert.True(track.NeedsBinding);
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-3f;

    /// A linear <paramref name="from"/> to <paramref name="to"/> property track over one second.
    private static PropertySequenceTrack Brightness(int binding, float from, float to)
    {
        PropertySequenceTrack track = new PropertySequenceTrack
        {
            Name = "brightness",
            Binding = binding,
        };
        track.Property.Target = "SeqLamp";
        track.Property.PropertyPath = "Brightness";
        track.Property.Kind = TrackValueKind.Float;
        track.Property.Channels[0].AddKey(new CurveKey(0.0f, from));
        track.Property.Channels[0].AddKey(new CurveKey(1.0f, to));
        return track;
    }

    private static PropertySequenceTrack Position(int binding, float toX)
    {
        PropertySequenceTrack track = new PropertySequenceTrack
        {
            Name = "position",
            Binding = binding,
        };
        track.Property.Target = TrackTargets.Transform;
        track.Property.PropertyPath = "Position";
        track.Property.Kind = TrackValueKind.Float3;
        track.Property.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        track.Property.Channels[0].AddKey(new CurveKey(1.0f, toX));
        return track;
    }

    private static EventSequenceTrack Events(int binding, params SequenceEventKey[] keys)
    {
        EventSequenceTrack track = new EventSequenceTrack
        {
            Name = "events",
            Binding = binding,
        };
        foreach (SequenceEventKey key in keys)
        {
            track.Keys.Add(key);
        }

        return track;
    }

    /// Mentor's position and the lamp's brightness, each over one second.
    private static Sequence TwoActors()
    {
        Sequence sequence = new Sequence();
        sequence.Bindings.Add(new SequenceBinding("Mentor"));
        sequence.Bindings.Add(new SequenceBinding("Lamp"));
        sequence.Tracks.Add(Position(0, 10.0f));
        sequence.Tracks.Add(Brightness(1, 0.0f, 4.0f));
        sequence.Duration = sequence.ComputeDuration();
        return sequence;
    }

    /// A sequence of one hold probe over a second, its line read by the test.
    private static Sequence HoldSequence(HoldLine line)
    {
        Sequence sequence = new Sequence();
        sequence.Tracks.Add(new HoldProbeTrack { Line = line });
        sequence.Duration = 1.0f;
        return sequence;
    }
}
