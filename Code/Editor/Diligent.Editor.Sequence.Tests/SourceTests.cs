namespace Diligent.Editor.Sequence.Tests;

using System;
using System.Collections.Generic;
using System.Reflection;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.PropertyAnimation;
using Diligent.Sequencing;
using Diligent.Sequencing.Pipeline;
using Diligent.Sequencing.Resource;
using Xunit;
using SequenceSource = Diligent.Editor.Sequence.SequenceSource;

/// The sequence panel's source: rows by binding then track then channel, whatever the track kinds
/// (each says what it holds), key channels and section rows side by side; key moves, section trims
/// and curve edits as gestures that preview from where they began and become one undo step; an edit
/// that changes nothing leaves no step.
public class SourceTests
{
    [Fact]
    public void RowsByBindingTrackAndChannelATrackWithoutKeyChannelsIsARowOfSections()
    {
        using Bed bed = new Bed();

        // x, y, z, the nested section row, the events.
        Assert.Equal(5, bed.Source.ChannelCount);
        Assert.Equal("Hero.Transform.Position.x", bed.Source.GetChannelPath(0));
        Assert.Equal("Hero.Sequence", bed.Source.GetChannelPath(3));
        Assert.Equal("Sequence.Event", bed.Source.GetChannelPath(4));
        Assert.False(bed.Source.IsSectionChannel(0));
        Assert.True(bed.Source.IsSectionChannel(3));

        List<TimelineSection> sections = [];
        bed.Source.GetSections(3, sections);
        Assert.Single(sections);
        Assert.True(Near(sections[0].Start, 0.5f));
        Assert.True(Near(sections[0].Length, 1.0f));

        List<float> times = [];
        bed.Source.GetKeyTimes(4, times);
        Assert.True(Near(Assert.Single(times), 0.25f));
    }

    [Fact]
    public void AKeyMovePreviewsFromWhereItBeganAndIsOneUndoStep()
    {
        using Bed bed = new Bed();
        TimelineKeyRef[] second = [new TimelineKeyRef(0, 1)];
        List<TimelineKeyRef> moved = [];
        bed.Source.BeginKeysMove();
        bed.Source.PreviewKeysMove(second, 0.5f, moved);

        // From the start, not from 1.5.
        bed.Source.PreviewKeysMove(second, 0.25f, moved);
        Assert.Equal(1, Assert.Single(moved).Index);
        bed.Source.CommitKeysMove();

        List<float> times = [];
        bed.Source.GetKeyTimes(0, times);
        Assert.True(Near(times[1], 1.25f));
        bed.Document.Commands.Undo();
        bed.Source.GetKeyTimes(0, times);
        Assert.True(Near(times[1], 1.0f));
    }

    [Fact]
    public void ASectionTrimsThroughItsKindADeletionThatChangesNothingLeavesNoStep()
    {
        using Bed bed = new Bed();
        bed.Source.BeginSectionEdit();
        bed.Source.PreviewSectionEdit(new TimelineSectionRef(3, 0), 0.75f, 0.75f);
        bed.Source.CommitSectionEdit();
        Assert.True(Near(bed.Inner.Start, 0.75f));
        Assert.True(Near(bed.Inner.Length, 0.75f));

        bed.Document.Commands.Undo();
        Assert.True(Near(bed.Inner.Start, 0.5f));
        bed.Document.Commands.Redo();
        Assert.False(bed.Document.Commands.CanRedo);

        // A nested track has one section and keeps it: no change, so nothing to undo but the trim.
        _ = bed.Source.DeleteSection(new TimelineSectionRef(3, 0));
        bed.Document.Commands.Undo();
        Assert.True(Near(bed.Inner.Start, 0.5f));

        // A drag that ends where it began leaves no step either.
        bed.Document.Commands.Redo();
        bed.Source.BeginSectionEdit();
        bed.Source.PreviewSectionEdit(new TimelineSectionRef(3, 0), 0.75f, 0.75f);
        bed.Source.CommitSectionEdit();
        bed.Document.Commands.Undo();
        Assert.True(Near(bed.Inner.Start, 0.5f));
    }

    [Fact]
    public void InsertingAndDeletingKeysAreOneStepEachTheCurveViewEditsAShownTracksCurves()
    {
        using Bed bed = new Bed();
        Assert.True(bed.Source.InsertKey(4, 0.75f, out TimelineKeyRef made));
        Assert.Equal(4, made.Channel);
        Assert.Equal(1, made.Index);
        Assert.Equal(2, bed.Cues.Keys.Count);
        Assert.Equal("event", bed.Cues.Keys[1].Name);

        Assert.True(bed.Source.DeleteKeys([new TimelineKeyRef(4, 0)]));
        Assert.Equal("event", Assert.Single(bed.Cues.Keys).Name);

        bed.Source.ShowTracks([0]);
        Assert.Equal(3, bed.Source.CurveCount);

        CurveInfo info = new CurveInfo();
        bed.Source.GetCurveInfo(0, info);
        Assert.Equal("Transform.Position.x", info.Name);
        Assert.Equal(2, bed.Source.GetKeys(0).Length);

        bed.Source.BeginKeysEdit();
        bed.Source.PreviewKeys(0, [Linear(0.0f, 0.0f), Linear(1.0f, 20.0f)]);
        bed.Source.CommitKeysEdit();
        Assert.True(Near(bed.Walk.Property.Channels[0].Evaluate(1.0f), 20.0f));
        bed.Document.Commands.Undo();
        Assert.True(Near(bed.Walk.Property.Channels[0].Evaluate(1.0f), 10.0f));
    }

    [Fact]
    public void AChangeMadeInPlaceIsRecordedAsOneStepFromWhereItStood()
    {
        using Bed bed = new Bed();

        // As the inspector writes a field.
        bed.Inner.Loop = true;
        bed.Document.RecordEdit("sequence-inspector");
        Assert.True(bed.Inner.Loop);
        bed.Document.Commands.Undo();
        Assert.False(bed.Inner.Loop);
        bed.Document.Commands.Redo();
        Assert.True(bed.Inner.Loop);

        int steps = bed.Document.Commands.UndoIndex;

        // Nothing changed since: no step.
        bed.Document.RecordEdit("sequence-inspector");
        Assert.Equal(steps, bed.Document.Commands.UndoIndex);
        bed.Document.Commands.Undo();
        Assert.False(bed.Inner.Loop);

        // The kinds show their FIELDS to the inspector (FieldPropertySource reads fields): the
        // base's with them, the binding hidden.
        Assert.NotNull(typeof(NestedSequenceTrack).GetField("Nested"));
        Assert.NotNull(typeof(NestedSequenceTrack).GetField("Loop"));
        Assert.NotNull(typeof(SequenceTrack).GetField("Name"));
        Assert.NotNull(typeof(EventSequenceTrack).GetField("Keys"));
        Assert.NotNull(typeof(SequenceEventKey).GetField("Value"));

        FieldInfo? binding = typeof(SequenceTrack).GetField("Binding");
        Assert.NotNull(binding);
        Assert.NotNull(Attribute.GetCustomAttribute(binding, typeof(HiddenAttribute)));
    }

    [Fact]
    public void ASectionRowTakesANewSectionThroughItsKindANestedTrackTakesNone()
    {
        using Bed bed = new Bed();

        // A nested track has its one section.
        Assert.False(bed.Source.InsertSection(3, 0.25f, out _));

        // A row of keys.
        Assert.False(bed.Source.InsertSection(0, 0.25f, out _));
        Assert.False(bed.Document.Commands.CanRedo);
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-3f;

    private static CurveKey Linear(float time, float value)
    {
        CurveKey key = new CurveKey(time, value, CurveKeyInterpolation.Linear)
        {
            TangentMode = CurveTangentMode.Broken,
        };

        return key;
    }

    /// "Hero" walks (Transform.Position, x 0 to 10 over a second) and plays a nested sequence from
    /// 0.5 for a second; an event track bound to no one cues at 0.25.
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_sequence_source_project";

        internal Bed()
        {
            SequenceResources.RegisterAll();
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

            Document = new SequenceDocument(Context);
            Assert.True(Document.Load(instance.Id));
            Source = new SequenceSource(Document);
            Document.OnChanged = Source.Refresh;
            Document.Edit("setup", s =>
            {
                s.Bindings.Add(new SequenceBinding("Hero"));

                PropertySequenceTrack walk = new PropertySequenceTrack
                {
                    Binding = 0,
                };

                walk.Property.Target = TrackTargets.Transform;
                walk.Property.PropertyPath = "Position";
                walk.Property.Kind = TrackValueKind.Float3;
                walk.Property.Channels[0].AddKey(Linear(0.0f, 0.0f));
                walk.Property.Channels[0].AddKey(Linear(1.0f, 10.0f));
                s.Tracks.Add(walk);

                s.Tracks.Add(new NestedSequenceTrack
                {
                    Binding = 0,
                    Start = 0.5f,
                    Length = 1.0f,
                });

                EventSequenceTrack cues = new EventSequenceTrack();
                cues.Keys.Add(new SequenceEventKey(0.25f, "cue", "gate"));
                s.Tracks.Add(cues);
            });
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal SequenceDocument Document { get; }

        internal SequenceSource Source { get; }

        internal PropertySequenceTrack Walk =>
            (PropertySequenceTrack)Document.Sequence.Tracks[0];

        internal NestedSequenceTrack Inner => (NestedSequenceTrack)Document.Sequence.Tracks[1];

        internal EventSequenceTrack Cues => (EventSequenceTrack)Document.Sequence.Tracks[2];

        public void Dispose()
        {
            Document.OnChanged = null;
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
