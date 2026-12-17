using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// A tiny data asset for the creation case; its content is beside the point.
[Serialized]
public sealed partial class ProbeAsset
{
    public int Value = 7;
}

/// The editor host's operations over the REAL services on a scratch project: a cook is requested
/// through the cook service and answered not finished until its revision lands; an import runs
/// the two phase path (worker prepare, main thread placement, the deferred flush on the job
/// service) and lands its stream; an export cooks first and then runs the export job, whose
/// failure (no template here) reaches the re-entered call as the tool's error. Every step is
/// pumped the way the editor pumps: the services' Update, then the operation again.
public class EditorProjectOperationsTests
{
    [Fact]
    public void ACookRidesTheCookServiceUntilItsRevisionLands()
    {
        using Bench bench = new Bench("mcp_ops_cook");
        EditorProjectOperations ops = new EditorProjectOperations(bench.Seams());

        CookOutcome outcome = default;
        StringBuilder error = new StringBuilder();
        Assert.Equal(OperationStep.Finished,
            Drive(bench, call => ops.Cook(call, false, ref outcome, error), out int waited));

        // The first entry only requested; the worker answered later.
        Assert.True(waited >= 1);
        Assert.Equal(0, outcome.Planned);
        Assert.Equal(1ul, bench.Cook.Revision);

        // The state resets: a second cook starts a new wait rather than answering from the old.
        Assert.Equal(OperationStep.Finished,
            Drive(bench, call => ops.Cook(call, true, ref outcome, error), out waited));
        Assert.True(waited >= 1);
        Assert.Equal(2ul, bench.Cook.Revision);
    }

    /// A cook has threads of its own: it runs while other work has every thread of the shared pool.
    [Fact]
    public void ACookRunsWhileTheSharedPoolIsBusy()
    {
        using Bench bench = new Bench("mcp_ops_cook_busy");
        EditorProjectOperations ops = new EditorProjectOperations(bench.Seams());
        ThreadPool.GetMinThreads(out int threads, out _);
        using ManualResetEventSlim release = new ManualResetEventSlim();
        using CountdownEvent left = new CountdownEvent(threads * 2);
        for (int i = 0; i < threads * 2; i++)
        {
            _ = ThreadPool.UnsafeQueueUserWorkItem(_ =>
            {
                release.Wait(CancellationToken.None);
                _ = left.Signal();
            }, null);
        }

        CookOutcome outcome = default;
        StringBuilder error = new StringBuilder();
        OperationStep step;
        try
        {
            step = Drive(bench, call => ops.Cook(call, false, ref outcome, error), out _);
        }
        finally
        {
            release.Set();
            left.Wait(TestContext.Current.CancellationToken);
        }

        Assert.Equal(OperationStep.Finished, step);
    }

    [Fact]
    public void AnImportRunsTheTwoPhasePathAndLandsItsStream()
    {
        using Bench bench = new Bench("mcp_ops_import");
        EditorProjectOperationsSeams seams = bench.Seams();

        // The host's after-import effects (a model's prefab, the cook, the browser) run once per
        // finished import, over its primary, and never for a failed one.
        int afterImports = 0;
        Guid lastImported = Guid.Empty;
        seams.OnImported = (primary, options) =>
        {
            afterImports++;
            lastImported = primary.Id;
        };

        EditorProjectOperations ops = new EditorProjectOperations(seams);
        TwoPhaseImporter importer = new TwoPhaseImporter(true);
        ImportRequest request = new ImportRequest
        {
            Source = "anything.two",
            Importer = importer,
        };

        ImportOutcome outcome = new ImportOutcome();
        StringBuilder error = new StringBuilder();
        Assert.Equal(OperationStep.Finished,
            Drive(bench, call => ops.Import(call, request, outcome, error), out int waited));

        // The prepare job, then the flush job, each landed through a pump.
        Assert.True(waited >= 2);
        Assert.Equal(1, importer.Prepares);
        Assert.Equal(1, importer.Imports);
        Assert.True(importer.SawPrepared);
        Assert.Equal("anything", outcome.Name);

        // The bulk write reached the instance's stream.
        Instance? instance = bench.Project.SourceDb.GetInstance(outcome.Id);
        Assert.NotNull(instance);

        IStream? bulk = instance.ReadData("bulk");
        Assert.NotNull(bulk);
        Assert.Equal(2, bulk.Size());
        (bulk as IDisposable)?.Dispose();
        Assert.Equal(1, afterImports);
        Assert.Equal(outcome.Id, lastImported);

        // An inline importer (no worker prepare) places at once and still flushes on the job.
        TwoPhaseImporter inlineImporter = new TwoPhaseImporter(false);
        request.Importer = inlineImporter;
        Assert.Equal(OperationStep.Finished,
            Drive(bench, call => ops.Import(call, request, outcome, error), out waited));
        Assert.Equal(0, inlineImporter.Prepares);
        Assert.False(inlineImporter.SawPrepared);

        // A placement failure is the tool's error, and the state is clean for the next call.
        TwoPhaseImporter failing = new TwoPhaseImporter(false, true);
        request.Importer = failing;
        Assert.Equal(OperationStep.Failed,
            Drive(bench, call => ops.Import(call, request, outcome, error), out waited));
        Assert.StartsWith("import of 'anything.two' failed", error.ToString(),
            StringComparison.Ordinal);
        Assert.Equal(2, afterImports);

        _ = error.Clear();
        request.Importer = inlineImporter;
        Assert.Equal(OperationStep.Finished,
            Drive(bench, call => ops.Import(call, request, outcome, error), out waited));
    }

    /// Two agents' imports at once: each call keeps its own progress, so they interleave through
    /// their phases and each lands its own asset. An import whose caller left mid-read ends with
    /// its call, the running job keeping what it shares.
    [Fact]
    public void TwoImportsInFlightEachLandTheirOwnAsset()
    {
        using Bench bench = new Bench("mcp_ops_import_two");
        EditorProjectOperations ops = new EditorProjectOperations(bench.Seams());
        TwoPhaseImporter importer = new TwoPhaseImporter(true);

        ImportRequest request = new ImportRequest
        {
            Source = "anything.two",
            Importer = importer,
        };

        ImportRequest other = request;
        other.Source = "other.two";

        ToolCall first = new ToolCall();
        ToolCall second = new ToolCall();
        ImportOutcome firstOutcome = new ImportOutcome();
        ImportOutcome secondOutcome = new ImportOutcome();
        StringBuilder error = new StringBuilder();
        OperationStep firstStep = OperationStep.NotYet;
        OperationStep secondStep = OperationStep.NotYet;
        for (int i = 0; i < 5000; i++)
        {
            if (firstStep == OperationStep.NotYet)
            {
                firstStep = ops.Import(first, request, firstOutcome, error);
            }

            if (secondStep == OperationStep.NotYet)
            {
                secondStep = ops.Import(second, other, secondOutcome, error);
            }

            if ((firstStep != OperationStep.NotYet) && (secondStep != OperationStep.NotYet))
            {
                break;
            }

            bench.Pump();
        }

        Assert.Equal(OperationStep.Finished, firstStep);
        Assert.Equal(OperationStep.Finished, secondStep);
        Assert.Equal(2, importer.Prepares);
        Assert.Equal(2, importer.Imports);
        Assert.NotEqual(secondOutcome.Id, firstOutcome.Id);
        Assert.NotNull(bench.Project.SourceDb.GetInstance(firstOutcome.Id));
        Assert.NotNull(bench.Project.SourceDb.GetInstance(secondOutcome.Id));

        // Abandoned mid-read: the call goes, the job runs out on its own reference. The Beef
        // deleted the call object; here the server abandons it and nothing else holds it.
        ToolCall left = new ToolCall();
        Assert.Equal(OperationStep.NotYet, ops.Import(left, request, firstOutcome, error));
        left.State = null;

        for (int i = 0; i < 5000; i++)
        {
            if (bench.Tasks.InFlight == 0)
            {
                break;
            }

            bench.Pump();
        }

        bench.Pump();
        Assert.Equal(0, bench.Tasks.InFlight);
        Assert.Equal(2, importer.Imports);
    }

    [Fact]
    public void AnExportCooksFirstThenRunsTheJobWhoseFailureReachesTheCall()
    {
        using Bench bench = new Bench("mcp_ops_export");
        EditorProjectOperations ops = new EditorProjectOperations(bench.Seams());

        ExportPresetSet presets = new ExportPresetSet();
        ExportPresetsFile.Defaults(presets);
        Assert.NotEmpty(presets.Presets);

        ExportRequest request = new ExportRequest
        {
            Preset = presets.Presets[0],
            OutRoot = "mcp_ops_export/Dist",
        };

        ExportResult result = new ExportResult();
        StringBuilder error = new StringBuilder();

        // No template is installed here, so the job fails: after the cook landed and the job ran.
        Assert.Equal(OperationStep.Failed,
            Drive(bench, call => ops.Export(call, request, result, error), out int waited));
        Assert.StartsWith("export of preset '", error.ToString(), StringComparison.Ordinal);
        Assert.True(waited >= 2);

        // The export's cook went through the cook service.
        Assert.Equal(1ul, bench.Cook.Revision);
        Assert.False(bench.Tasks.IsLaneBusy(bench.Lane));
    }

    /// A creation never writes while a cook or an export holds the databases: it answers not
    /// finished and runs once they are free, then hands the new asset to the host's effects
    /// (OnCreated, the editor's default scene and cook request). A taken name is refused.
    [Fact]
    public void ACreationWaitsForTheDatabasesThenRunsTheHostsEffects()
    {
        EditorAppTestSerializables.RegisterAll();

        using Bench bench = new Bench("mcp_ops_create");
        EditorProjectOperationsSeams seams = bench.Seams();
        Instance? created = null;
        AssetCreator? seen = null;
        seams.OnCreated = (creator, instance) =>
        {
            seen = creator;
            created = instance;
        };

        EditorProjectOperations ops = new EditorProjectOperations(seams);
        AssetCreator probe = new AssetCreator("Probe", string.Empty, typeof(ProbeAsset),
            context => AssetCreator.CreateWritten(context.Target, context.NameOr("Probe"),
                typeof(ProbeAsset), new ProbeAsset()));

        // Held: a cook reads the databases.
        bool locked = true;
        bench.Cook.ExternalMutationLock = () => locked;

        CreateRequest request = new CreateRequest
        {
            Creator = probe,
            GroupPath = "Made",
            Name = "First",
        };

        CreateOutcome outcome = new CreateOutcome();
        StringBuilder error = new StringBuilder();
        ToolCall call = new ToolCall();
        Assert.Equal(OperationStep.NotYet, ops.Create(call, request, outcome, error));
        Assert.Null(created);

        locked = false;
        Assert.Equal(OperationStep.Finished, ops.Create(call, request, outcome, error));
        Assert.NotNull(created);
        Assert.Same(probe, seen);
        Assert.Equal("First", outcome.Name);
        Assert.Equal("Made/First", outcome.Path);

        _ = error.Clear();
        Assert.Equal(OperationStep.Failed,
            ops.Create(new ToolCall(), request, outcome, error));
        Assert.Contains("already exists", error.ToString(), StringComparison.Ordinal);
        bench.Cook.ExternalMutationLock = () => false;
    }

    /// A creation's name follows the New dialog's rule, so it is one file name.
    [Fact]
    public void ACreationsNameFollowsTheDialogsRule()
    {
        EditorAppTestSerializables.RegisterAll();

        using Bench bench = new Bench("mcp_ops_create_name");
        EditorProjectOperations ops = new EditorProjectOperations(bench.Seams());
        AssetCreator probe = new AssetCreator("Probe", string.Empty, typeof(ProbeAsset),
            context => AssetCreator.CreateWritten(context.Target, context.NameOr("Probe"),
                typeof(ProbeAsset), new ProbeAsset()));

        foreach (string bad in new[] { "../Escape", "/abs", "C:x", "Ends." })
        {
            CreateRequest request = new CreateRequest
            {
                Creator = probe,
                Name = bad,
            };

            CreateOutcome outcome = new CreateOutcome();
            StringBuilder error = new StringBuilder();
            Assert.Equal(OperationStep.Failed,
                ops.Create(new ToolCall(), request, outcome, error));
            Assert.NotEqual(0, error.Length);
        }
    }

    /// One call, re-entered after each pump until it answers, as the host's pump does; `waited`
    /// counts the not finished answers, the frames the caller waited.
    private static OperationStep Drive(Bench bench, Func<ToolCall, OperationStep> step,
        out int waited)
    {
        waited = 0;
        ToolCall call = new ToolCall();
        for (int i = 0; i < 5000; i++)
        {
            OperationStep result = step(call);
            if (result != OperationStep.NotYet)
            {
                return result;
            }

            waited++;
            bench.Pump();
        }

        return OperationStep.Failed;
    }

    /// A two phase importer: the worker "reads" the file into a payload, the main thread places
    /// the asset, and one deferred stream write carries the bulk.
    private sealed class TwoPhaseImporter : IFileImporter
    {
        private readonly bool m_worker;
        private readonly bool m_failPlacement;

        internal TwoPhaseImporter(bool worker, bool failPlacement = false)
        {
            m_worker = worker;
            m_failPlacement = failPlacement;
        }

        internal int Prepares { get; private set; }

        internal int Imports { get; private set; }

        internal bool SawPrepared { get; private set; }

        public string Label => "TwoPhase";

        public bool WantsWorkerPrepare => m_worker;

        public bool Accepts(string extension) => extension == "two";

        public object? PrepareOnWorker(string sourcePath)
        {
            Prepares++;
            return new object();
        }

        public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
            ImportOptions? options, object? prepared,
            List<DeferredImportWrite>? deferredWrites)
        {
            Imports++;
            SawPrepared = prepared != null;
            if (m_failPlacement)
            {
                return Result<Instance>.Fail(ErrorCode.InvalidArgument);
            }

            // Named after the file, so the same file again is a reimport, as a real importer's.
            int dot = sourcePath.IndexOf('.', StringComparison.Ordinal);
            Instance? instance = group.CreateInstance(
                (dot > 0) ? sourcePath[..dot] : sourcePath, "Tests.Blob");
            if (instance == null)
            {
                return Result<Instance>.Fail(ErrorCode.Unknown);
            }

            if (deferredWrites != null)
            {
                DeferredImportWrite write = new DeferredImportWrite
                {
                    Instance = instance,
                    StreamName = "bulk",
                };

                write.Owned.Add(7);
                write.Owned.Add(9);
                deferredWrites.Add(write);
            }

            return instance;
        }
    }

    /// Everything an operations object runs on, over a scratch project.
    private sealed class Bench : IDisposable
    {
        private readonly string m_dir;

        internal Bench(string leaf)
        {
            m_dir = leaf;
            _ = FileSystem.RemoveDirectoryRecursive(m_dir);
            Assert.True(EditorProject.Create(m_dir, "Ops").IsOk);

            EditorProject? project = EditorProject.Open(m_dir);
            Assert.NotNull(project);
            Project = project;

            Lane = Tasks.CreateLane("Build");
            Cook.Initialize(Project, Builders);

            // The app's wiring: a running task of the build lane holds the databases like a cook
            // does.
            Cook.ExternalMutationLock = () => Tasks.IsLaneBusy(Lane);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal BuilderRegistry Builders { get; } = new BuilderRegistry();

        internal EditorCookService Cook { get; } = new EditorCookService();

        internal TaskPool Tasks { get; } = new TaskPool(2);

        internal TaskLane Lane { get; }

        /// The seams over this bench.
        internal EditorProjectOperationsSeams Seams(double timeoutSeconds = 30.0) =>
            new EditorProjectOperationsSeams
            {
                Project = Project,
                Context = Context,
                Cook = Cook,
                Tasks = Tasks,
                Lane = Lane,
                Builders = Builders,
                TimeoutSeconds = timeoutSeconds,
            };

        /// One editor frame: the services' main thread pumps.
        internal void Pump()
        {
            Cook.Update();
            Tasks.Pump();
            Thread.Sleep(1);
        }

        public void Dispose()
        {
            Cook.Shutdown();

            // Drops what waits and joins what runs, before the project goes.
            Tasks.Dispose();
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(m_dir);
        }
    }
}
