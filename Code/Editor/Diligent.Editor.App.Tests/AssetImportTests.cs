using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using Thread = System.Threading.Thread;

namespace Diligent.Editor.App.Tests;

/// An asset made from a file of its own, as a texture or a sound is.
[Serialized]
public sealed partial class PaintAsset : Asset
{
}

/// Importing files over a scratch project and importers of the test's own: a file no importer
/// takes left out, said; each file described with what it would create, a previous import's
/// choices laid over it; another importer chosen describing it again; the import waiting for a
/// file kept, saying why; the commit creating what is kept under the names chosen; and a file that
/// needs no review. Then a heavy file read on a worker, a read for a replaced importer or a closed
/// window let go, a failed read; the bulk writes flushed on a worker before the editor is told;
/// the cook of the group asked for; and an import waiting for a cook, its group found again when
/// it runs. A name another asset holds: one of another type waits for a rename, another file's of
/// its type for Replace or Keep both.
public class AssetImportTests
{
    /// A file nothing takes is left out and said, an import of nothing but such files is none;
    /// each file is described; the commit makes what is kept, named as chosen, once; and again
    /// into the same group the previous choice is laid over the plan, in another group not, until
    /// the import moves back.
    [Fact]
    public void AFileNothingTakesIsLeftOutEachIsDescribedTheCommitMakesWhatIsKept()
    {
        using Bed bed = new Bed("scratch_asset_import_commit");
        AssetImport.Session? session = bed.Import.Begin(
            ["/somewhere/box.crate", "/somewhere/notes.txt"], bed.Top);
        Assert.NotNull(session);
        Assert.Single(session.Files);
        Assert.Equal("Nothing imports notes.txt.", bed.LastSaid);

        AssetImport.File crate = session.Files[0];
        Assert.Equal("box.crate", crate.Name);
        Assert.Equal(AssetImport.FileState.Ready, crate.State);
        Assert.Equal(2, crate.Plan.Entries.Count);

        StringBuilder why = new StringBuilder();
        Assert.True(AssetImport.CanImport(session, why));
        Assert.Equal("Into Content.", why.ToString());
        Assert.False(AssetImport.NeedsNoReview(session));

        // The body renamed, the material left out.
        crate.Plan.Entries[0].TargetName = "Kept";
        crate.Plan.Entries[1].Enabled = false;
        Assert.True(bed.Import.Commit(session));

        Instance? kept = bed.Top.GetInstance("Kept");
        Assert.NotNull(kept);
        Assert.Null(bed.Top.GetInstance("Body"));
        Assert.Null(bed.Top.GetInstance("Paint"));
        Assert.Equal("Imported Kept (Paint).", bed.LastSaid);
        Assert.Single(bed.Told);
        Assert.Equal(kept.Id, bed.Told[0]);
        Assert.False(bed.Import.Commit(session), "an import runs once");
        Assert.Single(bed.Told);

        // Nothing left: no import.
        Assert.Null(bed.Import.Begin(["/somewhere/notes.txt"], bed.Top));

        // Again into the same group: the previous choice laid over the plan.
        AssetImport.Session? again = bed.Import.Begin(["/somewhere/box.crate"], bed.Top);
        Assert.NotNull(again);
        Assert.Equal("Hull", again.Files[0].Plan.Entries[0].TargetName);

        // Into another group: nothing there to lay over, until the import moves back.
        Group town = bed.Top.CreateGroup("Town")!;
        AssetImport.Session? elsewhere = bed.Import.Begin(["/somewhere/box.crate"], town);
        Assert.NotNull(elsewhere);
        Assert.Equal("Body", elsewhere.Files[0].Plan.Entries[0].TargetName);

        _ = why.Clear();
        Assert.True(AssetImport.CanImport(elsewhere, why));
        Assert.Equal("Into Town.", why.ToString());
        bed.Import.SetGroup(elsewhere, bed.Top);
        Assert.Equal("Hull", elsewhere.Files[0].Plan.Entries[0].TargetName);
        Assert.Same(bed.Top, bed.Import.GroupOf(elsewhere));
    }

    /// Another importer describes the file again; the import waits while nothing is kept; one file
    /// with one importer, no options and no plan needs no review and imports at once, but not two
    /// files, two importers, or options with a toggle.
    [Fact]
    public void AnotherImporterDescribesTheFileAgainTheImportWaitsForAFileKept()
    {
        using Bed bed = new Bed("scratch_asset_import_choice", true);
        AssetImport.Session? session = bed.Import.Begin(["/somewhere/box.crate"], bed.Top);
        Assert.NotNull(session);

        AssetImport.File file = session.Files[0];
        Assert.Equal(2, file.Importers.Count);
        Assert.Equal("Paint", file.Plan.Entries[1].SourceName);
        bed.Import.SetImporter(session, 0, 1);
        Assert.Equal("Varnish", file.Importer!.Label);
        Assert.Equal(2, file.Plan.Entries.Count);
        Assert.Equal("Varnish", file.Plan.Entries[1].SourceName);

        file.Kept = false;
        StringBuilder why = new StringBuilder();
        Assert.False(AssetImport.CanImport(session, why));
        Assert.Equal("No file is kept.", why.ToString());
        Assert.False(bed.Import.Commit(session));
        Assert.Null(bed.Top.GetInstance("Body"));

        AssetImport.Session? quick = bed.Import.Begin(["/somewhere/player.as"], bed.Top);
        Assert.NotNull(quick);
        Assert.True(AssetImport.NeedsNoReview(quick));
        Assert.True(bed.Import.Commit(quick));
        Assert.NotNull(bed.Top.GetInstance("Player"));

        AssetImport.Session? two = bed.Import.Begin(
            ["/somewhere/a.as", "/somewhere/b.as"], bed.Top);
        Assert.NotNull(two);
        Assert.False(AssetImport.NeedsNoReview(two), "two files are reviewed");

        _ = why.Clear();
        Assert.True(AssetImport.CanImport(two, why));
        Assert.Equal("2 of 2 files into Content.", why.ToString());
        two.Files[1].Kept = false;

        _ = why.Clear();
        Assert.True(AssetImport.CanImport(two, why));
        Assert.Equal("1 of 2 files into Content.", why.ToString());

        AssetImport.Session? chosen = bed.Import.Begin(["/somewhere/hud.ui"], bed.Top);
        Assert.NotNull(chosen);
        Assert.False(AssetImport.NeedsNoReview(chosen), "two importers take it: one is chosen");

        AssetImport.Session? toggled = bed.Import.Begin(["/somewhere/game.cfg"], bed.Top);
        Assert.NotNull(toggled);
        Assert.IsType<ToggledOptions>(toggled.Files[0].Options);
        Assert.False(AssetImport.NeedsNoReview(toggled), "its options are reviewed");
        Assert.True(((ToggledOptions)toggled.Files[0].Options!).Flip, "its defaults stand");

        // The importer sets a file's options up before the window shows them.
        AssetImport.Session? off = bed.Import.Begin(["/somewhere/off.cfg"], bed.Top);
        Assert.NotNull(off);
        Assert.False(((ToggledOptions)off.Files[0].Options!).Flip, "set up for this file");
    }

    /// A heavy file is read on a worker, the import waiting, saying so; another importer chosen
    /// meanwhile lets the first read go and describes from its own; a read for a closed window is
    /// let go; a file that could not be read is said, left out, and waits the import when kept.
    [Fact]
    public void AHeavyFileIsReadOnAWorkerAReadForAReplacedImporterOrAClosedWindowIsLetGo()
    {
        using Bed bed = new Bed("scratch_asset_import_read", true, true);
        AssetImport.Session? session = bed.Import.Begin(["/somewhere/rock.mesh"], bed.Top);
        Assert.NotNull(session);

        AssetImport.File file = session.Files[0];
        Assert.Equal(AssetImport.FileState.Reading, file.State);

        StringBuilder why = new StringBuilder();
        Assert.False(AssetImport.CanImport(session, why));
        Assert.Equal("Reading rock.mesh...", why.ToString());
        Assert.False(bed.Import.Commit(session));

        int changed = 0;
        session.OnChanged = index => changed++;

        // Baked: Raw's read, already asked, is stale.
        bed.Import.SetImporter(session, 0, 1);
        Assert.Equal(AssetImport.FileState.Reading, file.State);
        Assert.True(bed.PumpUntil(() => file.State != AssetImport.FileState.Reading));
        Assert.Equal(AssetImport.FileState.Ready, file.State);
        Assert.Equal(1, bed.Raw.Prepares);
        Assert.Equal(1, bed.Baked!.Prepares);
        Assert.Equal(0, bed.Raw.DescribedFromItsRead);
        Assert.Equal(0, bed.Raw.DescribedFromAnotherRead);
        Assert.Equal(1, bed.Baked.DescribedFromItsRead);
        Assert.Equal(0, bed.Baked.DescribedFromAnotherRead);
        Assert.NotNull(file.Prepared);
        Assert.Equal("Baked", file.Plan.Entries[1].SourceName);
        Assert.Equal(1, changed);

        _ = why.Clear();
        Assert.True(AssetImport.CanImport(session, why));
        Assert.Equal("Into Content.", why.ToString());

        // The window went before the read arrived: the read is let go, nothing told.
        AssetImport.Session? closed = bed.Import.Begin(["/somewhere/stone.mesh"], bed.Top);
        Assert.NotNull(closed);

        int heard = 0;
        closed.OnChanged = index => heard++;
        closed.Closed = true;

        AssetImport.File closedFile = closed.Files[0];
        Assert.True(bed.PumpUntil(() => bed.Tasks!.InFlight == 0));
        Assert.Equal(AssetImport.FileState.Reading, closedFile.State);
        Assert.Null(closedFile.Prepared);
        Assert.Equal(0, heard);

        // A file that could not be read: said, left out; kept again, the import waits.
        AssetImport.Session? broken = bed.Import.Begin(["/somewhere/broken.bad"], bed.Top);
        Assert.NotNull(broken);

        AssetImport.File bad = broken.Files[0];
        Assert.True(bed.PumpUntil(() => bad.State != AssetImport.FileState.Reading));
        Assert.Equal(AssetImport.FileState.Failed, bad.State);
        Assert.False(bad.Kept);
        Assert.Equal("broken.bad could not be read (see the Console).", bed.LastSaid);

        _ = why.Clear();
        Assert.False(AssetImport.CanImport(broken, why));
        Assert.Equal("No file is kept.", why.ToString());
        bad.Kept = true;

        _ = why.Clear();
        Assert.False(AssetImport.CanImport(broken, why));
        Assert.Equal("broken.bad could not be read: leave it out.", why.ToString());
    }

    /// The import runs under the plan with what the worker read, its bulk write flushed on a
    /// worker, and only then is the editor told; without jobs everything runs here, the importer
    /// writing inline.
    [Fact]
    public void TheImportRunsUnderItsPlanItsBulkWritesFlushedOnAWorkerBeforeTheEditorIsTold()
    {
        using (Bed bed = new Bed("scratch_asset_import_flush", false, true))
        {
            AssetImport.Session? session = bed.Import.Begin(["/somewhere/rock.mesh"], bed.Top);
            Assert.NotNull(session);

            AssetImport.File file = session.Files[0];
            Assert.True(bed.PumpUntil(() => file.State != AssetImport.FileState.Reading));
            file.Plan.Entries[0].TargetName = "Boulder";
            Assert.True(bed.Import.Commit(session));

            Instance? boulder = bed.Top.GetInstance("Boulder");
            Assert.NotNull(boulder);
            Assert.True(bed.Raw.ImportSawItsRead, "imported from what the worker read");
            Assert.True(bed.Raw.ImportGotWrites);
            Assert.Empty(bed.Told);
            Assert.True(bed.PumpUntil(() => bed.Told.Count != 0));
            Assert.Equal(boulder.Id, bed.Told[0]);
            Assert.Equal("Imported Boulder (Raw).", bed.LastSaid);
            Assert.NotEqual(0, bed.Raw.FlushThread);
            Assert.NotEqual(Environment.CurrentManagedThreadId, bed.Raw.FlushThread);

            IStream? bulk = boulder.ReadData("bulk");
            Assert.NotNull(bulk);
            Assert.Equal(1, bulk.Size());
            (bulk as IDisposable)?.Dispose();
        }

        using Bed inline = new Bed("scratch_asset_import_inline");
        AssetImport.Session? once = inline.Import.Begin(["/somewhere/rock.mesh"], inline.Top);
        Assert.NotNull(once);
        Assert.Equal(AssetImport.FileState.Ready, once.Files[0].State);
        Assert.Equal(0, inline.Raw.Prepares);
        Assert.True(inline.Import.Commit(once));
        Assert.False(inline.Raw.ImportGotWrites, "no jobs: the importer writes inline");
        Assert.Single(inline.Told);
    }

    /// While a cook reads the databases the import waits, said, nothing made; once the cook is
    /// idle it runs into its group, found again by its key, and the group's assets are cooked. A
    /// group deleted meanwhile is never reached: said, nothing made; and an import into a group
    /// already gone is refused, saying so.
    [Fact]
    public void AnImportWaitsForACookThenRunsIntoItsGroupAndTheGroupIsCooked()
    {
        using (Bed bed = new Bed("scratch_asset_import_cook", false, false, true))
        {
            Group town = bed.Top.CreateGroup("Town")!;
            AssetImport.Session? session = bed.Import.Begin(["/somewhere/box.crate"], town);
            Assert.NotNull(session);
            bed.Locked = true;
            Assert.True(bed.Import.Commit(session));
            Assert.Equal("The import waits for the cook to finish.", bed.LastSaid);
            Assert.Null(town.GetInstance("Body"));
            Assert.Empty(bed.Told);
            Assert.False(bed.Cook!.IsCooking);

            bed.Locked = false;
            bed.Cook.Update();
            Assert.NotNull(town.GetInstance("Body"));
            Assert.NotNull(town.GetInstance("Paint"));
            Assert.Single(bed.Told);
            Assert.True(bed.Cook.IsCooking, "the group's assets asked for");
        }

        using Bed gone = new Bed("scratch_asset_import_gone", false, false, true);
        Group doomed = gone.Top.CreateGroup("Town")!;
        AssetImport.Session? session2 = gone.Import.Begin(["/somewhere/box.crate"], doomed);
        Assert.NotNull(session2);
        gone.Locked = true;
        Assert.True(gone.Import.Commit(session2));
        Assert.True(gone.Project.SourceDb.DeleteGroup(doomed).IsOk);
        gone.Locked = false;
        gone.Cook!.Update();
        Assert.Equal("box.crate was not imported: its group is gone.", gone.LastSaid);
        Assert.Empty(gone.Told);
        Assert.Null(gone.Top.GetInstance("Body"));

        Group market = gone.Top.CreateGroup("Market")!;
        AssetImport.Session? late = gone.Import.Begin(["/somewhere/box.crate"], market);
        Assert.NotNull(late);
        Assert.True(gone.Project.SourceDb.DeleteGroup(market).IsOk);
        Assert.Null(gone.Import.GroupOf(late));
        Assert.False(gone.Import.Commit(late));
        Assert.Equal("The group the import goes in is gone: choose another.", gone.LastSaid);
        Assert.False(late.Committed, "it can go elsewhere");
    }

    [Fact]
    public void ANameAnotherAssetHoldsWaitsAnotherTypeForARenameAnothersForReplaceOrKeepBoth()
    {
        using Bed bed = new Bed("scratch_asset_import_clash");
        Assert.NotNull(bed.Top.CreateInstance("menu", "Tests.ImportedThing"));

        StringBuilder why = new StringBuilder();

        // A "SheetThing" named menu over an ImportedThing: said, no import, and no import at once
        // either.
        AssetImport.Session? other = bed.Import.Begin(["/somewhere/menu.sheet"], bed.Top);
        Assert.NotNull(other);

        ImportClash clash = new ImportClash();
        AssetImport.ClashOf(other, other.Files[0], clash);
        Assert.Equal(ImportClashKind.OtherType, clash.Kind);
        Assert.False(AssetImport.CanImport(other, why));
        Assert.Contains("already a Tests.ImportedThing", why.ToString(),
            StringComparison.OrdinalIgnoreCase);
        Assert.False(AssetImport.NeedsNoReview(other));

        // No choice lets another type through.
        other.Files[0].OnConflict = ImportConflictChoice.Replace;
        Assert.False(AssetImport.CanImport(other, why.Clear()));

        // Renamed: free.
        other.Files[0].Plan.Entries[0].TargetName = "menu sheet";
        Assert.True(AssetImport.CanImport(other, why.Clear()));

        // An ImportedThing named menu that another file made: waits for the user's choice.
        AssetImport.Session? same = bed.Import.Begin(["/elsewhere/menu.thing"], bed.Top);
        Assert.NotNull(same);
        AssetImport.ClashOf(same, same.Files[0], clash);
        Assert.Equal(ImportClashKind.SameType, clash.Kind);
        Assert.False(AssetImport.CanImport(same, why.Clear()));
        Assert.Contains("replace it, or keep both", why.ToString(),
            StringComparison.OrdinalIgnoreCase);
        same.Files[0].OnConflict = ImportConflictChoice.KeepBoth;
        Assert.True(AssetImport.CanImport(same, why.Clear()));
    }

    /// An import records its settings with its asset; a reimport takes the asset's file, its group
    /// and those settings; an asset made from no file of its own cannot be reimported, and says
    /// so.
    [Fact]
    public void AnImportRecordsItsSettingsAReimportTakesTheAssetsFileAndThoseSettings()
    {
        using Bed bed = new Bed("scratch_asset_import_reimport");
        string file = CorePath.Join(bed.Project.SourcesRoot(), "wall.paint");
        Assert.True(FileSystem.WriteFile(file, "p"u8).IsOk);

        AssetImport.Session? session = bed.Import.Begin([file], bed.Top);
        Assert.NotNull(session);
        ((PaintOptions)session.Files[0].Options!).Glossy = true;
        Assert.True(bed.Import.Commit(session));

        Instance? wall = bed.Top.GetInstance("wall");
        Assert.NotNull(wall);
        Assert.Equal("Glossy=true\n", ImportPaths.RecordedImportSettings(wall));

        // Reimported: the same file into the same group, glossy as before.
        AssetImport.Session? again = bed.Import.BeginReimport(wall.Id, out string why);
        Assert.True(again != null, why);
        Assert.Single(again.Files);
        Assert.Equal(file, again.Files[0].Path);
        Assert.Equal(GroupPicker.KeyOf(bed.Top), again.GroupKey);
        Assert.True(((PaintOptions)again.Files[0].Options!).Glossy, "as it was imported");

        // An asset made from no file of its own cannot be: it says so.
        Instance? loose = bed.Top.CreateInstance("Loose", "Tests.ImportedThing");
        Assert.NotNull(loose);
        Assert.Null(bed.Import.BeginReimport(loose.Id, out why));
        Assert.Contains("was not imported from a file of its own", why,
            StringComparison.Ordinal);
    }

    /// A changed setting describes the file again, keeping the choices made on its plan.
    [Fact]
    public void AChangedSettingDescribesTheFileAgainKeepingTheChoicesMadeOnItsPlan()
    {
        using Bed bed = new Bed("scratch_asset_import_refresh");
        AssetImport.Session? session = bed.Import.Begin(["/somewhere/box.kit"], bed.Top);
        Assert.NotNull(session);

        AssetImport.File file = session.Files[0];
        Assert.Single(file.Plan.Entries);

        // Renamed in the window.
        file.Plan.Entries[0].TargetName = "Hull";
        ((KitOptions)file.Options!).WithLid = true;
        bed.Import.RefreshPlan(session, 0);
        Assert.Equal(2, file.Plan.Entries.Count);
        Assert.Equal("Hull", file.Plan.Entries[0].TargetName);
        Assert.Equal("Lid", file.Plan.Entries[1].SourceName);

        // Off again: the lid goes, the rename stays.
        ((KitOptions)file.Options!).WithLid = false;
        bed.Import.RefreshPlan(session, 0);
        Assert.Single(file.Plan.Entries);
        Assert.Equal("Hull", file.Plan.Entries[0].TargetName);
    }

    /// A lid, or not.
    internal sealed class KitOptions : ImportOptions
    {
        [DisplayName("With lid")]
        public bool WithLid;
    }

    /// Takes ".kit": a body, and a lid when its setting says so (a plan that follows a setting).
    private sealed class KitImporter : IFileImporter
    {
        public string Label => "Kit";

        public bool Accepts(string ext) => ext == "kit";

        public ImportOptions? CreateOptions() => new KitOptions();

        public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
            ImportPlan outPlan)
        {
            outPlan.Add(new ImportPlanEntry(ImportResourceKind.Mesh, "Body", "Body"));
            if ((options is KitOptions kit) && kit.WithLid)
            {
                outPlan.Add(new ImportPlanEntry(ImportResourceKind.Mesh, "Lid", "Lid"));
            }
        }

        public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
            ImportOptions? options, object? prepared,
            List<DeferredImportWrite>? deferredWrites) =>
            Result<Instance>.Fail(ErrorCode.NotSupported);
    }

    /// One setting, so a reimport has something to take back.
    internal sealed class PaintOptions : ImportOptions
    {
        public bool Glossy;
    }

    /// Takes ".paint": one PaintAsset naming its file, with a setting.
    private sealed class PaintImporter : IFileImporter
    {
        public string Label => "Paint";

        public bool Accepts(string ext) => ext == "paint";

        public ImportOptions? CreateOptions() => new PaintOptions();

        public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
            ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
        {
            string fileName = new string(ImportPaths.FileNameOf(sourcePath));
            Instance? made = group.CreateInstance(new string(ImportPaths.StemOf(fileName)),
                typeof(PaintAsset).FullName!);
            if (made == null)
            {
                return Result<Instance>.Fail(ErrorCode.InvalidArgument);
            }

            PaintAsset asset = new PaintAsset
            {
                FileName = new SourcePath(fileName),
            };

            return made.WriteObject(asset).IsOk
                ? made
                : Result<Instance>.Fail(ErrorCode.InvalidArgument);
        }
    }

    /// A single-asset importer of `ext` making a `typeName` asset (the clash check's input).
    private sealed class SingleImporter : IFileImporter
    {
        private readonly string m_ext;
        private readonly string m_type;

        internal SingleImporter(string ext, string typeName)
        {
            m_ext = ext;
            m_type = typeName;
        }

        public string Label => m_ext;

        public bool Accepts(string ext) => ext == m_ext;

        public string AssetTypeName(string sourcePath) => m_type;

        public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
            ImportPlan outPlan) => ImportPaths.SingleAssetPlan(sourcePath, outPlan);

        public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
            ImportOptions? options, object? prepared,
            List<DeferredImportWrite>? deferredWrites) =>
            Result<Instance>.Fail(ErrorCode.NotSupported);
    }

    /// Takes ".crate": would make a mesh and a material, each kept or not and named as chosen.
    private sealed class CrateImporter : IFileImporter
    {
        private readonly string m_label;

        internal CrateImporter(string label) => m_label = label;

        public string Label => m_label;

        public bool Accepts(string ext) => ext == "crate";

        public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
            ImportPlan outPlan)
        {
            outPlan.Add(new ImportPlanEntry(ImportResourceKind.Mesh, "Body", "Body"));
            outPlan.Add(new ImportPlanEntry(ImportResourceKind.Material, m_label, m_label));
        }

        public void StoredSelection(Group? group, string sourcePath, ImportPlan outPlan)
        {
            // A previous import here renamed the body.
            if (group?.GetInstance("Kept") != null)
            {
                outPlan.Add(new ImportPlanEntry(ImportResourceKind.Mesh, "Body", "Hull"));
            }
        }

        public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
            ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
        {
            Instance? primary = null;
            Make(group, options, ImportResourceKind.Mesh, "Body", ref primary);
            Make(group, options, ImportResourceKind.Material, m_label, ref primary);
            return (primary != null)
                ? primary
                : Result<Instance>.Fail(ErrorCode.InvalidArgument);
        }

        private static void Make(Group group, ImportOptions? options, ImportResourceKind kind,
            string source, ref Instance? primary)
        {
            if ((options != null) && !options.SelectionEnabled(kind, source))
            {
                return;
            }

            Instance? made = group.CreateInstance(
                (options != null) ? options.SelectionName(kind, source) : source,
                "Tests.Imported");
            primary ??= made;
        }
    }

    /// No options and nothing to review: one instance of its name.
    private sealed class ScriptImporter : IFileImporter
    {
        private readonly string m_label;
        private readonly string m_ext;
        private readonly string m_makes;

        internal ScriptImporter(string label, string ext, string makes)
        {
            m_label = label;
            m_ext = ext;
            m_makes = makes;
        }

        public string Label => m_label;

        public bool Accepts(string ext) => ext == m_ext;

        public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
            ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
        {
            Instance? made = group.CreateInstance(m_makes, "Tests.Imported");
            return (made != null) ? made : Result<Instance>.Fail(ErrorCode.InvalidArgument);
        }
    }

    /// One setting, so a file with it is reviewed though it plans nothing.
    internal sealed class ToggledOptions : ImportOptions
    {
        public bool Flip = true;
    }

    /// Takes ".cfg": options with a toggle, no plan; a file named "off" starts with it off.
    private sealed class ToggledImporter : IFileImporter
    {
        public string Label => "Config";

        public bool Accepts(string ext) => ext == "cfg";

        public ImportOptions? CreateOptions() => new ToggledOptions();

        public void InitializeOptions(string sourcePath, ImportOptions options)
        {
            if (options is ToggledOptions toggled)
            {
                toggled.Flip = !sourcePath.EndsWith("off.cfg", StringComparison.Ordinal);
            }
        }

        public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
            ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
        {
            Instance? made = group.CreateInstance("Config", "Tests.Imported");
            return (made != null) ? made : Result<Instance>.Fail(ErrorCode.InvalidArgument);
        }
    }

    /// What a heavy importer's worker read: whose read it was.
    private sealed class Payload
    {
        internal string From { get; set; } = string.Empty;
    }

    /// A heavy importer: its file read on a worker (or failing to be), described from what was
    /// read, a body and a material named after it; its import parks one bulk write when it may,
    /// recording the thread that ran it.
    private sealed class HeavyImporter : IFileImporter
    {
        private readonly string m_label;
        private readonly string m_ext;
        private readonly bool m_fails;

        internal HeavyImporter(string label, string ext, bool fails = false)
        {
            m_label = label;
            m_ext = ext;
            m_fails = fails;
        }

        /// Worker written, main read after the job's completion.
        internal int Prepares { get; private set; }

        internal int DescribedFromItsRead { get; private set; }

        internal int DescribedFromAnotherRead { get; private set; }

        internal bool ImportSawItsRead { get; private set; }

        internal bool ImportGotWrites { get; private set; }

        internal int FlushThread { get; private set; }

        public string Label => m_label;

        public bool WantsWorkerPrepare => true;

        public bool Accepts(string ext) => ext == m_ext;

        public object? PrepareOnWorker(string sourcePath)
        {
            Prepares++;
            return m_fails ? null : new Payload { From = m_label };
        }

        public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
            ImportPlan outPlan)
        {
            if (prepared is Payload payload)
            {
                if (payload.From == m_label)
                {
                    DescribedFromItsRead++;
                }
                else
                {
                    DescribedFromAnotherRead++;
                }
            }

            outPlan.Add(new ImportPlanEntry(ImportResourceKind.Mesh, "Body", "Body"));
            outPlan.Add(new ImportPlanEntry(ImportResourceKind.Material, m_label, m_label));
        }

        public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
            ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
        {
            ImportSawItsRead = (prepared is Payload payload) && (payload.From == m_label);
            ImportGotWrites = deferredWrites != null;

            Instance? instance = group.CreateInstance(
                (options != null) ? options.SelectionName(ImportResourceKind.Mesh, "Body")
                    : "Body",
                "Tests.Imported");
            if (instance == null)
            {
                return Result<Instance>.Fail(ErrorCode.InvalidArgument);
            }

            if (deferredWrites != null)
            {
                DeferredImportWrite write = new DeferredImportWrite
                {
                    Instance = instance,
                    StreamName = "bulk",
                    Produce = bytes =>
                    {
                        FlushThread = Environment.CurrentManagedThreadId;
                        bytes.Add(7);
                        return Result.Ok;
                    },
                };

                deferredWrites.Add(write);
            }

            return instance;
        }
    }

    /// A scratch project open in an editor context, its importers registered: Paint (".crate"),
    /// Script (".as"), Document and Layout (both ".ui"), Config (".cfg"), Raw (".mesh", heavy) and
    /// Broken (".bad", heavy, its read failing); with `second`, Varnish (".crate") and Baked
    /// (".mesh", heavy) after them. The notices in Said, the imported primaries the editor was
    /// told of in Told. With a pool (`withJobs`) a heavy file is read and the bulk written on a
    /// worker; with a cook over no builders (`withCook`), its mutation lock the bed's Locked.
    private sealed class Bed : IDisposable
    {
        private readonly string m_dir;

        internal Bed(string dir, bool second = false, bool withJobs = false,
            bool withCook = false)
        {
            EditorAppTestSerializables.RegisterAll();
            m_dir = dir;
            _ = FileSystem.RemoveDirectoryRecursive(m_dir);
            Assert.True(EditorProject.Create(m_dir, "Import").IsOk);

            EditorProject? project = EditorProject.Open(m_dir);
            Assert.NotNull(project);
            Project = project;
            Top = Project.SourceDb.RootGroup;
            Context.SetProject(Project);
            Context.OnNotice = (kind, message) => Said.Add(message);
            Context.AddImportListener((instance, options) => Told.Add(instance.Id));

            ImporterRegistry importers = Context.Importers;
            importers.Register(new CrateImporter("Paint"));
            importers.Register(new ScriptImporter("Script", "as", "Player"));
            importers.Register(new ScriptImporter("Document", "ui", "Hud"));
            importers.Register(new ScriptImporter("Layout", "ui", "Hud"));
            importers.Register(new ToggledImporter());
            importers.Register(new PaintImporter());
            importers.Register(new KitImporter());
            Raw = new HeavyImporter("Raw", "mesh");
            importers.Register(Raw);
            importers.Register(new HeavyImporter("Broken", "bad", true));
            importers.Register(new SingleImporter("sheet", "Tests.SheetThing"));
            importers.Register(new SingleImporter("thing", "Tests.ImportedThing"));
            if (second)
            {
                importers.Register(new CrateImporter("Varnish"));
                Baked = new HeavyImporter("Baked", "mesh");
                importers.Register(Baked);
            }

            if (withJobs)
            {
                Tasks = new TaskPool(2);
                Lane = Tasks.CreateLane("Build");
            }

            if (withCook)
            {
                Builders = new BuilderRegistry();
                Cook = new EditorCookService
                {
                    ExternalMutationLock = () => Locked,
                };

                Cook.Initialize(Project, Builders);
            }

            Import = new AssetImport(new AssetImportServices
            {
                Context = Context,
                Cook = Cook,
                Tasks = Tasks,
                Lane = Lane,
            });
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal BuilderRegistry? Builders { get; }

        internal EditorCookService? Cook { get; }

        internal TaskPool? Tasks { get; }

        internal TaskLane Lane { get; } = TaskLane.Shared;

        internal bool Locked { get; set; }

        internal AssetImport Import { get; }

        internal List<string> Said { get; } = [];

        internal List<Guid> Told { get; } = [];

        internal Group Top { get; }

        /// Borrowed: the context's registry owns them.
        internal HeavyImporter Raw { get; }

        internal HeavyImporter? Baked { get; }

        internal string LastSaid => (Said.Count == 0) ? string.Empty : Said[^1];

        /// The editor's frames, the services' pumps, until `done` holds; false when it never did.
        internal bool PumpUntil(Func<bool> done)
        {
            for (int i = 0; i < 5000; i++)
            {
                if (done())
                {
                    return true;
                }

                Tasks?.Pump();
                Cook?.Update();
                Thread.Sleep(1);
            }

            return done();
        }

        public void Dispose()
        {
            // The pool first (it drops what waits and joins what runs, no completion run), then
            // the cook, the context (its importers) before the project it borrows.
            Tasks?.Dispose();
            Cook?.Shutdown();
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(m_dir);
        }
    }
}
