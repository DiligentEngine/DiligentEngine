using System;
using System.IO;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Engine.Project;
using Diligent.Pipeline.Core;
using Diligent.VFS;
using Xunit;

using FileSystem = Diligent.Core.IO.FileSystem;
using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// A stored object for the database round trip.
[Serialized]
public sealed partial class TestMaterial
{
    public int Shininess;
}

/// The registry for this suite's serializable types, generated from the declarations.
[SerializableRegistry]
public static partial class EditorProjectTestSerializables
{
}

/// The Content/ watcher: a file written outside the editor taken in only once it has settled, a
/// burst one refresh with each record told once, settled paths held back only so long by one that
/// keeps changing, the editor's own writes never reported, a deleted record reported with where it
/// lived, an unreadable envelope tried again until it reads, a sweep taken in after the editor's
/// writes reporting none of them; and the cook service polling it, held off while a reader has the
/// databases and at once when the window comes back, its sweeps on a task pool's lane.
///
/// THE PAGE HALF STAYS WITH Editor.Core. The Beef's eighth case drove `EditorContext`, its open
/// pages and its asset selection through a deleted record, and the burst case asserted on pages
/// too; those are the context's, which is a later row. What is here is the watcher's own behaviour
/// and the cook service's polling of it, which is this library's.
[Collection("EditorProjectContent")]
public sealed class ContentWatcherTests
{
    [Fact]
    public void AFileWrittenOutsideIsTakenInOnlyOnceItHasSettled()
    {
        using Bed bed = new Bed("scratch_content_watch_settle");
        using ContentWatcher watcher = new ContentWatcher(bed.Project);
        ContentChanges changes = new ContentChanges();
        AssertQuiet(watcher, changes, "nothing changed since it took Content/ in");

        Guid id = bed.WriteOutside("mats", "steel", 7);
        Assert.False(watcher.Poll(changes), "seen once: it may still be being written");
        Assert.Equal(1, watcher.PendingCount);
        Assert.Null(bed.Project.SourceDb.GetInstance(id));

        // Written again before it settled: it waits again.
        _ = bed.WriteOutside("mats", "steel", 123456);
        Assert.False(watcher.Poll(changes));
        Assert.Null(bed.Project.SourceDb.GetInstance(id));
        Assert.True(watcher.Poll(changes), "the same on two looks: settled");
        Assert.Single(changes.Added);
        Assert.Equal(id, changes.Added[0]);
        Assert.Empty(changes.Changed);
        Assert.Empty(changes.Removed);
        Instance? instance = bed.Project.SourceDb.GetInstanceByPath("mats/steel");
        Assert.NotNull(instance);
        Assert.Equal(id, instance.Id);
        AssertQuiet(watcher, changes, "taken in: told once");
    }

    [Fact]
    public void ABurstOverSeveralPollsIsOneRefreshAndEachRecordIsToldOnce()
    {
        using Bed bed = new Bed("scratch_content_watch_burst");
        using ContentWatcher watcher = new ContentWatcher(bed.Project);
        ContentChanges changes = new ContentChanges();

        Guid a = bed.WriteOutside("burst", "a", 1);
        Guid b = bed.WriteOutside("burst", "b", 2);
        Assert.False(watcher.Poll(changes));

        // More of a, its envelope again and a data stream, while b has settled.
        Assert.True(bed.Outside.GetInstance(a)!
            .WriteData("scene", Encoding.UTF8.GetBytes("pulled"), StreamEncoding.Text).IsOk);
        _ = bed.WriteOutside("burst", "a", 22222);
        Assert.False(watcher.Poll(changes), "b settled, held for a, still changing");
        Assert.Null(bed.Project.SourceDb.GetInstance(b));
        Assert.True(watcher.Poll(changes), "everything settled: one refresh");
        Assert.Equal(2, changes.Added.Count);
        Assert.Contains(a, changes.Added);
        Assert.Contains(b, changes.Added);
        Assert.Empty(changes.Changed);
        AssertQuiet(watcher, changes, "nothing more");

        // A data stream alone: its record changed.
        Assert.True(bed.Outside.GetInstance(a)!
            .WriteData("scene", Encoding.UTF8.GetBytes("pulled again"), StreamEncoding.Text).IsOk);
        Assert.False(watcher.Poll(changes));
        Assert.True(watcher.Poll(changes));
        Assert.Single(changes.Changed);
        Assert.Equal(a, changes.Changed[0]);
        Assert.Empty(changes.Added);
    }

    [Fact]
    public void AFileThatKeepsChangingHoldsTheSettledBackOnlySoLong()
    {
        using Bed bed = new Bed("scratch_content_watch_hold");
        using ContentWatcher watcher = new ContentWatcher(bed.Project);
        ContentChanges changes = new ContentChanges();

        Guid busy = bed.WriteOutside("hold", "busy", 1);
        Guid quiet = bed.WriteOutside("hold", "quiet", 2);
        Assert.False(watcher.Poll(changes));

        // Each poll finds busy grown again (a digit more each time), quiet as it was.
        int shininess = 10;
        for (int i = 0; i < ContentWatcher.MaxHoldPolls; i++)
        {
            _ = bed.WriteOutside("hold", "busy", shininess);
            shininess *= 10;
            Assert.False(watcher.Poll(changes), "quiet held while busy changes");
        }

        _ = bed.WriteOutside("hold", "busy", shininess);
        Assert.True(watcher.Poll(changes), "held long enough: quiet goes");
        Assert.Single(changes.Added);
        Assert.Equal(quiet, changes.Added[0]);
        Assert.Null(bed.Project.SourceDb.GetInstance(busy));
        Assert.Equal(1, watcher.PendingCount);
        Assert.True(watcher.Poll(changes), "busy stopped: settled");
        Assert.Single(changes.Added);
        Assert.Equal(busy, changes.Added[0]);
    }

    [Fact]
    public void TheEditorsOwnWritesAreNeverReported()
    {
        using Bed bed = new Bed("scratch_content_watch_own");
        using ContentWatcher watcher = new ContentWatcher(bed.Project);
        ContentChanges changes = new ContentChanges();
        ContentDatabase db = bed.Project.SourceDb;

        TestMaterial material = new TestMaterial();
        Instance? mine = db.RootGroup.CreateGroup("mine")?.CreateInstance("brass", bed.TypeName);
        Assert.NotNull(mine);
        Guid id = mine.Id;
        Assert.True(mine.WriteObject(material).IsOk);
        Assert.True(mine.WriteData("notes", Encoding.UTF8.GetBytes("notes"),
            StreamEncoding.Text).IsOk);
        AssertQuiet(watcher, changes, "written");
        material.Shininess = 4096;
        Assert.True(mine.WriteObject(material).IsOk);
        Assert.True(mine.DeleteData("notes").IsOk);
        AssertQuiet(watcher, changes, "written again, a stream deleted");
        Assert.True(db.RenameInstance(id, "bronze").IsOk);
        AssertQuiet(watcher, changes, "renamed");
        Assert.True(db.MoveInstance(id, db.RootGroup.CreateGroup("moved")!).IsOk);
        AssertQuiet(watcher, changes, "moved to a new folder");
        Assert.True(db.RenameGroup(db.RootGroup.GetGroup("moved")!, "renamed").IsOk);
        AssertQuiet(watcher, changes, "its group renamed");
        Assert.Equal(id, db.GetInstanceByPath("renamed/bronze")!.Id);

        // An outside write beside one of the editor's: only the outside one is told.
        Guid outside = bed.WriteOutside("theirs", "tin", 3);
        material.Shininess = 77;
        Assert.True(db.GetInstance(id)!.WriteObject(material).IsOk);
        Assert.False(watcher.Poll(changes));
        Assert.True(watcher.Poll(changes));
        Assert.Single(changes.Added);
        Assert.Equal(outside, changes.Added[0]);
        Assert.Empty(changes.Changed);

        Assert.True(db.DeleteInstance(id).IsOk);
        AssertQuiet(watcher, changes, "deleted");
    }

    /// A sweep made on a worker reads Content/ before the editor writes it and is taken in after.
    /// It compares with what was taken in before the writes, which it holds while the watcher works
    /// on a copy, so it reports none of them and leaves nothing waiting.
    [Fact]
    public void ASweepTakenInAfterTheEditorsWritesReportsNoneOfThem()
    {
        using Bed bed = new Bed("scratch_content_watch_stale");
        using ContentWatcher watcher = new ContentWatcher(bed.Project);
        ContentChanges changes = new ContentChanges();
        ContentDatabase db = bed.Project.SourceDb;

        TestMaterial material = new TestMaterial();
        Instance? kept = db.RootGroup.CreateGroup("mine")?.CreateInstance("kept", bed.TypeName);
        Instance? gone = db.RootGroup.GetGroup("mine")?.CreateInstance("gone", bed.TypeName);
        Assert.NotNull(kept);
        Assert.NotNull(gone);
        Assert.True(kept.WriteObject(material).IsOk);
        Assert.True(gone.WriteObject(material).IsOk);
        AssertQuiet(watcher, changes, "written");

        // Nothing holds what was taken in: the watcher changes it where it is.
        ContentWatcher.Snapshot unheld = watcher.Baseline;
        material.Shininess = 9;
        Assert.True(kept.WriteObject(material).IsOk);
        AssertQuiet(watcher, changes, "written while nothing held the baseline");
        Assert.Same(unheld, watcher.Baseline);

        ContentWatcher.Snapshot baseline = watcher.Baseline; // as a sweep's work holds it
        baseline.Hold();
        ContentWatcher.Found stale = new ContentWatcher.Found();
        ContentWatcher.Sweep(watcher.Mount, string.Empty, stale.Files);

        // After the sweep: one record changed, one made, one deleted.
        material.Shininess = 4096;
        Assert.True(kept.WriteObject(material).IsOk);
        Instance? made = db.RootGroup.GetGroup("mine")?.CreateInstance("made", bed.TypeName);
        Assert.NotNull(made);
        Assert.True(made.WriteObject(material).IsOk);
        Assert.True(db.DeleteInstance(gone.Id).IsOk);

        ContentWatcher.Compare(baseline.Files, stale);
        Assert.True(stale.Differing.Count == 0 && stale.Missing.Count == 0,
            "as it was before the writes");

        // Taken in while the sweep's work still holds the baseline (a look made here beside one out
        // on a worker): the writes go to a copy, and the held one stays as the sweep saw it.
        Assert.False(watcher.Apply(stale, changes));
        Assert.True(changes.IsEmpty);
        Assert.Equal(0, watcher.PendingCount);
        Assert.NotSame(baseline, watcher.Baseline);
        Assert.True(baseline.Files.ContainsKey("mine/gone.xasset"));
        baseline.Release(); // the work ends
        AssertQuiet(watcher, changes, "the next looks match what the writes took in");
    }

    [Fact]
    public void ARecordDeletedOutsideIsReportedRemovedWithWhereItLived()
    {
        using Bed bed = new Bed("scratch_content_watch_delete");
        using ContentWatcher watcher = new ContentWatcher(bed.Project);
        ContentChanges changes = new ContentChanges();
        ContentDatabase db = bed.Project.SourceDb;
        Guid id = bed.WriteOutside("mats", "steel", 7);
        Assert.False(watcher.Poll(changes));
        Assert.True(watcher.Poll(changes));
        Assert.Single(changes.Added);

        bed.DeleteOutside("mats/steel.xasset");
        Assert.False(watcher.Poll(changes));
        Assert.NotNull(db.GetInstance(id));
        Assert.True(watcher.Poll(changes));
        Assert.Single(changes.Removed);
        Assert.Equal(id, changes.Removed[0]);
        Assert.Empty(changes.Added);
        Assert.Empty(changes.Changed);
        Assert.Single(watcher.RemovedRecords);
        ContentWatcher.RemovedRecord place = watcher.RemovedRecords[0];
        Assert.Equal(id, place.Id);
        Assert.NotNull(place.Former);
        Assert.Equal("mats/steel", place.Path);
        Assert.Equal(bed.TypeName, place.TypeName);
        Assert.Null(db.GetInstance(id));
        Assert.Null(db.GetInstanceByPath("mats/steel"));
        AssertQuiet(watcher, changes, "told once");
        Assert.Empty(watcher.RemovedRecords);
    }

    [Fact]
    public void AnUnreadableEnvelopeIsTriedAgainUntilItReads()
    {
        using Bed bed = new Bed("scratch_content_watch_unreadable");
        using ContentWatcher watcher = new ContentWatcher(bed.Project);
        ContentChanges changes = new ContentChanges();
        ContentDatabase db = bed.Project.SourceDb;
        Guid id = bed.WriteOutside("mats", "steel", 7);
        Assert.False(watcher.Poll(changes));
        Assert.True(watcher.Poll(changes));

        // Cut off inside its header, as a file still being written is.
        string whole = File.ReadAllText(bed.ContentPath("mats/steel.xasset"), Encoding.UTF8);
        int typeAt = whole.IndexOf("typeName", StringComparison.Ordinal);
        Assert.True(typeAt > 0, whole);
        Assert.True(bed.OutsideMount.Save("mats/steel.xasset",
            Encoding.UTF8.GetBytes(whole[..typeAt])).IsOk);
        Assert.False(watcher.Poll(changes));
        Assert.False(watcher.Poll(changes), "settled, but it does not read: nothing told");
        Assert.Single(changes.Unreadable);
        Assert.Equal(1, watcher.PendingCount);
        Assert.NotNull(db.GetInstance(id));
        Assert.False(watcher.Poll(changes));
        Assert.Single(changes.Unreadable);

        // Written whole again: read once it settles.
        _ = bed.WriteOutside("mats", "steel", 123456);
        Assert.False(watcher.Poll(changes));
        Assert.True(watcher.Poll(changes));
        Assert.Single(changes.Changed);
        Assert.Equal(id, changes.Changed[0]);
        Assert.Empty(changes.Unreadable);
        AssertQuiet(watcher, changes, "read");
    }

    [Fact]
    public void TheCookServiceLooksAtContentHeldOffWhileARunnerReadsAndAtOnceOnFocus()
    {
        using Bed bed = new Bed("scratch_content_watch_cook");
        BuilderRegistry builders = new BuilderRegistry();
        using EditorCookService cook = new EditorCookService();
        cook.Initialize(bed.Project, builders);
        int heard = 0;
        Guid added = Guid.Empty;
        cook.OnContentChanged = (changes, removed) =>
        {
            heard++;
            if (changes.Added.Count == 1)
            {
                added = changes.Added[0];
            }
        };

        bool busy = true;
        cook.ExternalMutationLock = () => busy;

        Guid id = bed.WriteOutside("mats", "steel", 7);
        Assert.False(cook.PollContent());
        Assert.False(cook.PollContent());
        Assert.Null(bed.Project.SourceDb.GetInstance(id));
        busy = false;

        // The window coming back has the next Update look, whatever its clock says.
        cook.PollSoon();
        cook.Update();
        Assert.Equal(0, heard);
        cook.PollSoon();
        cook.Update();
        Assert.Equal(1, heard);
        Assert.Equal(id, added);
        Assert.NotNull(bed.Project.SourceDb.GetInstance(id));
        cook.Shutdown();
    }

    /// With a task pool the sweep runs on its lane and what it found is taken in by the completion,
    /// on the thread that pumps; a reader that took the databases meanwhile has the look dropped;
    /// Shutdown waits for a sweep in flight, whose completion then never runs.
    [Fact]
    public void WithATaskPoolTheCookServiceSweepsOnItsLaneAndTakesInWhenPumped()
    {
        using Bed bed = new Bed("scratch_content_watch_tasks");
        BuilderRegistry builders = new BuilderRegistry();
        using TaskPool tasks = new TaskPool(1);
        TaskLane lane = tasks.CreateLane("Watch");
        using EditorCookService cook = new EditorCookService();
        cook.Initialize(bed.Project, builders);
        cook.SetTasks(tasks, lane);
        int heard = 0;
        cook.OnContentChanged = (changes, removed) => heard++;
        bool busy = false;
        cook.ExternalMutationLock = () => busy;
        void Look()
        {
            cook.PollSoon();
            cook.Update();
            tasks.Finish(); // the sweeps end and their completions run here
        }

        Guid id = bed.WriteOutside("mats", "steel", 7);
        cook.PollSoon();
        cook.Update();
        Assert.True(cook.IsSweeping, "the sweep is out, nothing taken in yet");
        tasks.Finish();
        Assert.True(heard == 0, "seen once");
        Look();
        Assert.Equal(1, heard);
        Assert.NotNull(bed.Project.SourceDb.GetInstance(id));

        // A reader takes the databases while the sweep is out: what it found goes.
        Guid later = bed.WriteOutside("mats", "iron", 9);
        cook.PollSoon();
        cook.Update();
        busy = true;
        tasks.Finish();
        busy = false;
        Look();
        Assert.True(heard == 1, "only one look counted: seen once");
        Look();
        Assert.Equal(2, heard);
        Assert.NotNull(bed.Project.SourceDb.GetInstance(later));

        // Shut down with a sweep out: waited for, and its completion never runs.
        _ = bed.WriteOutside("mats", "tin", 3);
        Look();
        cook.PollSoon();
        cook.Update();
        cook.Shutdown();
        tasks.Finish();
        Assert.Equal(2, heard);
        Assert.False(cook.IsSweeping);
    }

    /// Two looks that find nothing to do and nothing waiting.
    private static void AssertQuiet(ContentWatcher watcher, ContentChanges changes, string why)
    {
        Assert.False(watcher.Poll(changes), why);
        Assert.True(changes.Added.Count == 0, why);
        Assert.False(watcher.Poll(changes), why);
        Assert.True(changes.Added.Count == 0, why);
        Assert.True(watcher.PendingCount == 0, why);
    }

    /// A project, and an outside writer over its Content/: a database of its own on a mount of its
    /// own, whose writes the project never hears of.
    private sealed class Bed : IDisposable
    {
        public Bed(string name)
        {
            EditorProjectTestSerializables.RegisterAll();
            Directory = IoPath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Directory);
            Assert.True(EditorProject.Create(Directory, "Watched").IsOk);
            EditorProject? project = EditorProject.Open(Directory);
            Assert.NotNull(project);
            Project = project;
            OutsideMount = new NativeFileSystem(
                IoPath.Join(Directory, ProjectLayout.ContentDir));
            Outside = new ContentDatabase(OutsideMount, Project.SourceDb.Serializers,
                ProjectLayout.SourceAssetExtension);
            TypeName = typeof(TestMaterial).FullName!;
        }

        public string Directory { get; }

        public EditorProject Project { get; }

        public NativeFileSystem OutsideMount { get; }

        public ContentDatabase Outside { get; }

        public string TypeName { get; }

        /// Writes "group/name" from outside, a record of its own or one it wrote before; the
        /// shininess decides the envelope's size, so each write can be told from the last.
        public Guid WriteOutside(string group, string name, int shininess)
        {
            Instance? instance = Outside.RootGroup.CreateGroup(group)?
                .CreateInstance(name, TypeName);
            Assert.NotNull(instance);
            Assert.True(instance.WriteObject(new TestMaterial { Shininess = shininess }).IsOk);
            return instance.Id;
        }

        /// A file under Content/, by its mount relative path.
        public string ContentPath(string relative) =>
            IoPath.Join(Directory, ProjectLayout.ContentDir, relative);

        /// Deletes a file under Content/ from outside.
        public void DeleteOutside(string relative) => File.Delete(ContentPath(relative));

        public void Dispose()
        {
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Directory);
        }
    }
}

/// THE SERIALIZABLE REGISTRY IS PROCESS WIDE, and these cases register this suite's own test type
/// into it while a database reads and writes through it; the cook service's own case runs a worker
/// over the same databases. One at a time, as the engine's own content suites do.
[CollectionDefinition("EditorProjectContent", DisableParallelization = true)]
public sealed class EditorProjectContentCollection;
