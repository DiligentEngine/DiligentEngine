using System;
using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Editor.Physics;
using Diligent.Editor.Project;
using Diligent.Editor.PropertyAnimation;
using Diligent.Editor.Sequence;
using Diligent.Editor.ViewportTools;
using Diligent.Engine.Animation;
using Diligent.Engine.Behavior;
using Diligent.Engine.Composition;
using Diligent.Engine.Physics;
using Diligent.Engine.Render;
using Diligent.Engine.Scenes;
using Diligent.Engine.Sequencing;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.PropertyAnimation;
using Diligent.PropertyAnimation.Pipeline;
using Diligent.Run;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.Sequencing.Pipeline;
using Diligent.Sequencing.Resource;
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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
        PhysicsAsLoaded.Enable();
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

    /// The rows' own drag carries their entities (the payload an entity slot takes), not the
    /// view: the hierarchy takes that as a move of its own rows. A drop handed to the model
    /// directly passed while a real drag was refused.
    [Fact]
    public void ARowDraggedWithTheMouseGoesUnderTheRowItLandsOnBeforeOneAtItsEdgeOrToTheRoots()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_row_drag");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneHierarchyView? tree = page.Hierarchy;
        Assert.NotNull(tree);

        Guid barrel = page.EditContext.CreateEntity("Barrel");
        Guid lid = page.EditContext.CreateEntity("Lid", bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Level |   Crate |     Lid |   Barrel", Rows(tree));

        Shown shown = new Shown(page);
        TreeView view = tree.Tree!;
        void Settle()
        {
            page.OnUpdate(bed.Host, 1.0f / 60.0f);
            shown.Root.UpdateLayout();
        }

        // Onto Crate's middle: under it, after Lid.
        shown.Drag(view, tree.ItemOf(barrel), tree.ItemOf(bed.Crate), 0.5f);
        Assert.Equal(EntityDrag.PayloadType, shown.Root.EventDispatcher.DragPayload.Type);
        Assert.Equal(DropEffect.Move, shown.Root.EventDispatcher.DropEffect);
        shown.Release();
        Settle();
        Assert.Equal("Level |   Crate |     Lid |     Barrel", Rows(tree));

        // At Lid's top edge: before it.
        shown.Drag(view, tree.ItemOf(barrel), tree.ItemOf(lid), 0.1f);
        shown.Release();
        Settle();
        Assert.Equal("Level |   Crate |     Barrel |     Lid", Rows(tree));

        // Onto the scene's row: a root again.
        shown.Drag(view, tree.ItemOf(barrel), 0, 0.5f);
        shown.Release();
        Settle();
        Assert.Equal("Level |   Crate |     Lid |   Barrel", Rows(tree));

        // Onto its own child: refused, nothing moves.
        shown.Drag(view, tree.ItemOf(bed.Crate), tree.ItemOf(lid), 0.5f);
        Assert.Equal(DropEffect.None, shown.Root.EventDispatcher.DropEffect);
        shown.Release();
        Settle();
        Assert.Equal("Level |   Crate |     Lid |   Barrel", Rows(tree));
        shown.Detach();
        page.OnClose();
    }

    [Fact]
    public void TheHierarchyShowsTheSceneOnTopItsEntitiesNestingAndSharesTheSelection()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_hierarchy");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneHierarchyView? tree = page.Hierarchy;
        Assert.NotNull(tree);

        Guid lid = page.EditContext.CreateEntity("Lid", bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Level |   Crate |     Lid", Rows(tree));

        Guid knob = page.EditContext.CreateEntity("Knob", lid);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Level |   Crate |     Lid |       Knob", Rows(tree));

        // Closed by the user: it stays closed.
        tree.Tree!.CollapseItem(tree.ItemOf(lid));
        _ = page.EditContext.CreateEntity("Spring", lid);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Level |   Crate |     Lid", Rows(tree));
        Assert.NotEqual(Guid.Empty, knob);

        // The page's selection (a viewport pick) shows in the tree; a click on a row is the
        // page's.
        page.EditContext.EntitySelection.Set(bed.Crate);
        Assert.True(tree.Tree.IsItemSelected(tree.ItemOf(bed.Crate)));

        Shown shown = new Shown(page);
        shown.Click(tree.Tree, tree.ItemOf(lid));
        Assert.True(page.EditContext.EntitySelection.Contains(lid));
        Assert.False(page.EditContext.EntitySelection.Contains(bed.Crate));

        // Several.
        shown.Click(tree.Tree, tree.ItemOf(bed.Crate), Events.KeyModCtrl);
        Assert.Equal(2, page.EditContext.EntitySelection.Count);

        // The scene's row: no entity.
        shown.Click(tree.Tree, 0);
        Assert.Equal(1, tree.Tree.SelectionCount);
        Assert.True(tree.Tree.IsItemSelected(0));
        Assert.True(page.EditContext.EntitySelection.IsEmpty);
        shown.Detach();

        // An entity that is not active dims; the model says so for its row.
        page.EditContext.SetEntityActive(lid, false);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("inactive",
            tree.Tree.Model!.Data(tree.IndexOf(lid), ModelRole.RowClass).AsString);
        page.OnClose();
    }

    [Fact]
    public void TheHierarchysSearchKeepsAMatchsWayAWholeGuidSelectsAndARenameIsOneUndo()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_search");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneHierarchyView? tree = page.Hierarchy;
        Assert.NotNull(tree);

        Guid lid = page.EditContext.CreateEntity("Lid", bed.Crate);
        _ = page.EditContext.CreateEntity("Barrel");
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        tree.Search("lid");
        Assert.Equal("Level |   Crate |     Lid", Rows(tree));
        page.EditContext.EntitySelection.Clear();
        tree.Search(lid.ToString("D"));
        Assert.True(page.EditContext.EntitySelection.Contains(lid));
        tree.Search(string.Empty);
        Assert.Equal("Level |   Crate |     Lid |   Barrel", Rows(tree));

        Assert.True(tree.Tree!.Model!.SetData(tree.IndexOf(lid), new Variant("Hatch")));
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Level |   Crate |     Hatch |   Barrel", Rows(tree));
        page.Commands.Undo();
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Level |   Crate |     Lid |   Barrel", Rows(tree));
        page.OnClose();
    }

    [Fact]
    public void AHierarchyRowDroppedGoesUnderBetweenOrToTheRootsNeverInsideItself()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_row_drop");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneHierarchyView? tree = page.Hierarchy;
        Assert.NotNull(tree);

        Guid barrel = page.EditContext.CreateEntity("Barrel");
        Guid lid = page.EditContext.CreateEntity("Lid", bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        IModel model = tree.Tree!.Model!;
        ulong[] moving = new ulong[1];
        ModelDrop Drop(Guid moved, Guid onto, DropPlace place)
        {
            moving[0] = model.IdOf(tree.IndexOf(moved));
            return new ModelDrop
            {
                Source = model,
                Ids = moving,
                Index = tree.IndexOf(onto),
                Place = place,
            };
        }

        Assert.True(tree.Take(Drop(barrel, bed.Crate, DropPlace.On)));
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Level |   Crate |     Lid |     Barrel", Rows(tree));

        Assert.True(tree.Take(Drop(barrel, lid, DropPlace.Before)));
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Level |   Crate |     Barrel |     Lid", Rows(tree));

        Assert.True(tree.Take(Drop(lid, Guid.Empty, DropPlace.On)), "onto the scene's row");
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Level |   Crate |     Barrel |   Lid", Rows(tree));

        Assert.False(tree.CanTake(Drop(bed.Crate, barrel, DropPlace.On)), "inside itself");
        Assert.False(tree.CanTake(Drop(Guid.Empty, barrel, DropPlace.On)), "the scene stays");

        // A drag carries its entities, for an entity slot.
        DragPayload payload = new DragPayload();
        tree.DragOf([lid], payload);

        List<Guid> carried = [];
        Assert.True(EntityDrag.Read(payload, carried));
        Assert.Equal(lid, Assert.Single(carried));
        Assert.Equal("Lid", payload.Label);
        page.OnClose();
    }

    [Fact]
    public void APrefabDroppedIsSpawnedUnderTheRowAndTheMenusAndAddAreTheScenesActions()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_prefab_drop");
        using (Diligent.Scenes.Scene authored = new Diligent.Scenes.Scene("barrel"))
        {
            // The prefab needs content: one root.
            _ = authored.CreateEntity("Barrel");
            Assert.True(SceneStorage.SavePrefab(authored, bed.Barrel).IsOk);
        }

        SceneEditorPage page = bed.Open(bed.Level);
        SceneHierarchyView? tree = page.Hierarchy;
        Assert.NotNull(tree);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        DragPayload asset = new DragPayload();
        AssetDrag.Payload(bed.Barrel.Id, typeof(PrefabDocument).FullName!, "Barrel", asset);
        ModelDrop drop = new ModelDrop
        {
            Payload = asset,
            Index = tree.IndexOf(bed.Crate),
            Place = DropPlace.On,
        };

        Assert.True(tree.Take(drop));
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Level |   Crate |     Barrel", Rows(tree));

        DragPayload level = new DragPayload();
        AssetDrag.Payload(bed.Level.Id, typeof(SceneDocument).FullName!, "Level", level);
        drop.Payload = level;
        Assert.False(tree.CanTake(drop), "only a prefab goes in");

        // A row's menu: its actions over the page.
        Shown shown = new Shown(page);
        tree.ShowMenu(tree.ItemOf(bed.Crate), new Float2(10.0f, 10.0f));
        Menu? menu = tree.OpenMenu;
        Assert.NotNull(menu);
        Assert.True(page.EditContext.EntitySelection.Contains(bed.Crate),
            "the row it was asked over");
        Assert.NotNull(ItemNamed(menu, "Delete"));
        menu.Close();
        shown.Detach();

        ToolButton? add = FindId<ToolButton>(page.Content, "hierarchy-add");
        Assert.NotNull(add);
        Assert.True(add.Enabled);
        Assert.StartsWith("Create Entity", add.TooltipText, StringComparison.Ordinal);

        page.StartSimulation();
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.False(add.Enabled, "refused visibly while it simulates");
        page.StopSimulation();
        page.OnClose();
    }

    [Fact]
    public void AHierarchyRowsCopyIdPutsTheEntitysGuidOnTheClipboardAndSaysSoWithNoClipboardItWarns()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_copy_id");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneHierarchyView? tree = page.Hierarchy;
        Assert.NotNull(tree);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        NoticeKind kind = NoticeKind.Info;
        string notice = string.Empty;
        bed.Context.OnNotice = (k, message) =>
        {
            kind = k;
            notice = message;
        };

        Shown shown = new Shown(page);
        TestClipboard clipboard = new TestClipboard();
        shown.Root.EventDispatcher.Clipboard = clipboard;

        // The scene's row has no id to copy.
        tree.ShowMenu(0, new Float2(10.0f, 10.0f));
        Assert.NotNull(tree.OpenMenu);
        Assert.Null(ItemNamed(tree.OpenMenu, "Copy ID"));
        tree.OpenMenu.Close();

        tree.ShowMenu(tree.ItemOf(bed.Crate), new Float2(10.0f, 10.0f));
        Assert.NotNull(tree.OpenMenu);
        MenuItem? copy = ItemNamed(tree.OpenMenu, "Copy ID");
        Assert.NotNull(copy);
        Assert.True(copy.HandleActivate());

        // The guid as the scene file spells it.
        Assert.Equal(bed.Crate.ToString("D"), clipboard.Stored);
        Assert.Equal(36, clipboard.Stored.Length);
        Assert.Equal(NoticeKind.Success, kind);
        Assert.Equal("Copied entity ID", notice);

        shown.Root.EventDispatcher.Clipboard = null;
        tree.ShowMenu(tree.ItemOf(bed.Crate), new Float2(10.0f, 10.0f));
        Assert.NotNull(tree.OpenMenu);
        copy = ItemNamed(tree.OpenMenu, "Copy ID");
        Assert.NotNull(copy);
        _ = copy.HandleActivate();
        Assert.Equal(NoticeKind.Warning, kind);
        Assert.Equal("Could not copy entity ID to the clipboard", notice);
        shown.Detach();
        page.OnClose();
    }

    [Fact]
    public void AHierarchyRowDoubleClickedFramesItsEntityEasedAndStartsNoRenameOneClickFramesNothing()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_double_click");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneHierarchyView? tree = page.Hierarchy;
        Assert.NotNull(tree);

        Guid lantern = page.EditContext.CreateEntity("Lantern");
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        EditorCamera? camera = page.ViewportCamera;
        Assert.NotNull(camera);
        Shown shown = new Shown(page);

        // The scene's row: no entity, nothing framed.
        shown.Click(tree.Tree!, 0);
        shown.Click(tree.Tree!, 0);
        Assert.False(camera.IsGliding);

        int item = tree.ItemOf(lantern);
        Assert.True(item >= 0);
        shown.Click(tree.Tree!, item);
        Assert.True(page.EditContext.EntitySelection.Contains(lantern));
        Assert.False(camera.IsGliding, "one click selects");
        shown.Click(tree.Tree!, item);
        Assert.True(camera.IsGliding, "the second frames, eased");
        Assert.False(tree.Tree!.IsEditing);

        // Once the glide is done, the pivot is on the entity (at the origin).
        camera.Advance(1.0f);
        Float3 pivot = camera.Position + (camera.Forward * camera.FocusDistance);
        Assert.True(Length(pivot) < 0.01f);
        shown.Detach();
        page.OnClose();
    }

    [Fact]
    public void TheHierarchysArrowKeysMoveTheTreesSelectionTheScenesFollowsUpOntoTheScenesRowClearsIt()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_arrows");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneHierarchyView? tree = page.Hierarchy;
        Assert.NotNull(tree);

        Guid barrel = page.EditContext.CreateEntity("Barrel");
        Guid lantern = page.EditContext.CreateEntity("Lantern");
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Level |   Crate |   Barrel |   Lantern", Rows(tree));

        Shown shown = new Shown(page);

        // The tree has the keys now.
        shown.Click(tree.Tree!, tree.ItemOf(bed.Crate));
        Assert.True(page.EditContext.EntitySelection.Contains(bed.Crate));
        shown.Key(Diligent.GUI.KeyCode.Down);
        Assert.True(page.EditContext.EntitySelection.Contains(barrel));
        Assert.Equal(1, page.EditContext.EntitySelection.Count);
        shown.Key(Diligent.GUI.KeyCode.Down);
        Assert.True(page.EditContext.EntitySelection.Contains(lantern));
        shown.Key(Diligent.GUI.KeyCode.Up);
        shown.Key(Diligent.GUI.KeyCode.Up);
        Assert.True(page.EditContext.EntitySelection.Contains(bed.Crate));
        shown.Key(Diligent.GUI.KeyCode.Up);
        Assert.True(page.EditContext.EntitySelection.IsEmpty, "the scene's row: no entity");
        Assert.True(tree.SceneSelected);
        shown.Detach();
        page.OnClose();
    }

    [Fact]
    public void InspectorASceneSettingsSectionIsTitledWithItsTypesDisplayNameElseItsNameLessSettings()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_settings_titles");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneInspectorView? inspector = page.Inspector;
        Assert.NotNull(inspector);

        Shown shown = new Shown(page);

        // The scene's row.
        shown.Click(page.Hierarchy!.Tree!, 0);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Scene", inspector.Kind);

        SceneEditContext edit = page.EditContext;
        Assert.NotNull(edit.FindSystemBySettingsType(typeof(EnvironmentSettings)));
        Assert.NotNull(inspector.SettingsOf("Environment"));
        Assert.NotNull(edit.FindSystemBySettingsType(typeof(PostProcessSettings)));
        Assert.NotNull(inspector.SettingsOf("Post Processing"));
        Assert.NotNull(edit.FindSystemBySettingsType(typeof(PhysicsSceneSettings)));
        Assert.NotNull(inspector.SettingsOf("Physics"));
        Assert.NotNull(edit.FindSystemBySettingsType(typeof(SceneBehaviorSettings)));
        Assert.NotNull(inspector.SettingsOf("Scene Behavior"));

        // No type name reads through.
        string titles = inspector.SectionTitles();
        Assert.DoesNotContain("PostProcess", titles, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PhysicsScene", titles, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Settings", titles, StringComparison.OrdinalIgnoreCase);
        shown.Detach();
        page.OnClose();
    }

    [Fact]
    public void AHierarchyOpensWithItsTopLevelShownWhatIsUnderAnEntityWaiting()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_hierarchy_open");
        {
            SceneEditorPage first = bed.Open(bed.Level);
            _ = first.EditContext.CreateEntity("Lid", bed.Crate);
            Assert.True(first.Save().IsOk);
            first.OnClose();
        }

        SceneEditorPage page = bed.Open(bed.Level);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Level |   Crate", Rows(page.Hierarchy!));
        page.OnClose();
    }

    [Fact]
    public void InspectorNothingSelectedSaysSoAnEntityShowsItsHeadEntityTransformAndEachComponentAddComponentAndItsUndo()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_inspector_head");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneInspectorView? inspector = page.Inspector;
        Assert.NotNull(inspector);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        Node content = page.Content;
        Assert.True(FindId<Node>(content, "inspector-state")!.Displayed);
        Assert.False(inspector.Grid!.Displayed);

        page.EditContext.EntitySelection.Set(bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.False(FindId<Node>(content, "inspector-state")!.Displayed);
        Assert.Equal("Crate", FindId<TextField>(content, "inspector-name")!.Text);
        Assert.Equal("Entity", inspector.Kind);
        Assert.Equal("Entity | Transform", inspector.SectionTitles());

        List<string> addable = [];
        inspector.AddableComponents(addable);
        Assert.Contains("LightComponent", addable);

        Assert.True(inspector.AddComponent("LightComponent"));
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Entity | Transform | Light", inspector.SectionTitles());

        // One step.
        page.Commands.Undo();
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Entity | Transform", inspector.SectionTitles());
        page.OnClose();
    }

    [Fact]
    public void InspectorATransformEditAndAComponentEditAreEachOneUndoStepTwoEditsOfOneRowAreTwo()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_inspector_edits");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneInspectorView inspector = page.Inspector!;
        page.EditContext.EntitySelection.Set(bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(inspector.AddComponent("LightComponent"));
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        Diligent.Scenes.Scene scene = page.LiveScene!;
        Commit(page, bed, inspector.PathOf("Transform", "Position.x"), 4.0);
        Assert.Equal(4.0f, scene.GetLocalTransform(scene.FindEntity(bed.Crate)).Position.X);

        string intensity = inspector.PathOf("Light", "Intensity");
        Commit(page, bed, intensity, 7.0);
        Commit(page, bed, intensity, 9.0);
        Assert.Equal(9.0f, LightOf(page, bed.Crate).Intensity);

        page.Commands.Undo();

        // The second edit alone.
        Assert.Equal(7.0f, LightOf(page, bed.Crate).Intensity);
        page.Commands.Undo();
        Assert.NotEqual(7.0f, LightOf(page, bed.Crate).Intensity);
        page.Commands.Redo();
        Assert.Equal(7.0f, LightOf(page, bed.Crate).Intensity);
        page.Commands.Undo();

        // The transform.
        page.Commands.Undo();
        Assert.Equal(0.0f, scene.GetLocalTransform(scene.FindEntity(bed.Crate)).Position.X);
        page.OnClose();
    }

    /// A frame where nothing moved costs the grid no layout; a value moved from outside reaches it.
    [Fact]
    public void InspectorAFrameWhereNothingMovedCostsTheGridNoLayoutAValueMovedFromOutsideReachesIt()
    {
        PhysicsAsLoaded.Enable();
        // The extras look every frame too.
        BuiltinInspectorExtras.Register();

        // Physics' notes and collision groups, as the editor adds them.
        PhysicsSceneEditor.Register();

        using Bed bed = new Bed("scratch_scene_page_inspector_idle");
        SceneEditorPage page = bed.Open(bed.Level);
        Shown shown = new Shown(page);
        SceneInspectorView inspector = page.Inspector!;

        // An entity selected: the inspector looks at it every frame.
        page.EditContext.EntitySelection.Set(bed.Crate);
        Settle(page, bed, shown);
        Frame(page, bed, shown);
        Assert.False(Waiting(shown),
            "the inspector found nothing new, so nothing is laid out again");

        Diligent.Scenes.Scene scene = page.LiveScene!;
        EntityHandle crate = scene.FindEntity(bed.Crate);
        Transform moved = scene.GetLocalTransform(crate);

        // Moved from outside the inspector (a gizmo's drag, a simulation).
        moved.Position = new Float3(12.5f, moved.Position.Y, moved.Position.Z);
        scene.SetLocalTransform(crate, moved);
        Frame(page, bed, shown);
        Assert.True(Waiting(shown), "the grid heard of it and shows it");
        shown.Root.UpdateLayout();

        Diligent.GUI.PropertyValue shownX = inspector.Grid!.ReadPropertyValue(
            inspector.PathOf("Transform", "Position.x"), PropertyKind.Float);
        Assert.True(Abs(shownX.Value.AsFloat - 12.5f) < 1e-4f);

        // The scene selected: its settings, and their extras (the physics block's collision
        // groups), are looked at every frame the same way.
        shown.Click(page.Hierarchy!.Tree!, 0);
        Settle(page, bed, shown);

        List<Diligent.GUI.PropertyInfo> rows = [];
        inspector.Sections.GetProperties(string.Empty, rows);
        bool groups = false;
        foreach (Diligent.GUI.PropertyInfo row in rows)
        {
            groups = groups || (row.DisplayName == "Collision Groups");
        }

        Assert.True(groups, "the extras show");
        Frame(page, bed, shown);
        Assert.False(Waiting(shown));
        shown.Detach();
        page.OnClose();
    }

    [Fact]
    public void InspectorSeveralEntitiesEditedAtOnceAComponentsHeaderHasItsVerbsReadOnlyWhileThePageSimulates()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_inspector_several");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneInspectorView inspector = page.Inspector!;
        Guid lamp = page.EditContext.CreateEntity("Lamp");
        page.EditContext.EntitySelection.Set([bed.Crate, lamp]);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("2 entities", inspector.Kind);

        // To both.
        Assert.True(inspector.AddComponent("LightComponent"));
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Entity | Transform | Light", inspector.SectionTitles());

        string intensity = inspector.PathOf("Light", "Intensity");
        Commit(page, bed, intensity, 3.0);
        Assert.Equal(3.0f, LightOf(page, lamp).Intensity);
        Assert.Equal(3.0f, LightOf(page, bed.Crate).Intensity);

        // The header's verbs: Remove Component takes it from both, one undo brings it back.
        Shown shown = new Shown(page);
        Assert.True(inspector.OpenHeaderMenu("#Light"));

        Menu? menu = inspector.Grid!.RowMenu;
        Assert.NotNull(menu);
        MenuItem? remove = ItemNamed(menu, "Remove Component");
        Assert.NotNull(remove);
        _ = remove.HandleActivate();
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Entity | Transform", inspector.SectionTitles());
        page.Commands.Undo();
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Entity | Transform | Light", inspector.SectionTitles());

        // Simulating: read only, and said.
        page.StartSimulation();
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(inspector.Sections.ReadOnly);
        Assert.True(FindId<Node>(page.Content, "inspector-note")!.Displayed);

        Diligent.GUI.Button? addComponent =
            FindId<Diligent.GUI.Button>(page.Content, "inspector-add");
        Assert.NotNull(addComponent);
        Assert.False(addComponent.Enabled,
            "Add Component is off too, not refused without a word");

        inspector.Sections.BeginEdit(intensity);
        inspector.Sections.CommitEdit(intensity, new PropertyWrite(new Variant(5.0)));
        Assert.Equal(3.0f, LightOf(page, lamp).Intensity);

        page.StopSimulation();
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.False(inspector.Sections.ReadOnly);
        Assert.True(addComponent.Enabled);
        shown.Detach();
        page.OnClose();
    }

    [Fact]
    public void InspectorAnEntityReferenceIsASlotOverTheScenesEntitiesItsNameAPickFromTheEntityPickerADraggedEntityOneUndoEach()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_entity_ref");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneInspectorView inspector = page.Inspector!;
        Guid lamp = page.EditContext.CreateEntity("Lamp");
        page.EditContext.EntitySelection.Set(bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(inspector.AddComponent("InstanceMemberComponent"));
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        Shown shown = new Shown(page);
        string path = inspector.PathOf("Instance Member", "InstancedMesh");
        Assert.NotEqual(string.Empty, path);

        // The entity slot, not the asset one.
        EntityRefEditor? slot = inspector.Grid!.FindEditor(path) as EntityRefEditor;
        Assert.NotNull(slot);
        Assert.Equal("Not set", slot.Slot.ShownName);

        // The pick: the entity picker, the scene as the hierarchy shows it; a search keeps a
        // match.
        int before = page.Commands.UndoIndex;
        Assert.True(page.PickEntity(slot.Request()));

        EntityPickerWindow? picker = page.EntityPicker;
        Assert.NotNull(picker);
        Assert.True(picker.IsOpen);
        Assert.Equal(Rows(page.Hierarchy!), PickerRows(picker));
        Assert.Equal("Level |   Crate |   Lamp", PickerRows(picker));
        Assert.Equal(string.Empty, LitName(picker));
        Assert.Equal("Enter picks, Esc closes", picker.Hint);

        // The scene's row: no pick.
        picker.Step(-1);
        picker.PickLit();
        Assert.True(picker.IsOpen);

        picker.Search("la");
        Assert.Equal("Level |   Lamp", PickerRows(picker));
        Assert.Equal("Lamp", LitName(picker));
        picker.Search("nothing like it");
        Assert.Equal("No entity matches \"nothing like it\".", picker.State);
        picker.Search("la");
        picker.PickLit();
        Assert.False(picker.IsOpen);
        Assert.True(page.Commands.UndoIndex > before);

        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        shown.Root.UpdateLayout();
        Assert.Equal(lamp, MemberOf(page, bed.Crate).InstancedMesh.Id);

        slot = inspector.Grid.FindEditor(path) as EntityRefEditor;
        Assert.NotNull(slot);
        Assert.Equal("Lamp", slot.Slot.ShownName);

        // Again: the current entity lit, the foot saying Esc keeps it; its close writes nothing
        // (no None to slip onto: the slot's own clear sets nothing).
        int picked = page.Commands.UndoIndex;
        Assert.True(page.PickEntity(slot.Request()));
        Assert.Equal("Lamp", LitName(picker));
        Assert.Equal("Enter picks, Esc keeps Lamp", picker.Hint);
        Assert.NotNull(picker.CloseButton);
        Assert.True(picker.CloseButton.HandleActivate());
        Assert.False(picker.IsOpen);
        Assert.Equal(picked, page.Commands.UndoIndex);

        // One step (the index counts a group's markers too).
        page.Commands.Undo();
        Assert.Equal(before, page.Commands.UndoIndex);
        Assert.True(MemberOf(page, bed.Crate).InstancedMesh.IsNil);

        // A dragged entity, as from the hierarchy; a clear.
        DragPayload dragged = new DragPayload();
        EntityDrag.Payload([bed.Crate], "Crate", dragged);
        Assert.True(slot.Take(dragged));
        Assert.Equal(bed.Crate, MemberOf(page, bed.Crate).InstancedMesh.Id);
        slot.Assign(Guid.Empty);
        Assert.True(MemberOf(page, bed.Crate).InstancedMesh.IsNil);
        shown.Detach();
        page.OnClose();
    }

    [Fact]
    public void InspectorABoneNamePicksFromTheSkeletonOfTheAnimatorAboveANameItLacksSaidSoWithNoneText()
    {
        PhysicsAsLoaded.Enable();
        // Before the page: the scene borrows it until the page goes.
        Diligent.Animation.Skeleton skeleton = new Diligent.Animation.Skeleton(3);
        string[] names = ["Thigh", "Shin", "Foot"];
        for (int i = 0; i < 3; i++)
        {
            skeleton.Bones[i].Index = i;
            skeleton.Bones[i].Name = names[i];
            skeleton.Bones[i].ParentIndex = i - 1;
        }

        skeleton.BuildNameMap();

        using Bed bed = new Bed("scratch_scene_page_bone_names");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneInspectorView inspector = page.Inspector!;
        SceneEditContext edit = page.EditContext;
        Diligent.Scenes.Scene scene = page.LiveScene!;

        Guid rider = edit.CreateEntity("Rider");
        Guid leg = edit.CreateEntity("LegIk", rider);
        SkeletalAnimationComponentManager? clips =
            scene.GetSystem<SkeletalAnimationComponentManager>();
        TwoBoneIkComponentManager? legs = scene.GetSystem<TwoBoneIkComponentManager>();
        Assert.NotNull(clips);
        Assert.NotNull(legs);

        clips.Add(scene.FindEntity(rider)).Skeleton.SetDirect(skeleton);
        legs.Add(scene.FindEntity(leg)).MidBone = "Knee";
        ref readonly TwoBoneIkComponent Live() => ref legs.Get(scene.FindEntity(leg));

        edit.EntitySelection.Set(leg);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Shown shown = new Shown(page);

        string startPath = inspector.PathOf("Two Bone IK", "StartBone");
        Assert.NotEqual(string.Empty, startPath);

        BoneNameEditor? start = inspector.Grid!.FindEditor(startPath) as BoneNameEditor;
        Assert.NotNull(start);
        Assert.True(start.ListsBones);

        ComboBox choices = start.ComboBox;
        Assert.Equal(4, choices.ItemCount);
        Assert.Equal("(none)|Thigh|Shin|Foot", choices.ItemsText);
        Assert.Equal(0, choices.SelectedIndex);

        int before = page.Commands.UndoIndex;
        choices.SelectByUser(1);
        Assert.Equal("Thigh", Live().StartBone);

        // One step (the index counts a group's markers too).
        Assert.True(page.Commands.UndoIndex > before);
        page.Commands.Undo();
        Assert.Equal(before, page.Commands.UndoIndex);
        Assert.Equal(string.Empty, Live().StartBone);

        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        shown.Root.UpdateLayout();

        BoneNameEditor? mid =
            inspector.Grid.FindEditor(inspector.PathOf("Two Bone IK", "MidBone"))
                as BoneNameEditor;
        Assert.NotNull(mid);
        Assert.Equal(5, mid.ComboBox.ItemCount);
        Assert.EndsWith("|Knee (not in the skeleton)", mid.ComboBox.ItemsText,
            StringComparison.Ordinal);
        Assert.Equal(4, mid.ComboBox.SelectedIndex);

        // With no animator above, the text field.
        Guid stray = edit.CreateEntity("Stray");
        _ = legs.Add(scene.FindEntity(stray));
        edit.EntitySelection.Set(stray);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        shown.Root.UpdateLayout();

        BoneNameEditor? text =
            inspector.Grid.FindEditor(inspector.PathOf("Two Bone IK", "StartBone"))
                as BoneNameEditor;
        Assert.NotNull(text);
        Assert.False(text.ListsBones);
        shown.Detach();
        page.OnClose();
    }

    [Fact]
    public void BehaviorClassEditorPicksTheLevelFromTheGamesSceneBehavioursOneUndoStep()
    {
        using Bed bed = new Bed("scratch_scene_page_behavior_class_editor");
        bed.Context.Behaviors = InspectedBehaviors.Catalog();
        SceneEditorPage page = bed.Open(bed.Level);
        SceneInspectorView inspector = page.Inspector!;
        Shown shown = new Shown(page);
        SceneBehaviorSettings Settings() =>
            (SceneBehaviorSettings)page.EditContext
                .FindSystemBySettingsType(typeof(SceneBehaviorSettings))!.Settings!;

        // The scene's row.
        shown.Click(page.Hierarchy!.Tree!, 0);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        shown.Root.UpdateLayout();
        string path = inspector.PathOf("Scene Behavior", "class");
        Assert.NotEqual(string.Empty, path);
        inspector.Grid!.ScrollToItem(inspector.Grid.FindRow(path));
        shown.Root.UpdateLayout();

        // The game's scene behaviours alone, none first and chosen.
        BehaviorClassEditor? editor = inspector.Grid.FindEditor(path) as BehaviorClassEditor;
        Assert.NotNull(editor);
        Assert.Equal("(none)|InspectedLevel (Tests)", editor.ComboBox.ItemsText);
        Assert.Equal(0, editor.ComboBox.SelectedIndex);

        int before = page.Commands.UndoIndex;
        editor.ComboBox.SelectByUser(1);
        Assert.Equal("Tests.InspectedLevel", Settings().BehaviorClass);
        Assert.True(page.Commands.UndoIndex > before);
        page.Commands.Undo();
        Assert.Equal(before, page.Commands.UndoIndex);
        Assert.Empty(Settings().BehaviorClass);

        // A class the game does not declare stays listed, and says so.
        Settings().BehaviorClass = "Tests.Gone";
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        shown.Root.UpdateLayout();
        editor = inspector.Grid.FindEditor(path) as BehaviorClassEditor;
        Assert.NotNull(editor);
        Assert.EndsWith("|Tests.Gone (not found)", editor.ComboBox.ItemsText,
            StringComparison.Ordinal);
        Assert.Equal(2, editor.ComboBox.SelectedIndex);

        Settings().BehaviorClass = string.Empty;
        shown.Detach();
        page.OnClose();
    }

    [Fact]
    public void SceneBarTheAnimationPanelsToggleShowsItCheckedWhileItShows()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_panel_toggles");
        SceneEditorPage page = bed.Open(bed.Level);
        Shown shown = new Shown(page);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        ButtonBase? animation = FindId<ButtonBase>(page.Content, "scene-animation-panel");
        Assert.NotNull(animation);
        Assert.False(animation.Checked);
        shown.Click(animation);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(page.AnimationPanelShown);
        Assert.True(animation.Checked);
        shown.Click(animation);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.False(page.AnimationPanelShown);

        // So does the sequence panel's; selecting an entity never shows it.
        ButtonBase? sequence = FindId<ButtonBase>(page.Content, "scene-sequence-panel");
        Assert.NotNull(sequence);
        page.EditContext.EntitySelection.Set(bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.False(page.SequencePanelShown);
        shown.Click(sequence);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(page.SequencePanelShown);
        Assert.True(sequence.Checked);
        shown.Click(sequence);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.False(page.SequencePanelShown);
        shown.Detach();
        page.OnClose();
    }

    /// The sequence panel beside the animation panel, its cast filled from a sequence component's,
    /// the scene saved as it is and not as the panel posed it.
    [Fact]
    public void TheSequencePanelBesideTheAnimationPanelCastFromAComponentTheSceneSavedAsItIs()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_sequence_panel");

        // The track kinds, as the editor's composition registers them.
        SequenceResources.RegisterAll();
        SequencePipeline.RegisterAll();

        Instance? asset = SequenceCreators.CreateSequence(bed.Project.SourceDb.RootGroup,
            "Arrival");
        Assert.NotNull(asset);

        SceneEditorPage page = bed.Open(bed.Level);
        SequencePanel? panel = page.SequencePanelView;
        Assert.NotNull(panel);

        Splitter? center = FindId<Splitter>(page.Content, "scene-center");
        Assert.NotNull(center);
        page.SetAnimationPanelShown(true);
        page.SetSequencePanelShown(true);
        Assert.Equal(3, center.PaneCount);
        page.SetAnimationPanelShown(false);
        Assert.Equal(2, center.PaneCount);

        // A sequence component's Edit Sequence: its sequence opened, its cast filled from the
        // component (the crate plays "Hero" as the component's own entity).
        page.EditContext.AddComponent(bed.Crate, typeof(SequenceComponent));
        SequenceComponentManager? components =
            page.LiveScene!.GetSystem<SequenceComponentManager>();
        Assert.NotNull(components);

        ref SequenceComponent component = ref components.Edit(page.LiveScene.FindEntity(bed.Crate));
        component.Cast ??= [];
        component.Cast.Add(new SequenceCastEntry { Name = "Hero", Self = true });

        page.EditSequence(asset.Id, bed.Crate);
        Assert.True(page.SequencePanelShown);
        Assert.Equal(asset.Id, panel.Document.SequenceId);
        Assert.Equal(bed.Crate, panel.CastEntity("Hero"));

        // Opened another way (the picker, the browser, sequence_preview without a cast), the
        // sequence takes the cast of the scene's component that plays it.
        component.Sequence = new Diligent.Resource.Ref<SequenceResource>(asset.Id);
        Assert.True(panel.LoadSequence(asset.Id));
        Assert.Equal(Guid.Empty, panel.CastEntity("Hero"));
        page.EditSequence(asset.Id, Guid.Empty);
        Assert.Equal(bed.Crate, panel.CastEntity("Hero"));

        // A part and a track posing the crate at x 5: the sequence unsaved, never the scene.
        page.EditContext.EntitySelection.Set(bed.Crate);
        Assert.Equal(0, panel.AddPartForSelected());

        List<SequenceTrackOffer> offers = [];
        panel.OfferedTracks(offers);
        SequenceTrackOffer? position = null;
        foreach (SequenceTrackOffer offer in offers)
        {
            if (offer.Property && (offer.Target!.PropertyPath == "Position"))
            {
                position = offer;
            }
        }

        Assert.NotNull(position);
        panel.AddTrack(position);
        panel.Document.Edit("test", s =>
        {
            Curve curve = s.Tracks[0].KeyCurve(0)!;
            CurveKey key = curve.Keys[0];
            key.Value = 5.0f;
            curve.Keys[0] = key;
        });

        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        EntityHandle crate = page.LiveScene.FindEntity(bed.Crate);
        Assert.True(Abs(page.LiveScene.GetLocalTransform(crate).Position.X - 5.0f) < 1e-3f);

        List<string> besides = [];
        page.ListUnsavedBesides(besides);
        Assert.Equal("The sequence 'Arrival'", Assert.Single(besides));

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

        // An agent's look (sequence_preview): the panel poses the sequence at a time with the cast
        // it is given; a sequence that is not there is refused. x 5 at 0 and 9 at 1: the look lands
        // on the time asked for.
        panel.Document.Edit("test", s =>
        {
            int at = s.Tracks[0].InsertKey(0, 1.0f);
            Curve curve = s.Tracks[0].KeyCurve(0)!;
            CurveKey key = curve.Keys[at];
            key.Value = 9.0f;
            curve.Keys[at] = key;
        });

        _ = panel.Document.Save();
        Assert.True(page.PreviewSequence(asset.Id, ["Hero"], [bed.Crate], 1.0f,
            new System.Text.StringBuilder()));
        Assert.True(Abs(page.LiveScene.GetLocalTransform(crate).Position.X - 9.0f) < 1e-3f);

        System.Text.StringBuilder reason = new System.Text.StringBuilder();
        Assert.False(page.PreviewSequence(Guid.NewGuid(), [], [], 0.0f, reason));
        Assert.NotEqual(string.Empty, reason.ToString());

        // Hidden from its own Close: what it posed goes back.
        Assert.NotNull(panel.RequestClose);
        panel.RequestClose();
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.False(page.SequencePanelShown);
        Assert.True(Abs(page.LiveScene.GetLocalTransform(crate).Position.X) < 1e-3f);
        page.OnClose();
    }

    [Fact]
    public void TheAnimationPanelBindsAnEntityPickedFromTheSceneAClipOpenedWhileThePageShowsGoesIntoIt()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_clip_binding");
        PropertyAnimationPipeline.RegisterAll();
        Instance? clip = PropertyAnimationCreators.CreateClip(bed.Project.SourceDb.RootGroup,
            "Swing");
        Assert.NotNull(clip);

        SceneEditorPage page = bed.Open(bed.Level);
        PropertyAnimationPanel? panel = page.AnimationPanel;
        Assert.NotNull(panel);
        Guid door = page.EditContext.CreateEntity("Door");
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        // Off screen, a clip's open is not the page's: it opens as an asset would.
        Assert.False(page.IsOnScreen);
        Assert.False(bed.Context.TryInterceptOpenAsset(clip));

        Shown shown = new Shown(page);
        Assert.True(page.IsOnScreen);
        page.EditContext.EntitySelection.Set(bed.Crate);
        Assert.True(bed.Context.TryInterceptOpenAsset(clip));
        Assert.True(page.AnimationPanelShown);
        Assert.Equal(clip.Id, panel.Document.ClipId);

        // The selection, as Edit Clip binds it.
        Assert.Equal(bed.Crate, panel.BoundEntity);

        // A prefab is not a clip.
        Assert.False(bed.Context.TryInterceptOpenAsset(bed.Barrel));

        // Pick: the entity picker, the bound entity lit; a pick binds, None keeps it.
        panel.PickEntity();
        EntityPickerWindow? picker = page.EntityPicker;
        Assert.NotNull(picker);
        Assert.True(picker.IsOpen);
        Assert.Equal("Crate", LitName(picker));
        picker.Search("door");
        picker.PickLit();
        Assert.Equal(door, panel.BoundEntity);
        shown.Detach();
        page.OnClose();

        // Closed: it let go.
        Assert.False(bed.Context.TryInterceptOpenAsset(clip));
    }

    [Fact]
    public void InspectorPasteComponentPutsTheCopiedComponentOnTheSelectionOneUndoOverOneItHasItAsksFirst()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_paste_component");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneInspectorView inspector = page.Inspector!;
        SceneEditContext edit = page.EditContext;
        Guid lamp = edit.CreateEntity("Lamp");
        edit.EntitySelection.Set(bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(inspector.AddComponent("InstanceMemberComponent"));
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        Shown shown = new Shown(page);

        // Nothing copied.
        Assert.False(inspector.CanPasteComponent);

        List<byte> blob = [];
        edit.CopyComponent(bed.Crate, typeof(InstanceMemberComponent), blob);
        Assert.NotEmpty(blob);
        bed.Context.CopyToEditorClipboard("component", [.. blob], "component");

        // Onto an entity without one: pasted at once, one step.
        edit.EntitySelection.Set(lamp);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(inspector.CanPasteComponent);

        Diligent.Scenes.Scene scene = page.LiveScene!;
        ComponentManagerBase? manager = edit.FindManager(typeof(InstanceMemberComponent));
        Assert.NotNull(manager);
        Assert.False(manager.HasComponent(scene.FindEntity(lamp)));

        int before = page.Commands.UndoIndex;
        Assert.True(inspector.PasteComponent());
        Assert.Null(inspector.PasteConfirm);
        Assert.True(manager.HasComponent(scene.FindEntity(lamp)));

        // One step (the index counts a group's markers too).
        page.Commands.Undo();
        Assert.Equal(before, page.Commands.UndoIndex);
        Assert.False(manager.HasComponent(scene.FindEntity(lamp)));

        // Onto one that has it: asked; Cancel leaves it, Overwrite pastes.
        edit.EntitySelection.Set(bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        int asked = page.Commands.UndoIndex;
        Assert.True(inspector.PasteComponent());
        Assert.NotNull(inspector.PasteConfirm);

        // Nothing yet.
        Assert.Equal(asked, page.Commands.UndoIndex);
        inspector.PasteConfirm.Close();
        Assert.True(inspector.PasteComponentNow());
        Assert.True(page.Commands.UndoIndex > asked);

        // One step.
        page.Commands.Undo();
        Assert.Equal(asked, page.Commands.UndoIndex);
        shown.Detach();
        page.OnClose();
    }

    [Fact]
    public void InspectorAComponentsExtrasUnderItsHeaderARigidBodysNoticeWhileItHasNoCollider()
    {
        PhysicsAsLoaded.Enable();
        BuiltinInspectorExtras.Register();

        // Physics' notes and collision groups, as the editor adds them.
        PhysicsSceneEditor.Register();

        using Bed bed = new Bed("scratch_scene_page_extras");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneInspectorView inspector = page.Inspector!;
        page.EditContext.EntitySelection.Set(bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(inspector.AddComponent("RigidBodyComponent"));
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        // A box: it has its collider.
        Assert.Equal(string.Empty, inspector.ExtraText("Rigid Body", "Collision"));

        // Cooked with no shape: said, and gone again once it is a box (a value edit, not a
        // rebuild).
        RigidBodyComponentManager? bodies = page.LiveScene!.GetSystem<RigidBodyComponentManager>();
        Assert.NotNull(bodies);

        bodies.Edit(page.LiveScene.FindEntity(bed.Crate)).Shape = Diligent.Physics.ShapeKind.Cooked;
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal(PhysicsSceneEditor.NoColliderText,
            inspector.ExtraText("Rigid Body", "Collision"));

        bodies.Edit(page.LiveScene.FindEntity(bed.Crate)).Shape = Diligent.Physics.ShapeKind.Box;
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal(string.Empty, inspector.ExtraText("Rigid Body", "Collision"));
        page.OnClose();
    }

    /// A backend that runs Jolt's worlds but has no continuous collision.
    private sealed class NoContinuousBackend : Diligent.Physics.IPhysicsBackend
    {
        public string Id => "no-ccd";

        public Diligent.Physics.PhysicsFeatures Features => new Diligent.Physics.PhysicsFeatures
        {
            CharacterController = true,
            JointKinds = Diligent.Physics.PhysicsFeatures.AllJoints,
            Heightfields = true,
            Planes = true,
        };

        public Diligent.Physics.IPhysicsWorld? CreateWorld(
            Diligent.Physics.PhysicsWorldSettings settings) =>
            new Diligent.Physics.PhysicsWorld(settings);

        public bool CookConvexHull(ReadOnlySpan<Float3> points, float tolerance,
            Diligent.Physics.CookedShape outShape) => false;

        public bool CookTriangleMesh(ReadOnlySpan<Float3> positions, ReadOnlySpan<uint> indices,
            ReadOnlySpan<uint> slots, Diligent.Physics.CookedShape outShape) => false;
    }

    /// A physics component the active backend cannot run as authored has a note saying so.
    [Fact]
    public void InspectorAPhysicsComponentTheActiveBackendCannotRunAsAuthoredHasANoteSayingSo()
    {
        PhysicsAsLoaded.Enable();
        BuiltinInspectorExtras.Register();

        // Physics' notes and collision groups, as the editor adds them.
        PhysicsSceneEditor.Register();

        using Bed bed = new Bed("scratch_scene_page_backend_note");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneInspectorView inspector = page.Inspector!;
        page.EditContext.EntitySelection.Set(bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(inspector.AddComponent("RigidBodyComponent"));
        RigidBodyComponentManager? bodies = page.LiveScene!.GetSystem<RigidBodyComponentManager>();
        Assert.NotNull(bodies);
        bodies.Edit(page.LiveScene.FindEntity(bed.Crate)).ContinuousCollision = true;
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.NotNull(PhysicsScene.ActiveBackend());
        string before = Diligent.Physics.PhysicsBackends.Active!.Id;
        Assert.True(inspector.ExtraText("Rigid Body", PhysicsSceneEditor.BackendNoticeName)
            .Length == 0, "Jolt has it");

        Diligent.Physics.PhysicsBackends.Register(new NoContinuousBackend());
        Assert.True(Diligent.Physics.PhysicsBackends.SetActive("no-ccd"));
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal(
            "The 'no-ccd' physics backend has no continuous collision: this body runs without it.",
            inspector.ExtraText("Rigid Body", PhysicsSceneEditor.BackendNoticeName));
        bodies.Edit(page.LiveScene.FindEntity(bed.Crate)).ContinuousCollision = false;
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal(string.Empty,
            inspector.ExtraText("Rigid Body", PhysicsSceneEditor.BackendNoticeName));

        Assert.True(Diligent.Physics.PhysicsBackends.SetActive(before));
        Assert.True(Diligent.Physics.PhysicsBackends.Unregister("no-ccd"));
        page.OnClose();
    }

    [Fact]
    public void BehaviorsAListOfBehavioursEachItsClassEnabledAndIntervalEveryEditOneUndoStepARevertItsDefault()
    {
        using Bed bed = new Bed("scratch_scene_page_behaviors");
        bed.Context.Behaviors = InspectedBehaviors.Catalog();
        SceneEditorPage page = bed.Open(bed.Level);
        SceneEditContext edit = page.EditContext;
        edit.AddComponent(bed.Crate, typeof(BehaviorComponent));

        BehaviorsSource source = new BehaviorsSource(edit, bed.Context, [bed.Crate]);
        BehaviorComponentManager? manager = page.LiveScene!.GetSystem<BehaviorComponentManager>();
        Assert.NotNull(manager);
        ref readonly BehaviorComponent Component() =>
            ref manager.Get(page.LiveScene.FindEntity(bed.Crate));

        List<Diligent.GUI.PropertyInfo> top = [];
        source.GetProperties(string.Empty, top);
        Assert.Equal(PropertyKind.List, Assert.Single(top).Kind);
        Assert.Equal(0, source.GetValue("behaviors", 0).AsInt);

        ListEdit insert = new ListEdit
        {
            Kind = ListEdit.ListOp.Insert,
            Index = 0,
        };

        Assert.True(source.EditList("behaviors", insert));
        Assert.Single(Component().Behaviors!);

        List<Diligent.GUI.PropertyInfo> elements = [];
        source.GetProperties("behaviors", elements);
        Assert.Equal("Behavior 1", Assert.Single(elements).DisplayName);

        List<Diligent.GUI.PropertyInfo> rows = [];
        source.GetProperties("behaviors.0", rows);

        // No class yet: its own rows only, the class picked as an entity behaviour.
        Assert.Equal(3, rows.Count);
        Assert.Equal(PropertyKind.String, rows[0].Kind);
        Assert.Equal(BehaviorClassEditor.HintOf(BehaviorKind.Entity), rows[0].Hint);

        // Picked: the class by its name, and its properties after the behaviour's own rows.
        source.CommitEdit("behaviors.0.class",
            new PropertyWrite(new Variant("Tests.InspectedGuard")));
        Assert.Equal("Tests.InspectedGuard", Component().Behaviors![0].BehaviorClass);
        Assert.Equal("Tests.InspectedGuard", source.GetValue("behaviors.0.class", 0).AsString);
        List<Diligent.GUI.PropertyInfo> picked = [];
        source.GetProperties("behaviors.0", picked);
        Assert.Equal("Top Speed", picked[3].DisplayName);

        source.CommitEdit("behaviors.0.enabled", new PropertyWrite(new Variant(false)));
        Assert.False(Component().Behaviors![0].Enabled);
        source.CommitEdit("behaviors.0.interval", new PropertyWrite(new Variant(0.5)));
        Assert.Equal(0.5f, Component().Behaviors![0].UpdateInterval);

        // The interval alone.
        page.Commands.Undo();
        Assert.Equal(0.0f, Component().Behaviors![0].UpdateInterval);
        Assert.False(Component().Behaviors![0].Enabled);
        Assert.True(source.Revert("behaviors.0.enabled"));
        Assert.True(Component().Behaviors![0].Enabled);

        // The revert, then the edit.
        page.Commands.Undo();
        page.Commands.Undo();
        Assert.True(Component().Behaviors![0].Enabled);

        // The class, then the insert.
        page.Commands.Undo();
        Assert.Empty(Component().Behaviors![0].BehaviorClass);
        page.Commands.Undo();
        Assert.Empty(Component().Behaviors!);
        page.OnClose();
    }

    [Fact]
    public void InspectorTheSceneSelectedShowsItsSettingsABlockASectionAnEditLandsInTheScenesBlockOneUndoStep()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_scene_settings");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneInspectorView inspector = page.Inspector!;
        Shown shown = new Shown(page);

        // The scene's row.
        shown.Click(page.Hierarchy!.Tree!, 0);
        Assert.True(page.Hierarchy.SceneSelected);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Scene", inspector.Kind);
        Assert.Equal("Level", FindId<TextField>(page.Content, "inspector-name")!.Text);

        // No components to add.
        Assert.False(FindId<Node>(page.Content, "inspector-add")!.Displayed);

        SceneSettingsSource? environment = inspector.SettingsOf("Environment");
        Assert.NotNull(environment);

        SceneSystem? system = page.EditContext.FindSystemBySettingsType(typeof(EnvironmentSettings));
        Assert.NotNull(system);
        float Turbidity() =>
            ((EnvironmentSettings)page.EditContext.SettingsEditTarget(typeof(EnvironmentSettings),
                Guid.Empty)!).Turbidity;

        float before = Turbidity();
        environment.BeginEdit("Turbidity");
        environment.CommitEdit("Turbidity", new PropertyWrite(new Variant(7.5)));
        Assert.Equal(7.5f, Turbidity());
        page.Commands.Undo();
        Assert.Equal(before, Turbidity());
        page.Commands.Redo();
        Assert.Equal(7.5f, Turbidity());

        // A block that can use a profile offers to make one while it uses its own values.
        if (system.SettingsProfileType != null)
        {
            Assert.True(inspector.ShowsProfileAction("Environment", "Make Profile"));
            Assert.False(inspector.ShowsProfileAction("Environment", "Open Profile"));
        }

        // An entity selected again: its inspector, not the scene's.
        page.EditContext.EntitySelection.Set(bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Entity", inspector.Kind);
        shown.Detach();
        page.OnClose();
    }

    [Fact]
    public void InspectorThePhysicsBlocksCollisionGroupsDefaultFirstANewGroupCollidesWithAllAPairBothWaysOnlyTheLastRemoved()
    {
        PhysicsAsLoaded.Enable();
        // The groups block is an extra; run alone, nothing else registered it.
        BuiltinInspectorExtras.Register();

        // Physics' notes and collision groups, as the editor adds them.
        PhysicsSceneEditor.Register();

        using Bed bed = new Bed("scratch_scene_page_collision_groups");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneInspectorView inspector = page.Inspector!;
        Shown shown = new Shown(page);

        // The scene's row.
        shown.Click(page.Hierarchy!.Tree!, 0);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        IPropertySource? groups = inspector.ExtraSource("Physics", 0);
        Assert.NotNull(groups);
        Assert.NotEqual(string.Empty, inspector.PathOf("Physics", "groups"));

        PhysicsSceneSettings Settings() =>
            (PhysicsSceneSettings)page.EditContext
                .FindSystemBySettingsType(typeof(PhysicsSceneSettings))!.Settings!;
        long IntOf(string path) => groups.GetValue(path, 0).AsInt;

        // None stored: one, Default.
        Assert.Equal(1, IntOf("groups"));
        Assert.Equal("Default", groups.GetValue("groups.0.name", 0).AsString);

        ListEdit add = new ListEdit
        {
            Kind = ListEdit.ListOp.Insert,

            // At the end whatever the place.
            Index = 0,
        };

        Assert.True(groups.EditList("groups", add));
        Assert.Equal(2, Settings().GroupNames.Count);
        Assert.Equal("Default", Settings().GroupNames[0]);
        Assert.Equal("Group 1", Settings().GroupNames[1]);
        Assert.Equal(3, IntOf("groups.1.collides"));

        List<Diligent.GUI.PropertyInfo> rows = [];
        groups.GetProperties("groups.1", rows);
        Assert.Equal("name", Assert.Single(rows).Name);

        rows.Clear();
        groups.GetProperties(string.Empty, rows);
        Assert.Equal(2, rows.Count);
        Assert.Equal("CollisionMatrix", rows[1].Hint);
        Assert.Equal(2, IntOf("matrix"));

        // The grid: a row and a column a group, a box at each pair; a click is the pair's write.
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        string matrixPath = inspector.PathOf("Physics", "matrix");
        Assert.NotEqual(string.Empty, matrixPath);

        int matrixRow = inspector.Grid!.FindRow(matrixPath);
        Assert.True(matrixRow >= 0);

        // Under the fold.
        inspector.Grid.ScrollToItem(matrixRow);
        shown.Root.UpdateLayout();

        CollisionMatrixEditor? matrix =
            inspector.Grid.FindEditor(matrixPath) as CollisionMatrixEditor;
        Assert.NotNull(matrix);
        Assert.Equal(2, matrix.Count);

        // Its grid row is as tall as the headers and a line per group, so the last line's boxes
        // lie in the row, not over the rows below it.
        Assert.NotNull(matrix.Parent);
        Rect rowBounds = matrix.Parent.ScreenBounds;
        Assert.True(rowBounds.Height >= (3.0f * CollisionMatrixEditor.Cell));
        Assert.NotNull(matrix.BoxAt(1, 1));

        Rect lastBox = matrix.BoxAt(1, 1)!.ScreenBounds;
        Assert.True((lastBox.Y + lastBox.Height) <= (rowBounds.Y + rowBounds.Height + 0.5f));
        Assert.NotNull(matrix.BoxAt(1, 0));
        Assert.Null(matrix.BoxAt(0, 1));
        Assert.True(matrix.BoxAt(1, 0)!.Checked);

        // Off: both ways.
        Assert.True(matrix.BoxAt(1, 0)!.HandleActivate());
        Assert.Equal(0u, Settings().GroupCollides[1] & 1u);
        Assert.Equal(0u, Settings().GroupCollides[0] & 2u);
        page.Commands.Undo();
        Assert.NotEqual(0u, Settings().GroupCollides[1] & 1u);

        // Group 1 no longer collides with Default: both rows say so.
        groups.CommitEdit("groups.1.collides", new PropertyWrite(new Variant((long)2), 1));
        Assert.Equal(0u, Settings().GroupCollides[1] & 1u);
        Assert.Equal(0u, Settings().GroupCollides[0] & 2u);
        Assert.Equal(1, IntOf("groups.0.collides"));

        groups.CommitEdit("groups.1.name", new PropertyWrite(new Variant("Players")));
        Assert.Equal("Players", Settings().GroupNames[1]);

        // The rename alone.
        page.Commands.Undo();
        Assert.Equal("Group 1", Settings().GroupNames[1]);
        Assert.Equal(0u, Settings().GroupCollides[0] & 2u);

        // Only the last: the others keep their bodies' indices.
        ListEdit remove = new ListEdit
        {
            Kind = ListEdit.ListOp.Remove,
            Index = 0,
        };

        Assert.False(groups.EditList("groups", remove));
        remove.Index = 1;
        Assert.True(groups.EditList("groups", remove));
        Assert.Equal(1, IntOf("groups"));

        // With one group fewer, the row is a line shorter.
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        inspector.Grid.ScrollToItem(inspector.Grid.FindRow(matrixPath));
        shown.Root.UpdateLayout();

        CollisionMatrixEditor? shorter =
            inspector.Grid.FindEditor(matrixPath) as CollisionMatrixEditor;
        Assert.NotNull(shorter);
        Assert.Equal(1, shorter.Count);
        Assert.True(shorter.Parent!.ScreenBounds.Height
            < (rowBounds.Height - (CollisionMatrixEditor.Cell * 0.5f)));

        // Default stays.
        remove.Index = 0;
        Assert.False(groups.EditList("groups", remove));

        // The remove.
        page.Commands.Undo();
        Assert.Equal(2, IntOf("groups"));

        // The physics world's cap: the list says its most, and an add past it is refused.
        rows.Clear();
        groups.GetProperties(string.Empty, rows);
        Assert.Equal((uint)Diligent.Physics.PhysicsWorldSettings.CollisionGroupCount,
            rows[0].MaxCount);
        while (IntOf("groups") < Diligent.Physics.PhysicsWorldSettings.CollisionGroupCount)
        {
            Assert.True(groups.EditList("groups", add));
        }

        Assert.False(groups.EditList("groups", add));
        Assert.Equal(Diligent.Physics.PhysicsWorldSettings.CollisionGroupCount, IntOf("groups"));
        shown.Detach();
        page.OnClose();
    }

    [Fact]
    public void LevelBehaviorTheLevelClasssPropertiesAsRowsAnEditAnOverrideOnTheScenesBlockOneUndoStepARevertDropsIt()
    {
        using Bed bed = new Bed("scratch_scene_page_level_behavior");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneEditContext edit = page.EditContext;
        SceneBehaviorSettings Settings() =>
            (SceneBehaviorSettings)edit
                .FindSystemBySettingsType(typeof(SceneBehaviorSettings))!.Settings!;

        bed.Context.Behaviors = InspectedBehaviors.Catalog();
        LevelScriptSource source = new LevelScriptSource(edit, bed.Context);
        List<Diligent.GUI.PropertyInfo> none = [];
        source.GetProperties(string.Empty, none);

        // No Level class: its class row alone, picked as a scene behaviour.
        Diligent.GUI.PropertyInfo picker = Assert.Single(none);
        Assert.Equal(PropertyKind.String, picker.Kind);
        Assert.Equal(BehaviorClassEditor.HintOf(BehaviorKind.Scene), picker.Hint);
        Assert.Empty(source.GetValue("class", 0).AsString);

        // Picked: one undo step, and its properties follow.
        string speed = $"p{BehaviorPropertyNames.HashOf("speed")}";
        string spawn = $"p{BehaviorPropertyNames.HashOf("spawn")}";
        ulong speedHash = BehaviorPropertyNames.HashOf("speed");
        ulong spawnHash = BehaviorPropertyNames.HashOf("spawn");
        PropertyWrite level = new PropertyWrite(new Variant("Tests.InspectedLevel"));
        source.CommitEdit("class", level);
        Assert.Equal("Tests.InspectedLevel", Settings().BehaviorClass);
        page.Commands.Undo();
        Assert.Empty(Settings().BehaviorClass);
        source.CommitEdit("class", level);
        Assert.Equal("Tests.InspectedLevel", source.GetValue("class", 0).AsString);

        List<Diligent.GUI.PropertyInfo> rows = [];
        source.GetProperties(string.Empty, rows);
        Assert.Equal(3, rows.Count);
        Assert.Equal("Speed", rows[1].DisplayName);
        Assert.Equal(PropertyKind.Float, rows[1].Kind);
        Assert.Equal(PropertyKind.Group, rows[2].Kind);

        List<Diligent.GUI.PropertyInfo> parts = [];
        source.GetProperties(rows[2].Name, parts);
        Assert.Equal(3, parts.Count);
        Assert.Equal(2.0, source.GetValue(speed, 0).AsFloat);

        source.CommitEdit(speed, new PropertyWrite(new Variant(5.0)));
        Assert.NotNull(Settings().FindOverride(speedHash));
        Assert.Equal(5.0, source.GetValue(speed, 0).AsFloat);

        source.CommitEdit($"{spawn}.y", new PropertyWrite(new Variant(3.0)));
        Assert.NotNull(Settings().FindOverride(spawnHash));
        Assert.Equal(3.0f, Settings().FindOverride(spawnHash)!.Value.AsFloat3().Y);

        // The part alone.
        page.Commands.Undo();
        Assert.Null(Settings().FindOverride(spawnHash));
        Assert.NotNull(Settings().FindOverride(speedHash));
        Assert.True(source.Revert(speed));
        Assert.Null(Settings().FindOverride(speedHash));
        Assert.Equal(2.0, source.GetValue(speed, 0).AsFloat);

        // The revert.
        page.Commands.Undo();
        Assert.NotNull(Settings().FindOverride(speedHash));

        // The game rebuilt without the class: its properties go, the class and the override kept;
        // registered again, they are back.
        BehaviorRegistry registry = bed.Context.Behaviors.Registry;
        registry.Clear();
        source.Refresh();
        List<Diligent.GUI.PropertyInfo> gone = [];
        source.GetProperties(string.Empty, gone);
        _ = Assert.Single(gone);
        Assert.Equal("Tests.InspectedLevel", source.GetValue("class", 0).AsString);
        Assert.NotNull(Settings().FindOverride(speedHash));
        registry.Register<InspectedLevel>("Tests.InspectedLevel");
        source.Refresh();
        List<Diligent.GUI.PropertyInfo> back = [];
        source.GetProperties(string.Empty, back);
        Assert.Equal(3, back.Count);
        Assert.Equal(5.0, source.GetValue(speed, 0).AsFloat);

        // The test's class goes before the scene.
        Settings().BehaviorClass = string.Empty;
        page.OnClose();
    }

    /// A behaviour's property shows as its field's attributes say, like a component's field, and
    /// one that shows only for another's value comes and goes with it.
    [Fact]
    public void BehaviorsAPropertyShowsAsItsFieldsAttributesSayAndAConditionalOneComesAndGoes()
    {
        using Bed bed = new Bed("scratch_scene_page_behavior_display");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneEditContext edit = page.EditContext;
        edit.AddComponent(bed.Crate, typeof(BehaviorComponent));
        BehaviorComponentManager manager = page.LiveScene!.GetSystem<BehaviorComponentManager>()!;
        bed.Context.Behaviors = InspectedBehaviors.Catalog();
        List<AttachedBehavior> Attached() =>
            manager.Get(page.LiveScene.FindEntity(bed.Crate)).Behaviors!;
        AttachedBehavior guard = new AttachedBehavior { BehaviorClass = "Tests.InspectedGuard" };
        Attached().Add(guard);

        BehaviorsSource source = new BehaviorsSource(edit, bed.Context, [bed.Crate]);
        List<Diligent.GUI.PropertyInfo> Rows()
        {
            List<Diligent.GUI.PropertyInfo> rows = [];
            source.GetProperties("behaviors.0", rows);

            // After its class, whether it is enabled and its interval.
            return rows[3..];
        }

        List<Diligent.GUI.PropertyInfo> rows = Rows();
        Assert.Equal(
            ["Top Speed", "Mode", "Arm Length", "Kills", "Plane", "Next"],
            rows.ConvertAll(r => r.DisplayName));
        Assert.Equal("slider", rows[0].Hint);
        Assert.Equal((1.0, 9.0, 0.5), (rows[0].Min, rows[0].Max, rows[0].Step));
        Assert.Equal("The topSpeed", rows[0].Description);
        Assert.Equal(PropertyKind.Enum, rows[1].Kind);
        Assert.Equal("Hunts Player", rows[1].Choices[1].Name);
        Assert.Equal(5, rows[1].Choices[1].Value);
        Assert.False(rows[2].Visible);
        Assert.True(rows[3].ReadOnly);
        Assert.Equal(PropertyKind.Group, rows[4].Kind);
        Assert.Equal(typeof(Diligent.Scenes.Resource.PrefabResource), rows[5].ReferenceType);

        // A Float4 that is no colour: four parts, each its own.
        List<Diligent.GUI.PropertyInfo> parts = [];
        source.GetProperties($"behaviors.0.{rows[4].Name}", parts);
        Assert.Equal(["x", "y", "z", "w"], parts.ConvertAll(r => r.Name));
        Assert.Equal(4.0, source.GetValue($"behaviors.0.{rows[4].Name}.w", 0).AsFloat);

        // The mode it shows for: the row comes, and the undo takes it away again.
        ulong mode = BehaviorPropertyNames.HashOf("mode");
        guard.SetOverride(mode, BehaviorValue.FromInt(5));
        RowNotices notices = new RowNotices();
        source.Client = notices;
        source.Refresh();
        Assert.Equal(1, notices.Properties);
        Assert.True(Rows()[2].Visible);
        guard.RemoveOverride(mode);
        source.Refresh();
        Assert.Equal(2, notices.Properties);
        Assert.False(Rows()[2].Visible);

        guard.BehaviorClass = string.Empty;
        page.OnClose();
    }

    /// Counts what a source tells its grid of its rows.
    private sealed class RowNotices : IPropertySourceClient
    {
        public int Properties { get; private set; }

        public void OnPropertiesChanged() => Properties++;

        public void OnValuesChanged()
        {
        }
    }

    [Fact]
    public void SceneBarTheEditingControlsAreThePagesActionsSelectTheSpacesIconSnapAndItsIncrements()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_bar");
        SceneEditorPage page = bed.Open(bed.Level);
        Shown shown = new Shown(page);
        SceneBar? bar = page.Bar;
        Assert.NotNull(bar);

        // Save, undo, redo, discard, four transform, space, snap, vertex snap, Simulate's three,
        // frame, the animation and sequence panels.
        Assert.Equal(17, bar.Bound);

        GizmoController? gizmos = page.Gizmos;
        Assert.NotNull(gizmos);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        ButtonBase? select = FindId<ButtonBase>(page.Content, "scene-select");
        ButtonBase? move = FindId<ButtonBase>(page.Content, "scene-move");
        Assert.NotNull(select);
        Assert.NotNull(move);
        Assert.True(move.Checked);
        Assert.False(select.Checked);
        Assert.Equal("Select (Q)", select.TooltipText);

        shown.Click(select);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.False(gizmos.HandlesShown);
        Assert.True(select.Checked);
        Assert.False(move.Checked);

        shown.Click(move);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(gizmos.HandlesShown);
        Assert.Equal(GizmoMode.Translate, gizmos.Mode);

        // The space's icon is the space it is in.
        ButtonBase? space = FindId<ButtonBase>(page.Content, "scene-space");
        Assert.NotNull(space);
        Assert.Equal("Editor/Icons/world.svg", space.Icon);
        shown.Click(space);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal(GizmoSpace.Local, gizmos.Space);
        Assert.Equal("Editor/Icons/local.svg", space.Icon);

        // Snap, and its increments: a fixed step, then the grid's cell where the camera is.
        ToolMenuButton? snap = FindId<ToolMenuButton>(page.Content, "scene-snap");
        Assert.NotNull(snap);
        Assert.False(gizmos.SnapMode);
        Assert.True(bed.Context.Actions.Execute(SceneActionIds.GizmoSnap, page).IsOk);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(gizmos.SnapMode);
        Assert.True(snap.Checked);

        bar.PickIncrement(SceneBar.SnapKind.Rotate, 2);
        Assert.Equal(45.0f, gizmos.Gizmo.RotateSnapDegrees);
        bar.PickIncrement(SceneBar.SnapKind.Move, 1);
        Assert.Equal(0.25f, gizmos.Gizmo.TranslateSnap);
        Assert.False(gizmos.MoveSnapsToGrid);

        // The grid's cell.
        bar.PickIncrement(SceneBar.SnapKind.Move, 5);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(gizmos.MoveSnapsToGrid);
        Assert.True(gizmos.Gizmo.TranslateSnap > 0.0f);
        shown.Detach();
        page.OnClose();
    }

    /// The Shading chip's Quality Level draws the viewport at one of the project's levels, listed
    /// as the menu opens: the editor's own, checked, then the project's levels by name; a level the
    /// project stops listing is no longer drawn at, nor offered.
    [Fact]
    public void SceneHudTheShadingChipsQualityLevelDrawsTheViewportAtOneOfTheProjectsLevels()
    {
        PhysicsAsLoaded.Enable();
        // A level in a database of its own, read through the resources as the editor's are.
        string root = CorePath.Join(FileSystem.CurrentDirectory, "scratch_scene_page_quality_db");
        _ = FileSystem.RemoveDirectoryRecursive(root);
        Assert.True(FileSystem.CreateDirectory(root));
        try
        {
            Diligent.Core.Serialization.SerializableRegistry serializables =
                new Diligent.Core.Serialization.SerializableRegistry();
            RenderProfileResources.RegisterAll(serializables);

            NativeFileSystem mount = new NativeFileSystem(root);
            ContentDatabase database = new ContentDatabase(mount,
                (stream, mode) => new Diligent.Core.Serialization.BinarySerializerContext(stream, mode), "asset",
                serializables);

            RenderQualitySource low = new RenderQualitySource();
            low.Values.Label = "Low";
            low.Values.MsaaSamples = 1;
            low.Values.AmbientOcclusion = QualityTier.Off;

            Instance? lowInstance = database.RootGroup.CreateInstance("low",
                "Diligent.Engine.Render.RenderQualitySource");
            Assert.NotNull(lowInstance);
            Assert.True(lowInstance.WriteObject(low).IsOk);
            Guid lowId = lowInstance.Id;

            using Diligent.Resource.ResourceManager manager =
                new Diligent.Resource.ResourceManager(database);
            manager.AddFactory(new RenderQualityFactory());

            using Bed bed = new Bed("scratch_scene_page_quality");
            bed.Context.Resources = manager;
            try
            {
                bed.Project.Settings.QualityLevelIds.Add(lowId);
                SceneEditorPage page = bed.Open(bed.Level);
                SceneHud? hud = page.Hud;
                Assert.NotNull(hud);

                Menu? levels = hud.QualityMenu;
                Assert.NotNull(levels);

                // The editor's own level, checked, then the project's levels by name.
                hud.ListQualityLevels();
                Assert.Equal(3, levels.RowCount);
                Assert.Equal(2, levels.ItemCount);
                MenuItem? Row(int i) => levels.GetChildAt(i) as MenuItem;
                Assert.NotNull(Row(0));
                Assert.NotNull(Row(2));
                Assert.Equal("Editor's Own", Row(0)!.Text);
                Assert.True(Row(0)!.Checked);

                // Its asset is not in the project's sources.
                Assert.Equal(lowId.ToString("D"), Row(2)!.Text);
                Assert.Null(page.PreviewedQuality);

                // Picking a level draws the viewport at it; the next listing checks it.
                Assert.True(Row(2)!.HandleActivate());
                RenderQualitySettings? previewed = page.PreviewedQuality;
                Assert.NotNull(previewed);
                Assert.Equal("Low", previewed.Label);
                Assert.Equal(QualityTier.Off, previewed.AmbientOcclusion);
                hud.ListQualityLevels();
                Assert.False(Row(0)!.Checked);
                Assert.True(Row(2)!.Checked);

                // A level the project stops listing is no longer drawn at, nor offered.
                bed.Project.Settings.QualityLevelIds.Clear();
                Assert.Null(page.PreviewedQuality);
                hud.ListQualityLevels();
                Assert.Equal(1, levels.RowCount);
                Assert.True(Row(0)!.Checked, "the level the viewport is drawn at");

                // The editor's own again.
                bed.Project.Settings.QualityLevelIds.Add(lowId);
                hud.SetQualityLevel(Guid.Empty);
                Assert.Null(page.PreviewedQuality);
                page.OnClose();
            }
            finally
            {
                bed.Context.Resources = null;
            }
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(root);
        }
    }

    [Fact]
    public void SceneHudTheChipsSayWhatIsOnAndChangeItTheStatsTheViewGizmoTheZoomReadoutAndTheToolsStatus()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_hud");
        SceneEditorPage page = bed.Open(bed.Level);
        Shown shown = new Shown(page);
        SceneHud? hud = page.Hud;
        Assert.NotNull(hud);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        EditorCamera camera = page.ViewportCamera!;

        // Projection: the chip names it, an axis view by its name, in the accent off perspective.
        Assert.Equal("Perspective", hud.ChipText("chip-projection"));
        Assert.False(hud.ChipOn("chip-projection"));
        hud.SetProjection(SceneHud.Projection.Orthographic);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(camera.Orthographic);
        Assert.Equal("Orthographic", hud.ChipText("chip-projection"));
        Assert.True(hud.ChipOn("chip-projection"));
        hud.LookAlong(new Float3(0, 1, 0));
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Top", hud.ChipText("chip-projection"));

        // Shading: Unlit is the albedo term; a texture names itself; Lit is the default, not
        // marked.
        Assert.Equal("Lit", hud.ChipText("chip-shading"));
        hud.SetShading(Diligent.Render.ViewDebugSemantic.Albedo);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Unlit", hud.ChipText("chip-shading"));
        Assert.True(hud.ChipOn("chip-shading"));
        hud.ShowTexture("ssgi.filtered");
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("ssgi.filtered", hud.ChipText("chip-shading"));
        hud.SetShading(Diligent.Render.ViewDebugSemantic.Off);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Lit", hud.ChipText("chip-shading"));
        Assert.False(hud.ChipOn("chip-shading"));

        // The menus are built, their checks following the state.
        Assert.NotNull(hud.ChipMenu("chip-overlays"));
        Assert.False(hud.StatsShown);
        page.Overlays.Settings.ShowFps = true;
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(hud.StatsShown);

        // The view gizmo's centre switches the projection; a knob looks along its axis.
        ViewGizmoView? gizmo = hud.Gizmo;
        Assert.NotNull(gizmo);
        shown.Root.UpdateLayout();
        hud.SetProjection(SceneHud.Projection.Perspective);
        camera.Yaw = 0.3f;
        camera.Pitch = -0.3f;
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        shown.Root.UpdateLayout();
        Assert.True(gizmo.PressAt(gizmo.Layout.Center));
        Assert.True(camera.Orthographic);

        ViewGizmoLayout layout = gizmo.Layout;
        int plusX = -1;
        for (int i = 0; i < 6; i++)
        {
            if (layout.Poles[i].Positive && (layout.Poles[i].Axis.X > 0.5f))
            {
                plusX = i;
            }
        }

        Assert.True(plusX >= 0);
        Assert.True(gizmo.PressAt(layout.Poles[plusX].Screen));

        // Looking down -X, from +X.
        Assert.True(Dot(camera.Forward, new Float3(-1, 0, 0)) > 0.999f);

        // The zoom readout shows after a wheel zoom, then fades.
        Assert.False(hud.ZoomShown);
        hud.Zoomed();
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(hud.ZoomShown);
        for (int i = 0; i < 4; i++)
        {
            page.OnUpdate(bed.Host, 1.0f);
        }

        Assert.False(hud.ZoomShown);

        // The select tool's status in parts: its mode, space, snap and what is selected.
        page.EditContext.EntitySelection.Set(bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Move | World | Crate", hud.StatusText());
        page.Gizmos!.SnapMode = true;
        page.Gizmos.Gizmo.TranslateSnap = 0.5f;
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Move | World | Snap 0.5 m | Crate", hud.StatusText());
        page.Gizmos.SetHandlesShown(false);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal("Select | Crate", hud.StatusText());
        shown.Detach();
        page.OnClose();
    }

    [Fact]
    public void SceneToolsEachToolAnActionAndOnTheBarByCategoryItsPanelUnderTheChipsMovedKeptPutBack()
    {
        PhysicsAsLoaded.Enable();
        ViewportToolProviderRegistry.Register(s_brushes);
        ViewportToolPanelRegistry.Global.Register(s_sculptPanel);

        using Bed bed = new Bed("scratch_scene_page_tools");
        SceneEditorPage page = bed.Open(bed.Level);
        Shown shown = new Shown(page);
        SceneTools? tools = page.ToolsView;
        Assert.NotNull(tools);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        // The actions: Paint disabled, saying why.
        EditorActionRegistry actions = bed.Context.Actions;
        string sculpt = SceneTools.ActionOf("test.sculpt");
        string paint = SceneTools.ActionOf("test.paint");
        Assert.NotNull(actions.Find(sculpt));
        Assert.Equal("Scene/Tools/Brushes/Sculpt", actions.Find(sculpt)!.MenuPath);
        Assert.True(actions.IsEnabled(sculpt, page));
        Assert.False(actions.IsEnabled(paint, page));
        System.Text.StringBuilder why = new System.Text.StringBuilder();
        actions.DisabledReason(paint, page, why);
        Assert.Equal("Paint needs something to paint.", why.ToString());

        // On the bar: the category one menu, its items as the actions are.
        ToolMenuButton? category = tools.CategoryButton("Brushes");
        Assert.NotNull(category);
        Assert.Equal("Editor/Icons/cube.svg", category.Icon);
        Assert.False(category.Checked);

        // Sculpt on: the category lit, its panel under the chips in the tool's chrome.
        Assert.True(actions.Execute(sculpt, page).IsOk);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(category.Checked);
        Assert.True(actions.IsChecked(sculpt, page));
        Assert.NotNull(tools.Panel);
        Assert.Equal("Sculpt", tools.PanelTitle);
        Assert.False(tools.Place.HasValue);

        // Under the chips until moved; dragged by its head anywhere in the view, kept inside it.
        // The panel came after the sheet was applied.
        shown.Restyle();
        shown.Root.UpdateLayout();
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        shown.Root.UpdateLayout();

        Rect chips = FindId<Node>(page.Content, "hud-top-start")!.ScreenBounds;
        Rect viewport = FindId<Node>(page.Content, "scene-viewport")!.ScreenBounds;
        Float2 under = new Float2(tools.Panel!.ScreenBounds.X - viewport.X,
            tools.Panel.ScreenBounds.Y - viewport.Y);

        // Under the chips.
        Assert.True(Abs(tools.Panel.ScreenBounds.Y - (chips.Y + chips.Height)) < 0.5f);

        ToolPanelHead head = tools.Head;
        Rect bounds = head.ScreenBounds;
        Float2 grab = new Float2(bounds.X + 10.0f, bounds.Y + (bounds.Height * 0.5f));
        EventDispatcher d = shown.Root.EventDispatcher;
        _ = d.InjectMouseMove(grab);
        _ = d.InjectMouseDown(grab, Diligent.GUI.MouseButton.Left);
        _ = d.InjectMouseMove(grab + new Float2(120.0f, 80.0f));
        _ = d.InjectMouseUp(grab + new Float2(120.0f, 80.0f), Diligent.GUI.MouseButton.Left);
        Assert.True(tools.Place.HasValue);

        Float2 place = tools.Place!.Value;
        Assert.True(Abs(place.X - (under.X + 120.0f)) < 0.5f);
        Assert.True(Abs(place.Y - (under.Y + 80.0f)) < 0.5f);

        // Far outside: kept inside the view.
        _ = d.InjectMouseDown(grab + new Float2(120.0f, 80.0f), Diligent.GUI.MouseButton.Left);
        _ = d.InjectMouseMove(grab + new Float2(-5000.0f, 9000.0f));
        _ = d.InjectMouseUp(grab + new Float2(-5000.0f, 9000.0f), Diligent.GUI.MouseButton.Left);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        shown.Root.UpdateLayout();
        Assert.True(tools.Place.HasValue);
        Assert.True(Abs(tools.Place!.Value.X) < 0.5f);

        Float2 pane = FindId<Node>(page.Content, "scene-viewport")!.Size;
        Assert.True(tools.Place!.Value.Y <= ((pane.Y - tools.Panel!.Size.Y) + 0.5f));

        // Folded to its head, and back.
        tools.SetFolded(true);
        Assert.True(tools.Folded);
        tools.SetFolded(false);

        // Put back under the chips: no place.
        tools.SetPlace(null);
        Assert.False(tools.Place.HasValue);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        shown.Root.UpdateLayout();
        Assert.True(Abs(tools.Panel!.ScreenBounds.X - viewport.X - under.X) < 0.5f);

        // Sculpt again: back to Select, no panel. Paint refused while unavailable, then taken.
        Assert.True(actions.Execute(sculpt, page).IsOk);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Null(tools.Panel);
        Assert.False(category.Checked);

        s_paintAvailable = true;
        Assert.True(actions.Execute(paint, page).IsOk);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(actions.IsChecked(paint, page));

        // Paint has no panel.
        Assert.Null(tools.Panel);
        s_paintAvailable = false;
        shown.Detach();
        page.OnClose();
    }

    /// Whether the Paint brush below has anything to paint; a case sets it.
    private static bool s_paintAvailable;

    private static readonly FakeBrushes s_brushes = new FakeBrushes();

    private static readonly FakeSculptPanel s_sculptPanel = new FakeSculptPanel();

    /// Two brushes of one category, one with a panel; the second available only when told.
    private sealed class FakeBrush : IViewportTool
    {
        private readonly bool m_always;

        internal FakeBrush(string id, string name, bool always)
        {
            Id = id;
            DisplayName = name;
            m_always = always;
        }

        public string Id { get; }

        public string DisplayName { get; }

        public string Category => "Brushes";

        public string Icon => "Editor/Icons/cube.svg";

        public bool IsAvailable => m_always || s_paintAvailable;

        public string UnavailableReason => "Paint needs something to paint.";

        public string StatusText => string.Empty;

        public void OnActivate()
        {
        }

        public void OnDeactivate()
        {
        }

        public bool Update(in ViewportToolInput input) => false;

        public void Draw(Diligent.Render.DebugDraw drawList)
        {
        }
    }

    private sealed class FakeBrushes : IViewportToolProvider
    {
        public void CreateTools(ViewportToolManager manager,
            in ViewportToolHostContext context)
        {
            manager.Add(new FakeBrush("test.sculpt", "Sculpt", true));
            manager.Add(new FakeBrush("test.paint", "Paint", false));
        }
    }

    private sealed class FakeSculptPanel : IViewportToolPanelProvider
    {
        public string ToolId => "test.sculpt";

        public Node CreatePanel(IViewportTool tool, in ViewportToolHostContext context)
        {
            Panel body = new Panel();
            body.AddChild(new Label { Text = "Radius" });
            return body;
        }
    }

    [Fact]
    public void InspectorAReferenceSetInTheGridBindsAtOnceItsUndoLetsItGo()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_reference");
        using Diligent.Resource.ResourceManager resources =
            new Diligent.Resource.ResourceManager(bed.Project.SourceDb);
        resources.AddFactory(new AnyMesh());
        bed.Context.Resources = resources;
        try
        {
            Instance? rock = bed.Project.SourceDb.RootGroup.CreateInstance("Rock",
                typeof(SceneDocument).FullName!);
            Assert.NotNull(rock);

            SceneEditorPage page = bed.Open(bed.Level);
            SceneInspectorView inspector = page.Inspector!;
            page.EditContext.AddComponent(bed.Crate, typeof(MeshComponent));
            page.EditContext.EntitySelection.Set(bed.Crate);
            page.OnUpdate(bed.Host, 1.0f / 60.0f);

            MeshComponentManager? meshes = page.LiveScene!.GetSystem<MeshComponentManager>();
            Assert.NotNull(meshes);
            ref readonly MeshComponent Mesh() =>
                ref meshes.Get(page.LiveScene.FindEntity(bed.Crate));
            Assert.Null(Mesh().Mesh.Get);

            string path = inspector.PathOf("Mesh", "Mesh");
            Assert.NotEqual(string.Empty, path);
            inspector.Sections.BeginEdit(path);
            inspector.Sections.CommitEdit(path, new PropertyWrite(new Variant(rock.Id.ToString())));
            Assert.Equal(rock.Id, Mesh().Mesh.Id);

            // Bound now: it draws without a reopen.
            Assert.NotNull(Mesh().Mesh.Get);
            page.Commands.Undo();
            Assert.Equal(Guid.Empty, Mesh().Mesh.Id);

            // And let go on undo.
            Assert.Null(Mesh().Mesh.Get);
            page.OnClose();
        }
        finally
        {
            bed.Context.Resources = null;
        }
    }

    [Fact]
    public void InspectorAddComponentsPickerListsEachComponentByItsDisplayNameUnderItsCategoryTheCategoriesTogether()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_add_picker");
        SceneEditorPage page = bed.Open(bed.Level);
        page.EditContext.EntitySelection.Set(bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        page.Inspector!.OpenAddComponent();

        Assert.NotNull(bed.Picked);
        Assert.NotEmpty(bed.Picked.Items);

        PickerItem? light = null;
        foreach (PickerItem item in bed.Picked.Items)
        {
            if (item.Key == "LightComponent")
            {
                light = item;
            }
        }

        Assert.NotNull(light);

        // Its display name, not its type's name; its category; its description for the foot while
        // lit; and nothing on its row, where a sentence overran the name.
        Assert.Equal("Light", light.Name);
        Assert.Equal("Rendering", light.Section);
        Assert.NotEqual(string.Empty, light.Description);
        Assert.Equal(string.Empty, light.Detail);

        // Each category's rows together, so a section shows once.
        List<PickerItem> items = bed.Picked.Items;
        for (int i = 2; i < items.Count; i++)
        {
            if (items[i].Section == items[i - 1].Section)
            {
                continue;
            }

            for (int j = 0; (j + 1) < i; j++)
            {
                Assert.NotEqual(items[j].Section, items[i].Section);
            }
        }

        page.OnClose();
    }

    [Fact]
    public void InspectorAValueTypedIntoTheGridStaysFramesOnNotPutBack()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_typed_value");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneInspectorView inspector = page.Inspector!;
        Shown shown = new Shown(page);
        page.EditContext.AddComponent(bed.Crate, typeof(LightComponent));
        page.EditContext.EntitySelection.Set(bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        shown.Restyle();
        shown.Root.UpdateLayout();

        PropertyGrid grid = inspector.Grid!;
        string path = inspector.PathOf("Light", "Intensity");
        int item = grid.FindRow(path);
        Assert.True(item >= 0);
        grid.ScrollToItem(item);
        shown.Root.UpdateLayout();

        ItemRow? row = grid.RowForItem(item);
        Assert.NotNull(row);
        NumberField? field = FirstOf<NumberField>(row);
        Assert.NotNull(field);

        // Typed: click into it, select all, type, Return; then frames go by.
        EventDispatcher d = shown.Root.EventDispatcher;
        Rect bounds = field.ScreenBounds;
        Float2 at = new Float2(bounds.X + (bounds.Width * 0.5f),
            bounds.Y + (bounds.Height * 0.5f));
        _ = d.InjectMouseMove(at);
        _ = d.InjectMouseDown(at, Diligent.GUI.MouseButton.Left);
        _ = d.InjectMouseUp(at, Diligent.GUI.MouseButton.Left);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        _ = d.InjectKeyDown((uint)Diligent.GUI.KeyCode.A, Events.KeyModCtrl);
        _ = d.InjectText("7.5");
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        _ = d.InjectKeyDown((uint)Diligent.GUI.KeyCode.Return);
        for (int i = 0; i < 5; i++)
        {
            page.OnUpdate(bed.Host, 1.0f / 60.0f);
            shown.Root.UpdateLayout();
        }

        Assert.Equal(7.5f, LightOf(page, bed.Crate).Intensity);
        shown.Detach();
        page.OnClose();
    }

    [Fact]
    public void CameraPreviewTheSelectedCamerasViewTitledWithItsNameAtItsAspectAPinKeepsItAStalePinClears()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_camera_preview");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneCameraPreview? preview = page.CameraPreview;
        Assert.NotNull(preview);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.False(preview.IsShown, "no camera selected");

        // A camera selected: shown, titled with it, at its aspect.
        Guid eye = page.EditContext.CreateEntity("Eye");
        page.EditContext.EntitySelection.Set(eye);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(page.Inspector!.AddComponent("CameraComponent"));
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(preview.IsShown);
        Assert.Equal(eye, preview.Target);
        Assert.Equal("Eye", preview.Title);
        Assert.Equal(SceneCameraPreview.PictureWidth, preview.PictureSize.X);
        Assert.Equal(109.0f, preview.PictureSize.Y);

        Diligent.Scenes.Scene scene = page.LiveScene!;
        CameraComponentManager? cameras = scene.GetSystem<CameraComponentManager>();
        Assert.NotNull(cameras);
        cameras.Edit(scene.FindEntity(eye)).Aspect = 1.0f;
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal(SceneCameraPreview.PictureWidth, preview.PictureSize.Y);

        // Another entity selected: hidden, unless the camera is pinned.
        page.EditContext.EntitySelection.Set(bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.False(preview.IsShown);
        page.EditContext.EntitySelection.Set(eye);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        preview.TogglePin();
        Assert.Equal(eye, preview.Pinned);
        page.EditContext.EntitySelection.Set(bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(preview.IsShown);
        Assert.Equal(eye, preview.Target);

        // Unpinned: the selection's again.
        preview.TogglePin();
        Assert.Equal(Guid.Empty, preview.Pinned);
        Assert.False(preview.IsShown);
        page.EditContext.EntitySelection.Set(eye);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        preview.TogglePin();

        // The pinned camera deleted: the pin clears and the preview goes.
        page.EditContext.DestroyEntity(eye);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.Equal(Guid.Empty, preview.Pinned);
        Assert.False(preview.IsShown);
        page.OnClose();
    }

    /// A scene page opened while a plugin's gizmo provider is registered draws its gizmos beside
    /// the built-in ones; one opened after it is removed does not.
    [Fact]
    public void AScenePageDrawsTheGizmosAPluginProvides()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_plugin_gizmos");
        GizmoRendererProviders.Register(AddPluginGizmo);
        SceneEditorPage page = bed.Open(bed.Level);
        GizmoRendererProviders.Unregister(AddPluginGizmo);
        Assert.NotNull(page.ComponentGizmos.Find(typeof(PluginGizmo)));
        Assert.NotNull(page.ComponentGizmos.Find(typeof(LightComponent)));
        page.OnClose();

        SceneEditorPage later = bed.Open(bed.Level);
        Assert.Null(later.ComponentGizmos.Find(typeof(PluginGizmo)));
        later.OnClose();
    }

    [Fact]
    public void SceneBarSimulatePauseAndStopAreThePagesActionsItsStateNamedBesideThemWhileItRuns()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_simulate_bar");
        SceneEditorPage page = bed.Open(bed.Level);
        Shown shown = new Shown(page);
        SceneBar? bar = page.Bar;
        Assert.NotNull(bar);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        ButtonBase? simulate = FindId<ButtonBase>(page.Content, "scene-simulate");
        ButtonBase? pause = FindId<ButtonBase>(page.Content, "scene-pause");
        ButtonBase? stop = FindId<ButtonBase>(page.Content, "scene-stop");
        Assert.NotNull(simulate);
        Assert.NotNull(pause);
        Assert.NotNull(stop);
        Assert.StartsWith("Simulate", simulate.TooltipText, StringComparison.Ordinal);
        Assert.True(simulate.Enabled);
        Assert.False(pause.Enabled);
        Assert.False(stop.Enabled);
        Assert.Equal(string.Empty, bar.State);

        // Stopped, the label says nothing and has no colour, but is never hidden: the toolbar sets
        // its items' visibility itself, and would show a hidden one again on its next layout.
        Label? state = FindId<Label>(page.Content, "scene-simulate-state");
        Assert.NotNull(state);
        Assert.True(state.Visible);
        Assert.False(state.HasClass("playing"));

        // The buttons are centred beside the state: it keeps its place and one width whatever it
        // says, so they never move as the scene starts, pauses or stops.
        float PauseAt()
        {
            shown.Root.UpdateLayout();
            return pause.ScreenBounds.X;
        }

        float resting = PauseAt();

        shown.Click(simulate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(page.IsSimulating);
        Assert.Equal("Simulating", bar.State);
        Assert.False(simulate.Enabled);
        Assert.True(stop.Enabled);
        Assert.True(Abs(PauseAt() - resting) < 1e-3f);

        shown.Click(pause);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(page.IsPaused);
        Assert.Equal("Paused", bar.State);
        Assert.True(pause.Checked);
        Assert.True(Abs(PauseAt() - resting) < 1e-3f);

        shown.Click(stop);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.False(page.IsSimulating);
        Assert.Equal(string.Empty, bar.State);
        Assert.True(state.Visible);
        Assert.False(state.HasClass("paused"));
        Assert.False(state.HasClass("playing"));
        Assert.True(Abs(PauseAt() - resting) < 1e-3f);
        shown.Detach();
        page.OnClose();
    }

    [Fact]
    public void ShiftIsReadWithThePointerSoABrushsShiftWheelWorksWhileItsPanelHasTheKeys()
    {
        PhysicsAsLoaded.Enable();
        HeldKeys device = new HeldKeys
        {
            Held = Diligent.Shell.KeyCode.LeftShift,
        };

        // The view focused, Shift not held.
        HeldKeys focusedUp = new HeldKeys();

        // The view focused: its own keyboard says.
        Assert.True(SceneViewport.ShiftHeldOver(device, device, false));
        Assert.False(SceneViewport.ShiftHeldOver(focusedUp, device, true));

        // Not focused (the brush's panel has the keys): the device's Shift while the pointer is
        // over it.
        Assert.True(SceneViewport.ShiftHeldOver(null, device, true));

        // The pointer elsewhere.
        Assert.False(SceneViewport.ShiftHeldOver(null, device, false));
        device.Held = Diligent.Shell.KeyCode.RightShift;
        Assert.True(SceneViewport.ShiftHeldOver(null, device, true));
        Assert.False(SceneViewport.ShiftHeldOver(null, null, true));
    }

    /// The add groups were never locked, and consecutive groups of one type coalesce: add X then
    /// add Y was one step, and Undo took both away.
    [Fact]
    public void TwoComponentsAddedOneAfterTheOtherAreTwoUndoSteps()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_two_adds");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneInspectorView inspector = page.Inspector!;
        page.EditContext.EntitySelection.Set(bed.Crate);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        List<string> names = [];
        inspector.AddableComponents(names);
        string? other = null;
        foreach (string name in names)
        {
            if ((other == null) && (name != "LightComponent"))
            {
                other = name;
            }
        }

        Assert.NotNull(other);
        Assert.True(inspector.AddComponent("LightComponent"));
        Assert.True(inspector.AddComponent(other));
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        string both = inspector.SectionTitles();
        page.Commands.Undo();
        page.OnUpdate(bed.Host, 1.0f / 60.0f);

        string after = inspector.SectionTitles();
        Assert.Contains("Light", after, StringComparison.Ordinal);
        Assert.True(after.Length < both.Length, $"'{after}' after '{both}'");
        page.OnClose();
    }

    /// Both wrote around the command stack: Revert could not be undone, and Apply left the page
    /// clean though its scene had changed.
    [Fact]
    public void PrefabRevertAndApplyAreOneUndoStepEachAndApplyLeavesThePageDirty()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_prefab_flows");
        SceneEditorPage page = bed.Open(bed.Level);
        SceneEditContext edit = page.EditContext;
        Diligent.Scenes.Scene scene = page.LiveScene!;
        Guid boxEntity = edit.CreateEntity("Box");
        _ = edit.CreateEntity("Lid", boxEntity);

        Guid level = bed.Level.Id;
        PrefabFlows flows = new PrefabFlows(new PrefabFlowServices
        {
            Context = bed.Context,
            Edit = edit,
            PageAsset = () => level,
            Later = work => work(),
            Confirm = (title, text, verb, yes) => yes(),
        });

        flows.CreateFromEntity(boxEntity);
        Guid root = Guid.Empty;
        Guid prefabId = Guid.Empty;
        scene.ForEachPrefabInstance(state =>
        {
            root = state.RootEntityId;
            prefabId = state.PrefabId;
        });

        Assert.NotEqual(Guid.Empty, root);
        Assert.True(Named(scene, "Lid").IsAssigned);

        // An override: the lid moved.
        float LidX() => scene.GetLocalTransform(Named(scene, "Lid")).Position.X;
        Transform moved = scene.GetLocalTransform(Named(scene, "Lid"));
        moved.Position = new Float3(5.0f, moved.Position.Y, moved.Position.Z);
        edit.SetLocalTransform(scene.GetEntityId(Named(scene, "Lid")), moved);
        Assert.True(Abs(LidX() - 5.0f) < 1e-4f);

        flows.Revert(root);
        Assert.True(Abs(LidX()) < 1e-4f);
        page.Commands.Undo();
        Assert.True(Abs(LidX() - 5.0f) < 1e-4f, "the override is back");
        Assert.NotNull(scene.FindPrefabInstanceByRoot(root));
        page.Commands.Redo();
        Assert.True(Abs(LidX()) < 1e-4f);
        page.Commands.Undo();

        // Apply: the prefab takes the moved lid; Undo writes the prefab as it was.
        Instance? prefab = bed.Project.SourceDb.GetInstance(prefabId);
        Assert.NotNull(prefab);
        string Payload()
        {
            IStream? stream = prefab.ReadData("scene");
            Assert.NotNull(stream);
            try
            {
                List<byte> bytes = [];
                PrefabFlows.ReadAll(stream, bytes);
                return System.Text.Encoding.UTF8.GetString([.. bytes]);
            }
            finally
            {
                (stream as IDisposable)?.Dispose();
            }
        }

        string before = Payload();
        Assert.True(page.Save().IsOk);
        Assert.False(page.IsDirty);
        flows.Apply(root);
        Assert.NotEqual(before, Payload());
        Assert.True(page.IsDirty);
        Assert.True(Abs(LidX() - 5.0f) < 1e-4f);
        page.Commands.Undo();
        Assert.Equal(before, Payload());
        Assert.True(Abs(LidX() - 5.0f) < 1e-4f,
            "the scene as it was: the override over the old prefab");
        Assert.False(page.IsDirty);
        page.Commands.Redo();
        Assert.NotEqual(before, Payload());
        page.OnClose();
    }

    /// A sequence keys the scene's settings on no part: offered with no part cast and labelled for
    /// the scene, keyed first with what the scene shows, posed, saved as it is, put back on close.
    [Fact]
    public void ASequenceKeysTheScenesSettingsOnNoPartPosedSavedAsItIsPutBackOnClose()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_sequence_settings");
        SequenceResources.RegisterAll();
        SequencePipeline.RegisterAll();
        Instance? asset = SequenceCreators.CreateSequence(bed.Project.SourceDb.RootGroup, "Dusk");
        Assert.NotNull(asset);

        SceneEditorPage page = bed.Open(bed.Level);
        SequencePanel? panel = page.SequencePanelView;
        Assert.NotNull(panel);
        page.SetSequencePanelShown(true);
        page.EditSequence(asset.Id, Guid.Empty);
        float before = Ambient(page.LiveScene!);

        List<SequenceTrackOffer> offers = [];
        panel.OfferedTracks(offers);
        SequenceTrackOffer? ambient = null;
        foreach (SequenceTrackOffer offer in offers)
        {
            if (offer.Property && (offer.Target!.Source == PropertyTargetSources.Settings)
                && (offer.Target.Target == "environment")
                && (offer.Target.PropertyPath == "AmbientIntensity"))
            {
                ambient = offer;
            }
        }

        Assert.NotNull(ambient);
        Assert.Equal(-1, ambient.Binding);
        Assert.Equal("Scene: environment.AmbientIntensity", ambient.Label);
        panel.AddTrack(ambient);

        Assert.Single(panel.Document.Sequence.Tracks);
        Assert.Equal(-1, panel.Document.Sequence.Tracks[0].Binding);

        // Its first key is what the scene shows; moving it poses the scene.
        Assert.True(Abs(panel.Document.Sequence.Tracks[0].KeyCurve(0)!.Keys[0].Value - before)
            < 1e-3f);
        panel.Document.Edit("test", s =>
        {
            Curve curve = s.Tracks[0].KeyCurve(0)!;
            CurveKey key = curve.Keys[0];
            key.Value = before + 2.0f;
            curve.Keys[0] = key;
        });

        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(Abs(Ambient(page.LiveScene!) - (before + 2.0f)) < 1e-3f);

        // Saving writes the scene's settings as they are, not as posed.
        _ = page.EditContext.CreateEntity("Barrel");
        Assert.True(page.Save().IsOk);
        using (Diligent.Scenes.Scene stored = new Diligent.Scenes.Scene("stored"))
        {
            EngineSceneComposition.Build().Instantiate(stored);
            Assert.True(SceneStorage.LoadScene(bed.Level, stored).IsOk);
            Assert.True(Abs(Ambient(stored) - before) < 1e-3f);
        }

        // Closing the panel puts the light back.
        Assert.NotNull(panel.RequestClose);
        panel.RequestClose();
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(Abs(Ambient(page.LiveScene!) - before) < 1e-3f);
        page.OnClose();
    }

    /// An entity's clip keys the scene's settings, posed and put back.
    [Fact]
    public void AnEntitysClipKeysTheScenesSettingsPosedAndPutBack()
    {
        PhysicsAsLoaded.Enable();
        using Bed bed = new Bed("scratch_scene_page_clip_settings");
        PropertyAnimationPipeline.RegisterAll();
        Instance? clip = PropertyAnimationCreators.CreateClip(bed.Project.SourceDb.RootGroup,
            "Flicker");
        Assert.NotNull(clip);

        SceneEditorPage page = bed.Open(bed.Level);
        PropertyAnimationPanel? panel = page.AnimationPanel;
        Assert.NotNull(panel);
        page.EditAnimationClip(clip.Id, bed.Crate);
        float before = Ambient(page.LiveScene!);

        List<AnimatablePropertyInfo> offered = [];
        panel.OfferedTracks(offered);
        AnimatablePropertyInfo? ambient = null;
        foreach (AnimatablePropertyInfo seed in offered)
        {
            if ((seed.Source == PropertyTargetSources.Settings)
                && (seed.Target == "environment")
                && (seed.PropertyPath == "AmbientIntensity"))
            {
                ambient = seed;
            }
        }

        Assert.NotNull(ambient);
        panel.AddTrack(ambient);
        panel.Document.Edit("test", c =>
        {
            Curve channel = c.Tracks[0].Channels[0];
            CurveKey key = channel.Keys[0];
            key.Value = before + 1.5f;
            channel.Keys[0] = key;
        });

        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(Abs(Ambient(page.LiveScene!) - (before + 1.5f)) < 1e-3f);

        // Hiding the panel ends its preview.
        page.SetAnimationPanelShown(false);
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        Assert.True(Abs(Ambient(page.LiveScene!) - before) < 1e-3f);
        page.OnClose();
    }

    /// The scene's ambient as the page's scene has it.
    private static float Ambient(Diligent.Scenes.Scene scene)
    {
        TrackTarget target = new TrackTarget();
        TrackTargets.Resolve(scene, PropertyTargetSources.Settings, "environment",
            "AmbientIntensity", target);
        return TrackTargets.Read(scene, target, EntityHandle.Invalid).Scalar;
    }

    /// The entity of that name, or an unassigned handle.
    private static EntityHandle Named(Diligent.Scenes.Scene scene, string name)
    {
        EntityHandle found = EntityHandle.Invalid;
        scene.ForEachEntity(e =>
        {
            if (scene.GetEntityName(e) == name)
            {
                found = e;
            }
        });

        return found;
    }

    /// The first `T` in `node`'s tree, itself first.
    private static T? FirstOf<T>(Node node)
        where T : Node
    {
        T? found = node as T;
        for (int i = 0; (found == null) && (i < node.ChildCount); i++)
        {
            found = FirstOf<T>(node.GetChildAt(i)!);
        }

        return found;
    }

    /// Adds the gizmo below, as a plugin's provider would.
    private static void AddPluginGizmo(GizmoRendererRegistry registry) =>
        registry.Register(new PluginGizmo());

    /// A mesh for any instance: what the inspector's mesh slot binds to.
    private sealed class AnyMesh : Diligent.Resource.IResourceFactory
    {
        public ulong ProductTypeId =>
            Diligent.Resource.ResourceManager.ProductTypeIdOf<Diligent.Geometry.StaticMesh>();

        public Type CookedType => typeof(Diligent.Geometry.StaticMesh);

        public object Create(Diligent.Resource.ResourceManager manager, Instance instance) =>
            new Diligent.Geometry.StaticMesh();
    }

    /// A gizmo for a component a plugin owns.
    private sealed class PluginGizmo : IGizmoRenderer
    {
        public Type ComponentType => typeof(PluginGizmo);

        public void Draw(object component, EntityHandle owner, GizmoContext ctx)
        {
        }
    }

    /// A keyboard holding the key it is given.
    private sealed class HeldKeys : IKeyboard
    {
        public Diligent.Shell.KeyCode Held = Diligent.Shell.KeyCode.Unknown;

        public KeyModifiers Modifiers => KeyModifiers.None;

        public bool IsKeyDown(Diligent.Shell.KeyCode key) => key == Held;

        public bool IsKeyPressed(Diligent.Shell.KeyCode key) => false;

        public bool IsKeyReleased(Diligent.Shell.KeyCode key) => false;
    }

    /// One frame of the page, the sheet over what it changed.
    private static void Frame(SceneEditorPage page, Bed bed, Shown shown)
    {
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
        shown.Restyle();
    }

    /// A few frames, each laid out.
    private static void Settle(SceneEditorPage page, Bed bed, Shown shown)
    {
        for (int i = 0; i < 4; i++)
        {
            Frame(page, bed, shown);
            shown.Root.UpdateLayout();
        }
    }

    /// Whether anything waits to be laid out again.
    private static bool Waiting(Shown shown) =>
        shown.Root.IsLayoutDirty || shown.Root.HasLayoutDirtyDescendant;

    /// The scene's light on `entity`.
    ///
    /// THE BEEF TOOK ITS ADDRESS and read through the pointer; the port asks the manager for the
    /// component by reference, which is the same read without an address.
    private static ref readonly LightComponent LightOf(SceneEditorPage page, Guid entity)
    {
        LightComponentManager? lights =
            page.EditContext.FindManager(typeof(LightComponent)) as LightComponentManager;
        Assert.NotNull(lights);
        return ref lights.Get(page.LiveScene!.FindEntity(entity));
    }

    /// The scene's instance member on `entity`, by reference as LightOf is.
    private static ref readonly InstanceMemberComponent MemberOf(SceneEditorPage page, Guid entity)
    {
        InstanceMemberComponentManager? members =
            page.EditContext.FindManager(typeof(InstanceMemberComponent))
                as InstanceMemberComponentManager;
        Assert.NotNull(members);
        return ref members.Get(page.LiveScene!.FindEntity(entity));
    }

    /// An edit of `path` through the inspector's sections to `value`, as the grid makes one, and a
    /// frame.
    private static void Commit(SceneEditorPage page, Bed bed, string path, double value)
    {
        page.Inspector!.Sections.BeginEdit(path);
        page.Inspector.Sections.CommitEdit(path, new PropertyWrite(new Variant(value)));
        page.OnUpdate(bed.Host, 1.0f / 60.0f);
    }

    /// The picker's rows, by " | ", as the window spells them.
    private static string PickerRows(EntityPickerWindow picker)
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        picker.Rows(text);
        return text.ToString();
    }

    /// The name of the row the picker has lit, or empty.
    private static string LitName(EntityPickerWindow picker)
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        picker.LitName(text);
        return text.ToString();
    }

    /// The hierarchy's rows, by " | ", as the view spells them.
    private static string Rows(SceneHierarchyView tree)
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        tree.Rows(text);
        return text.ToString();
    }

    /// The menu item with that text, at any depth under `menu`, or null.
    private static MenuItem? ItemNamed(Node menu, string text)
    {
        for (int i = 0; i < menu.ChildCount; i++)
        {
            Node node = menu.GetChildAt(i)!;
            if ((node is MenuItem item) && (item.Text == text))
            {
                return item;
            }

            MenuItem? found = ItemNamed(node, text);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    /// The GUI's clipboard, in memory.
    private sealed class TestClipboard : IClipboard
    {
        internal string Stored { get; private set; } = string.Empty;

        public bool HasText => Stored.Length != 0;

        public void GetText(System.Text.StringBuilder outText) => outText.Append(Stored);

        public void SetText(ReadOnlySpan<char> text) => Stored = new string(text);
    }

    /// The page laid out in a GUI of its own under the editor's sheet, for its hierarchy's rows to
    /// be pressed where they show.
    private sealed class Shown
    {
        private readonly StyleManager m_styles;
        private readonly Node m_content;
        private Float2 m_held;

        internal Shown(SceneEditorPage page)
        {
            string data = DataRoot.FindDataRoot();
            Assert.NotEqual(string.Empty, data);

            // The editor's folder alone, as the window watches.
            EditorResources resources = new EditorResources(data, EditorWindow.EditorFolder);
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            EditorWindow.SheetFor(resources, new EditorLook { Density = "default" }, text);

            StyleSheet sheet = new StyleSheet();
            CSSParser.Parse(text.ToString(), EditorWindow.SheetPath, sheet);
            m_styles = new StyleManager(sheet)
            {
                ResourceProvider = resources,
            };

            Root = new SceneRoot(new GUIContext())
            {
                Size = new Float2(1200.0f, 700.0f),
            };

            m_content = page.Content;
            Root.AddChild(m_content);
            m_styles.ApplyTree(Root);
            Root.UpdateLayout();
        }

        internal SceneRoot Root { get; }

        /// The sheet over the tree again, for nodes added after it was applied.
        internal void Restyle() => m_styles.ApplyTree(Root);

        /// Gives the page its content back, so the page still owns what it made.
        internal void Detach() => Root.RemoveChild(m_content);

        /// A press and release in the middle of `node`.
        internal void Click(Node node)
        {
            Root.UpdateLayout();
            Float2 at = Middle(node.ScreenBounds, 0.5f);
            _ = Root.EventDispatcher.InjectMouseMove(at);
            _ = Root.EventDispatcher.InjectMouseDown(at, Diligent.GUI.MouseButton.Left);
            _ = Root.EventDispatcher.InjectMouseUp(at, Diligent.GUI.MouseButton.Left);
        }

        /// A press and release in the middle of the row showing `item`.
        internal void Click(TreeView tree, int item, uint modifiers = 0)
        {
            Root.UpdateLayout();
            ItemRow? row = tree.RowForItem(item);
            Assert.NotNull(row);

            Float2 at = Middle(row.ScreenBounds, 0.5f);
            _ = Root.EventDispatcher.InjectMouseMove(at);
            _ = Root.EventDispatcher.InjectMouseDown(at, Diligent.GUI.MouseButton.Left, modifiers);
            _ = Root.EventDispatcher.InjectMouseUp(at, Diligent.GUI.MouseButton.Left, modifiers);
        }

        /// A key pressed on what has the focus.
        internal void Key(Diligent.GUI.KeyCode key) =>
            Root.EventDispatcher.InjectKeyDown((uint)key);

        /// Presses row `item`, drags it past the threshold and over row `onto` at `down` of its
        /// height (0 its top edge, 0.5 its middle), and leaves it held there for the test to look
        /// at before Release.
        internal void Drag(TreeView tree, int item, int onto, float down)
        {
            Root.UpdateLayout();
            ItemRow? from = tree.RowForItem(item);
            ItemRow? to = tree.RowForItem(onto);
            Assert.NotNull(from);
            Assert.NotNull(to);

            Float2 press = Middle(from.ScreenBounds, 0.5f);
            m_held = Middle(to.ScreenBounds, down);
            _ = Root.EventDispatcher.InjectMouseMove(press);
            _ = Root.EventDispatcher.InjectMouseDown(press, Diligent.GUI.MouseButton.Left);
            _ = Root.EventDispatcher.InjectMouseMove(new Float2(press.X + 12.0f,
                press.Y + 4.0f));
            _ = Root.EventDispatcher.InjectMouseMove(m_held);
        }

        internal void Release() =>
            Root.EventDispatcher.InjectMouseUp(m_held, Diligent.GUI.MouseButton.Left);

        /// The point across the middle of `bounds` and `down` of its height.
        private static Float2 Middle(Rect bounds, float down) =>
            new Float2(bounds.X + (bounds.Width * 0.5f), bounds.Y + (bounds.Height * down));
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
