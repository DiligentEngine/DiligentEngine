namespace Diligent.Editor.Core.Tests;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core.IO;
using Xunit;
using IoPath = System.IO.Path;

/// The thumbnail service: icon first then one ready signal, negatives, the content hash disk cache,
/// RAM only on an unknown hash, a corrupt file self healing; and the GPU lane's one in flight queue,
/// its negatives, its disk round trip, Reset, and routing by type.
public sealed class ThumbnailServiceTests
{
    [Fact]
    public void IconFirstThenTheDrawableAndOneReadySignal()
    {
        Scratch("scratch_thumbs_happy");
        using ThumbnailFixture f = new ThumbnailFixture("scratch_thumbs_happy");
        int ready = 0;
        f.Service.OnThumbnailReady = id => ready++;

        // A miss schedules; the caller keeps its icon.
        Assert.Null(f.Service.Get(f.Known));
        f.PumpLight();
        GUI.Drawable? thumb = f.Service.Get(f.Known);
        Assert.NotNull(thumb);
        Assert.Equal(1, ready);
        Assert.Equal(1, f.Generates);

        // A stable instance, no rescheduling.
        Assert.Same(thumb, f.Service.Get(f.Known));
    }

    [Fact]
    public void NegativesNeverReschedule()
    {
        Scratch("scratch_thumbs_negative");
        Scratch("scratch_thumbs_fail");
        using ThumbnailFixture f = new ThumbnailFixture("scratch_thumbs_negative");
        Guid unknown = Guid.Parse("00000009-0000-0000-0000-000000000009");
        Assert.Null(f.Service.Get(unknown));
        Assert.Null(f.Service.Get(unknown));

        // An unknown id: a negative, no job.
        Assert.Equal(1, f.Service.CachedCount);
        Assert.Equal(0, f.Prepares);

        using ThumbnailFixture g = new ThumbnailFixture("scratch_thumbs_fail", 0x77, true);
        Assert.Null(g.Service.Get(g.Known));
        g.PumpLight();
        Assert.Null(g.Service.Get(g.Known));
        Assert.Equal(1, g.Generates);
        g.PumpLight();

        // The negative held.
        Assert.Equal(1, g.Generates);
        g.Service.Invalidate(g.Known);
        Assert.Null(g.Service.Get(g.Known));
        g.PumpLight();

        // Invalidate re-arms.
        Assert.Equal(2, g.Generates);
    }

    [Fact]
    public void TheContentHashDiskCacheRoundTripsWithoutRegenerating()
    {
        Scratch("scratch_thumbs_disk");
        {
            using ThumbnailFixture f = new ThumbnailFixture("scratch_thumbs_disk", 0xabc);
            _ = f.Service.Get(f.Known);
            f.PumpLight();
            Assert.NotNull(f.Service.Get(f.Known));
            Assert.Equal(1, f.Generates);
        }

        {
            // A fresh service, a new session: the file serves; neither Generate nor Prepare.
            using ThumbnailFixture f = new ThumbnailFixture("scratch_thumbs_disk", 0xabc);
            _ = f.Service.Get(f.Known);
            f.PumpLight();
            Assert.NotNull(f.Service.Get(f.Known));
            Assert.Equal(0, f.Generates);
            Assert.Equal(0, f.Prepares);
        }

        {
            // A DIFFERENT hash, the content changed: the old file mismatches; regenerate.
            using ThumbnailFixture f = new ThumbnailFixture("scratch_thumbs_disk", 0xdef);
            _ = f.Service.Get(f.Known);
            f.PumpLight();
            Assert.NotNull(f.Service.Get(f.Known));
            Assert.Equal(1, f.Generates);
        }
    }

    [Fact]
    public void AnUnknownContentHashIsRamOnly()
    {
        Scratch("scratch_thumbs_ram");
        {
            using ThumbnailFixture f = new ThumbnailFixture("scratch_thumbs_ram", 0);
            _ = f.Service.Get(f.Known);
            f.PumpLight();
            Assert.NotNull(f.Service.Get(f.Known));
            Assert.Equal(1, f.Generates);
        }

        {
            using ThumbnailFixture f = new ThumbnailFixture("scratch_thumbs_ram", 0);
            _ = f.Service.Get(f.Known);
            f.PumpLight();

            // Nothing persisted: a fresh session regenerates.
            Assert.Equal(1, f.Generates);
        }
    }

    [Fact]
    public void ACorruptCacheFileSelfHeals()
    {
        Scratch("scratch_thumbs_corrupt");
        string path;
        {
            using ThumbnailFixture f = new ThumbnailFixture("scratch_thumbs_corrupt", 0x55);
            _ = f.Service.Get(f.Known);
            f.PumpLight();
            Assert.NotNull(f.Service.Get(f.Known));
            path = string.Create(CultureInfo.InvariantCulture,
                $"{f.CacheDir}/{f.Known}-{(ulong)0x55}.png");
            Assert.True(FileSystem.FileExists(path));
        }

        // Corrupted: the load fails, and since the file existed Prepare was skipped, which once
        // cached a silent PERMANENT negative.
        Assert.True(FileSystem.WriteFile(path, Encoding.UTF8.GetBytes("junk")).IsOk);
        {
            using ThumbnailFixture f = new ThumbnailFixture("scratch_thumbs_corrupt", 0x55);
            Assert.Null(f.Service.Get(f.Known));
            f.PumpLight();

            // The stale file was deleted, and NOTHING was cached.
            Assert.False(FileSystem.FileExists(path));
            Assert.Equal(0, f.Service.CachedCount);
            Assert.Null(f.Service.Get(f.Known));
            f.PumpLight();
            Assert.NotNull(f.Service.Get(f.Known));
            Assert.Equal(1, f.Generates);

            // Rewritten.
            Assert.True(FileSystem.FileExists(path));
        }
    }

    [Fact]
    public void ASceneGeneratedTypeQueuesOneGpuJobOnMiss()
    {
        Scratch("scratch_thumbs_gpu_queue");
        using ThumbnailFixture fx =
            new ThumbnailFixture("scratch_thumbs_gpu_queue", 0x99, false, true);
        Assert.Equal(1, fx.Service.SceneGeneratorCount);

        // A miss: queued for the stage.
        Assert.Null(fx.Service.Get(fx.Known));
        Assert.Equal(1, fx.Service.QueuedSceneJobs);
        Assert.Null(fx.Service.Get(fx.Known));

        // A re-query does not duplicate.
        Assert.Equal(1, fx.Service.QueuedSceneJobs);
        SceneThumbnailJob job = fx.Service.TakeSceneJob();
        Assert.Equal(fx.Known, job.Id);
        Assert.NotNull(job.Generator);

        // One job in flight at a time.
        Assert.True(fx.Service.TakeSceneJob().IsEmpty);
        Assert.Null(fx.Service.Get(fx.Known));

        // The taken job still counts, no re-queue.
        Assert.Equal(1, fx.Service.QueuedSceneJobs);
        int ready = 0;
        fx.Service.OnThumbnailReady = id => ready++;
        fx.Service.AcceptSceneResult(fx.Known, SolidTile(180), true);
        Assert.Equal(1, ready);

        // Published immediately.
        Assert.NotNull(fx.Service.Get(fx.Known));
        Assert.Equal(0, fx.Service.QueuedSceneJobs);
        fx.PumpLight();

        // The PNG persisted on the light lane.
        Assert.True(CachedFiles(fx.CacheDir) >= 1);
    }

    /// A new project's first open: its meshes are not cooked yet (no content hash), so a scene
    /// thumbnail would bind a missing product and fail, warning twice per asset. It waits quietly
    /// instead, and the cook finishing (InvalidateAll) lets the next Get queue it.
    [Fact]
    public void ASceneGeneratedTypeWaitsForItsCookRatherThanFailing()
    {
        Scratch("scratch_thumbs_gpu_uncooked");
        using ThumbnailFixture fx =
            new ThumbnailFixture("scratch_thumbs_gpu_uncooked", 0, false, true);
        Assert.Null(fx.Service.Get(fx.Known));

        // Nothing to stage yet.
        Assert.Equal(0, fx.Service.QueuedSceneJobs);
        Assert.Null(fx.Service.Get(fx.Known));

        // And no retry every frame.
        Assert.Equal(0, fx.Service.QueuedSceneJobs);

        // The cook finished.
        fx.Hash = 0x77;
        fx.Service.InvalidateAll();
        Assert.Null(fx.Service.Get(fx.Known));

        // Now it renders.
        Assert.Equal(1, fx.Service.QueuedSceneJobs);
    }

    /// The cook keeps no record of a scene or a prefab, so its recipe hash is always nought; waiting
    /// for one left them with their icons for good. The generator's own hash names them.
    [Fact]
    public void ADocumentTheCookKeepsNoRecordOfIsNamedByItsGeneratorsHash()
    {
        Scratch("scratch_thumbs_gpu_document");
        using ThumbnailFixture fx =
            new ThumbnailFixture("scratch_thumbs_gpu_document", 0, false, true, 85);
        Assert.Null(fx.Service.Get(fx.Known));

        // Queued, not left waiting for a cook.
        Assert.Equal(1, fx.Service.QueuedSceneJobs);
        SceneThumbnailJob job = fx.Service.TakeSceneJob();
        Assert.Equal(fx.Known, job.Id);
        fx.Service.AcceptSceneResult(fx.Known, SolidTile(90), true);
        Assert.NotNull(fx.Service.Get(fx.Known));
        fx.PumpLight();

        // Saved under its own hash.
        Assert.True(FileSystem.FileExists(
            string.Create(CultureInfo.InvariantCulture, $"{fx.CacheDir}/{fx.Known}-85.png")));
    }

    /// A document's thumbnail is named by what it shows as cooked: one drawn before its mesh was
    /// cooked (or before a cook remade it) is never served again, the new name missing on disk; and
    /// while a cook runs, when those recipe hashes read nought, it waits rather than file under a
    /// passing name.
    [Fact]
    public void ADocumentsFileFollowsTheCookedStateOfWhatItShowsARunningCookWaits()
    {
        Scratch("scratch_thumbs_gpu_dependent");
        bool cooking = false;
        using ThumbnailFixture fx =
            new ThumbnailFixture("scratch_thumbs_gpu_dependent", 0, false, true, 85);
        fx.Shown = Guid.Parse("00008888-0000-0000-0000-000000009999");

        // Not cooked yet.
        fx.ShownHash = 0;
        fx.SceneGenerator!.Shown.Add(fx.Shown);
        fx.Service.SetCookBusy(() => cooking);

        Assert.Null(fx.Service.Get(fx.Known));
        Assert.Equal(1, fx.Service.QueuedSceneJobs);
        Assert.Equal(fx.Known, fx.Service.TakeSceneJob().Id);
        fx.Service.AcceptSceneResult(fx.Known, SolidTile(90), true);
        fx.PumpLight();
        Assert.Equal(1, CachedFiles(fx.CacheDir));

        // The cook runs: the thumbnail waits, nothing queued.
        cooking = true;
        fx.Service.InvalidateAll();
        Assert.Null(fx.Service.Get(fx.Known));
        Assert.Equal(0, fx.Service.QueuedSceneJobs);

        // It made the mesh: a new name, missing on disk, so the thumbnail is drawn again.
        cooking = false;
        fx.ShownHash = 0x1234;
        fx.Service.InvalidateAll();
        Assert.Null(fx.Service.Get(fx.Known));
        Assert.Equal(1, fx.Service.QueuedSceneJobs);
        Assert.Equal(fx.Known, fx.Service.TakeSceneJob().Id);
        fx.Service.AcceptSceneResult(fx.Known, SolidTile(120), true);
        fx.PumpLight();
        Assert.Equal(2, CachedFiles(fx.CacheDir));

        // Unchanged since: the same name, served from disk with no new drawing.
        fx.Service.InvalidateAll();
        Assert.Null(fx.Service.Get(fx.Known));

        // Served from its file.
        Assert.Equal(0, fx.Service.QueuedSceneJobs);
        fx.PumpLight();
        Assert.NotNull(fx.Service.Get(fx.Known));
        fx.Service.Reset();
    }

    /// A job whose assets wait for the cook (its generator asked for them) draws and caches nothing;
    /// it does not come back each frame, and the cook's InvalidateAll lets it run again.
    [Fact]
    public void AJobWaitingForItsCookCachesNothingAndRunsAgainAfterTheCook()
    {
        Scratch("scratch_thumbs_gpu_deferred");
        using ThumbnailFixture fx =
            new ThumbnailFixture("scratch_thumbs_gpu_deferred", 0x99, false, true);
        _ = fx.Service.Get(fx.Known);
        Assert.Equal(fx.Known, fx.Service.TakeSceneJob().Id);
        fx.Service.DeferSceneJob(fx.Known);
        Assert.Equal(0, fx.Service.QueuedSceneJobs);
        Assert.Null(fx.Service.Get(fx.Known));

        // Waits: no retry every frame.
        Assert.Equal(0, fx.Service.QueuedSceneJobs);
        fx.PumpLight();

        // Nothing written.
        Assert.Equal(0, CachedFiles(fx.CacheDir));

        // The cook finished.
        fx.Service.InvalidateAll();
        Assert.Null(fx.Service.Get(fx.Known));
        Assert.Equal(1, fx.Service.QueuedSceneJobs);
        fx.Service.Reset();
    }

    [Fact]
    public void AFailedStageResultCachesANegativeAndNeverRequeues()
    {
        Scratch("scratch_thumbs_gpu_fail");
        using ThumbnailFixture fx =
            new ThumbnailFixture("scratch_thumbs_gpu_fail", 0x99, false, true);
        _ = fx.Service.Get(fx.Known);
        SceneThumbnailJob job = fx.Service.TakeSceneJob();
        Assert.Equal(fx.Known, job.Id);
        fx.Service.AcceptSceneResult(fx.Known, new Diligent.Image.Image(), false);
        Assert.Null(fx.Service.Get(fx.Known));

        // The negative stopped rescheduling.
        Assert.Equal(0, fx.Service.QueuedSceneJobs);
    }

    [Fact]
    public void TheSceneGeneratedDiskCacheRoundTripsThroughTheLightLane()
    {
        Scratch("scratch_thumbs_gpu_disk");
        {
            using ThumbnailFixture first =
                new ThumbnailFixture("scratch_thumbs_gpu_disk", 0x99, false, true);
            _ = first.Service.Get(first.Known);
            _ = first.Service.TakeSceneJob();
            first.Service.AcceptSceneResult(first.Known, SolidTile(90), true);
            first.PumpLight();
        }

        // A fresh service, the same cache and hash: the file serves on the LIGHT lane and the GPU
        // queue is never touched.
        using ThumbnailFixture fx =
            new ThumbnailFixture("scratch_thumbs_gpu_disk", 0x99, false, true);

        // Scheduled, not yet loaded.
        Assert.Null(fx.Service.Get(fx.Known));
        Assert.Equal(0, fx.Service.QueuedSceneJobs);
        fx.PumpLight();
        Assert.NotNull(fx.Service.Get(fx.Known));
        Assert.Equal(0, fx.Service.QueuedSceneJobs);
    }

    [Fact]
    public void ResetClearsTheGpuQueueAndDropsATakenJobsResult()
    {
        Scratch("scratch_thumbs_gpu_reset");
        using ThumbnailFixture fx =
            new ThumbnailFixture("scratch_thumbs_gpu_reset", 0x99, false, true);
        _ = fx.Service.Get(fx.Known);
        SceneThumbnailJob job = fx.Service.TakeSceneJob();
        Assert.Equal(fx.Known, job.Id);
        fx.Service.Reset();
        Assert.Equal(0, fx.Service.QueuedSceneJobs);
        fx.Service.AcceptSceneResult(job.Id, SolidTile(50), true);

        // Dropped, not published.
        Assert.Equal(0, fx.Service.CachedCount);
    }

    [Fact]
    public void JobsRouteToTheGeneratorCoveringTheAssetsType()
    {
        Scratch("scratch_thumbs_gpu_route");
        using ThumbnailFixture fx =
            new ThumbnailFixture("scratch_thumbs_gpu_route", 0x99, false, true);
        fx.Service.RegisterSceneGenerator(new StubSceneThumbnailGenerator("OtherGpuAsset", true));
        Assert.Equal(2, fx.Service.SceneGeneratorCount);
        Assert.Null(fx.Service.Get(fx.Known));
        SceneThumbnailJob job = fx.Service.TakeSceneJob();
        Assert.NotNull(job.Generator);
        List<string> names = [];
        job.Generator.AssetTypeNames(names);

        // The stub, not the other.
        Assert.Equal("StubGpuAsset", names[0]);
        Assert.False(job.Generator.NeedsPrivateScene);

        // The stage frames the bounds unless the generator has a view.
        ThumbnailFraming framing = new ThumbnailFraming();
        Assert.Equal(1.0f, framing.Radius);
        Assert.False(framing.HasView);
        Assert.Equal(0u, framing.PrewarmSteps);
        fx.Service.Reset();
    }

    /// A plugin's generator removed as it unloads, with a load of its type on the worker: the load
    /// finishes with it and publishes nothing.
    ///
    /// THE BEEF ALSO WATCHED THE GENERATOR BEING FREED, through a `bool*` its destructor set: the
    /// service held a removed generator until its load completed and deleted it then. Nothing frees
    /// it here, so what is left to assert is the behaviour that mattered: the load runs to the end
    /// (its Prepare counted), the thumbnail is not published, and the type falls back to its icon.
    [Fact]
    public void ARemovedGeneratorFinishesTheLoadItStartedAndPublishesNothing()
    {
        Scratch("scratch_thumbs_removed");
        using ThumbnailFixture f = new ThumbnailFixture("scratch_thumbs_removed");
        int ready = 0;
        f.Service.OnThumbnailReady = id => ready++;

        // Scheduled.
        Assert.Null(f.Service.Get(f.Known));
        f.Service.RemoveGenerator(f.Generator!);
        Assert.Equal(0, f.Service.GeneratorCount);
        f.PumpLight();

        // What it drew is not published.
        Assert.Equal(0, ready);

        // Its type has no generator now: the icon stays.
        Assert.Null(f.Service.Get(f.Known));
        f.PumpLight();
        Assert.Equal(1, f.Prepares);
    }

    /// A removed GPU generator's queued jobs go, and a job the stage took drops its result; the
    /// generator is still usable while its job is out.
    [Fact]
    public void ARemovedGpuGeneratorsQueuedJobsGoAndATakenJobsResultIsDropped()
    {
        Scratch("scratch_thumbs_gpu_removed");
        using ThumbnailFixture fx =
            new ThumbnailFixture("scratch_thumbs_gpu_removed", 0x99, false, true);
        StubSceneThumbnailGenerator other = new StubSceneThumbnailGenerator("OtherGpuAsset", true);
        fx.Service.RegisterSceneGenerator(other);
        fx.Service.RemoveSceneGenerator(other);
        Assert.Equal(1, fx.Service.SceneGeneratorCount);

        // Queued for the stub.
        Assert.Null(fx.Service.Get(fx.Known));
        SceneThumbnailJob job = fx.Service.TakeSceneJob();
        Assert.NotNull(job.Generator);
        fx.Service.RemoveSceneGenerator(job.Generator);
        Assert.Equal(0, fx.Service.SceneGeneratorCount);
        List<string> names = [];

        // Still usable while its job is out.
        job.Generator.AssetTypeNames(names);
        Assert.Equal("StubGpuAsset", names[0]);
        fx.Service.AcceptSceneResult(job.Id, SolidTile(50), true);

        // Dropped, not published.
        Assert.Equal(0, fx.Service.CachedCount);
        Assert.Equal(0, fx.Service.QueuedSceneJobs);

        // Queued but not taken: the job goes with its generator.
        StubSceneThumbnailGenerator again = new StubSceneThumbnailGenerator("StubGpuAsset", false);
        fx.Service.RegisterSceneGenerator(again);
        Assert.Null(fx.Service.Get(fx.Known));
        Assert.Equal(1, fx.Service.QueuedSceneJobs);
        fx.Service.RemoveSceneGenerator(again);
        Assert.Equal(0, fx.Service.QueuedSceneJobs);
        fx.Service.Reset();
    }

    private static void Scratch(string name) =>
        FileSystem.RemoveDirectoryRecursive(IoPath.Join(FileSystem.CurrentDirectory, name));

    private static Diligent.Image.Image SolidTile(byte red)
    {
        Diligent.Image.Image image = new Diligent.Image.Image();
        StubThumbnailGenerator.SolidTile(red, image);
        return image;
    }

    /// How many thumbnail files the cache folder holds.
    private static int CachedFiles(string dir)
    {
        int files = 0;
        _ = FileSystem.ListDirectory(dir, (name, isDirectory) =>
        {
            if (!isDirectory)
            {
                files++;
            }
        });
        return files;
    }
}
