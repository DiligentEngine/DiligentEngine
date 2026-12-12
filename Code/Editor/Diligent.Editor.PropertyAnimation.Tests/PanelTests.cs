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
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using Panel = Diligent.GUI.Panel;

namespace Diligent.Editor.PropertyAnimation.Tests;

/// The property animation panel over its markup (Data/Editor/PropertyAnimationPanel.xml), a scratch
/// project's clip and a scene: the state with no clip, the clip's name and unsaved mark; an entity
/// bound, a track added holding what it shows, keyed and removed, each one step; its keys the
/// clip's while it holds the focus; the scrub's pose, put back, never while the scene simulates.
public class PanelTests
{
    [Fact]
    public void WithNoClipAStateSaysSoAClipOpenedItsNameUnsavedOnceEdited()
    {
        using Bed bed = new Bed();
        Node? empty = bed.Find<Node>("anim-empty");
        Node? body = bed.Find<Node>("anim-body");
        Label? name = bed.Find<Label>("anim-clip");
        Node? dirty = bed.Find<Node>("anim-dirty");
        Assert.NotNull(empty);
        Assert.NotNull(body);
        Assert.NotNull(name);
        Assert.NotNull(dirty);
        Assert.True(empty.Displayed);
        Assert.False(body.Displayed);
        Assert.Equal("No clip", name.Text);

        Assert.True(bed.View.LoadClip(bed.Clip));
        Assert.False(empty.Displayed);
        Assert.True(body.Displayed);
        Assert.Equal("Bounce", name.Text);
        Assert.False(dirty.Displayed);

        bed.View.SetLength(2.0f);
        Assert.True(dirty.Displayed);
        Assert.True(Near(bed.View.Axis.Duration, 2.0f));
        Assert.True(bed.View.Save().IsOk);
        Assert.False(dirty.Displayed);
    }

    [Fact]
    public void AnEntityBoundATrackAddedHoldingWhatItShowsKeyedAndRemovedEachOneStep()
    {
        using Bed bed = new Bed();
        Assert.True(bed.View.LoadClip(bed.Clip));

        // No entity yet.
        Assert.Equal(0, bed.OfferedCount());

        // Use Selected is on from the start (the page's selection read as it is clicked).
        ButtonBase? bind = bed.Find<ButtonBase>("anim-bind");
        Assert.NotNull(bind);
        Assert.True(bind.Enabled);
        bed.View.BindSelected();
        Assert.Equal(bed.Level.GetEntityId(bed.Box), bed.View.BoundEntity);
        Assert.Equal("Box", bed.Find<Label>("anim-entity")!.Text);

        // Add Track: the transform's three first; Position added, keyed with where the box is.
        Assert.True(bed.OfferedCount() >= 3);
        bed.View.AddTrack(bed.PositionSeed());
        Assert.Single(bed.ClipNow.Tracks);
        Assert.True(Near(bed.ClipNow.Tracks[0].Channels[1].Evaluate(0.0f), 2.0f));

        List<AnimatablePropertyInfo> offered = [];
        bed.View.OfferedTracks(offered);
        foreach (AnimatablePropertyInfo other in offered)
        {
            // Offered once.
            Assert.NotEqual("Position", other.PropertyPath);
        }

        // The box moved, the playhead at 1 s: Key keys every track (none chosen) with where it is
        // now.
        bed.View.StopPreview();
        bed.Level.SetLocalPosition(bed.Box, new Float3(5.0f, 6.0f, 7.0f));
        bed.View.Scrub(1.0f);

        // The scrub posed the box from the clip (at 1 s it holds the first key); move it again, as
        // a gizmo would, and key that.
        bed.Level.SetLocalPosition(bed.Box, new Float3(5.0f, 6.0f, 7.0f));
        Assert.Equal(1, bed.View.KeyChosen());
        Assert.Equal(2, bed.ClipNow.Tracks[0].Channels[0].KeyCount);
        Assert.True(Near(bed.ClipNow.Tracks[0].Channels[0].Evaluate(1.0f), 5.0f));

        // A key chosen in the dopesheet chooses its track; Remove takes it away; one step back.
        bed.View.Sheet!.SetSelection([new TimelineKeyRef(0, 0)]);

        List<int> chosen = [];
        bed.View.ChosenTracks(chosen);
        Assert.Single(chosen);
        Assert.True(bed.View.RemoveChosen());
        Assert.Empty(bed.ClipNow.Tracks);
        bed.View.Undo();
        Assert.Single(bed.ClipNow.Tracks);
        bed.View.Redo();
        Assert.Empty(bed.ClipNow.Tracks);
    }

    [Fact]
    public void TheCurveViewsValuesFitWhatItShowsWhenThatChangesNotAsAKeyIsEdited()
    {
        using Bed bed = new Bed();
        Assert.True(bed.View.LoadClip(bed.Clip));
        bed.View.BindSelected();

        // Keys at 1, 2 and 3 (where the box is).
        bed.View.AddTrack(bed.PositionSeed());
        bed.View.Update(0.0f, false);

        CurveView? curves = bed.Find<CurveView>("anim-curves");
        Assert.NotNull(curves);
        Assert.True(curves.ValueLow < 1.0f);
        Assert.True(curves.ValueHigh > 3.0f);

        // Fitted, a tenth either side.
        Assert.True(curves.ValueHigh < 4.0f);

        // A key's value edited: no refit (the view would jump under the drag).
        float high = curves.ValueHigh;
        bed.View.Document.Edit("test", clip =>
        {
            Span<CurveKey> keys = CollectionsMarshal.AsSpan(clip.Tracks[0].Channels[2].Keys);
            keys[0].Value = 50.0f;
        });

        bed.View.Update(0.0f, false);
        Assert.True(Near(curves.ValueHigh, high));

        // Frame: everything shown, the new value too.
        bed.View.FrameCurves();
        Assert.True(curves.ValueHigh >= 50.0f);
    }

    [Fact]
    public void ItsKeysAreTheClipsWhileItHoldsTheFocusTheRestGoOnToThePage()
    {
        using Bed bed = new Bed();
        Assert.True(bed.View.LoadClip(bed.Clip));
        bed.View.SetLength(3.0f);
        Assert.True(bed.View.Document.Commands.CanUndo);
        Assert.NotNull(bed.View.Sheet);
        bed.View.Sheet.RequestFocus();
        Assert.True(bed.View.Sheet.IsFocused);

        // Ctrl+Z's command: the clip's step taken back, the page's never told.
        Assert.True(bed.Root.RunCommand("edit.undo"));
        Assert.False(bed.View.Document.Commands.CanUndo);
        Assert.Equal(0, bed.PageUndos);

        // With nothing left to undo, still the clip's: it never reaches the scene.
        _ = bed.Root.RunCommand("edit.undo");
        Assert.Equal(0, bed.PageUndos);

        // A key it does not bind goes on to the page.
        Assert.True(bed.Root.RunCommand("scene.frame"));
        Assert.Equal(1, bed.PageOthers);

        // Focus elsewhere: Undo is the page's again.
        bed.View.Sheet.ReleaseFocus();

        Button other = new Button();
        _ = bed.Page.AddChild(other);
        other.RequestFocus();
        _ = bed.Root.RunCommand("edit.undo");
        Assert.Equal(1, bed.PageUndos);
    }

    [Fact]
    public void AScrubPosesTheBoundEntityPutBackWhenItStopsNothingPosedWhileSimulating()
    {
        using Bed bed = new Bed();
        Assert.True(bed.View.LoadClip(bed.Clip));
        bed.View.BindSelected();

        // A key at 0 s: (1, 2, 3).
        bed.View.AddTrack(bed.PositionSeed());
        bed.View.StopPreview();
        bed.Level.SetLocalPosition(bed.Box, new Float3(9.0f, 9.0f, 9.0f));
        bed.View.Scrub(1.0f);
        bed.Level.SetLocalPosition(bed.Box, new Float3(9.0f, 9.0f, 9.0f));

        // A key at 1 s: (9, 9, 9).
        _ = bed.View.KeyChosen();
        bed.View.StopPreview();

        // Where the scene has it.
        bed.Level.SetLocalPosition(bed.Box, new Float3(0.0f, 0.0f, 0.0f));

        bed.View.Scrub(0.0f);
        Assert.True(Near(bed.Position.X, 1.0f));
        Assert.True(bed.View.Preview.IsPosing);

        // Played on: the transport moves the playhead and the pose.
        bed.View.Play();
        bed.View.Update(0.5f, false);
        Assert.True(Near(bed.View.Axis.Playhead, 0.5f));
        Assert.True(bed.Position.X > 1.0f);
        bed.View.Pause();

        // Simulating: the preview stands down, the scene's own value back.
        bed.View.Update(0.0f, true);
        Assert.False(bed.View.Preview.IsPosing);
        Assert.True(Near(bed.Position.X, 0.0f));
        bed.View.Scrub(0.25f);

        // No pose while simulating.
        Assert.True(Near(bed.Position.X, 0.0f));
        bed.View.Update(0.0f, false);
        bed.View.Scrub(0.0f);
        Assert.True(Near(bed.Position.X, 1.0f));
        bed.View.StopPreview();
        Assert.True(Near(bed.Position.X, 0.0f));
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        System.Math.Abs(a - b) <= epsilon;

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

    /// A scratch project with one clip, "Bounce", and a scene with one entity, "Box", at (1, 2, 3);
    /// the panel in a root, under a node standing for the scene page.
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_anim_panel_project";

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

            Box = Level.CreateEntity("Box");
            Level.SetLocalPosition(Box, new Float3(1.0f, 2.0f, 3.0f));

            Root = new SceneRoot(new GUIContext())
            {
                Size = new Float2(1200.0f, 400.0f),
            };

            Page = new Panel();
            _ = Root.AddChild(Page);
            _ = Page.OnCommand("edit.undo", (ref CommandEvent command) => PageUndos++);
            _ = Page.OnCommand("scene.frame", (ref CommandEvent command) => PageOthers++);

            Node? content = LoadMarkup(PropertyAnimationPanel.MarkupPath);
            Assert.NotNull(content);
            _ = Page.AddChild(content);
            View = new PropertyAnimationPanel(Context, Level, content);

            Guid boxId = Level.GetEntityId(Box);
            View.SelectedEntity = () => boxId;
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal Scene Level { get; } = new Scene("Level");

        internal EntityHandle Box { get; }

        internal Guid Clip { get; }

        internal SceneRoot Root { get; }

        internal Panel Page { get; }

        internal PropertyAnimationPanel View { get; }

        internal int PageUndos { get; private set; }

        internal int PageOthers { get; private set; }

        internal Float3 Position => Level.GetLocalTransform(Box).Position;

        internal PropertyAnimationClip ClipNow => View.Document.Clip;

        /// The Transform's Position seed.
        internal AnimatablePropertyInfo PositionSeed()
        {
            List<AnimatablePropertyInfo> offered = [];
            View.OfferedTracks(offered);
            foreach (AnimatablePropertyInfo seed in offered)
            {
                if (seed.PropertyPath == "Position")
                {
                    return seed.Clone();
                }
            }

            Assert.Fail("no position seed");
            return new AnimatablePropertyInfo();
        }

        internal int OfferedCount()
        {
            List<AnimatablePropertyInfo> offered = [];
            View.OfferedTracks(offered);
            return offered.Count;
        }

        internal T? Find<T>(string id)
            where T : Node =>
            View.Content!.FindElement(id) as T;

        public void Dispose()
        {
            View.Close();
            Level.Dispose();
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
