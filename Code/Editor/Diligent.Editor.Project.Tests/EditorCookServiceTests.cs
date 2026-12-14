using System;
using System.Collections.Generic;
using System.Diagnostics;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Pipeline.Core;
using Diligent.Render.Pipeline;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// The cook service: the mutation lock defers structural work, and a real project cooks through the
/// three phases on a background worker with the badges and the hot reload list following.
///
/// WHAT IT COOKS IS A QUALITY ASSET, where the Beef's case imported and cooked an AngelScript
/// class: there is no script to cook here, and what the case is about is the SERVICE (three phases,
/// a worker, badges, remembered requests, progress lines), which any buildable asset exercises.
/// `RenderQualityAsset` is the smallest one the engine has: its builder reads only the asset and
/// references nothing.
///
/// THE BEEF'S SKIPPED CASE IS NOT HERE. `AScriptInALanguageNotLoadedIsSkippedAndItsBadgeSaysSo`
/// cooked a script whose language plugin was absent, which is how an asset came to be SKIPPED
/// rather than failed. No asset in this engine skips for that reason yet (a plugin's builder would
/// have to be absent), so the badge's Skipped arm is reached by nothing a test can set up without
/// inventing a builder. It comes back with the first plugin-owned builder.
[Collection("EditorProjectContent")]
public sealed class EditorCookServiceTests
{
    [Fact]
    public void TheExternalMutationLockDefersRunWhenIdleUntilReleased()
    {
        // The app wires it to the job service: a background export reads the databases from its
        // worker, so structural mutations defer exactly as during a cook.
        using EditorCookService cook = new EditorCookService();
        bool busy = false;
        cook.ExternalMutationLock = () => busy;
        Assert.False(cook.MutationLocked);
        int ran = 0;
        cook.RunWhenIdle(() => ran++);
        Assert.Equal(1, ran);
        busy = true;
        Assert.True(cook.MutationLocked);
        cook.RunWhenIdle(() => ran++);
        Assert.Equal(1, ran);
        cook.Update();
        Assert.Equal(1, ran);
        busy = false;
        cook.Update();
        Assert.Equal(2, ran);
    }

    [Fact]
    public void AProjectCooksOnTheWorkerAndTheBadgesFollow()
    {
        using Scratch scratch = new Scratch("scratch_editor_cook_service");
        Assert.True(EditorProject.Create(scratch.Path, "Cook").IsOk);
        using EditorProject? project = EditorProject.Open(scratch.Path);
        Assert.NotNull(project);
        RenderPipeline.RegisterAll();
        BuilderRegistry builders = new BuilderRegistry();
        _ = builders.Register(new RenderQualityAssetBuilder());

        // A buildable asset: a quality level, which the project's own upgrade writes too.
        Instance? instance = project.SourceDb.RootGroup.CreateGroup("Quality")?
            .CreateInstance("Default", typeof(RenderQualityAsset).FullName!);
        Assert.NotNull(instance);
        RenderQualityAsset asset = new RenderQualityAsset();
        asset.Values.Label = "Default";
        Assert.True(instance.WriteObject(asset).IsOk);
        Instance? scene = project.SourceDb.RootGroup.CreateInstance("level",
            McpDocumentNames.SceneDocumentName);
        Assert.NotNull(scene);

        using EditorCookService cook = new EditorCookService();
        Assert.False(cook.IsReady);
        cook.Initialize(project, builders);
        Assert.True(cook.IsReady);
        Assert.True(cook.IsIdle);
        Assert.Equal(CookBadge.Missing, cook.BadgeFor(instance));
        Assert.Equal(CookBadge.NoBuilder, cook.BadgeFor(scene));
        Assert.Equal(0UL, cook.RecipeHashFor(instance.Id));

        int finished = 0;
        cook.OnCookFinished = () => finished++;
        List<string> lines = [];
        cook.RequestCook();
        Assert.True(cook.IsCooking);
        Assert.True(cook.MutationLocked);
        Assert.False(cook.IsIdle);

        // A structural mutation while cooking defers; a second request is remembered.
        int deferred = 0;
        cook.RunWhenIdle(() => deferred++);
        cook.RequestCook();
        Assert.Equal(0, deferred);
        PumpUntilIdle(cook, lines);

        Assert.Equal(2, finished);
        Assert.Equal(1, deferred);
        Assert.Equal(2UL, cook.Revision);
        Assert.Equal(CookBadge.Cooked, cook.BadgeFor(instance));
        Assert.NotEqual(0UL, cook.RecipeHashFor(instance.Id));
        Assert.NotNull(project.CookedDb.GetInstance(instance.Id));
        bool sawPlanned = false;
        bool sawCooked = false;
        foreach (string line in lines)
        {
            sawPlanned |= line.StartsWith("cooking 1 asset", StringComparison.Ordinal);
            sawCooked |= line.StartsWith("cooked ", StringComparison.Ordinal)
                && line.Contains("Default", StringComparison.Ordinal);
        }

        Assert.True(sawPlanned && sawCooked, "the progress lines reached the status");

        // A scoped request for the same asset finds nothing to do and reports silently.
        lines.Clear();
        cook.RequestCookFor([instance.Id]);
        PumpUntilIdle(cook, lines);
        Assert.Equal(3, finished);
        Assert.Equal(0, cook.LastCookSummary.Cooked);
        cook.Shutdown();
        Assert.False(cook.IsReady);
    }

    [Fact]
    public void ARequestLandsThroughUpdateWithItsSummaryAndShutdownLeavesItQuiescent()
    {
        using Scratch scratch = new Scratch("scratch_cook_service_summary");
        Assert.True(EditorProject.Create(scratch.Path, "Cooked").IsOk);
        using EditorProject? project = EditorProject.Open(scratch.Path);
        Assert.NotNull(project);

        // Nothing buildable: an empty plan.
        BuilderRegistry builders = new BuilderRegistry();

        using EditorCookService cook = new EditorCookService();
        Assert.False(cook.IsReady);
        cook.Initialize(project, builders);
        Assert.True(cook.IsReady);
        Assert.True(cook.IsIdle);
        Assert.Equal(0UL, cook.Revision);
        int finished = 0;
        cook.OnCookFinished = () => finished++;

        // One cook: it runs on the worker and is observed only through Update on this thread.
        cook.RequestCook(false);
        Assert.False(cook.IsIdle);
        Assert.True(PumpUntil(cook, () => (cook.Revision == 1) && cook.IsIdle));
        Assert.Equal(1, finished);
        CookSummary summary = cook.LastCookSummary;
        Assert.Equal(0, summary.Planned);
        Assert.Equal(0, summary.Cooked);
        Assert.Equal(0, summary.Failed);
        Assert.Empty(cook.LastCookedProducts);

        // A request while one is in flight is REMEMBERED and re-issued: two cooks land.
        cook.RequestCook(false);

        // Arrives mid cook, or just after the plan: never lost.
        cook.RequestCook(true);
        Assert.True(PumpUntil(cook, () => (cook.Revision == 3) && cook.IsIdle));
        Assert.Equal(3, finished);

        // Shutdown joins whatever is running and leaves the service quiescent; a request after it
        // is ignored.
        cook.RequestCook(false);
        cook.Shutdown();
        Assert.False(cook.IsReady);
        cook.RequestCook(false);
        Assert.True(cook.IsIdle);
    }

    /// A Sources/ file changed outside, swept on a task pool's lane when the window comes back: the
    /// change found is acted on (a cook) once no reader has the databases, not dropped while one
    /// does.
    [Fact]
    public void ASourcesChangeSweptOnATaskLaneCooksHeldWhileAReaderHasTheDatabases()
    {
        using Scratch scratch = new Scratch("scratch_cook_service_sources");
        Assert.True(EditorProject.Create(scratch.Path, "Sourced").IsOk);
        using EditorProject? project = EditorProject.Open(scratch.Path);
        Assert.NotNull(project);
        BuilderRegistry builders = new BuilderRegistry();
        using TaskPool tasks = new TaskPool(1);
        TaskLane lane = tasks.CreateLane("Watch");
        using EditorCookService cook = new EditorCookService();
        cook.Initialize(project, builders);
        cook.SetTasks(tasks, lane);
        bool busy = false;
        cook.ExternalMutationLock = () => busy;

        // Nothing changed: a look starts no cook.
        cook.PollSoon();
        cook.Update();
        Assert.True(cook.IsSweeping, "the sweep is out");
        tasks.Finish();
        Assert.False(cook.IsSweeping);
        Assert.True(cook.IsIdle && (cook.Revision == 0));

        string sources = project.SourcesRoot();
        _ = FileSystem.CreateDirectory(sources);
        Assert.True(FileSystem.WriteFile(IoPath.Join(sources, "note.txt"),
            "painted outside"u8).IsOk);
        cook.PollSoon();
        cook.Update();
        busy = true; // a reader took the databases while the sweep was out
        tasks.Finish();
        for (int i = 0; i < 20; i++)
        {
            cook.Update();
        }

        Assert.True(cook.Revision == 0, "held, not cooked");
        busy = false;
        Assert.True(PumpUntil(cook, () => (cook.Revision == 1) && cook.IsIdle));
        cook.Shutdown();
    }

    /// Pumps until the cook is idle; bounded so a hang fails.
    private static void PumpUntilIdle(EditorCookService cook, List<string> lines)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (!cook.IsIdle && (watch.ElapsedMilliseconds < 60000))
        {
            cook.Update(lines.Add);
        }

        cook.Update(lines.Add);
    }

    /// Pumps until done says so, or about five seconds pass: a cook of nothing takes far less.
    private static bool PumpUntil(EditorCookService cook, Func<bool> done)
    {
        for (int i = 0; i < 5000; i++)
        {
            cook.Update();
            if (done())
            {
                return true;
            }

            System.Threading.Thread.Sleep(1);
        }

        return false;
    }

    /// A scratch folder under the working directory, gone at the end of the case.
    private sealed class Scratch : IDisposable
    {
        public Scratch(string name)
        {
            Path = IoPath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Path);
        }

        public string Path { get; }

        public void Dispose() => FileSystem.RemoveDirectoryRecursive(Path);
    }
}
