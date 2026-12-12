using System;
using System.Collections.Generic;
using Diligent.Animation.Pipeline;
using Diligent.Animation.Resource;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.VFS;
using Xunit;
using static Diligent.Xml.Serialization.XmlFormat;
using CorePath = Diligent.Core.IO.Path;
using PropertyInfo = Diligent.GUI.PropertyInfo;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Animation.Tests;

/// The animation clip page over its markup (Data/Editor/AnimationClipPage.xml) and a scratch
/// project, without a host (nothing cooked: nothing plays): the clip's rows its own, its facts read
/// only, its events named by their names and the ruler's markers; each edit one undo step, a new
/// event at the playhead; a marker dragged one step, a cancelled drag none; the preview's rig, its
/// travel and its clock the page's own; and the rig kept with the project.
///
/// THE BEEF ALSO HAD A CASE for a preferences file written before the pages moved from
/// Editor.Scene, which their registration rescued with four type renames. Decision 5's clean break
/// means no payload of the Beef's reads here, so the renames are gone and so is the case.
public class ClipPageTests
{
    private static Guid SkeletonId => new Guid(0x5d2b1c7e, 0x9a41, 0x4f0e, 0x8a, 0x3b, 0x0c, 0x6d,
        0x7e, 0x8f, 0x9a, 0x10);

    [Fact]
    public void TheClipsRowsItsOwnItsFactsReadOnlyItsEventsNamedByTheirNames()
    {
        using Bed bed = new Bed();
        Assert.Equal("walk", bed.Page.Fact("Name"));
        Assert.Equal("1.20 s", bed.Page.Fact("Duration"));
        Assert.Equal("2", bed.Page.Fact("Tracks"));
        Assert.Equal("4", bed.Page.Fact("Keys"));
        Assert.False(bed.Page.ClipRows!.GetValue("looping", 0).AsBool);
        Assert.False(bed.Page.RootRows!.GetValue("yaw", 0).AsBool);

        // The events as a list of groups, each named by its name, closed showing when it fires.
        PropertyInfo? first = Info(bed.Page.EventRows!, "events", "0");
        Assert.NotNull(first);
        Assert.Equal("FootLeft", first.DisplayName);
        Assert.Equal("at 0.30 s", first.Summary);
        Assert.Equal("FootRight", bed.Page.EventRows!.GetValue("events.1.name", 0).AsString);
        Assert.True(Near(bed.Page.EventRows.GetValue("events.1.time", 0).AsFloat, 0.9));
    }

    [Fact]
    public void EachEditOneUndoStepANewEventAtThePlayhead()
    {
        using Bed bed = new Bed();
        Edit(bed.Page.ClipRows!, "looping", new Variant(true));
        Assert.True(bed.Source.IsLooping);
        Assert.True(bed.Page.IsDirty);
        Edit(bed.Page.RootRows!, "yaw", new Variant(true));
        Assert.True(bed.Source.RootYaw);
        Edit(bed.Page.RootRows!, "bone", new Variant(" Hips "));
        Assert.Equal("Hips", bed.Source.RootBone);
        Edit(bed.Page.EventRows!, "events.1.name", new Variant("Land"));
        Assert.Equal("Land", bed.Source.EventName[1]);

        // Kept within the clip.
        Edit(bed.Page.EventRows!, "events.0.time", new Variant(5.0));
        Assert.True(Near(bed.Source.EventTime[0], 1.2));

        bed.Page.Commands.Undo();
        Assert.True(Near(bed.Source.EventTime[0], 0.3));

        // The row follows.
        Assert.True(Near(bed.Page.EventRows!.GetValue("events.0.time", 0).AsFloat, 0.3));
        bed.Page.Commands.Undo();
        Assert.Equal("FootRight", bed.Source.EventName[1]);
        bed.Page.Commands.Undo();
        bed.Page.Commands.Undo();
        Assert.False(bed.Source.RootYaw);
        bed.Page.Commands.Undo();
        Assert.False(bed.Source.IsLooping);

        // Added where the playhead is, named to be renamed; removed by its place.
        bed.Page.SetTime(0.6f);
        Assert.True(bed.Page.EventRows!.EditList("events",
            new ListEdit(ListEdit.ListOp.Insert, 2)));
        Assert.Equal(3, bed.Source.EventTime.Count);
        Assert.True(Near(bed.Source.EventTime[2], 0.6));
        Assert.Equal("Event", bed.Source.EventName[2]);
        Assert.True(bed.Page.EventRows.EditList("events",
            new ListEdit(ListEdit.ListOp.Remove, 0)));
        Assert.Equal(2, bed.Source.EventTime.Count);
        Assert.Equal("FootRight", bed.Source.EventName[0]);
        bed.Page.Commands.Undo();
        bed.Page.Commands.Undo();
        Assert.Equal(2, bed.Source.EventTime.Count);
        Assert.Equal("FootLeft", bed.Source.EventName[0]);
    }

    [Fact]
    public void TheEventsAreTheRulersMarkersAMarkersMoveIsOneStepACancelledOneNone()
    {
        using Bed bed = new Bed();
        Assert.NotNull(bed.Page.Ruler);
        Assert.Same(bed.Page.Markers, bed.Page.Ruler.MarkerSource);
        Assert.Equal(2, bed.Page.MarkerCount);

        TimeMarker marker = new TimeMarker();
        bed.Page.GetMarker(0, marker);
        Assert.Equal("FootLeft", marker.Label);
        bed.Page.GetMarker(1, marker);
        Assert.True(Near(marker.Time, 0.9));

        bed.Page.BeginMarkerMove(1);
        bed.Page.PreviewMarkerMove(1, 0.7f);
        Assert.True(Near(bed.Source.EventTime[1], 0.7));

        // Live in its row.
        Assert.True(Near(bed.Page.EventRows!.GetValue("events.1.time", 0).AsFloat, 0.7));
        bed.Page.PreviewMarkerMove(1, 0.75f);
        bed.Page.CommitMarkerMove();
        Assert.True(Near(bed.Source.EventTime[1], 0.75));
        Assert.True(bed.Page.IsDirty);
        bed.Page.Commands.Undo();
        Assert.True(Near(bed.Source.EventTime[1], 0.9));
        bed.Page.Commands.Redo();
        Assert.True(Near(bed.Source.EventTime[1], 0.75));
        bed.Page.Commands.Undo();

        bed.Page.BeginMarkerMove(0);
        bed.Page.PreviewMarkerMove(0, 1.0f);
        bed.Page.CancelMarkerMove();
        Assert.True(Near(bed.Source.EventTime[0], 0.3));
        Assert.True(Near(bed.Page.EventRows.GetValue("events.0.time", 0).AsFloat, 0.3));
        Assert.False(bed.Page.Commands.CanUndo);

        // Chosen on the page: the same event chosen on the ruler.
        bed.Page.ChooseEvent(1);
        Assert.Equal(1, bed.Page.Ruler.ChosenMarker);
    }

    [Fact]
    public void ThePreviewStartsOnTheSkeletonItsImportNamesTravelAndTheClockAreThePagesOwn()
    {
        using Bed bed = new Bed();
        Assert.NotNull(bed.Page.Rig);
        Assert.Equal(SkeletonId, bed.Page.Rig.SkeletonId);
        Assert.Equal(Guid.Empty, bed.Page.Rig.MeshId);
        Assert.NotNull(bed.Page.Rig.SkeletonSlot);
        Assert.NotNull(bed.Page.Rig.MeshSlot);

        // Not cooked here: nothing to play, the clock still the page's to move.
        Assert.False(bed.Page.CanPlay);
        bed.Page.SetTime(0.5f);
        Assert.True(Near(bed.Page.Time, 0.5));
        Assert.True(Near(bed.Page.Ruler!.TimeAxis!.Playhead, 0.5));
        bed.Page.StopPlayback();
        Assert.Equal(0.0f, bed.Page.Time);
        Assert.False(bed.Page.IsPlaying);

        // A scrub of the ruler pauses the clock where it is put.
        bed.Page.Restart();
        Assert.True(bed.Page.IsPlaying);
        bed.Page.Ruler.TimeAxis.Playhead = 0.4f;
        Assert.True(Near(bed.Page.Time, 0.4));
        Assert.False(bed.Page.IsPlaying);

        bed.Page.SetTravel(true);
        Assert.True(bed.Page.Travels);

        // Never the clip's.
        Assert.False(bed.Page.IsDirty);
    }

    [Fact]
    public void ThePreviewRigRoundTripsThroughTheSettingsStore()
    {
        AnimationEditorSerializables.Register();
        Guid clipA = new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2);
        Guid clipB = new Guid(3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 4);
        Guid rig = new Guid(5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 6);
        Guid mesh = new Guid(7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 8);

        SettingsStore store = new SettingsStore();
        Guid skeleton = Guid.Empty;
        Guid meshOut = Guid.Empty;
        Assert.False(ClipPreviewPrefs.Load(store, clipA, ref skeleton, ref meshOut));
        Assert.True(ClipPreviewPrefs.Save(store, clipA, rig, mesh));
        Assert.True(ClipPreviewPrefs.Save(store, clipB, rig, Guid.Empty));
        Assert.False(ClipPreviewPrefs.Save(store, Guid.Empty, rig, mesh));
        Assert.False(ClipPreviewPrefs.Save(null, clipA, rig, mesh));
        Assert.True(ClipPreviewPrefs.Load(store, clipA, ref skeleton, ref meshOut));
        Assert.Equal(rig, skeleton);
        Assert.Equal(mesh, meshOut);
        Assert.True(ClipPreviewPrefs.Load(store, clipB, ref skeleton, ref meshOut));
        Assert.Equal(rig, skeleton);
        Assert.Equal(Guid.Empty, meshOut);

        // A second save updates in place.
        Assert.True(ClipPreviewPrefs.Save(store, clipA, Guid.Empty, mesh));
        Assert.Equal(2, store.Section<ClipPreviewSettings>().Prefs.Count);

        Diligent.Core.Serialization.SerializerFactory factory = XmlSerializerFactory();
        MemoryStream buffer = new MemoryStream();
        Assert.True(store.Save(buffer, factory).IsOk);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        SettingsStore loaded = new SettingsStore();
        Assert.True(loaded.Load(buffer, factory).IsOk);
        Assert.True(ClipPreviewPrefs.Load(loaded, clipA, ref skeleton, ref meshOut));
        Assert.Equal(Guid.Empty, skeleton);
        Assert.Equal(mesh, meshOut);
    }

    private static bool Near(double a, double b) => System.Math.Abs(a - b) <= 1e-4;

    private static void Edit(PropertyBag rows, string path, Variant value)
    {
        rows.BeginEdit(path);
        rows.CommitEdit(path, new PropertyWrite(value));
    }

    /// The row `name` under `parent`, or null when there is none.
    private static PropertyInfo? Info(PropertyBag rows, string parent, string name)
    {
        List<PropertyInfo> found = [];
        rows.GetProperties(parent, found);
        foreach (PropertyInfo info in found)
        {
            if (info.Name == name)
            {
                return info;
            }
        }

        return null;
    }

    /// Markup under the data root, with the elements the editor's window registers.
    private static Node? LoadMarkup(string relative)
    {
        string data = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, data);

        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(CorePath.Join(data, relative), bytes).IsOk);

        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        MarkupLoader loader = new MarkupLoader(ElementSet.All());
        return loader.LoadFromString(System.Text.Encoding.UTF8.GetString([.. bytes]));
    }

    /// A scratch project holding one clip, "Walk": 1.2 s, two tracks, its events a footstep each
    /// side.
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_clip_page_project";

        internal Bed()
        {
            AnimationPipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            Instance? instance = Project.SourceDb.RootGroup.CreateInstance("Walk",
                typeof(AnimationClipAsset).FullName!);
            Assert.NotNull(instance);

            AnimationClipAsset asset = new AnimationClipAsset
            {
                Skeleton = SkeletonId,
            };

            AnimationClipSource source = asset.Source;
            source.Name = "walk";
            source.Duration = 1.2f;
            source.TrackBone.Add(0);
            source.TrackBone.Add(1);
            source.TrackKindValue.Add(0);
            source.TrackKindValue.Add(1);
            source.TrackInterp.Add(0);
            source.TrackInterp.Add(0);
            source.TrackStart.Add(0);
            source.TrackStart.Add(2);
            source.TrackCount.Add(2);
            source.TrackCount.Add(2);
            foreach (float time in (float[])[0.0f, 1.2f, 0.0f, 1.2f])
            {
                source.KeyTime.Add(time);
            }

            foreach (Float4 value in (Float4[])[new Float4(0, 0, 0, 0), new Float4(0, 0, 0, 0),
                new Float4(0, 0, 0, 1), new Float4(0, 0, 0, 1)])
            {
                source.KeyValue.Add(value);
            }

            source.EventTime.Add(0.3f);
            source.EventTime.Add(0.9f);
            source.EventName.Add("FootLeft");
            source.EventName.Add("FootRight");
            Assert.True(instance.WriteObject(asset).IsOk);

            Page = new AnimationClipEditorPage(Context,
                new AssetPageServices { LoadMarkup = LoadMarkup }, instance);
            Assert.False(Page.LoadFailed);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal AnimationClipEditorPage Page { get; }

        internal AnimationClipSource Source => Page.Clip!.Source;

        public void Dispose()
        {
            Page.OnClose();
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
