using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Pipeline.Core;
using Diligent.VFS;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// A stored object for the operations' assets, so a duplicate has something to copy.
[Serialized]
public sealed partial class OpsAsset
{
    public int Value;
}

/// What can be done to a project's assets and groups, over a scratch project: a rename kept by the
/// name rule (refused saying why, the default scene's path mirror following), a group's rename; a
/// duplicate beside its source; a new group a folder on disk at once; a delete naming what goes,
/// its pages closed first and the default scene let go with it; a group's delete with all it
/// holds; the export flag kept with the project; and a move into another group, its files with it,
/// one whose name is taken there staying. Then the cooked product's name and group following a
/// rename, and its place following a move; the path mirror of a manifest with no guid; a delete
/// run after the event that asked, an agent's delete at once; and every operation waiting for a
/// cook that reads the databases, saying so, then running.
public class AssetOperationsTests
{
    private static readonly Guid Missing = new Guid(9, 9, 0, [0, 0, 0, 0, 0, 0, 0, 0]);

    /// A rename keeps the name rule, saying why not; its cooked product's name and the default
    /// scene's path follow, saved with the manifest.
    [Fact]
    public void ARenameKeepsTheNameRuleSayingWhyNotTheCookedNameAndTheDefaultScenesPathFollow()
    {
        using Bed bed = new Bed("scratch_asset_ops_rename");
        AssetOperations ops = bed.Ops;
        StringBuilder why = new StringBuilder();
        Assert.False(ops.Rename(bed.Crate.Id, "Barrel", why));
        Assert.Equal("Barrel is already in Content.", why.ToString());

        _ = why.Clear();
        Assert.False(ops.Rename(bed.Crate.Id, "a/b", why));
        Assert.Equal("A name cannot hold /.", why.ToString());

        _ = why.Clear();
        Assert.False(ops.Rename(bed.Crate.Id, string.Empty, why));
        Assert.Equal("Enter a name.", why.ToString());

        _ = why.Clear();
        Assert.False(ops.Rename(Missing, "Box", why));
        Assert.Equal("That asset is gone.", why.ToString());
        Assert.Equal("Crate", bed.Crate.Name);

        _ = why.Clear();
        Assert.True(ops.Rename(bed.Crate.Id, "Crate", why));
        Assert.Equal(0, why.Length);

        Instance? cooked = bed.Project.CookedDb.RootGroup.CreateInstanceWithId(bed.Crate.Id,
            "Crate", bed.TypeName);
        Assert.NotNull(cooked);
        bed.Project.Settings.DefaultSceneId = bed.Crate.Id;
        bed.Project.Settings.DefaultScene = "Crate";
        Assert.True(ops.Rename(bed.Crate.Id, "Box", why));
        Assert.Equal(0, why.Length);
        Assert.Equal("Box", bed.Crate.Name);
        Assert.Equal("Box", cooked.Name);
        Assert.Equal("Box", bed.Project.Settings.DefaultScene);

        using (EditorProject? again = EditorProject.Open(bed.Dir))
        {
            Assert.NotNull(again);
            Assert.Equal("Box", again.Settings.DefaultScene);
            Assert.NotNull(again.SourceDb.RootGroup.GetInstance("Box"));
        }

        // A manifest with only the path takes the guid with the new one.
        bed.Project.Settings.DefaultSceneId = Guid.Empty;
        bed.Project.Settings.DefaultScene = "Barrel";
        Assert.True(ops.Rename(bed.Barrel.Id, "Keg", why));
        Assert.Equal(0, why.Length);
        Assert.Equal(bed.Barrel.Id, bed.Project.Settings.DefaultSceneId);
        Assert.Equal("Keg", bed.Project.Settings.DefaultScene);
    }

    /// A group renames, not the top one, by the folder's rule; the cooked group of its path and
    /// the default scene's path follow, from its guid, or from its path in a manifest with none.
    [Fact]
    public void AGroupRenamesItsCookedGroupAndTheDefaultScenesPathFollow()
    {
        using Bed bed = new Bed("scratch_asset_ops_rename_group");
        AssetOperations ops = bed.Ops;
        StringBuilder why = new StringBuilder();
        Assert.False(ops.RenameGroup(bed.Top, "Top", why));
        Assert.Equal("Content cannot be renamed.", why.ToString());

        _ = why.Clear();
        Assert.False(ops.RenameGroup(bed.Town, "a:b", why));
        Assert.Equal("A name cannot hold :.", why.ToString());

        _ = why.Clear();
        Assert.False(ops.RenameGroup(bed.Town, string.Empty, why));
        Assert.Equal("Enter a name.", why.ToString());

        _ = why.Clear();
        Assert.NotNull(bed.Top.CreateGroup("Market"));
        Assert.False(ops.RenameGroup(bed.Town, "Market", why));
        Assert.Equal("Market is already there.", why.ToString());

        _ = why.Clear();
        Assert.Equal("Town", bed.Town.Name);

        Group? cooked = bed.Project.CookedDb.RootGroup.CreateGroup("Town");
        Assert.NotNull(cooked);
        bed.Project.Settings.DefaultSceneId = bed.Bell.Id;
        bed.Project.Settings.DefaultScene = "Town/Bell";
        Assert.True(ops.RenameGroup(bed.Town, "Village", why));
        Assert.Equal(0, why.Length);
        Assert.Equal("Village", bed.Town.Name);
        Assert.Equal("Village/Bell", bed.Bell.GetPath());
        Assert.Same(cooked, bed.Project.CookedDb.RootGroup.GetGroup("Village"));
        Assert.Equal("Village/Bell", bed.Project.Settings.DefaultScene);

        // No guid: the path under the group moves with it.
        bed.Project.Settings.DefaultSceneId = Guid.Empty;
        Assert.True(ops.RenameGroup(bed.Town, "Hamlet", why));
        Assert.Equal(0, why.Length);
        Assert.Equal("Hamlet/Bell", bed.Project.Settings.DefaultScene);

        using EditorProject? again = EditorProject.Open(bed.Dir);
        Assert.NotNull(again);
        Assert.Equal("Hamlet/Bell", again.Settings.DefaultScene);
        Assert.NotNull(again.SourceDb.RootGroup.GetGroup("Hamlet"));
    }

    /// A duplicate lands beside its source, a copy of it by the next free name, said; a new group
    /// is a folder at once, so a project opened again has it while it is empty.
    [Fact]
    public void ADuplicateLandsBesideItsSourceANewGroupIsAFolderAtOnce()
    {
        using Bed bed = new Bed("scratch_asset_ops_make");
        AssetOperations ops = bed.Ops;
        Instance? copy = ops.Duplicate(bed.Crate.Id);
        Assert.NotNull(copy);
        Assert.Same(bed.Top, copy.OwningGroup);
        Assert.Equal("Crate.2", copy.Name);
        Assert.NotEqual(bed.Crate.Id, copy.Id);

        ISerializable? read = copy.ReadObject();
        Assert.NotNull(read);
        Assert.Equal(7, ((OpsAsset)read).Value);
        Assert.Equal("Duplicated as Crate.2.", bed.LastStatus);

        Instance? third = ops.Duplicate(bed.Crate.Id);
        Assert.NotNull(third);
        Assert.Equal("Crate.3", third.Name);
        Assert.Null(ops.Duplicate(Missing));

        Group? made = ops.CreateGroup(bed.Town);
        Assert.NotNull(made);
        Assert.Equal("Group", made.Name);
        Assert.Same(bed.Town, made.Parent);
        Assert.True(bed.Project.SourceDb.Mount.Exists("Town/Group"), "on disk while empty");

        Group? second = ops.CreateGroup(bed.Town);
        Assert.NotNull(second);
        Assert.Equal("Group.2", second.Name);

        using EditorProject? again = EditorProject.Open(bed.Dir);
        Assert.NotNull(again);

        Group? town = again.SourceDb.RootGroup.GetGroup("Town");
        Assert.NotNull(town);
        Assert.NotNull(town.GetGroup("Group"));
    }

    /// A delete names what goes; it runs after the event that asked, its pages closed first, and
    /// lets the default scene go with it, saying how many went. A group goes with all it holds,
    /// what showed it moved to its parent first; the top group is never deleted. An agent's delete
    /// runs at once.
    [Fact]
    public void ADeleteNamesWhatGoesClosesItsPagesFirstAndLetsTheDefaultSceneGo()
    {
        using Bed bed = new Bed("scratch_asset_ops_delete", false, true);
        AssetOperations ops = bed.Ops;
        Instance? anvil = bed.Top.CreateInstance("Anvil", bed.TypeName);
        Assert.NotNull(anvil);

        Guid[] ids = [bed.Crate.Id, bed.Barrel.Id, bed.Bell.Id, anvil.Id, Missing];
        Assert.Equal("Crate", ops.Names(ids.AsSpan(0, 1)));
        Assert.Equal("Crate and Barrel", ops.Names(ids.AsSpan(0, 2)));
        Assert.Equal("Crate, Barrel and Bell", ops.Names(ids.AsSpan(0, 3)));
        Assert.Equal("Crate, Barrel and 2 more", ops.Names(ids.AsSpan(0, 4)));
        Assert.Equal(string.Empty, ops.Names(ids.AsSpan(4, 1)));

        Guid crate = bed.Crate.Id;
        Guid barrel = bed.Barrel.Id;
        bed.Project.Settings.DefaultSceneId = crate;
        ops.Delete(ids.AsSpan(0, 2));
        Assert.NotNull(bed.Project.SourceDb.GetInstance(crate));
        Assert.Empty(bed.Closed);
        Assert.Single(bed.Waiting);

        bed.RunLater();
        Assert.Null(bed.Project.SourceDb.GetInstance(crate));
        Assert.Null(bed.Project.SourceDb.GetInstance(barrel));
        Assert.Equal(2, bed.Closed.Count);
        Assert.Equal(crate, bed.Closed[0]);
        Assert.Equal(barrel, bed.Closed[1]);
        Assert.Equal(2, bed.ClosedWhileThere);
        Assert.Equal(Guid.Empty, bed.Project.Settings.DefaultSceneId);
        Assert.Equal(string.Empty, bed.Project.Settings.DefaultScene);
        Assert.Equal("Deleted 2 assets.", bed.LastStatus);

        using (EditorProject? again = EditorProject.Open(bed.Dir))
        {
            Assert.NotNull(again);
            Assert.Equal(Guid.Empty, again.Settings.DefaultSceneId);
            Assert.Null(again.SourceDb.RootGroup.GetInstance("Crate"));
        }

        // A group with all it holds, all the way down; what showed it is moved to its parent
        // first.
        Group inner = bed.Town.CreateGroup("Inner")!;
        Instance? gong = inner.CreateInstance("Gong", bed.TypeName);
        Assert.NotNull(gong);

        Guid bell = bed.Bell.Id;
        Guid gongId = gong.Id;
        bed.Project.Settings.DefaultSceneId = gongId;
        Assert.Equal(2, AssetOperations.CountAssets(bed.Town));

        List<Guid> collected = [];
        AssetOperations.CollectAssets(bed.Town, collected);
        Assert.Equal(2, collected.Count);
        Assert.Contains(bell, collected);
        Assert.Contains(gongId, collected);

        ops.DeleteGroup(bed.Town, next => bed.ShownNext = next);
        Assert.NotNull(bed.Top.GetGroup("Town"));
        bed.RunLater();
        Assert.Same(bed.Top, bed.ShownNext);
        Assert.Null(bed.Top.GetGroup("Town"));
        Assert.Null(bed.Project.SourceDb.GetInstance(bell));
        Assert.Null(bed.Project.SourceDb.GetInstance(gongId));
        Assert.Equal(4, bed.Closed.Count);
        Assert.Equal(4, bed.ClosedWhileThere);
        Assert.Equal(Guid.Empty, bed.Project.Settings.DefaultSceneId);
        Assert.Equal("Deleted Town.", bed.LastStatus);
        Assert.False(bed.Project.SourceDb.Mount.Exists("Town"), "its folder gone");

        ops.DeleteGroup(bed.Top, next => bed.ShownNext = null);
        Assert.Empty(bed.Waiting);
        Assert.Same(bed.Top, bed.ShownNext);

        // An agent's: at once, its page closed, the default scene let go; not there, false.
        bed.Project.Settings.DefaultSceneId = anvil.Id;

        Guid anvilId = anvil.Id;
        Assert.True(ops.DeleteOne(anvilId));
        Assert.Empty(bed.Waiting);
        Assert.Null(bed.Project.SourceDb.GetInstance(anvilId));
        Assert.Equal(5, bed.Closed.Count);
        Assert.Equal(anvilId, bed.Closed[4]);
        Assert.Equal(5, bed.ClosedWhileThere);
        Assert.Equal(Guid.Empty, bed.Project.Settings.DefaultSceneId);
        Assert.False(ops.DeleteOne(anvilId));
        Assert.Equal(5, bed.Closed.Count);
    }

    /// The export flag on an asset and on a group's contents, said, kept with the project.
    [Fact]
    public void TheExportFlagOnAnAssetAndOnAGroupsContentsKeptWithTheProject()
    {
        using Bed bed = new Bed("scratch_asset_ops_export");
        AssetOperations ops = bed.Ops;
        Assert.False(ops.IsAlwaysExported(bed.Crate.Id));
        ops.ToggleAlwaysExport(bed.Crate.Id);
        Assert.True(ops.IsAlwaysExported(bed.Crate.Id));
        Assert.Equal("Crate is always exported.", bed.LastSaid);
        Assert.False(ops.IsAlwaysExported(bed.Town));
        ops.ToggleAlwaysExport(bed.Town);
        Assert.True(ops.IsAlwaysExported(bed.Town));
        Assert.Equal("Everything in Town is always exported.", bed.LastSaid);

        using (EditorProject? again = EditorProject.Open(bed.Dir))
        {
            Assert.NotNull(again);
            Assert.True(again.ExportRoots.HasInstance(bed.Crate.Id));
            Assert.True(again.ExportRoots.HasGroup("Town"));
        }

        ops.ToggleAlwaysExport(bed.Crate.Id);
        Assert.False(ops.IsAlwaysExported(bed.Crate.Id));
        Assert.Equal("Crate is exported when reached.", bed.LastSaid);
        ops.ToggleAlwaysExport(bed.Town);
        Assert.False(ops.IsAlwaysExported(bed.Town));
        Assert.Equal("Town is exported when reached.", bed.LastSaid);

        using EditorProject? empty = EditorProject.Open(bed.Dir);
        Assert.NotNull(empty);
        Assert.True(empty.ExportRoots.IsEmpty);
    }

    /// While a cook reads the databases every change waits, said, nothing changed; once the cook
    /// is idle each runs, in the order asked. A cook asked for is the cook service's.
    [Fact]
    public void EachChangeWaitsForACookSayingSoThenRuns()
    {
        using Bed bed = new Bed("scratch_asset_ops_wait", true);
        AssetOperations ops = bed.Ops;
        Group market = bed.Top.CreateGroup("Market")!;
        Instance? stall = market.CreateInstance("Stall", bed.TypeName);
        Assert.NotNull(stall);

        bed.Locked = true;
        StringBuilder why = new StringBuilder();
        Assert.True(ops.Rename(bed.Crate.Id, "Box", why));
        Assert.Equal(0, why.Length);
        Assert.True(ops.RenameGroup(bed.Town, "Village", why));
        Assert.Equal(0, why.Length);
        Assert.Null(ops.CreateGroup(bed.Top));

        Guid[] barrelOnly = [bed.Barrel.Id];
        ops.Delete(barrelOnly);
        ops.DeleteGroup(market, next => bed.ShownNext = next);
        Assert.Null(ops.Duplicate(bed.Crate.Id));
        Assert.Equal(6, bed.Said.Count);
        Assert.Equal("Rename waits for the cook to finish.", bed.Said[0]);
        Assert.Equal("Rename waits for the cook to finish.", bed.Said[1]);
        Assert.Equal("New group waits for the cook to finish.", bed.Said[2]);
        Assert.Equal("Delete waits for the cook to finish.", bed.Said[3]);
        Assert.Equal("Delete waits for the cook to finish.", bed.Said[4]);
        Assert.Equal("Duplicate waits for the cook to finish.", bed.Said[5]);

        // Nothing changed while the cook reads.
        Assert.Equal("Crate", bed.Crate.Name);
        Assert.Equal("Town", bed.Town.Name);
        Assert.Null(bed.Top.GetGroup("Group"));
        Assert.NotNull(bed.Project.SourceDb.GetInstance(bed.Barrel.Id));
        Assert.NotNull(bed.Top.GetGroup("Market"));
        Assert.Null(bed.Top.GetInstance("Crate.2"));
        Assert.Empty(bed.Closed);

        bed.Locked = false;

        Guid barrelId = bed.Barrel.Id;
        Guid stallId = stall.Id;
        bed.Cook!.Update();
        Assert.Equal("Box", bed.Crate.Name);
        Assert.Equal("Village/Bell", bed.Bell.GetPath());
        Assert.NotNull(bed.Top.GetGroup("Group"));
        Assert.Null(bed.Project.SourceDb.GetInstance(barrelId));
        Assert.Null(bed.Project.SourceDb.GetInstance(stallId));
        Assert.Null(bed.Top.GetGroup("Market"));
        Assert.Same(bed.Top, bed.ShownNext);
        Assert.NotNull(bed.Top.GetInstance("Box.2"));
        Assert.Equal(2, bed.Closed.Count);
        Assert.Equal(barrelId, bed.Closed[0]);
        Assert.Equal(stallId, bed.Closed[1]);
    }

    /// Cook asks the cook service for the assets (a group's, all the way down), nothing when there
    /// are none; Cook All for everything.
    [Fact]
    public void ACookIsTheCookServicesForTheAssetsAGroupHoldsOrAll()
    {
        using (Bed bed = new Bed("scratch_asset_ops_cook", true))
        {
            AssetOperations ops = bed.Ops;

            // Asked while locked, so no cook starts: what is asked waits, and the service is not
            // idle.
            bed.Locked = true;
            ops.Cook([], false);

            Group empty = bed.Top.CreateGroup("Empty")!;
            ops.CookGroup(empty, true);
            bed.Locked = false;
            Assert.True(bed.Cook!.IsIdle, "nothing to cook: nothing asked");

            bed.Locked = true;
            ops.CookGroup(bed.Town, false);
            bed.Locked = false;
            Assert.False(bed.Cook.IsIdle, "the group's assets asked for");
        }

        using Bed all = new Bed("scratch_asset_ops_cook_all", true);
        all.Locked = true;
        all.Ops.CookAll(false);
        all.Locked = false;
        Assert.False(all.Cook!.IsIdle, "everything asked for");
    }

    /// A move takes assets and their files into another group; all there already, it is refused,
    /// saying so; one whose name is taken there is refused, saying so, and stays while the others
    /// move. The cooked product's place in the cooked mirror follows (its group made there), and
    /// the default scene's path, from its guid, or from its path in a manifest with none.
    [Fact]
    public void AMoveTakesAssetsAndTheirFilesIntoAnotherGroupOneWhoseNameIsTakenThereStays()
    {
        using Bed bed = new Bed("scratch_asset_ops_move");
        AssetOperations ops = bed.Ops;
        StringBuilder why = new StringBuilder();
        Guid[] two = [bed.Crate.Id, bed.Barrel.Id];

        Instance? cooked = bed.Project.CookedDb.RootGroup.CreateInstanceWithId(bed.Crate.Id,
            "Crate", bed.TypeName);
        Assert.NotNull(cooked);
        Assert.Null(bed.Project.CookedDb.RootGroup.GetGroup("Town"));
        bed.Project.Settings.DefaultSceneId = bed.Crate.Id;
        bed.Project.Settings.DefaultScene = "Crate";
        Assert.True(ops.CanMove(two, bed.Town, why));
        Assert.Equal(0, why.Length);

        ops.MoveTo(two, bed.Town);
        Assert.Same(bed.Town, bed.Crate.OwningGroup);
        Assert.Same(bed.Town, bed.Barrel.OwningGroup);

        // Its file moved with it: it reads where it is now.
        Assert.NotNull(bed.Crate.ReadObject());
        Assert.Equal("Moved 2 assets to Town.", bed.LastStatus);
        Assert.Equal("Town", cooked.OwningGroup!.GetPath());
        Assert.Equal("Town/Crate", bed.Project.Settings.DefaultScene);

        using (EditorProject? again = EditorProject.Open(bed.Dir))
        {
            Assert.NotNull(again);
            Assert.Equal("Town/Crate", again.Settings.DefaultScene);

            Group? town = again.SourceDb.RootGroup.GetGroup("Town");
            Assert.NotNull(town);
            Assert.NotNull(town.GetInstance("Crate"));
            Assert.NotNull(town.GetInstance("Barrel"));
            Assert.Null(again.SourceDb.RootGroup.GetInstance("Crate"));
        }

        Assert.False(ops.CanMove(two, bed.Town, why));
        Assert.Equal("Already in Town", why.ToString());

        int said = bed.Said.Count;
        ops.MoveTo(two, bed.Town);
        Assert.Equal(said, bed.Said.Count);
        Assert.Equal("Moved 2 assets to Town.", bed.LastStatus);

        // To the top, in a manifest with only the path: it takes the guid with the new path.
        bed.Project.Settings.DefaultSceneId = Guid.Empty;
        bed.Project.Settings.DefaultScene = "Town/Barrel";
        ops.MoveTo([bed.Barrel.Id], bed.Top);
        Assert.Same(bed.Top, bed.Barrel.OwningGroup);
        Assert.Equal("Moved 1 asset to Content.", bed.LastStatus);
        Assert.Equal(bed.Barrel.Id, bed.Project.Settings.DefaultSceneId);
        Assert.Equal("Barrel", bed.Project.Settings.DefaultScene);

        // A name taken where it would go: refused, saying so; moved with another, it stays, said.
        // Town has a Bell.
        Instance? other = bed.Top.CreateInstance("Bell", bed.TypeName);
        Assert.NotNull(other);

        _ = why.Clear();
        Assert.False(ops.CanMove([other.Id], bed.Town, why));
        Assert.Equal("Bell is already in Town", why.ToString());

        ops.MoveTo([other.Id, bed.Barrel.Id], bed.Town);
        Assert.Same(bed.Top, other.OwningGroup);
        Assert.Equal("Bell stays: Town has one of that name.", bed.LastSaid);
        Assert.Same(bed.Town, bed.Barrel.OwningGroup);
        Assert.Equal("Moved 1 asset to Town.", bed.LastStatus);
    }

    /// While a cook reads the databases a move waits, said, nothing moved; once the cook is idle
    /// it runs into the group found again by its path, and into none when that group went
    /// meanwhile.
    [Fact]
    public void AMoveWaitsForACookAndFindsItsGroupAgainByItsPath()
    {
        using Bed bed = new Bed("scratch_asset_ops_move_wait", true);
        AssetOperations ops = bed.Ops;
        Group? market = bed.Top.CreateGroup("Market");
        Assert.NotNull(market);

        bed.Locked = true;
        ops.MoveTo([bed.Crate.Id], bed.Town);
        ops.MoveTo([bed.Barrel.Id], market);
        Assert.Equal(2, bed.Said.Count);
        Assert.Equal("Move waits for the cook to finish.", bed.Said[0]);
        Assert.Equal("Move waits for the cook to finish.", bed.Said[1]);
        Assert.Same(bed.Top, bed.Crate.OwningGroup);

        // Gone before the move runs.
        Assert.True(bed.Project.SourceDb.DeleteGroup(market).IsOk);

        bed.Locked = false;
        bed.Cook!.Update();
        Assert.Same(bed.Town, bed.Crate.OwningGroup);
        Assert.Same(bed.Top, bed.Barrel.OwningGroup);
    }

    /// A plugin's content: its group shows a linked folder and keeps its place; a read-only one's
    /// records stay as they are, each refusal saying why, and nothing new is made beside the
    /// plugins' groups.
    [Fact]
    public void APluginsContentGroupKeepsItsPlaceAndReadOnlyContentRefusesChangeSayingWhy()
    {
        using Bed bed = new Bed("scratch_asset_ops_plugin");
        string torchDir = System.IO.Path.Join(bed.Dir, "Torch");
        {
            NativeFileSystem package = new NativeFileSystem(torchDir);
            ContentDatabase database = new ContentDatabase(package,
                Diligent.Xml.Serialization.XmlFormat.XmlSerializerFactory(), "xasset");
            Instance made = database.RootGroup.CreateInstance("Flame", bed.TypeName)!;
            Assert.True(made.WriteObject(new OpsAsset()).IsOk);
        }

        NativeFileSystem? mount = bed.Project.SourceDb.Mount as NativeFileSystem;
        Assert.NotNull(mount);
        mount.Link("Plugins/torch", torchDir, true);
        ContentChanges changes = new ContentChanges();
        bed.Project.SourceDb.Refresh(["Plugins/torch/Flame.xasset"], changes);
        Assert.Single(changes.Added);
        Guid flame = changes.Added[0];
        Group? plugins = bed.Top.GetGroup("Plugins");
        Assert.NotNull(plugins);
        Group? torch = plugins.GetGroup("torch");
        Assert.NotNull(torch);

        Assert.Equal("Editor/Icons/folder-link.svg", GroupIcons.Of(torch));
        Assert.Equal("Editor/Icons/folder.svg", GroupIcons.Of(plugins));
        Assert.Equal("Editor/Icons/folder.svg", GroupIcons.Of(bed.Town));

        StringBuilder why = new StringBuilder();
        Assert.False(bed.Ops.RenameGroup(torch, "Candle", why));
        Assert.Contains("plugins", why.ToString(), StringComparison.Ordinal);
        _ = why.Clear();
        Assert.False(bed.Ops.RenameGroup(plugins, "Mods", why));
        Assert.Contains("plugins", why.ToString(), StringComparison.Ordinal);
        _ = why.Clear();
        Assert.False(bed.Ops.Rename(flame, "Ember", why));
        Assert.Contains("read-only", why.ToString(), StringComparison.Ordinal);
        Assert.Null(bed.Ops.CreateGroup(plugins));
        Assert.Null(bed.Ops.CreateGroup(torch));
        Assert.Null(bed.Ops.Duplicate(flame));
        _ = why.Clear();
        Assert.False(bed.Ops.CanMove([bed.Crate.Id], torch, why));
        Assert.Contains("read-only", why.ToString(), StringComparison.Ordinal);
        Assert.False(bed.Ops.DeleteOne(flame));
        Assert.NotNull(bed.Project.SourceDb.GetInstance(flame));
        Assert.Equal("Flame", bed.Project.SourceDb.GetInstance(flame)!.Name);
        Assert.True(FileSystem.FileExists(System.IO.Path.Join(torchDir, "Flame.xasset")));
    }

    /// Content (Crate, Barrel, Town (Bell)), each written, open in an editor context; the
    /// operations over it, the pages they close in Closed (ClosedWhileThere counting the ones
    /// closed before their asset went), the notices in Said, the status lines in Statuses. With a
    /// cook over no builders, its mutation lock the bed's Locked (`withCook`); with the work an
    /// operation runs later held in Waiting until RunLater (`deferred`), else run at once.
    private sealed class Bed : IDisposable
    {
        internal Bed(string dir, bool withCook = false, bool deferred = false)
        {
            EditorAppTestSerializables.RegisterAll();
            Dir = dir;
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "Ops").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;

            TypeName = typeof(OpsAsset).FullName!;
            Top = Project.SourceDb.RootGroup;
            Crate = Top.CreateInstance("Crate", TypeName)!;
            Barrel = Top.CreateInstance("Barrel", TypeName)!;
            Town = Top.CreateGroup("Town")!;
            Bell = Town.CreateInstance("Bell", TypeName)!;
            Assert.NotNull(Crate);
            Assert.NotNull(Barrel);
            Assert.NotNull(Bell);
            Write(Crate);
            Write(Barrel);
            Write(Bell);

            Context.SetProject(Project);
            Context.OnNotice = (kind, message) => Said.Add(message);
            Context.OnStatus = Statuses.Add;
            if (withCook)
            {
                Builders = new BuilderRegistry();
                Cook = new EditorCookService
                {
                    ExternalMutationLock = () => Locked,
                };

                Cook.Initialize(Project, Builders);
            }

            AssetOperationsServices services = new AssetOperationsServices
            {
                Context = Context,
                Cook = Cook,
                ClosePages = id =>
                {
                    Closed.Add(id);
                    if (Project.SourceDb.GetInstance(id) != null)
                    {
                        ClosedWhileThere++;
                    }
                },
            };

            if (deferred)
            {
                services.Later = Waiting.Add;
            }

            Ops = new AssetOperations(services);
        }

        internal string Dir { get; }

        internal string TypeName { get; }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal BuilderRegistry? Builders { get; }

        internal EditorCookService? Cook { get; }

        internal bool Locked { get; set; }

        internal AssetOperations Ops { get; }

        internal List<Guid> Closed { get; } = [];

        internal int ClosedWhileThere { get; private set; }

        internal List<string> Said { get; } = [];

        internal List<string> Statuses { get; } = [];

        internal List<System.Action> Waiting { get; } = [];

        /// The group a group's delete said to show next.
        internal Group? ShownNext { get; set; }

        internal Group Top { get; }

        internal Group Town { get; }

        internal Instance Crate { get; }

        internal Instance Barrel { get; }

        internal Instance Bell { get; }

        internal string LastSaid => (Said.Count == 0) ? string.Empty : Said[^1];

        internal string LastStatus => (Statuses.Count == 0) ? string.Empty : Statuses[^1];

        /// `instance` holding an OpsAsset of 7.
        internal static void Write(Instance instance) =>
            Assert.True(instance.WriteObject(new OpsAsset { Value = 7 }).IsOk);

        /// Runs the work given to run later, as the GUI's drain does.
        internal void RunLater()
        {
            List<System.Action> work = [.. Waiting];
            Waiting.Clear();
            foreach (System.Action w in work)
            {
                w();
            }
        }

        public void Dispose()
        {
            // The cook first (it drops what waits on it), then the context before the project it
            // borrows.
            Cook?.Shutdown();
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
