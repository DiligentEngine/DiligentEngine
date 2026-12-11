using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Sequencing;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Render.Tests;

/// A sequence's camera cut: a claim on the view comes before the primary camera in the camera
/// pick, the play begun last wins, and letting go passes the view back. The camera knows nothing
/// of it.
public sealed class CameraCutTests
{
    [Fact]
    public void AClaimOnTheViewComesBeforeThePrimaryCameraTheLatestOrderWinning()
    {
        using CameraStage stage = new CameraStage();
        Assert.Equal(stage.Gameplay, stage.View());

        object first = new object();
        object second = new object();
        stage.Cameras.ViewClaims.Claim(first, 1, stage.Wide);
        Assert.Equal(stage.Wide, stage.View());
        stage.Cameras.ViewClaims.Claim(second, 2, stage.Close);
        Assert.Equal(stage.Close, stage.View());
        stage.Cameras.ViewClaims.Release(second);

        // Back to the claim under it.
        Assert.Equal(stage.Wide, stage.View());
        stage.Cameras.ViewClaims.Release(first);
        Assert.Equal(stage.Gameplay, stage.View());

        // A lower order claimed later does not take the view.
        stage.Cameras.ViewClaims.Claim(second, 2, stage.Close);
        stage.Cameras.ViewClaims.Claim(first, 1, stage.Wide);
        Assert.Equal(stage.Close, stage.View());
        stage.Cameras.ViewClaims.Release(second);

        // An inactive camera cannot be the view: the pick falls back to the primary.
        stage.World.SetActive(stage.Wide, false);
        Assert.Equal(stage.Gameplay, stage.View());
    }

    [Fact]
    public void APlayCutsBetweenItsCamerasAndGivesTheViewBackWhenItFinishes()
    {
        using CameraStage stage = new CameraStage();
        Sequence sequence = TwoShots();
        SequencePlay play = new SequencePlay(stage.World, sequence);
        Assert.True(play.Bind("Wide", stage.Wide));
        Assert.True(play.Bind("Close", stage.Close));

        play.Play();
        Assert.Equal(stage.Wide, stage.View());
        play.Advance(0.5f);
        Assert.Equal(stage.Wide, stage.View());

        // Exactly on the cut: the shot cut to takes the view.
        play.Advance(0.5f);
        Assert.Equal(stage.Close, stage.View());
        play.Advance(0.5f);
        Assert.Equal(stage.Close, stage.View());

        // The end, released.
        play.Advance(1.0f);
        Assert.True(play.IsFinished);
        Assert.Equal(stage.Gameplay, stage.View());
    }

    [Fact]
    public void BetweenSectionsTheViewGoesBack()
    {
        using CameraStage stage = new CameraStage();
        Sequence sequence = OneShot(1.0f);

        // The shot is the first second of three.
        sequence.Duration = 3.0f;
        SequencePlay play = new SequencePlay(stage.World, sequence);
        Assert.True(play.Bind("Camera", stage.Wide));

        play.Play();
        Assert.Equal(stage.Wide, stage.View());
        play.Advance(1.5f);
        Assert.False(play.IsFinished);

        // The section is over, the play is not.
        Assert.Equal(stage.Gameplay, stage.View());
        play.Stop();
    }

    [Fact]
    public void AHeldPlayKeepsItsLastShotUntilItStops()
    {
        using CameraStage stage = new CameraStage();
        Sequence sequence = TwoShots();
        SequencePlay play = new SequencePlay(stage.World, sequence)
        {
            Finish = SequenceFinish.Hold,
        };
        Assert.True(play.Bind("Wide", stage.Wide));
        Assert.True(play.Bind("Close", stage.Close));

        play.Play();
        play.Advance(3.0f);
        Assert.True(play.IsFinished);
        Assert.Equal(stage.Close, stage.View());
        play.Stop();
        Assert.Equal(stage.Gameplay, stage.View());
    }

    [Fact]
    public void ThePlayBegunLastHoldsTheViewAndGivesItBackToTheOneUnderIt()
    {
        using CameraStage stage = new CameraStage();
        Sequence longShot = OneShot(10.0f);
        Sequence shortShot = OneShot(1.0f);

        SequencePlay under = new SequencePlay(stage.World, longShot);
        Assert.True(under.Bind("Camera", stage.Wide));
        SequencePlay over = new SequencePlay(stage.World, shortShot);
        Assert.True(over.Bind("Camera", stage.Close));

        under.Play();
        over.Play();
        Assert.True(over.StartOrder > under.StartOrder);
        Assert.Equal(stage.Close, stage.View());

        // The earlier play steps again: the later one keeps the view.
        under.Advance(0.5f);
        Assert.Equal(stage.Close, stage.View());
        over.Advance(2.0f);
        Assert.True(over.IsFinished);
        Assert.Equal(stage.Wide, stage.View());
        under.Stop();
        Assert.Equal(stage.Gameplay, stage.View());
    }

    [Fact]
    public void ANestedPlayAnswersItsOutermostPlaysStartOrder()
    {
        using CameraStage stage = new CameraStage();
        Sequence outerShot = OneShot(1.0f);
        Sequence innerShot = OneShot(1.0f);
        SequencePlay outer = new SequencePlay(stage.World, outerShot);
        SequencePlay inner = new SequencePlay(stage.World, innerShot);
        inner.SetParent(outer);
        outer.Play();

        // Begun later, yet it answers for the play it is inside.
        inner.Play();
        Assert.Equal(outer.StartOrder, inner.StartOrder);
        outer.Stop();
        inner.Stop();
    }

    [Fact]
    public void ATrackBoundToAnEntityWithoutACameraIsSkipped()
    {
        using CameraStage stage = new CameraStage();
        EntityHandle prop = stage.World.CreateEntity("prop");
        Sequence sequence = OneShot(1.0f);
        SequencePlay play = new SequencePlay(stage.World, sequence);
        Assert.True(play.Bind("Camera", prop));
        play.Play();
        Assert.Equal(stage.Gameplay, stage.View());
    }

    [Fact]
    public void ASequenceReadsItsCameraCutsBackByTheirKind()
    {
        RenderSequenceTracks.Register();
        Sequence original = TwoShots();
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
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

        Assert.Equal(2, read.Tracks.Count);
        CameraCutSequenceTrack? close = read.Tracks[1] as CameraCutSequenceTrack;
        Assert.NotNull(close);
        Assert.Equal(1, close.Binding);
        Assert.Single(close.Sections);
        Assert.True(Abs(close.Sections[0].Start - 1.0f) < 1e-5f);
        Assert.True(Abs(close.Sections[0].Duration - 1.0f) < 1e-5f);
        Assert.True(Abs(close.Duration - 2.0f) < 1e-5f);

        // The kind is listed with the others, so the editor offers it.
        bool listed = false;
        foreach (Type kind in SequenceTracks.Kinds)
        {
            listed |= kind == typeof(CameraCutSequenceTrack);
        }

        Assert.True(listed);
    }

    private static CameraCutSequenceTrack Cut(int binding, float start, float duration)
    {
        CameraCutSequenceTrack track = new CameraCutSequenceTrack
        {
            Binding = binding,
        };
        track.Sections.Add(new CameraCutSection(start, duration));
        return track;
    }

    /// "Wide" for the first second, "Close" for the second.
    private static Sequence TwoShots()
    {
        Sequence sequence = new Sequence
        {
            Duration = 2.0f,
        };
        sequence.Bindings.Add(new SequenceBinding("Wide"));
        sequence.Bindings.Add(new SequenceBinding("Close"));
        sequence.Tracks.Add(Cut(0, 0.0f, 1.0f));
        sequence.Tracks.Add(Cut(1, 1.0f, 1.0f));
        return sequence;
    }

    /// One shot of `duration` seconds on the camera named "Camera".
    private static Sequence OneShot(float duration)
    {
        Sequence sequence = new Sequence
        {
            Duration = duration,
        };
        sequence.Bindings.Add(new SequenceBinding("Camera"));
        sequence.Tracks.Add(Cut(0, 0.0f, duration));
        return sequence;
    }

    /// A gameplay camera (primary) and two cutscene cameras (not primary).
    private sealed class CameraStage : IDisposable
    {
        public CameraStage()
        {
            World = new Scene("cuts");
            Cameras = World.AddSystem<CameraComponentManager>();
            Gameplay = Camera("gameplay", 0.0f, true);
            Wide = Camera("wide", 10.0f, false);
            Close = Camera("close", 20.0f, false);
            World.UpdateTransforms();
        }

        public Scene World { get; }

        public CameraComponentManager Cameras { get; }

        public EntityHandle Gameplay { get; }

        public EntityHandle Wide { get; }

        public EntityHandle Close { get; }

        public EntityHandle Camera(string name, float x, bool primary)
        {
            EntityHandle entity = World.CreateEntity(name);
            World.SetLocalPosition(entity, new Float3(x, 0, 0));
            Cameras.Add(entity).Primary = primary;
            return entity;
        }

        /// The camera the view is drawn from now.
        public EntityHandle View()
        {
            ViewCamera camera = new ViewCamera();
            return RenderExtract.ExtractPrimaryCamera(World, ref camera, out _,
                out EntityHandle picked)
                ? picked
                : EntityHandle.Invalid;
        }

        public void Dispose() => World.Dispose();
    }
}
