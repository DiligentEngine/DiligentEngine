using System;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.PropertyAnimation;
using Diligent.Scenes;
using Diligent.Sequencing;
using Diligent.Sequencing.Pipeline;
using Xunit;
using SequenceData = Diligent.Sequencing.Sequence;

namespace Diligent.Editor.Sequence.Tests;

/// The sequence panel's UI-free half: the document over a scratch project (its edits, gestures,
/// history, unsaved mark and save, each change rebuilding the tracks it holds), and the preview
/// posing a scene through the game's own play and putting it back.
public class DocumentTests
{
    [Fact]
    public void AnEditIsOneStepUndoneAndRedoneAndTheUnsavedMarkFollowsTheHistory()
    {
        using Bed bed = new Bed();
        Assert.Equal("Arrival", bed.Document.Name);
        Assert.False(bed.Document.IsDirty);

        // At least a second.
        Assert.True(Near(bed.Document.Length, 1.0f));

        ulong before = bed.Document.Version;
        bed.AddWalk(10.0f);

        // The tracks were rebuilt.
        Assert.NotEqual(before, bed.Document.Version);
        Assert.Single(bed.Document.Sequence.Tracks);

        // Grew to cover the walk.
        Assert.True(Near(bed.Document.Sequence.Duration, 1.0f));
        Assert.True(bed.Document.IsDirty);

        bed.Document.Commands.Undo();
        Assert.Empty(bed.Document.Sequence.Tracks);

        // Back where it was saved.
        Assert.False(bed.Document.IsDirty);
        bed.Document.Commands.Redo();
        Assert.Single(bed.Document.Sequence.Tracks);
        Assert.True(Near(WalkEnd(bed.Document.Sequence), 10.0f));
    }

    [Fact]
    public void AnUndoStepKeepsItsOwnTracksNotTheLiveOnes()
    {
        using Bed bed = new Bed();
        bed.AddWalk(10.0f);

        // A gesture changes the live track in place; the step before it still holds 10.
        bed.Document.BeginGesture();
        SetWalkEnd(bed.Document.GestureSequence, 20.0f);
        bed.Document.PreviewGesture();
        bed.Document.CommitGesture("test-drag");
        Assert.True(Near(WalkEnd(bed.Document.Sequence), 20.0f));
        bed.Document.Commands.Undo();
        Assert.True(Near(WalkEnd(bed.Document.Sequence), 10.0f));

        // A cancelled gesture leaves no step and puts the sequence back.
        bed.Document.BeginGesture();
        SetWalkEnd(bed.Document.GestureSequence, 30.0f);
        bed.Document.CancelGesture();
        Assert.True(Near(WalkEnd(bed.Document.Sequence), 10.0f));

        // The drag's step is still there to redo.
        Assert.True(bed.Document.Commands.CanRedo);
    }

    [Fact]
    public void ASaveWritesTheAssetAndClearsTheMarkALoadReadsItBack()
    {
        using Bed bed = new Bed();
        bed.AddWalk(4.0f);
        Assert.True(bed.Document.Save().IsOk);
        Assert.False(bed.Document.IsDirty);

        // The document keeps its sequence after the save.
        Assert.Single(bed.Document.Sequence.Tracks);

        SequenceDocument again = new SequenceDocument(bed.Context);
        Assert.True(again.Load(bed.Id));
        Assert.Equal("Actor", Assert.Single(again.Sequence.Bindings).Name);
        Assert.Single(again.Sequence.Tracks);
        Assert.True(Near(WalkEnd(again.Sequence), 4.0f));

        // No such sequence.
        Assert.False(again.Load(new Guid(1, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0)));
    }

    [Fact]
    public void ThePreviewPosesTheCastBeginsAgainOnNewTracksAndPutsTheSceneBack()
    {
        using Bed bed = new Bed();
        bed.AddWalk(10.0f);

        using Scene world = new Scene("stage");
        EntityHandle actor = world.CreateEntity("actor");
        world.SetLocalPosition(actor, new Float3(-3.0f, 0.0f, 0.0f));

        float X(EntityHandle entity) => world.GetLocalTransform(entity).Position.X;

        SequencePreview preview = new SequencePreview(world);
        preview.Bind("Actor", world.GetEntityId(actor));
        Assert.Equal(world.GetEntityId(actor), preview.BoundEntity("Actor"));
        preview.Pose(bed.Document.Sequence, bed.Document.Version, 0.5f);
        Assert.True(preview.IsPosing);
        Assert.True(Near(X(actor), 5.0f));

        // The walk goes and comes back: the tracks the play began on are gone.
        bed.Document.Commands.Undo();
        bed.Document.Commands.Redo();
        preview.Pose(bed.Document.Sequence, bed.Document.Version, 0.25f);
        Assert.True(Near(X(actor), 2.5f));

        // A gesture changes the same sequence in place: its new version begins the play again.
        bed.Document.BeginGesture();
        SetWalkEnd(bed.Document.GestureSequence, 20.0f);
        bed.Document.PreviewGesture();
        preview.Pose(bed.Document.Sequence, bed.Document.Version, 0.5f);

        // Posed on the dragged key.
        Assert.True(Near(X(actor), 10.0f));
        bed.Document.CancelGesture();
        preview.Pose(bed.Document.Sequence, bed.Document.Version, 0.25f);
        Assert.True(Near(X(actor), 2.5f));

        preview.Stop();
        Assert.False(preview.IsPosing);

        // As it was.
        Assert.True(Near(X(actor), -3.0f));

        // Another entity in the part: the first goes back before the second is posed.
        EntityHandle stand = world.CreateEntity("stand-in");
        preview.Pose(bed.Document.Sequence, bed.Document.Version, 1.0f);
        preview.Bind("Actor", world.GetEntityId(stand));
        Assert.True(Near(X(actor), -3.0f));
        preview.Pose(bed.Document.Sequence, bed.Document.Version, 1.0f);
        Assert.True(Near(X(stand), 10.0f));
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-3f;

    /// "Actor" walks along X from 0 to `toX` over a second.
    private static PropertySequenceTrack Walk(float toX)
    {
        PropertySequenceTrack track = new PropertySequenceTrack
        {
            Binding = 0,
        };

        track.Property.Target = TrackTargets.Transform;
        track.Property.PropertyPath = "Position";
        track.Property.Kind = TrackValueKind.Float3;
        track.Property.Channels[0].AddKey(
            new CurveKey(0.0f, 0.0f, CurveKeyInterpolation.Linear));
        track.Property.Channels[0].AddKey(
            new CurveKey(1.0f, toX, CurveKeyInterpolation.Linear));
        return track;
    }

    private static float WalkEnd(SequenceData sequence)
    {
        PropertySequenceTrack? walk = sequence.Tracks[0] as PropertySequenceTrack;
        Assert.NotNull(walk);
        return walk.Property.Sample(1.0f).Vector.X;
    }

    /// The walk's last key moved, in place: a C# List hands out a copy of its struct.
    private static void SetWalkEnd(SequenceData sequence, float toX)
    {
        PropertySequenceTrack? walk = sequence.Tracks[0] as PropertySequenceTrack;
        Assert.NotNull(walk);

        Span<CurveKey> keys = CollectionsMarshal.AsSpan(walk.Property.Channels[0].Keys);
        keys[1].Value = toX;
    }

    /// A scratch project holding one sequence, "Arrival", read into a document.
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_sequence_document_project";

        internal Bed()
        {
            SequenceTracks.RegisterTypes();
            SequencePipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            Instance? instance = SequenceCreators.CreateSequence(Project.SourceDb.RootGroup,
                "Arrival");
            Assert.NotNull(instance);
            Id = instance.Id;

            Document = new SequenceDocument(Context);
            Document.OnChanged = () => Changes++;
            Assert.True(Document.Load(Id));
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal SequenceDocument Document { get; }

        internal Guid Id { get; }

        internal int Changes { get; private set; }

        internal void AddWalk(float toX) => Document.Edit("test", edited =>
        {
            if (edited.Bindings.Count == 0)
            {
                edited.Bindings.Add(new SequenceBinding("Actor"));
            }

            edited.Tracks.Add(Walk(toX));
        });

        public void Dispose()
        {
            Document.OnChanged = null;
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
