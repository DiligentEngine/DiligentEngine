using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Editor.PropertyAnimation;
using Diligent.Engine.Animation;
using Diligent.Engine.Behavior;
using Diligent.Engine.Composition;
using Diligent.Engine.Scenes;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.PropertyAnimation.Pipeline;
using Diligent.Run;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.Shell;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.Math;
using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Scene.Tests;

/// The scene page on the GUI, headless: a scratch project, a runtime context with a scene
/// subsystem and no renderer, the page's own markup. It opens its scene into a scene of its own
/// with the viewport in its pane; its bar's Save follows its own page; a scene that did not load
/// says so on the page and is not saved over; a prefab is marked and refused a second root;
/// Simulate locks the edits and gives the scene back; where the scene was left (the camera, the
/// selection, the panes, the overlays) comes back when it opens again. And the parts: the panes'
/// weights against the prefs' nested ratios, and a prefab's own instance refused.
public class ScenePageTests
{
    [Fact]
    public void ItsSceneOpenedIntoASceneOfItsOwnTheViewportInItsPaneItsBarsSaveFollowingItsOwnPage()
    {
        using Bed bed = new Bed("scratch_scene_page_open");
        SceneEditorPage page = bed.Open(bed.Level);
        Assert.NotNull(page.LiveScene);
        Assert.True(page.LiveScene.FindEntity(bed.Crate).IsAssigned);
        Assert.False(page.LoadFailed);
        Assert.False(page.IsPrefab);

        Node content = page.Content;
        Node? pane = FindId<Node>(content, "scene-viewport");
        Assert.NotNull(pane);
        Assert.Same(page.Viewport.View, pane.GetChildAt(0));
        Assert.False(FindId<UIWidget>(content, "scene-state")!.Displayed);
        Assert.False(FindId<UIWidget>(content, "scene-kind")!.Displayed);

        // Clean: Save is off; an edit makes it dirty and the bar follows on its next frame.
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        ToolButton? save = FindId<ToolButton>(content, "scene-save");
        Assert.NotNull(save);
        Assert.StartsWith("Save", save.TooltipText, StringComparison.Ordinal);
        Assert.False(save.Enabled);

        _ = page.EditContext.CreateEntity("Barrel");
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(page.IsDirty);
        Assert.True(save.Enabled);
        Assert.True(page.Save().IsOk);
        Assert.False(page.IsDirty);
        page.OnClose();
    }

    /// The animation panel under the viewport: shown and hidden, an animator's clip opened in it,
    /// its clip asked about apart from the scene, the scene saved as it is and not as the panel
    /// posed it.
    [Fact]
    public void TheAnimationPanelUnderTheViewportItsClipItsOwnTheSceneSavedAsItIsAndNotAsPosed()
    {
        using Bed bed = new Bed("scratch_scene_page_animation");
        PropertyAnimationPipeline.RegisterAll();
        Instance? clip = PropertyAnimationCreators.CreateClip(bed.Project.SourceDb.RootGroup,
            "Bounce");
        Assert.NotNull(clip);

        SceneEditorPage page = bed.Open(bed.Level);
        PropertyAnimationPanel? panel = page.AnimationPanel;
        Assert.NotNull(panel);

        Splitter? center = FindId<Splitter>(page.Content, "scene-center");
        Assert.NotNull(center);
        Assert.Equal(1, center.PaneCount);
        Assert.False(page.AnimationPanelShown);
        page.SetAnimationPanelShown(true);
        Assert.Equal(2, center.PaneCount);
        page.SetAnimationPanelShown(false);
        Assert.Equal(1, center.PaneCount);

        // An animator's Edit Clip: shown, the clip opened, the entity bound.
        page.EditAnimationClip(clip.Id, bed.Crate);
        Assert.True(page.AnimationPanelShown);
        Assert.Equal(clip.Id, panel.Document.ClipId);
        Assert.Equal(bed.Crate, panel.BoundEntity);

        // A track posing the crate at x 5: the clip unsaved, never the scene.
        List<AnimatablePropertyInfo> offered = [];
        panel.OfferedTracks(offered);
        AnimatablePropertyInfo? position = null;
        foreach (AnimatablePropertyInfo seed in offered)
        {
            if (seed.PropertyPath == "Position")
            {
                position = seed;
            }
        }

        Assert.NotNull(position);
        panel.AddTrack(position);
        panel.Document.Edit("test", c =>
        {
            // A key is a value in its channel's list: read, set, put back.
            CurveKey key = c.Tracks[0].Channels[0].Keys[0];
            key.Value = 5.0f;
            c.Tracks[0].Channels[0].Keys[0] = key;
        });
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        EntityHandle crate = page.LiveScene!.FindEntity(bed.Crate);
        Assert.True(Abs(page.LiveScene.GetLocalTransform(crate).Position.X - 5.0f) < 1e-3f);
        Assert.False(page.IsDirty);

        List<string> besides = [];
        page.ListUnsavedBesides(besides);
        Assert.Equal("The clip 'Bounce'", Assert.Single(besides));
        Assert.True(page.HasUnsavedWork);

        // Saved: the scene as it is (x 0), the crate posed again after.
        _ = page.EditContext.CreateEntity("Barrel");
        Assert.True(page.Save().IsOk);
        Assert.True(Abs(page.LiveScene.GetLocalTransform(crate).Position.X - 5.0f) < 1e-3f);

        using (Diligent.Scenes.Scene stored = new Diligent.Scenes.Scene("stored"))
        {
            Assert.True(SceneStorage.LoadScene(bed.Level, stored).IsOk);
            Assert.True(Abs(stored.GetLocalTransform(stored.FindEntity(bed.Crate)).Position.X)
                < 1e-3f);
        }

        Assert.True(page.SaveBesides().IsOk);
        Assert.False(page.HasUnsavedBesides);

        // Hidden from its own Close: what it posed goes back.
        Assert.NotNull(panel.RequestClose);
        panel.RequestClose();
        Assert.False(page.AnimationPanelShown);
        Assert.True(Abs(page.LiveScene.GetLocalTransform(crate).Position.X) < 1e-3f);

        // New on an entity whose animator has no clip: the clip made in Animations and given to
        // it, one step of the scene's; an animator playing a clip keeps it.
        page.EditContext.AddComponent(bed.Crate, typeof(PropertyAnimatorComponent));
        Assert.NotNull(panel.RequestNewClip);
        panel.RequestNewClip();

        PropertyAnimatorComponentManager? animators =
            page.LiveScene.GetSystem<PropertyAnimatorComponentManager>();
        Assert.NotNull(animators);

        Guid made = animators.Get(crate).Clip.Id;
        Assert.NotEqual(Guid.Empty, made);
        Assert.Equal(made, panel.Document.ClipId);
        Assert.Equal("Crate Clip", panel.Document.Name);

        page.EditContext.Commands.Undo();
        Assert.Equal(Guid.Empty, animators.Get(crate).Clip.Id);
        page.EditContext.Commands.Redo();

        // Another: the animator keeps the first.
        panel.RequestNewClip();
        Assert.Equal(made, animators.Get(crate).Clip.Id);
        Assert.NotEqual(made, panel.Document.ClipId);
        page.OnClose();
    }

    [Fact]
    public void ASceneThatDidNotLoadSaysSoOnThePageAndIsNotSavedOver()
    {
        using Bed bed = new Bed("scratch_scene_page_broken");
        SceneEditorPage page = bed.Open(bed.Broken);
        Assert.True(page.LoadFailed);
        Assert.True(FindId<UIWidget>(page.Content, "scene-state")!.Displayed);

        _ = page.EditContext.CreateEntity("Lost");
        Result saved = page.Save();
        Assert.True(saved.IsError);
        Assert.Equal(ErrorCode.NotSupported, saved.Error);

        // The source is as it was.
        IStream? stream = bed.Broken.ReadData("scene");
        Assert.NotNull(stream);
        Assert.Equal((long)Bed.Junk.Length, stream.Size());
        (stream as IDisposable)?.Dispose();
        page.OnClose();
    }

    [Fact]
    public void APrefabIsMarkedAsOneAndRefusedASecondRoot()
    {
        using Bed bed = new Bed("scratch_scene_page_prefab");
        SceneEditorPage page = bed.Open(bed.Barrel);
        Assert.True(page.IsPrefab);
        Assert.True(FindId<UIWidget>(page.Content, "scene-kind")!.Displayed);

        _ = page.EditContext.CreateEntity("Hoop");
        Assert.True(page.Save().IsOk, "one root");
        _ = page.EditContext.CreateEntity("Lid");

        // The page says why, before the storage's own refusal.
        string said = string.Empty;
        bed.Context.OnNotice = (kind, message) => said = message;
        Result saved = page.Save();
        Assert.True(saved.IsError);
        Assert.Equal(ErrorCode.InvalidArgument, saved.Error);
        Assert.StartsWith("A prefab needs exactly one root", said, StringComparison.Ordinal);

        string why = PrefabFlows.SaveRefusal(page.LiveScene!, bed.Barrel.Id);
        Assert.StartsWith("A prefab needs exactly one root", why, StringComparison.Ordinal);
        page.OnClose();
    }

    [Fact]
    public void SimulateLocksTheEditsAndGivesTheSceneBackAsItWas()
    {
        using Bed bed = new Bed("scratch_scene_page_simulate");
        SceneEditorPage page = bed.Open(bed.Level);
        uint before = page.LiveScene!.EntityCount;

        page.StartSimulation();
        Assert.True(page.IsSimulating);
        Assert.Equal(Guid.Empty, page.EditContext.CreateEntity("Refused"));
        _ = page.LiveScene.CreateEntity("Spawned by the run");
        page.PauseSimulation(true);
        Assert.True(page.IsPaused);

        page.StopSimulation();
        Assert.False(page.IsSimulating);
        Assert.Equal(before, page.LiveScene.EntityCount);
        Assert.True(page.LiveScene.FindEntity(bed.Crate).IsAssigned);
        Assert.NotEqual(Guid.Empty, page.EditContext.CreateEntity("Allowed"));
        page.OnClose();
    }

    [Fact]
    public void SaveDuringSimulateWritesTheSceneSimulateStartedFromNotWhatTheRunDid()
    {
        using Bed bed = new Bed("scratch_scene_page_save_simulating");
        SceneEditorPage page = bed.Open(bed.Level);

        Guid barrel = page.EditContext.CreateEntity("Barrel");
        Assert.NotEqual(Guid.Empty, barrel);
        Assert.True(page.IsDirty);

        page.StartSimulation();
        Assert.True(page.IsSimulating);
        _ = page.LiveScene!.CreateEntity("Spawned by the run");
        page.LiveScene.DestroyEntity(page.LiveScene.FindEntity(bed.Crate));

        Assert.True(page.Save().IsOk);
        Assert.False(page.IsDirty, "the edits are saved; the run is not an edit");

        using (Diligent.Scenes.Scene stored = new Diligent.Scenes.Scene("stored"))
        {
            Assert.True(SceneStorage.LoadScene(bed.Level, stored).IsOk);
            Assert.True(stored.FindEntity(barrel).IsAssigned);
            Assert.True(stored.FindEntity(bed.Crate).IsAssigned);
            Assert.False(stored.FindEntityByName("Spawned by the run").IsAssigned);
        }

        // The run goes on as it was, and its stop puts the edited scene back, still saved.
        Assert.True(page.IsSimulating);
        Assert.True(page.LiveScene.FindEntityByName("Spawned by the run").IsAssigned);
        page.StopSimulation();
        Assert.True(page.LiveScene.FindEntity(barrel).IsAssigned);
        Assert.True(page.LiveScene.FindEntity(bed.Crate).IsAssigned);
        Assert.False(page.IsDirty);
        page.OnClose();
    }

    [Fact]
    public void DiscardDuringSimulateStopsItThenPutsTheSceneBackAsLastSaved()
    {
        using Bed bed = new Bed("scratch_scene_page_discard");
        SceneEditorPage page = bed.Open(bed.Level);

        Guid saved = page.EditContext.CreateEntity("Saved");
        Assert.True(page.Save().IsOk);
        Guid unsaved = page.EditContext.CreateEntity("Unsaved");
        page.StartSimulation();
        _ = page.LiveScene!.CreateEntity("Spawned by the run");

        Assert.True(page.DiscardChanges());
        Assert.False(page.IsSimulating);
        Assert.False(page.IsDirty);
        Assert.True(page.LiveScene.FindEntity(saved).IsAssigned);
        Assert.False(page.LiveScene.FindEntity(unsaved).IsAssigned);
        Assert.False(page.LiveScene.FindEntityByName("Spawned by the run").IsAssigned);
        Assert.True(page.LiveScene.FindEntity(bed.Crate).IsAssigned);
        page.OnClose();
    }

    /// The page is a run, which joins the live runs: its scene carries it, its behaviours bind to
    /// its own behaviour host, and each Simulate is one session of it, paused with it and ended at
    /// Stop or at a close mid run. Another page is another run, with a host of its own; the run
    /// leaves with its page.
    [Fact]
    public void ThePageIsARunItsSceneCarriesItAndItsBehaviorHostAndEachSimulateIsOneSession()
    {
        using Bed bed = new Bed("scratch_scene_page_run");
        RunsHeard heard = new RunsHeard();
        using RunRegistry runs = new RunRegistry();
        runs.Subscribe(heard);

        SceneEditorPage page = bed.Open(bed.Level, runs);
        IRun? run = page.LiveScene!.Run;
        Assert.NotNull(run);
        Assert.Equal(1, runs.Count);
        Assert.Same(run, runs.Find(run.Id));
        Assert.Equal("Level", run.Name);
        Assert.Equal(RunState.Idle, run.State);

        BehaviorRunHost? host = RunServices.Get<BehaviorRunHost>(run);
        Assert.NotNull(host);
        Assert.Same(run, host.OwningRun);
        Assert.Same(host, page.LiveScene.GetSystem<BehaviorSystem>()!.Host);
        Assert.Same(run.Events, page.LiveScene.Events);

        page.StartSimulation();
        Assert.Equal(RunState.Running, run.State);
        page.PauseSimulation(true);
        Assert.Equal(RunState.Paused, run.State);
        page.PauseSimulation(false);
        page.StopSimulation();
        Assert.Equal(RunState.Idle, run.State);
        Assert.Equal(1, heard.Started);
        Assert.Equal(2, heard.Paused);
        Assert.Equal(1, heard.Stopping);

        // Another page is another run, with a host of its own.
        SceneEditorPage other = bed.Open(bed.Barrel, runs);
        IRun? otherRun = other.LiveScene!.Run;
        Assert.NotNull(otherRun);
        Assert.NotSame(run, otherRun);
        Assert.NotSame(host, RunServices.Get<BehaviorRunHost>(otherRun));
        Assert.Equal(2, runs.Count);

        // Closed mid Simulate, the session ends with the close; the run leaves with the page.
        // THE BEEF ENDED THE SESSION at OnClose and dropped the run in the page's destructor;
        // the port's OnClose closes the run itself, so one call does both.
        page.StartSimulation();
        page.OnClose();
        Assert.Equal(2, heard.Stopping);
        Assert.Equal(1, heard.Destroyed);
        Assert.Equal(1, runs.Count);
        other.OnClose();
        Assert.Equal(0, runs.Count);
        runs.Unsubscribe(heard);
    }

    /// Simulate makes the page's run the focused one, the one heard, as Play does for its tab;
    /// Stop keeps it, as a stopped Game tab keeps it, and it goes with the page's run.
    [Fact]
    public void SimulateMakesThePagesRunTheFocusedOneAsPlayDoesForItsTab()
    {
        using Bed bed = new Bed("scratch_scene_page_focus");
        using RunRegistry runs = new RunRegistry();

        // A Game tab's run, focused by its Play.
        using RunBase game = new RunBase("Game 1");
        runs.Add(game);
        runs.SetFocused(game);

        SceneEditorPage page = bed.Open(bed.Level, runs);
        Assert.Same(game, runs.Focused);
        page.StartSimulation();
        Assert.Same(page.LiveScene!.Run, runs.Focused);
        page.StopSimulation();
        Assert.Same(page.LiveScene.Run, runs.Focused);
        page.OnClose();
        Assert.Null(runs.Focused);
    }

    /// A scene's thumbnail is taken from where its page left the camera, so the page saving its
    /// view drops the cached picture: the next one asked for takes the new view.
    [Fact]
    public void ThePageSavingItsViewDropsTheScenesCachedThumbnail()
    {
        using Bed bed = new Bed("scratch_scene_page_thumbnail");
        using TaskPool tasks = new TaskPool(1);
        ThumbnailService thumbnails = new ThumbnailService();

        // Nothing resolves, so a Get caches a negative at once: an entry to drop.
        thumbnails.Configure(bed.Dir, id => null, tasks, tasks.CreateLane("Light"), id => 0,
            bed.Dir);
        bed.Context.Thumbnails = thumbnails;
        try
        {
            SceneEditorPage page = bed.Open(bed.Level);
            Assert.Null(thumbnails.Get(bed.Level.Id));
            int cached = thumbnails.CachedCount;
            Assert.True(cached >= 1);
            page.OnClose();
            Assert.Equal(cached - 1, thumbnails.CachedCount);
        }
        finally
        {
            bed.Context.Thumbnails = null;
        }
    }

    [Fact]
    public void WhereTheSceneWasLeftComesBackWhenItOpensAgain()
    {
        using Bed bed = new Bed("scratch_scene_page_view");
        {
            SceneEditorPage page = bed.Open(bed.Level);
            page.Viewport.Camera.Position = new Float3(4.0f, 5.0f, 6.0f);
            page.EditContext.EntitySelection.Set(bed.Crate);
            page.Overlays.Settings.ShowFps = true;

            Splitter? body = FindId<Splitter>(page.Content, "scene-body");
            Assert.NotNull(body);
            body.SetWeights([0.3f, 0.5f, 0.2f]);
            page.OnClose();
        }

        SceneEditorPage again = bed.Open(bed.Level);
        Assert.True(Abs(again.Viewport.Camera.Position.X - 4.0f) < 0.001f);
        Assert.True(again.EditContext.EntitySelection.Contains(bed.Crate));
        Assert.True(again.Overlays.Settings.ShowFps);

        List<float> weights = [];
        FindId<Splitter>(again.Content, "scene-body")!.GetWeights(weights);
        Assert.Equal(3, weights.Count);
        float total = weights[0] + weights[1] + weights[2];
        Assert.True(Abs((weights[0] / total) - 0.3f) < 0.001f);
        Assert.True(Abs((weights[2] / total) - 0.2f) < 0.001f);
        again.OnClose();
    }

    [Fact]
    public void ASceneIsFramedWholeInPerspectiveFromAboveAndNothingMeasuredLeavesTheCamera()
    {
        EditorCamera camera = new EditorCamera();
        Float3 before = camera.Position;
        Assert.False(SceneViewState.FrameWhole(AABB.Empty(), camera));
        Assert.Equal(before, camera.Position);

        AABB bounds = new AABB(new Float3(90.0f, 0.0f, 90.0f), new Float3(110.0f, 10.0f, 110.0f));
        camera.SetOrthographic(true);
        Assert.True(SceneViewState.FrameWhole(bounds, camera));
        Assert.False(camera.Orthographic);

        Float3 toCenter = bounds.Center() - camera.Position;
        float distance = Length(toCenter);
        Assert.True(Abs(Dot(toCenter / distance, camera.Forward) - 1.0f) < 0.001f,
            "it looks at the middle");
        Assert.True(camera.Position.Y > bounds.Center().Y, "from above");
        Assert.True((distance * Sin(0.5f * camera.FovY)) >= (Length(bounds.Extents()) - 0.01f),
            "the bounds fit its view");
        Assert.True(Abs(camera.FocusDistance - distance) < 0.01f, "an orbit turns about it");
        Assert.True(camera.FarZ > (distance + Length(bounds.Extents())));
        Assert.Equal(new EditorCamera().NearZ, camera.NearZ);
    }

    /// A scene built away from the origin (a terrain) opened on the sky; one with no saved view
    /// now opens showing what is in it, and once its view is saved, opens where it was left.
    [Fact]
    public void ASceneWithNoSavedViewOpensShowingWhatIsInItNotTheOrigin()
    {
        using Bed bed = new Bed("scratch_scene_page_frame");
        Float3 shown;
        {
            SceneEditorPage page = bed.Open(bed.Level);
            Float3 opened = page.Viewport.Camera.Position;

            // The crate measured far from the origin, as a domain would.
            _ = page.LiveScene!.AddSystem<FarBox>();
            page.OnUpdate(bed.Host, 1.0f / 60.0f);

            EditorCamera camera = page.Viewport.Camera;
            Assert.NotEqual(opened, camera.Position);
            Float3 toCenter = FarBox.Box.Center() - camera.Position;
            Assert.True(Abs(Dot(Normalized(toCenter), camera.Forward) - 1.0f) < 0.001f);
            shown = camera.Position;
            page.OnClose();
        }

        // Its view was saved as it closed: the next open keeps it, framing nothing again.
        SceneEditorPage again = bed.Open(bed.Level);
        Float3 kept = again.Viewport.Camera.Position;
        again.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal(kept, again.Viewport.Camera.Position);
        Assert.True(Abs(kept.X - shown.X) < 0.001f);
        again.OnClose();
    }

    [Fact]
    public void ThePanesWeightsAndThePrefsNestedRatiosConvertBothWays()
    {
        ScenePaneWeights weights = SceneViewState.WeightsFromSplits(0.2f, 0.72f);
        Assert.True(Abs(weights.Hierarchy - 0.2f) < 0.0001f);
        Assert.True(Abs(weights.Viewport - (0.8f * 0.72f)) < 0.0001f);
        Assert.True(Abs(weights.Inspector - (0.8f * 0.28f)) < 0.0001f);

        // Any scale.
        SceneViewState.SplitsFromWeights(new ScenePaneWeights(2.0f, 6.0f, 2.0f),
            out float hierarchy, out float inspector);
        Assert.True(Abs(hierarchy - 0.2f) < 0.0001f);
        Assert.True(Abs(inspector - 0.75f) < 0.0001f);
    }

    [Fact]
    public void APrefabsPageRefusesAnInstanceOfItselfSayingSo()
    {
        using Bed bed = new Bed("scratch_scene_page_self_instance");
        SceneEditorPage page = bed.Open(bed.Barrel);
        Guid self = bed.Barrel.Id;
        PrefabFlows flows = new PrefabFlows(new PrefabFlowServices
        {
            Context = bed.Context,
            Edit = page.EditContext,
            PageAsset = () => self,
        });

        // Saved once, the prefab has content: it is refused for what it is, not for being empty.
        _ = page.EditContext.CreateEntity("Hoop");
        Assert.True(page.Save().IsOk);

        string said = string.Empty;
        bed.Context.OnNotice = (kind, message) => said = message;
        Assert.False(flows.Spawn(self, Guid.Empty));
        Assert.StartsWith("A prefab cannot contain an instance of itself", said,
            StringComparison.Ordinal);

        said = string.Empty;
        Assert.False(flows.Spawn(Guid.Empty, Guid.Empty), "nothing picked");
        Assert.Equal(string.Empty, said);
        page.OnClose();
    }

    [Fact]
    public void AScenesFileReplacedOutsideReloadsItsCleanPageAndADirtyOneWarnsKeepingItsEdits()
    {
        using Bed bed = new Bed("scratch_scene_page_outside_change");
        SceneEditorPage page = bed.Open(bed.Level);

        // The context's now, as an opened page is.
        _ = bed.Context.AdoptPage(page);
        Guid levelId = bed.Level.Id;

        OutsideWriter outside = new OutsideWriter(bed);
        using ContentWatcher watcher = new ContentWatcher(bed.Project);
        ContentChanges changes = new ContentChanges();
        string said = string.Empty;
        bed.Context.OnNotice = (kind, message) => said = message;

        // Clean: what came from outside is read in, the history before it gone.
        Guid lamp;
        using (Diligent.Scenes.Scene pulled = new Diligent.Scenes.Scene("pulled"))
        {
            lamp = pulled.GetEntityId(pulled.CreateEntity("Lamp"));
            Assert.True(SceneStorage.SaveScene(pulled,
                outside.Database.GetInstance(levelId)!).IsOk);
        }

        TakeInOutsideChange(bed, watcher, changes);

        // By name: a fresh scene's first entity gets the same id in every scene, so the pulled
        // Lamp has the Crate's.
        Assert.True(page.LiveScene!.FindEntity(lamp).IsAssigned, "reloaded");
        Assert.True(page.LiveScene.FindEntityByName("Lamp").IsAssigned);
        Assert.False(page.LiveScene.FindEntityByName("Crate").IsAssigned, "the old content gone");
        Assert.False(page.IsDirty);

        // Dirty: its edits kept, the user warned.
        Guid mine = page.EditContext.CreateEntity("Mine");
        Assert.True(page.IsDirty);
        using (Diligent.Scenes.Scene again = new Diligent.Scenes.Scene("pulled again"))
        {
            _ = again.CreateEntity("Lamp");
            _ = again.CreateEntity("Post");
            Assert.True(SceneStorage.SaveScene(again,
                outside.Database.GetInstance(levelId)!).IsOk);
        }

        TakeInOutsideChange(bed, watcher, changes);
        Assert.True(page.LiveScene.FindEntity(mine).IsAssigned, "its edits kept");
        Assert.True(page.IsDirty);
        Assert.Contains("unsaved edits", said, StringComparison.Ordinal);
        page.OnClose();
        bed.Context.ClosePage(page);
    }

    [Fact]
    public void AScenesFileDeletedOutsideLeavesItsPageOpenToldAndItsSaveWritesItBack()
    {
        using Bed bed = new Bed("scratch_scene_page_outside_delete");
        SceneEditorPage page = bed.Open(bed.Level);
        _ = bed.Context.AdoptPage(page);
        Guid levelId = bed.Level.Id;

        OutsideWriter outside = new OutsideWriter(bed);
        using ContentWatcher watcher = new ContentWatcher(bed.Project);
        ContentChanges changes = new ContentChanges();
        string said = string.Empty;
        bed.Context.OnNotice = (kind, message) => said = message;

        // Its envelope and its scene stream go; the bed's Level record goes with them.
        Assert.True(outside.Database.DeleteInstance(levelId).IsOk);
        TakeInOutsideChange(bed, watcher, changes);
        Assert.Null(bed.Project.SourceDb.GetInstance(levelId));
        Assert.Contains(page, bed.Context.OpenPages);
        Assert.True(page.IsAssetDeleted);
        Assert.True(page.IsDirty);
        Assert.True(page.LiveScene!.FindEntity(bed.Crate).IsAssigned, "what it shows is kept");
        Assert.Contains("deleted on disk", said, StringComparison.Ordinal);

        // Saved: the record back at its place with its identity, the scene written whole.
        Assert.True(bed.Context.SavePage(page).IsOk);
        Assert.False(page.IsAssetDeleted);
        Assert.False(page.IsDirty);

        Instance? back = bed.Project.SourceDb.GetInstance(levelId);
        Assert.NotNull(back);
        Assert.Equal("Level", back.Name);
        using (Diligent.Scenes.Scene stored = new Diligent.Scenes.Scene("stored"))
        {
            Assert.True(SceneStorage.LoadScene(back, stored).IsOk);
            Assert.True(stored.FindEntity(bed.Crate).IsAssigned);
        }

        Assert.False(watcher.Poll(changes));
        Assert.False(watcher.Poll(changes));
        Assert.True(changes.IsEmpty, "the save is the editor's own write");
        page.OnClose();
        bed.Context.ClosePage(page);
    }

    [Fact]
    public void APagesOwnSaveIsNotTakenForAnOutsideChangeSoItsHistoryStays()
    {
        using Bed bed = new Bed("scratch_scene_page_own_save");
        SceneEditorPage page = bed.Open(bed.Level);
        _ = bed.Context.AdoptPage(page);

        using ContentWatcher watcher = new ContentWatcher(bed.Project);
        ContentChanges changes = new ContentChanges();

        _ = page.EditContext.CreateEntity("Barrel");
        Assert.True(bed.Context.SavePage(page).IsOk);
        Assert.False(page.IsDirty);
        Assert.True(page.Commands.CanUndo);

        for (int i = 0; i < 3; i++)
        {
            Assert.False(watcher.Poll(changes));
            Assert.True(changes.IsEmpty);
            bed.Context.ApplyContentChanges(changes, watcher.RemovedRecords);
        }

        Assert.Equal(0, watcher.PendingCount);
        Assert.True(page.Commands.CanUndo, "not reloaded: its history stays");
        page.OnClose();
        bed.Context.ClosePage(page);
    }

    /// A prefab page's own save is not an outside change, so nothing else tells the loaded prefab:
    /// the save reloads it, and the next spawn of a running game is what was saved.
    [Fact]
    public void APrefabPagesSaveReloadsTheLoadedPrefab()
    {
        using Bed bed = new Bed("scratch_scene_page_prefab_reload");

        // The editor's resources: the cooked database over the sources, a prefab falling through.
        using Diligent.Resource.ResourceManager resources =
            new Diligent.Resource.ResourceManager(bed.Project.ResourceDb);
        resources.AddFactory(new PrefabFactory());
        bed.Project.ResourceDb.SetFallthrough(resources.ReadsAuthoredRecord);
        bed.Context.Resources = resources;
        try
        {
            Assert.Equal(bed.Barrel, bed.Project.ResourceDb.GetInstance(bed.Barrel.Id));
            Assert.Null(bed.Project.ResourceDb.GetInstance(bed.Level.Id));

            SceneEditorPage page = bed.Open(bed.Barrel);
            _ = page.EditContext.CreateEntity("Hoop");
            Assert.True(page.Save().IsOk);

            Diligent.Resource.Proxy<PrefabResource> proxy = resources.Bind<PrefabResource>(bed.Barrel.Id);
            Assert.Equal("Hoop", SpawnedRootName(proxy.Get));

            EntityHandle hoop = page.LiveScene!.FindEntityByName("Hoop");
            Assert.True(hoop.IsAssigned);
            page.LiveScene.SetEntityName(hoop, "Ring");
            Assert.True(page.Save().IsOk);
            Assert.Equal(Diligent.Resource.ResourceState.Ready, proxy.State);
            Assert.Equal("Ring", SpawnedRootName(proxy.Get));
            page.OnClose();
        }
        finally
        {
            bed.Context.Resources = null;
            bed.Project.ResourceDb.SetFallthrough(null);
        }
    }

    /// The watcher looks twice (seen, then settled), the database takes the change in, and the
    /// context tells the pages, as the editor's cook service and session do.
    private static void TakeInOutsideChange(Bed bed, ContentWatcher watcher,
        ContentChanges changes)
    {
        Assert.False(watcher.Poll(changes), "seen once: it may still be being written");
        Assert.True(watcher.Poll(changes), "settled");
        bed.Context.ApplyContentChanges(changes, watcher.RemovedRecords);
    }

    /// The name of the root a loaded prefab spawns, read from its payload alone.
    private static string SpawnedRootName(PrefabResource? prefab)
    {
        Assert.NotNull(prefab);

        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene("spawned");
        IStream payload = prefab.OpenPayload();
        try
        {
            EntityHandle root = PrefabSpawn.Spawn(scene, payload, prefab.Id);
            Assert.True(root.IsAssigned);
            return scene.GetEntityName(root);
        }
        finally
        {
            (payload as IDisposable)?.Dispose();
        }
    }

    /// A writer outside the editor over the bed's Content/ (a pull, another tool): a database on a
    /// mount of its own, whose writes the project never hears of.
    private sealed class OutsideWriter
    {
        private readonly NativeFileSystem m_mount;

        internal OutsideWriter(Bed bed)
        {
            m_mount = new NativeFileSystem(CorePath.Join(bed.Dir,
                Diligent.Engine.Project.ProjectLayout.ContentDir));
            Database = new ContentDatabase(m_mount, bed.Project.SourceDb.Serializers,
                bed.Project.SourceDb.Extension);
        }

        internal ContentDatabase Database { get; }
    }

    /// The node with that id under `node`, or null.
    private static T? FindId<T>(Node node, string id)
        where T : Node
    {
        if ((node is UIWidget widget) && (widget.Id == id))
        {
            return node as T;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            T? found = FindId<T>(node.GetChildAt(i)!, id);
            if (found != null)
            {
                return found;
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

    /// What the runs announce, counted.
    private sealed class RunsHeard : IRunListener
    {
        public int Started;
        public int Paused;
        public int Stopping;
        public int Destroyed;

        public void OnRunStarted(IRun run) => Started++;

        public void OnRunPaused(IRun run, bool paused) => Paused++;

        public void OnRunStopping(IRun run) => Stopping++;

        public void OnRunDestroyed(IRun run) => Destroyed++;
    }

    /// A host whose subsystem manager has the scene and behaviour subsystems and nothing else: no
    /// renderer, no window.
    private sealed class SceneHost : IApplicationHost, IDisposable
    {
        internal SceneHost()
        {
            // The engine's full composition, so a scene's entities take its components.
            Subsystems.AddSubsystem<SceneSubsystem>()
                .SetComposition(EngineSceneComposition.Build());

            // Binds a scene's behaviours to its run's host.
            _ = Subsystems.AddSubsystem<BehaviorSubsystem>();
            Subsystems.Startup();
        }

        public SubsystemManager Subsystems { get; } = new SubsystemManager();

        public IShell? Shell => null;

        public GraphicsDevice? Graphics => null;

        public RenderWindow? MainRenderWindow => null;

        public RenderWindow? OpenWindow(WindowSettings windowSettings,
            RenderWindowDesc renderDesc) => null;

        public void CloseWindow(RenderWindow? window)
        {
        }

        public void RequestExit(int code = 0)
        {
        }

        public void Dispose()
        {
            Subsystems.Shutdown();
            Subsystems.Dispose();
        }
    }

    /// A project with a scene ("Level", a Crate in it), a prefab ("Barrel") and a scene whose
    /// source is not a scene ("Broken").
    ///
    /// EACH TEST TAKES ITS OWN FOLDER, where the Beef's suite shared one name: xunit runs the
    /// cases of a class in parallel, and two beds in one folder would be one project.
    private sealed class Bed : IDisposable
    {
        /// The project's editor settings.
        private readonly SettingsStore m_store = new SettingsStore();

        internal Bed(string folder)
        {
            Dir = CorePath.Join(FileSystem.CurrentDirectory, folder);
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            SceneResources.RegisterAll();
            SceneEditorSerializables.Register();
            Context.ProjectEditorSettings = m_store;
            SceneActions.Register(Context);

            // The bar's Save, Undo and Redo, as the editor registers them.
            EditorAppActions.RegisterFileActions(Context.Actions, new FileActions
            {
                Save = page => _ = page.Save(),
            });
            EditorAppActions.RegisterEditActions(Context.Actions, new EditActions());

            Group top = Project.SourceDb.RootGroup;
            Instance? level = top.CreateInstance("Level", typeof(SceneDocument).FullName!);
            Instance? barrel = top.CreateInstance("Barrel", typeof(PrefabDocument).FullName!);
            Instance? broken = top.CreateInstance("Broken", typeof(SceneDocument).FullName!);
            Assert.NotNull(level);
            Assert.NotNull(barrel);
            Assert.NotNull(broken);
            Level = level;
            Barrel = barrel;
            Broken = broken;

            using (Diligent.Scenes.Scene authored = new Diligent.Scenes.Scene("authored"))
            {
                EntityHandle crate = authored.CreateEntity("Crate");
                Crate = authored.GetEntityId(crate);
                Assert.True(SceneStorage.SaveScene(authored, Level).IsOk);
            }

            Assert.True(Broken.WriteData("scene", System.Text.Encoding.UTF8.GetBytes(Junk),
                StreamEncoding.Text).IsOk);
        }

        internal const string Junk = "this is not a scene";

        internal string Dir { get; }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal SceneHost Host { get; } = new SceneHost();

        internal Instance Level { get; }

        internal Instance Barrel { get; }

        internal Instance Broken { get; }

        internal Guid Crate { get; }

        /// What the page last asked its picker to show.
        internal PickerRequest? Picked { get; private set; }

        /// The page over `instance`; the caller's.
        internal SceneEditorPage Open(Instance instance, RunRegistry? runs = null) =>
            new SceneEditorPage(Context, new SceneEditorPageServices
            {
                Host = Host,
                Runs = runs,
                LoadMarkup = LoadMarkup,
                Pick = request => Picked = request,
            }, instance);

        public void Dispose()
        {
            Context.ProjectEditorSettings = null;
            Context.SetProject(null);
            Project.Dispose();
            Host.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
