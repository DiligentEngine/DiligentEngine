using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Pipeline.Core;
using Xunit;
using Menu = Diligent.GUI.Menu;

namespace Diligent.Editor.App.Tests;

/// The type the test creators make; only its name is stored, the instances never written.
public sealed class CreatedThing
{
}

/// A builder for CreatedThing, so a create of one asks for a cook. The cook finds nothing to
/// read in the unwritten instance and counts it unbuildable; Build is never reached.
public sealed class CreatedThingBuilder : IAssetBuilder
{
    public Type AssetType => typeof(CreatedThing);

    public Type ProductType => typeof(CreatedThing);

    public Result Build(Asset asset, AssetBuildContext context) =>
        Result.Fail(ErrorCode.Unknown);
}

/// EditorAssetCreation: a create with no project, or one its creator cannot write, says so and
/// opens nothing; one that writes its asset opens its page, says the row exists, and a scene
/// becomes the project's default (saved) when it has none; a create during a cook waits for it;
/// a type a builder cooks is cooked at once. File > New lists the creators, a category a submenu.
public class EditorAssetCreationTests
{
    [Fact]
    public void ACreateWithNoProjectOrAFailedWriteSaysSoAndOpensNothing()
    {
        using Bench bench = new Bench();
        AssetCreator failing = new AssetCreator("Scene", string.Empty, typeof(CreatedThing),
            at => null, true);
        EditorAssetCreation creation = new EditorAssetCreation(bench.Services());

        creation.CreateAndOpen(failing);
        Assert.Equal("Create failed: no project is open.", bench.Last);

        bench.OpenProject("scratch_editor_asset_creation_refused");
        creation.SetProject(bench.Project);
        creation.CreateAndOpen(failing);
        Assert.Equal("Create failed: the Scene could not be written.", bench.Last);
        Assert.Equal(2, bench.Said.Count);
        Assert.Empty(bench.Opened);
        Assert.Empty(bench.Created);
        Assert.False(bench.Project!.Settings.DefaultSceneId != Guid.Empty);
        Assert.Equal(string.Empty, bench.Project.Settings.DefaultScene);
    }

    /// The flow File > New takes: the asset lands in the picked group, its page opens, the view
    /// hears of it, and a first scene becomes the default, written to the manifest; a second
    /// scene leaves the default alone.
    [Fact]
    public void AWrittenSceneOpensAndBecomesTheSavedDefaultOnlyWhenThereIsNone()
    {
        using Bench bench = new Bench();
        bench.OpenProject("scratch_editor_asset_creation_scene");

        AssetCreator scene = new AssetCreator("Scene", string.Empty, typeof(CreatedThing),
            WriteLevel, true);
        EditorAssetCreation creation = new EditorAssetCreation(bench.Services());
        creation.SetProject(bench.Project);

        Group? picked = bench.Project!.SourceDb.RootGroup.CreateGroup("Scenes");
        creation.CreateAndOpen(scene, picked);
        Assert.Empty(bench.Said);
        Assert.Single(bench.Opened);

        Instance first = bench.Opened[0];
        Assert.Same(picked, first.OwningGroup);
        Assert.Single(bench.Created);
        Assert.Same(first, bench.Created[0]);
        Assert.Equal(first.Id, bench.Project.Settings.DefaultSceneId);
        Assert.Equal("Scenes/Level", bench.Project.Settings.DefaultScene);

        // Saved: a fresh read of the manifest names it.
        EditorProject? reopened = EditorProject.Open(bench.Dir);
        Assert.NotNull(reopened);
        Assert.Equal(first.Id, reopened.Settings.DefaultSceneId);
        Assert.Equal("Scenes/Level", reopened.Settings.DefaultScene);
        reopened.Dispose();

        creation.CreateAndOpen(scene, picked);
        Assert.Equal(2, bench.Opened.Count);
        Assert.NotSame(first, bench.Opened[1]);
        Assert.Equal(2, bench.Created.Count);
        Assert.Equal(first.Id, bench.Project.Settings.DefaultSceneId);
        Assert.Equal("Scenes/Level", bench.Project.Settings.DefaultScene);
    }

    /// Only a creator that says so sets the default scene; a default named by path alone (an
    /// older manifest's) or by id alone counts as one.
    [Fact]
    public void ANonSceneOrAPathOnlyDefaultLeavesTheDefaultAlone()
    {
        using Bench bench = new Bench();
        bench.OpenProject("scratch_editor_asset_creation_nonscene");

        AssetCreator thing = new AssetCreator("Thing", string.Empty, typeof(CreatedThing),
            WriteLevel);
        AssetCreator scene = new AssetCreator("Scene", string.Empty, typeof(CreatedThing),
            WriteLevel, true);
        EditorAssetCreation creation = new EditorAssetCreation(bench.Services());
        creation.SetProject(bench.Project);

        creation.CreateAndOpen(thing);
        Assert.Single(bench.Opened);

        // No pick: the root.
        Assert.Same(bench.Project!.SourceDb.RootGroup, bench.Opened[0].OwningGroup);
        Assert.Equal(Guid.Empty, bench.Project.Settings.DefaultSceneId);
        Assert.Equal(string.Empty, bench.Project.Settings.DefaultScene);

        bench.Project.Settings.DefaultScene = "Old/Scene";
        creation.CreateAndOpen(scene);
        Assert.Equal(2, bench.Opened.Count);
        Assert.Equal(Guid.Empty, bench.Project.Settings.DefaultSceneId);
        Assert.Equal("Old/Scene", bench.Project.Settings.DefaultScene);

        // And one named by id alone, its path not yet filled in.
        Guid named = bench.Opened[0].Id;
        bench.Project.Settings.DefaultScene = string.Empty;
        bench.Project.Settings.DefaultSceneId = named;
        creation.CreateAndOpen(scene);
        Assert.Equal(3, bench.Opened.Count);
        Assert.Equal(named, bench.Project.Settings.DefaultSceneId);
        Assert.Equal(string.Empty, bench.Project.Settings.DefaultScene);
    }

    /// A create while a background reader holds the databases waits, says so, and runs, page and
    /// all, once the cook service's pump finds the lock released.
    [Fact]
    public void ACreateDuringACookWaitsAndRunsWhenItIsDone()
    {
        using Bench bench = new Bench();
        bench.OpenProject("scratch_editor_asset_creation_queued");

        AssetCreator scene = new AssetCreator("Scene", string.Empty, typeof(CreatedThing),
            WriteLevel, true);
        EditorAssetCreation creation = new EditorAssetCreation(bench.Services());
        creation.SetProject(bench.Project);

        bench.Locked = true;
        creation.CreateAndOpen(scene);
        Assert.Equal("Create queued until the current cook finishes.", bench.Last);
        Assert.Empty(bench.Opened);
        Assert.Empty(bench.Created);
        Assert.Empty(bench.Project!.SourceDb.RootGroup.Instances);
        bench.Cook.Update();

        // Still locked.
        Assert.Empty(bench.Opened);

        bench.Locked = false;
        bench.Cook.Update();
        Assert.Single(bench.Opened);
        Assert.Single(bench.Created);
        Assert.Equal(bench.Opened[0].Id, bench.Project.Settings.DefaultSceneId);
        Assert.Single(bench.Said);
    }

    /// A type no builder cooks asks for no cook; one a builder cooks is cooked at once, through
    /// the cook service.
    [Fact]
    public void ATypeABuilderCooksIsCookedAtOnce()
    {
        using Bench bench = new Bench();
        bench.OpenProject("scratch_editor_asset_creation_cook");

        AssetCreator thing = new AssetCreator("Thing", string.Empty, typeof(CreatedThing),
            WriteLevel);
        EditorAssetCreation creation = new EditorAssetCreation(bench.Services());
        creation.SetProject(bench.Project);

        creation.CreateAndOpen(thing);
        Assert.Single(bench.Opened);
        Assert.True(bench.Cook.IsIdle);
        bench.PumpUntilIdle();
        Assert.Equal(0ul, bench.Cook.Revision);

        bench.Builders.Register(new CreatedThingBuilder());
        creation.CreateAndOpen(thing);
        Assert.Equal(2, bench.Opened.Count);
        Assert.False(bench.Cook.IsIdle);
        bench.PumpUntilIdle();
        Assert.Equal(1ul, bench.Cook.Revision);
    }

    /// File > New, which leads the menu bar's File menu: an item per creator with no category,
    /// "New &lt;label&gt;" in registration order, then a submenu per category, by name, holding
    /// its creators in registration order; each item creates with its own creator.
    [Fact]
    public void FileNewHasAnItemPerCreatorAndASubmenuPerCategoryByName()
    {
        using Bench bench = new Bench();
        bench.OpenProject("scratch_editor_asset_creation_file_new");

        // None writes, so each create says which creator ran.
        AssetCreatorRegistry creators = bench.Context.Creators;
        creators.Register(new AssetCreator("Scene", string.Empty, typeof(CreatedThing),
            at => null, true));
        creators.Register(new AssetCreator("Cube", "Primitives", typeof(CreatedThing),
            at => null));
        creators.Register(new AssetCreator("Material", string.Empty, typeof(CreatedThing),
            at => null));
        creators.Register(new AssetCreator("Sphere", "Primitives", typeof(CreatedThing),
            at => null));
        creators.Register(new AssetCreator("Box", "Colliders", typeof(CreatedThing),
            at => null));

        EditorAssetCreation creation = new EditorAssetCreation(bench.Services());
        creation.SetProject(bench.Project);

        Menu file = new Menu();
        creation.AddNewItems(file);
        Assert.Equal("New Scene|New Material|Colliders>|Primitives>", MenuRows.Labels(file));

        Menu? primitives = MenuRows.SubMenuNamed(file, "Primitives");
        Assert.NotNull(primitives);
        Assert.Equal("Cube|Sphere", MenuRows.Labels(primitives));

        Menu? colliders = MenuRows.SubMenuNamed(file, "Colliders");
        Assert.NotNull(colliders);
        Assert.Equal("Box", MenuRows.Labels(colliders));

        Assert.True(MenuRows.ItemNamed(file, "New Material")!.HandleActivate());
        Assert.Equal("Create failed: the Material could not be written.", bench.Last);
        Assert.True(MenuRows.ItemNamed(primitives, "Sphere")!.HandleActivate());
        Assert.Equal("Create failed: the Sphere could not be written.", bench.Last);
        Assert.Equal(2, bench.Said.Count);
        Assert.Empty(bench.Opened);
    }

    /// A creator's run: a uniquely named "Level" of CreatedThing in its target group.
    private static Instance? WriteLevel(AssetCreationContext at)
    {
        Group? group = at.Target;
        return group?.CreateInstance(group.UniqueInstanceName("Level"),
            typeof(CreatedThing).FullName!);
    }

    /// The services a creation runs on, over the real cook service; the notices land in Said,
    /// the pages opened in Opened and the creations reported in Created.
    private sealed class Bench : IDisposable
    {
        internal Bench()
        {
            Context.OnNotice = (kind, message) => Said.Add(message);
            Cook.ExternalMutationLock = () => Locked;
        }

        internal EditorContext Context { get; } = new EditorContext();

        internal BuilderRegistry Builders { get; } = new BuilderRegistry();

        internal EditorCookService Cook { get; } = new EditorCookService();

        internal List<string> Said { get; } = [];

        /// Borrowed from the project's database.
        internal List<Instance> Opened { get; } = [];

        internal List<Instance> Created { get; } = [];

        /// Stands in for a background export: true holds the cook's mutation lock.
        internal bool Locked { get; set; }

        internal EditorProject? Project { get; private set; }

        internal string Dir { get; private set; } = string.Empty;

        internal string Last => (Said.Count == 0) ? string.Empty : Said[^1];

        /// A scratch project, the cook initialised over it as the application does.
        internal void OpenProject(string leaf)
        {
            Dir = leaf;
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "Create").IsOk);
            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Cook.Initialize(Project, Builders);
        }

        /// The services over this bench.
        internal EditorAssetCreationServices Services() =>
            new EditorAssetCreationServices
            {
                Context = Context,
                Cook = Cook,
                Builders = Builders,
                OnOpenPage = Opened.Add,
                OnCreated = Created.Add,
            };

        /// Pumps the cook until it is idle; bounded so a hang fails.
        internal void PumpUntilIdle()
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (!Cook.IsIdle && (watch.ElapsedMilliseconds < 60000))
            {
                Cook.Update();
                Thread.Sleep(1);
            }

            Cook.Update();
            Assert.True(Cook.IsIdle);
        }

        public void Dispose()
        {
            Cook.Shutdown();
            if (Project != null)
            {
                Project.Dispose();
                Project = null;
                _ = FileSystem.RemoveDirectoryRecursive(Dir);
            }
        }
    }
}
