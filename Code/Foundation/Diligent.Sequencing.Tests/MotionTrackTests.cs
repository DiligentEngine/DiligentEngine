using Diligent.Core;
using Diligent.Core.Serialization;
using Xunit;

namespace Diligent.Sequencing.Tests;

/// The kinds that move a part without keying a property: show and hide it, turn it toward another
/// part, shake it on top of what else moves it.
public class MotionTrackTests
{
    [Fact]
    public void AShowHideTrackHidesThenShowsItsPartAndARestoreBringsBackWhatItWas()
    {
        using SequenceStage stage = new SequenceStage();
        Sequence sequence = new Sequence();
        sequence.Bindings.Add(new SequenceBinding("Mentor"));
        ShowHideSequenceTrack track = new ShowHideSequenceTrack { Binding = 0 };
        Assert.Equal(0, track.InsertKey(0, 0.5f));
        Assert.Equal(1, track.InsertKey(0, 1.0f));
        Assert.False(track.Keys[0].Shown); // the first key hides
        Assert.True(track.Keys[1].Shown);  // the next flips it back
        sequence.Tracks.Add(track);
        sequence.Duration = 1.5f;

        SequencePlay play = new SequencePlay(stage.World, sequence) { Finish = SequenceFinish.Restore };
        _ = play.Bind("Mentor", stage.Mentor);
        play.Play();
        Assert.True(stage.World.IsActive(stage.Mentor)); // before the first key, as it was
        play.Advance(0.6f);
        Assert.False(stage.World.IsActive(stage.Mentor));
        play.Advance(0.6f);
        Assert.True(stage.World.IsActive(stage.Mentor));

        track.Keys[1].Shown = false;
        SequencePlay again = new SequencePlay(stage.World, sequence) { Finish = SequenceFinish.Restore };
        _ = again.Bind("Mentor", stage.Mentor);
        again.Play();
        again.Advance(1.2f);
        Assert.False(stage.World.IsActive(stage.Mentor));
        again.Advance(1.0f);
        Assert.True(again.IsFinished);
        Assert.True(stage.World.IsActive(stage.Mentor)); // restored
    }

    [Fact]
    public void ALookAtTrackTurnsItsPartToFaceAnotherPartDuringItsSections()
    {
        using SequenceStage stage = new SequenceStage();
        stage.World.SetLocalPosition(stage.Lamp, new Float3(10.0f, 0.0f, 0.0f));
        stage.World.UpdateTransforms();
        Sequence sequence = new Sequence();
        sequence.Bindings.Add(new SequenceBinding("Mentor"));
        sequence.Bindings.Add(new SequenceBinding("Lamp"));
        LookAtSequenceTrack track = new LookAtSequenceTrack { Binding = 0 };
        track.Sections.Add(new LookAtSection(0.5f, 1.0f, "Lamp"));
        sequence.Tracks.Add(track);
        sequence.Duration = 2.0f;

        SequencePlay play = new SequencePlay(stage.World, sequence) { Finish = SequenceFinish.Restore };
        _ = play.Bind("Mentor", stage.Mentor);
        _ = play.Bind("Lamp", stage.Lamp);
        play.Play();
        Assert.Equal(Quaternion.Identity, stage.World.GetLocalTransform(stage.Mentor).Rotation);
        play.Advance(1.0f);

        // Its forward, minus Z, now points along plus X, at the lamp.
        Float3 forward = Diligent.Core.Math.RotateVector(stage.World.GetLocalTransform(stage.Mentor).Rotation,
            new Float3(0.0f, 0.0f, -1.0f));
        Assert.True(System.Math.Abs(forward.X - 1.0f) < 1e-4f, $"forward {forward}");
        Assert.True(System.Math.Abs(forward.Z) < 1e-4f);

        play.Advance(2.0f);
        Assert.Equal(Quaternion.Identity, stage.World.GetLocalTransform(stage.Mentor).Rotation);
        Assert.Equal(Quaternion.Identity, LookAtSequenceTrack.Facing(Float3.Zero));
    }

    [Fact]
    public void AShakeTremblesItsPartOnTopOfWhatElseMovesItAndLeavesNothingBehind()
    {
        using SequenceStage stage = new SequenceStage();
        Sequence sequence = new Sequence();
        sequence.Bindings.Add(new SequenceBinding("Mentor"));
        ShakeSequenceTrack track = new ShakeSequenceTrack { Binding = 0 };
        Assert.Equal(0, track.AddSection(0.0f));
        track.Sections[0].Duration = 1.0f;
        track.Sections[0].Amplitude = new Float3(0.5f, 0.5f, 0.0f);
        sequence.Tracks.Add(track);
        sequence.Duration = 1.0f;

        stage.World.SetLocalPosition(stage.Mentor, new Float3(3.0f, 0.0f, 0.0f));
        SequencePlay play = new SequencePlay(stage.World, sequence);
        _ = play.Bind("Mentor", stage.Mentor);
        play.Play();
        play.Advance(0.13f);
        Float3 shaken = stage.World.GetLocalTransform(stage.Mentor).Position;
        Assert.NotEqual(new Float3(3.0f, 0.0f, 0.0f), shaken);
        Assert.True(System.Math.Abs(shaken.X - 3.0f) <= 0.5f);

        // Something else places the part between frames: the shake goes on top of the new place.
        stage.World.SetLocalPosition(stage.Mentor, new Float3(7.0f, 0.0f, 0.0f));
        play.Advance(0.1f);
        Assert.True(System.Math.Abs(stage.X(stage.Mentor) - 7.0f) <= 0.5f);

        play.Advance(1.0f);
        Assert.True(play.IsFinished);
        Transform left = stage.World.GetLocalTransform(stage.Mentor);
        Assert.True(Diligent.Core.Math.Length(left.Position - new Float3(7.0f, 0.0f, 0.0f)) < 1e-5f);
        Assert.True(System.Math.Abs(Diligent.Core.Math.Dot(left.Rotation, Quaternion.Identity)) > 1.0f - 1e-6f);
    }

    [Fact]
    public void TheMotionKindsReadBackWhatTheyWrote()
    {
        SequenceTracks.RegisterTypes();
        Sequence sequence = new Sequence();
        sequence.Bindings.Add(new SequenceBinding("Mentor"));
        ShowHideSequenceTrack shown = new ShowHideSequenceTrack { Binding = 0 };
        shown.Keys.Add(new ShowHideKey(0.25f, false));
        LookAtSequenceTrack look = new LookAtSequenceTrack { Binding = 0 };
        look.Sections.Add(new LookAtSection(0.5f, 2.0f, "Lamp"));
        ShakeSequenceTrack shake = new ShakeSequenceTrack { Binding = 0 };
        shake.Sections.Add(new ShakeSection(1.0f, 0.75f) { Frequency = 9.0f, Amplitude = new Float3(1.0f, 2.0f, 3.0f) });
        sequence.Tracks.Add(shown);
        sequence.Tracks.Add(look);
        sequence.Tracks.Add(shake);

        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        sequence.Serialize(writer);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        Sequence read = new Sequence();
        read.Serialize(new BinarySerializer(buffer, SerializeMode.Read));

        ShowHideSequenceTrack readShown = Assert.IsType<ShowHideSequenceTrack>(read.Tracks[0]);
        Assert.False(Assert.Single(readShown.Keys).Shown);
        LookAtSequenceTrack readLook = Assert.IsType<LookAtSequenceTrack>(read.Tracks[1]);
        Assert.Equal("Lamp", Assert.Single(readLook.Sections).Target);
        ShakeSequenceTrack readShake = Assert.IsType<ShakeSequenceTrack>(read.Tracks[2]);
        Assert.Equal(9.0f, Assert.Single(readShake.Sections).Frequency);
        Assert.Equal(new Float3(1.0f, 2.0f, 3.0f), readShake.Sections[0].Amplitude);
    }
}
