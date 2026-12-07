using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.PropertyAnimation;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.VFS;
using Xunit;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Sequencing.Resource.Tests;

/// Counts the "step" events it hears.
internal sealed class StepCounter : ISequenceListener
{
    public int Steps;

    public void OnSequenceEvent(EntityHandle target, string name, string value)
    {
        if (string.Equals(name, "step", StringComparison.Ordinal))
        {
            Steps++;
        }
    }

    public void OnSequenceHeld(string marker)
    {
    }

    public void OnSequenceFinished()
    {
    }
}

/// A kind whose runner keeps whether it was last told the play paused.
internal sealed class PauseFlagTrack : SequenceTrack
{
    public bool Paused;

    public override float Duration => 1.0f;

    public override bool NeedsBinding => false;

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "The base says a kind may reflect; this one does not, and must say so to match.")]
    public override SequenceTrackRunner Begin(SequenceTrackContext context) => new Runner(this);

    private sealed class Runner : SequenceTrackRunner
    {
        private readonly PauseFlagTrack m_track;

        public Runner(PauseFlagTrack track) => m_track = track;

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "The base says a runner may reflect; this one does not, and must say so to match.")]
        public override void Evaluate(SequenceStep sequenceStep)
        {
        }

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "The base says a runner may reflect; this one does not, and must say so to match.")]
        public override void Release(bool restore)
        {
        }

        public override void SetPaused(bool paused) => m_track.Paused = paused;
    }
}

/// A nested sequence over a section of another, on the outer cast; looping over its section;
/// never inside itself; and the factory loading a cooked sequence and binding what its tracks
/// refer to.
public class SequenceResourceTests
{
    [Fact]
    public void ANestedSequencePlaysOverItsSectionOnTheOuterCast()
    {
        SequenceResources.RegisterAll();
        using Scene world = new Scene("nested");
        EntityHandle actor = world.CreateEntity("Actor");
        SequenceResource walk = new SequenceResource();
        FillWalk(walk.Sequence, 10.0f);

        Sequence outer = new Sequence();
        outer.Bindings.Add(new SequenceBinding("Actor"));
        outer.Tracks.Add(Nested(walk, 1.0f, 0.0f, false));
        outer.Duration = outer.ComputeDuration();
        Assert.True(Near(outer.Duration, 2.0f));

        StepCounter counter = new StepCounter();
        SequencePlay play = new SequencePlay(world, outer);
        play.SetListener(counter);
        _ = play.Bind("Actor", actor);
        play.Play();
        play.Advance(0.5f); // before the section: nothing moves
        Assert.True(Near(X(world, actor), 0.0f));
        play.Advance(1.0f); // 1.5: halfway through the nested walk
        Assert.True(Near(X(world, actor), 5.0f));
        Assert.Equal(1, counter.Steps);
        play.Advance(1.0f); // past the end: it stays at its end
        Assert.True(Near(X(world, actor), 10.0f));
        Assert.Equal(1, counter.Steps);
    }

    [Fact]
    public void ALoopedNestedSequenceRepeatsOverItsSection()
    {
        SequenceResources.RegisterAll();
        using Scene world = new Scene("looped");
        EntityHandle actor = world.CreateEntity("Actor");
        SequenceResource walk = new SequenceResource();
        FillWalk(walk.Sequence, 10.0f);

        Sequence outer = new Sequence();
        outer.Bindings.Add(new SequenceBinding("Actor"));
        outer.Tracks.Add(Nested(walk, 0.0f, 3.0f, true));
        outer.Duration = outer.ComputeDuration();

        StepCounter counter = new StepCounter();
        SequencePlay play = new SequencePlay(world, outer);
        play.SetListener(counter);
        _ = play.Bind("Actor", actor);
        play.Play();
        play.Advance(1.25f); // a quarter into the second pass
        Assert.True(Near(X(world, actor), 2.5f));
        play.Advance(1.0f); // 2.25: a quarter into the third pass
        Assert.True(Near(X(world, actor), 2.5f));
        Assert.Equal(2, counter.Steps);
    }

    [Fact]
    public void ASequenceNeverPlaysInsideItself()
    {
        SequenceResources.RegisterAll();
        using Scene world = new Scene("self");
        SequenceResource loop = new SequenceResource();
        loop.Sequence.Tracks.Add(Nested(loop, 0.0f, 1.0f, false));
        loop.Sequence.Duration = 1.0f;

        SequencePlay play = new SequencePlay(world, loop.Sequence);
        play.Play(); // the nested track is refused with a warning; nothing recurses
        play.Advance(0.5f);
        Assert.True(play.IsPlaying);
    }

    /// The cycle through another sequence is found by walking the plays it is nested in.
    [Fact]
    public void ASequenceNeverPlaysInsideItselfThroughAnother()
    {
        SequenceResources.RegisterAll();
        using Scene world = new Scene("cycle");
        SequenceResource first = new SequenceResource();
        SequenceResource second = new SequenceResource();
        first.Sequence.Tracks.Add(Nested(second, 0.0f, 1.0f, false));
        first.Sequence.Duration = 1.0f;
        second.Sequence.Tracks.Add(Nested(first, 0.0f, 1.0f, false));
        second.Sequence.Duration = 1.0f;

        SequencePlay play = new SequencePlay(world, first.Sequence);
        play.Play(); // second plays inside first; first inside that is refused
        play.Advance(0.5f);
        Assert.True(play.IsPlaying);
    }

    [Fact]
    public void TheFactoryLoadsACookedSequenceAndBindsWhatItsTracksReferTo()
    {
        SequenceResources.RegisterAll();
        const string Root = "scratch_sequence_resource_db";
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            SerializableRegistry serializables = new SerializableRegistry();
            SequenceResources.RegisterAll(serializables);
            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid walkId;
            Guid outerId;
            {
                ContentDatabase db =
                    new ContentDatabase(mount, serializers, "asset", serializables);
                Instance? walkInstance = db.RootGroup.CreateInstance("walk", SourceTypeName);
                Instance? outerInstance = db.RootGroup.CreateInstance("outer", SourceTypeName);
                Assert.NotNull(walkInstance);
                Assert.NotNull(outerInstance);
                walkId = walkInstance.Id;
                outerId = outerInstance.Id;

                SequenceSource walk = new SequenceSource();
                FillWalk(walk.Sequence, 10.0f);
                Assert.True(walkInstance.WriteObject(walk).IsOk);

                SequenceSource outer = new SequenceSource();
                outer.Sequence.Bindings.Add(new SequenceBinding("Actor"));
                NestedSequenceTrack nestedTrack = new NestedSequenceTrack
                {
                    Start = 0.5f,
                };
                nestedTrack.Nested.SetId(walkId);
                outer.Sequence.Tracks.Add(nestedTrack);
                outer.Sequence.Duration = 1.5f;
                Assert.True(outerInstance.WriteObject(outer).IsOk);
            }

            ContentDatabase reopened =
                new ContentDatabase(mount, serializers, "asset", serializables);
            SequenceFactory factory = new SequenceFactory();
            using ResourceManager manager = new ResourceManager(reopened);
            manager.AddFactory(factory);

            SequenceResource? outerResource = manager.Bind<SequenceResource>(outerId).Get;
            Assert.NotNull(outerResource);
            NestedSequenceTrack nested = Assert.IsType<NestedSequenceTrack>(
                Assert.Single(outerResource.Sequence.Tracks));
            Assert.True(Near(nested.Start, 0.5f));
            Assert.NotNull(nested.Nested.Get);
            Assert.Equal(2, nested.Nested.Get.Sequence.Tracks.Count);
            Assert.True(Near(nested.SectionLength, 1.0f));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    [Fact]
    public void ANestedSequencesRunnersPauseWithTheOuterPlay()
    {
        SequenceResources.RegisterAll();
        using Scene world = new Scene("paused");
        SequenceResource inner = new SequenceResource();
        PauseFlagTrack flag = new PauseFlagTrack();
        inner.Sequence.Tracks.Add(flag);
        inner.Sequence.Duration = 1.0f;

        Sequence outer = new Sequence();
        outer.Tracks.Add(Nested(inner, 0.0f, 0.0f, false));
        outer.Duration = outer.ComputeDuration();

        SequencePlay play = new SequencePlay(world, outer);
        play.Play();
        play.Advance(0.25f);
        play.Pause();
        Assert.True(flag.Paused);
        play.Resume();
        Assert.False(flag.Paused);
    }

    private const string SourceTypeName = "Diligent.Sequencing.Resource.SequenceSource";

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-3f;

    /// Moves "Actor" along X from 0 to <paramref name="toX"/> over one second, with a "step"
    /// event at its middle.
    private static void FillWalk(Sequence walk, float toX)
    {
        walk.Bindings.Add(new SequenceBinding("Actor"));

        PropertySequenceTrack track = new PropertySequenceTrack
        {
            Binding = 0,
        };
        track.Property.Target = TrackTargets.Transform;
        track.Property.PropertyPath = "Position";
        track.Property.Kind = TrackValueKind.Float3;
        track.Property.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        track.Property.Channels[0].AddKey(new CurveKey(1.0f, toX));
        walk.Tracks.Add(track);

        EventSequenceTrack step = new EventSequenceTrack();
        step.Keys.Add(new SequenceEventKey(0.5f, "step"));
        walk.Tracks.Add(step);
        walk.Duration = 1.0f;
    }

    private static NestedSequenceTrack Nested(SequenceResource inner, float start, float length,
        bool loop)
    {
        NestedSequenceTrack track = new NestedSequenceTrack
        {
            Name = "nested",
            Start = start,
            Length = length,
            Loop = loop,
        };
        track.Nested.SetDirect(inner);
        return track;
    }

    private static float X(Scene world, EntityHandle entity) =>
        world.GetLocalTransform(entity).Position.X;
}
