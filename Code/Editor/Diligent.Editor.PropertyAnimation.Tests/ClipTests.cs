using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.PropertyAnimation;
using Diligent.PropertyAnimation.Pipeline;
using Diligent.Scenes;
using Xunit;
using PropertyValue = Diligent.PropertyAnimation.PropertyValue;

namespace Diligent.Editor.PropertyAnimation.Tests;

/// The property animation panel's UI-free half: the track seeds; the clip document over a scratch
/// project (its own history, its unsaved mark following the history to where it was saved, a
/// gesture one step or nothing); the clip as the dopesheet's and the curve view's source (its
/// channels and paths, keys moved, deleted and inserted, each one step); the preview (the entity
/// posed, what it held put back, never a step of anyone's); the transport's clock.
public class ClipTests
{
    [Fact]
    public void TheSeedsTheFourAnimatableKindsNestedLeavesByTheirPathsNothingElse()
    {
        Assert.Equal(TrackValueKind.Float, AnimatableProperties.InferTrackKind(typeof(float)));
        Assert.Equal(TrackValueKind.Float3, AnimatableProperties.InferTrackKind(typeof(Float3)));
        Assert.Equal(TrackValueKind.Color, AnimatableProperties.InferTrackKind(typeof(Color)));
        Assert.Equal(TrackValueKind.Quat,
            AnimatableProperties.InferTrackKind(typeof(Quaternion)));
        Assert.Null(AnimatableProperties.InferTrackKind(typeof(int)));

        List<AnimatablePropertyInfo> collected = [];
        AnimatableProperties.Collect(typeof(TestComp), collected);

        // Position, Rotation, Intensity, Light.Tint: not Flags.
        Assert.Equal(4, collected.Count);

        bool tint = false;
        foreach (AnimatablePropertyInfo seed in collected)
        {
            tint = tint || ((seed.PropertyPath == "Light.Tint")
                && (seed.Kind == TrackValueKind.Color));
        }

        Assert.True(tint);

        // An entity's: its transform's three first, then its components'.
        using Scene scene = new Scene("seeds");
        ComponentManager<PreviewComp> manager = scene.AddSystem<ComponentManager<PreviewComp>>();
        EntityHandle e = scene.CreateEntity("e");
        _ = manager.Add(e);

        ClipPreview preview = new ClipPreview(scene);
        List<AnimatablePropertyInfo> seeds = [];
        preview.TrackSeeds(scene.GetEntityId(e), seeds);
        Assert.Equal(4, seeds.Count);
        Assert.Equal("Transform", seeds[0].Target);
        Assert.Equal(TrackValueKind.Quat, seeds[1].Kind);
        Assert.Equal("PreviewComp", seeds[3].Target);

        List<AnimatablePropertyInfo> none = [];
        preview.TrackSeeds(Guid.Empty, none);
        Assert.Empty(none);
    }

    [Fact]
    public void TheDocumentItsOwnHistoryUnsavedUntilBackWhereItWasSavedAGestureOneStepOrNothing()
    {
        using Bed bed = new Bed();
        Assert.True(bed.Document.HasClip);
        Assert.Equal("Bounce", bed.Document.Name);
        Assert.False(bed.Document.IsDirty);

        bed.AddTrack(Float3Track("PreviewComp", 1.0f, 2.0f, 3.0f));
        Assert.Single(bed.Document.Clip.Tracks);
        Assert.True(bed.Document.IsDirty);
        bed.Document.Commands.Undo();
        Assert.Empty(bed.Document.Clip.Tracks);

        // Back where it was loaded.
        Assert.False(bed.Document.IsDirty);
        bed.Document.Commands.Redo();
        Assert.True(bed.Document.IsDirty);

        // Saved, then read back: the track kept.
        Assert.True(bed.Document.Save().IsOk);
        Assert.False(bed.Document.IsDirty);

        ClipDocument again = new ClipDocument(bed.Context);
        Assert.True(again.Load(bed.Clip));
        Assert.Single(again.Clip.Tracks);
        Assert.True(Near(again.Clip.Tracks[0].Channels[1].Evaluate(0.0f), 2.0f));

        // Below the save, a new step: the save is off the history, unsaved even back there.
        bed.Document.Commands.Undo();
        Assert.True(bed.Document.IsDirty);
        bed.AddTrack(Float3Track("PreviewComp", 0.0f, 0.0f, 0.0f));
        bed.Document.Commands.Undo();
        Assert.True(bed.Document.IsDirty);

        // A gesture: live, then one step; cancelled, nothing.
        bed.Document.Commands.Redo();
        int steps = bed.Document.Commands.Count;
        bed.Document.BeginGesture();
        SetKeyValue(bed.Document.GestureClip.Tracks[0].Channels[0], 0, 9.0f);
        bed.Document.PreviewGesture();
        Assert.True(Near(bed.Document.Clip.Tracks[0].Channels[0].Evaluate(0.0f), 9.0f));
        bed.Document.CommitGesture("test");
        Assert.Equal(steps + 1, bed.Document.Commands.Count);

        bed.Document.BeginGesture();
        SetKeyValue(bed.Document.GestureClip.Tracks[0].Channels[0], 0, 4.0f);
        bed.Document.CancelGesture();
        Assert.True(Near(bed.Document.Clip.Tracks[0].Channels[0].Evaluate(0.0f), 9.0f));
        Assert.Equal(steps + 1, bed.Document.Commands.Count);

        // Its length covers its keys.
        bed.Document.Edit("test", clip => clip.Tracks[0].Channels[0].AddKey(Key(3.0f, 1.0f)));
        Assert.True(Near(bed.Document.Length, 3.0f));
        Assert.True(bed.Changes > 0);

        bed.Document.Close();
        Assert.False(bed.Document.HasClip);
        Assert.False(bed.Document.IsDirty);
    }

    [Fact]
    public void TheSourceAChannelPerCurveAndPerRotationKeysMovedDeletedAndInsertedEachOneStep()
    {
        using Bed bed = new Bed();
        ClipSource source = new ClipSource(bed.Document);
        bed.Document.OnChanged = source.Refresh;

        bed.AddTrack(Float3Track("Transform", 1.0f, 2.0f, 3.0f));

        PropertyTrack spin = new PropertyTrack
        {
            Target = "Transform",
            PropertyPath = "Rotation",
            Kind = TrackValueKind.Quat,
        };

        spin.QuatKeys.Add(new QuatKey(0.0f, Quaternion.Identity));
        spin.QuatKeys.Add(new QuatKey(1.0f, Quaternion.Identity));
        bed.AddTrack(spin);

        Assert.Equal(4, source.ChannelCount);
        Assert.Equal("Transform.Position.x", source.GetChannelPath(0));
        Assert.Equal("Transform.Position.z", source.GetChannelPath(2));
        Assert.Equal("Transform.Rotation", source.GetChannelPath(3));

        List<float> times = [];
        source.GetKeyTimes(3, times);
        Assert.Equal(2, times.Count);
        Assert.True(Near(times[1], 1.0f));

        // A move previewed from where the keys were, then one step; the key's new place told.
        // Channels 4..6.
        bed.AddTrack(Float3Track("PreviewComp", 0.0f, 0.0f, 0.0f));
        bed.Document.Edit("test", clip => clip.Tracks[2].Channels[0].AddKey(Key(1.0f, 5.0f)));

        int steps = bed.Document.Commands.Count;
        source.BeginKeysMove();

        TimelineKeyRef[] first = [new TimelineKeyRef(4, 0)];
        List<TimelineKeyRef> moved = [];
        source.PreviewKeysMove(first, 2.0f, moved);

        // Past the key at 1 s.
        Assert.Equal(1, Assert.Single(moved).Index);
        source.PreviewKeysMove(first, 0.5f, moved);

        // Each preview from the start.
        Assert.Equal(0, moved[0].Index);
        source.CommitKeysMove();
        Assert.Equal(steps + 1, bed.Document.Commands.Count);
        source.GetKeyTimes(4, times);
        Assert.True(Near(times[0], 0.5f));
        bed.Document.Commands.Undo();
        source.GetKeyTimes(4, times);
        Assert.True(Near(times[0], 0.0f));

        // Deleted: one step; none there, nothing.
        Assert.True(source.DeleteKeys([new TimelineKeyRef(3, 0)]));
        Assert.Single(bed.Document.Clip.Tracks[1].QuatKeys);
        Assert.False(source.DeleteKeys([new TimelineKeyRef(3, 9)]));

        // Inserted: the clip's value there; on an empty channel, the application's.
        Assert.True(source.InsertKey(4, 0.5f, out TimelineKeyRef made));
        Assert.Equal(1, made.Index);

        // Halfway 0 -> 5.
        Assert.True(Near(bed.Document.Clip.Tracks[2].Channels[0].Keys[1].Value, 2.5f));

        source.CurrentValue = track =>
            PropertyValue.FromFloat3(new Float3(7.0f, 8.0f, 9.0f));
        bed.Document.Edit("test", clip => clip.Tracks[2].Channels[1].Clear());
        Assert.True(source.InsertKey(5, 1.0f, out made));
        Assert.True(Near(bed.Document.Clip.Tracks[2].Channels[1].Keys[0].Value, 8.0f));

        // The curve view: the shown tracks' scalar curves, never a rotation's.
        source.ShowTracks([0, 1]);
        Assert.Equal(3, source.CurveCount);

        CurveInfo info = new CurveInfo();
        source.GetCurveInfo(1, info);
        Assert.Equal("Transform.Position.y", info.Name);

        source.BeginKeysEdit();
        source.PreviewKeys(1, [Key(0.0f, 4.0f)]);
        source.CommitKeysEdit();
        Assert.True(Near(bed.Document.Clip.Tracks[0].Channels[1].Evaluate(0.0f), 4.0f));
        bed.Document.Commands.Undo();
        Assert.True(Near(bed.Document.Clip.Tracks[0].Channels[1].Evaluate(0.0f), 2.0f));
        bed.Document.OnChanged = null;
    }

    [Fact]
    public void ThePreviewTheEntityPosedWhatItHeldPutBackKeptAgainWhenTheTracksChange()
    {
        using Scene scene = new Scene("preview");
        ComponentManager<PreviewComp> manager = scene.AddSystem<ComponentManager<PreviewComp>>();
        EntityHandle e = scene.CreateEntity("e");
        manager.Add(e).Position = new Float3(5.0f, 6.0f, 7.0f);
        scene.SetLocalPosition(e, new Float3(1.0f, 1.0f, 1.0f));

        Guid id = scene.GetEntityId(e);

        PropertyAnimationClip clip = new PropertyAnimationClip();
        clip.Tracks.Add(Float3Track("PreviewComp", 100.0f, 200.0f, 300.0f));

        ClipPreview preview = new ClipPreview(scene);
        preview.Pose(id, clip, 0.5f);
        Assert.True(preview.IsPosing);
        Assert.True(Near(manager.Get(e).Position.Y, 200.0f));
        Assert.True(Near(
            preview.Read(id, "component", "PreviewComp", "Position").Vector.Z, 300.0f));

        // A transform track added: the preview keeps the transform as it was too.
        clip.Tracks.Add(Float3Track("Transform", 9.0f, 9.0f, 9.0f));
        preview.Pose(id, clip, 0.5f);
        Assert.True(Near(scene.GetLocalTransform(e).Position.X, 9.0f));
        preview.Stop();
        Assert.False(preview.IsPosing);
        Assert.True(Near(manager.Get(e).Position.X, 5.0f));
        Assert.True(Near(scene.GetLocalTransform(e).Position.X, 1.0f));

        // No such entity: nothing posed.
        preview.Pose(Guid.Empty, clip, 0.0f);
        Assert.False(preview.IsPosing);
    }

    [Fact]
    public void TheTransportPlaysFromWhereItStandsWrapsWhenLoopingElseStopsAtTheEnd()
    {
        ClipTransport transport = new ClipTransport();

        // Stopped.
        Assert.False(transport.Advance(0.1f, 2.0f));
        transport.Play(2.0f);
        Assert.True(transport.IsPlaying);
        Assert.True(transport.Advance(1.5f, 2.0f));
        Assert.True(transport.Advance(1.0f, 2.0f));

        // Wrapped.
        Assert.True(Near(transport.Time, 0.5f));
        transport.Pause();
        Assert.True(transport.IsPaused);
        Assert.False(transport.Advance(1.0f, 2.0f));

        transport.SetLooping(false);
        transport.Play(2.0f);
        Assert.True(transport.Advance(3.0f, 2.0f));
        Assert.True(Near(transport.Time, 2.0f));
        Assert.False(transport.IsPlaying);

        // At the end: from the start.
        transport.Play(2.0f);
        Assert.True(Near(transport.Time, 0.0f));
        transport.Stop();
        Assert.False(transport.IsPlaying);
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        System.Math.Abs(a - b) <= epsilon;

    private static CurveKey Key(float time, float value)
    {
        CurveKey key = new CurveKey(time, value, CurveKeyInterpolation.Linear)
        {
            TangentMode = CurveTangentMode.Broken,
        };

        return key;
    }

    /// A key's value written in place: a C# List hands out a copy of its struct.
    private static void SetKeyValue(Curve curve, int index, float value)
    {
        Span<CurveKey> keys = CollectionsMarshal.AsSpan(curve.Keys);
        keys[index].Value = value;
    }

    /// A Float3 track on `component`'s Position, one key a channel at 0.
    private static PropertyTrack Float3Track(string component, float x, float y, float z)
    {
        PropertyTrack track = new PropertyTrack
        {
            Target = component,
            PropertyPath = "Position",
            Kind = TrackValueKind.Float3,
        };

        track.Channels[0].AddKey(Key(0.0f, x));
        track.Channels[1].AddKey(Key(0.0f, y));
        track.Channels[2].AddKey(Key(0.0f, z));
        return track;
    }

    /// A scratch project holding one clip, "Bounce", read into a document.
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_clip_document_project";

        internal Bed()
        {
            PropertyAnimationPipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            Instance? instance = PropertyAnimationCreators.CreateClip(
                Project.SourceDb.RootGroup, "Bounce");
            Assert.NotNull(instance);
            Clip = instance.Id;

            Document = new ClipDocument(Context);
            Document.OnChanged = () => Changes++;
            Assert.True(Document.Load(Clip));
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal ClipDocument Document { get; }

        internal Guid Clip { get; }

        internal int Changes { get; private set; }

        /// `track` added as one step.
        internal void AddTrack(PropertyTrack track) =>
            Document.Edit("test", clip => clip.Tracks.Add(track));

        public void Dispose()
        {
            Document.OnChanged = null;
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
