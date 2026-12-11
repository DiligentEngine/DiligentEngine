using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Engine.Project;
using Diligent.Engine.Render;
using Diligent.Engine.Run;
using Diligent.Profiling;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;

using static Diligent.Core.IO.FileSystem;
using static Diligent.Xml.Serialization.XmlFormat;

using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Engine.DefaultApp.Tests;

/// How a run's window presents: the mode it starts in (a command line's for one run, else the
/// player's saved choice or a Game tab's for the session, else the project's setting), the modes a
/// run offers, and a choice kept in the user's settings and read back as the next run's.
[Collection("DefaultApp")]
public sealed class DisplayModesTests
{
    [Fact]
    public void TheModeARunStartsInInOrderOfWhoChoseIt()
    {
        ProjectSettings settings = new ProjectSettings();
        Assert.True(DisplayModes.StartupPresentMode(settings, "") == "vsync",
            "the project's default");

        settings.PresentMode = WindowPresentMode.Mailbox;
        Assert.Equal("mailbox", DisplayModes.StartupPresentMode(settings, ""));

        // The player's saved choice over the project's, and a command line's over both.
        Assert.Equal("immediate", DisplayModes.StartupPresentMode(settings, "immediate"));
        Assert.Equal("vsync", DisplayModes.StartupPresentMode(settings, "immediate", "vsync"));

        // A name no mode has is passed over.
        Assert.Equal("mailbox", DisplayModes.StartupPresentMode(settings, "uncapped"));
        Assert.Equal("immediate",
            DisplayModes.StartupPresentMode(settings, "immediate", "uncapped"));

        Assert.Equal(RHI.PresentMode.Fifo, DisplayModes.PresentModeOf(WindowPresentMode.Vsync));
        Assert.Equal(RHI.PresentMode.Mailbox,
            DisplayModes.PresentModeOf(WindowPresentMode.Mailbox));
        Assert.Equal(RHI.PresentMode.Immediate,
            DisplayModes.PresentModeOf(WindowPresentMode.Immediate));
    }

    [Fact]
    public void TheRunOffersEveryModeAndAChoiceIsKeptAcrossRuns()
    {
        DefaultAppUserSettings.RegisterAll();
        ProjectSettings settings = new ProjectSettings();

        // The first run: no saved choice, so the project's.
        DisplayOptions display = new DisplayOptions();
        SettingsStore user = new SettingsStore();
        DisplayModes.Offer(display,
            DisplayModes.StartupPresentMode(settings, DisplayModes.Saved(user)));
        List<string> modes = [];
        display.PresentModes(modes);
        Assert.True((modes.Count == 3) && (modes[0] == "vsync") && (modes[1] == "mailbox")
            && (modes[2] == "immediate"));
        Assert.Equal("vsync", display.PresentMode());

        // The player's options menu picks immediate: kept in the user's settings, written to their
        // file.
        display.SetOnChoose(name =>
        {
            DisplayModes.Keep(user, name);
            return true;
        });
        Assert.True(display.SetPresentMode("immediate"));
        Assert.Equal("immediate", DisplayModes.Saved(user));
        SerializerFactory xml = XmlSerializerFactory();
        Core.IO.MemoryStream file = new Core.IO.MemoryStream();
        Assert.True(user.Save(file, xml).IsOk);

        // The next run reads the file back and starts in the saved choice.
        SettingsStore read = new SettingsStore();
        _ = file.Seek(0, System.IO.SeekOrigin.Begin);
        Assert.True(read.Load(file, xml).IsOk);
        DisplayOptions next = new DisplayOptions();
        DisplayModes.Offer(next,
            DisplayModes.StartupPresentMode(settings, DisplayModes.Saved(read)));
        Assert.Equal("immediate", next.PresentMode());
    }
}

/// The quality levels a run offers and the player's saved choice: the project's levels in its order
/// (one that does not resolve left out), the starting level (the saved choice while the project
/// lists it, else the project's), and a choice kept in the user's settings and read back as the
/// next run's starting level, as the player does across runs.
[Collection("DefaultApp")]
public sealed class QualityChoiceTests
{
    [Fact]
    public void TheRunOffersTheProjectsLevelsAndStartsAtTheSavedChoiceKeptAcrossRuns()
    {
        DefaultAppUserSettings.RegisterAll();
        const string Root = "scratch_defaultapp_quality_db";
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            SerializableRegistry serializables = new SerializableRegistry();
            RenderProfileResources.RegisterAll(serializables);
            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(mount, serializers, "asset",
                serializables);
            using ResourceManager resources = new ResourceManager(database);
            resources.AddFactory(new RenderQualityFactory());

            Guid Write(string name, uint msaa)
            {
                RenderQualitySource source = new RenderQualitySource();
                source.Values.Label = name;
                source.Values.MsaaSamples = msaa;
                Instance? instance = database.RootGroup.CreateInstance(name,
                    "Diligent.Engine.Render.RenderQualitySource");
                Assert.NotNull(instance);
                Assert.True(instance.WriteObject(source).IsOk);
                return instance.Id;
            }

            Guid low = Write("Low", 1);
            Guid high = Write("High", 4);

            ProjectSettings settings = new ProjectSettings();
            Guid missing = new Guid(0x71, 0x72, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            settings.QualityLevelIds.Add(low);

            // Listed, but nothing resolves it.
            settings.QualityLevelIds.Add(missing);
            settings.QualityLevelIds.Add(high);
            settings.DefaultQualityId = high;

            // The first run: no saved choice, so the project's default; the missing level not
            // offered.
            QualityLevels levels = new QualityLevels();
            Assert.Equal(high, QualityChoice.Offer(levels, settings, resources, Guid.Empty));
            Assert.Equal(2, levels.Count());
            Assert.Equal("Low", levels.Label(0));
            Assert.Equal("High", levels.Label(1));
            Assert.Equal(high, levels.CurrentId);

            // The player's options menu picks Low: the choice is kept in the user's settings,
            // which are written to their file.
            SettingsStore user = new SettingsStore();
            levels.SetOnChoose(id => QualityChoice.Keep(user, id));
            Assert.True(levels.Set("Low"));
            Assert.Equal(low, QualityChoice.Saved(user));
            SerializerFactory xml = XmlSerializerFactory();
            Core.IO.MemoryStream file = new Core.IO.MemoryStream();
            Assert.True(user.Save(file, xml).IsOk);

            // The next run reads the file back and starts at the saved choice.
            SettingsStore read = new SettingsStore();
            _ = file.Seek(0, System.IO.SeekOrigin.Begin);
            Assert.True(read.Load(file, xml).IsOk);
            QualityLevels next = new QualityLevels();
            Assert.Equal(low,
                QualityChoice.Offer(next, settings, resources, QualityChoice.Saved(read)));
            Assert.Equal(low, next.CurrentId);

            // A saved level the project no longer lists is ignored for the project's default; a
            // project whose starting level does not resolve starts at the engine's own (nil).
            settings.QualityLevelIds.Clear();
            settings.QualityLevelIds.Add(high);
            Assert.Equal(high, QualityChoice.Offer(next, settings, resources, low));
            settings.QualityLevelIds[0] = missing;
            settings.DefaultQualityId = missing;
            Assert.Equal(Guid.Empty, QualityChoice.Offer(next, settings, resources, Guid.Empty));
            Assert.Equal(0, next.Count());
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }
}

/// `--measure`: frames averaged from the profiler after a warm-up, a report printed and written,
/// and the application exits.
[Collection("DefaultApp")]
public sealed class MeasureTests
{
    [Fact]
    public void AMeasureAveragesItsFramesWritesTheReportAndExits()
    {
        const string Folder = "scratch_measure";
        _ = RemoveDirectoryRecursive(Folder);
        _ = CreateDirectory(Folder);
        try
        {
            string outPath = Core.IO.Path.Join(Folder, "measure.txt");

            using StubHost host = new StubHost();
            using DefaultApplication app = new DefaultApplication();
            app.SetMeasureArguments(["--measure", "3", "--measure-out", outPath]);
            app.SetMeasureLabel("probe");
            Assert.True(app.Measuring);

            app.Configure(host);
            host.Subsystems.Startup();
            app.OnStartup(host);
            Profiler? profiler = GlobalProfiler.Current;
            Assert.NotNull(profiler);

            // A counter set every frame, and a GPU pass with pipeline statistics on every frame,
            // as a device that counts them reports one.
            uint counter = profiler.RegisterCounter("measure.probe", CounterUnit.Count);
            uint passName = profiler.InternName("measure.pass");
            int updates = 0;
            while ((updates < 400) && !host.ExitRequested)
            {
                profiler.BeginFrame();
                profiler.SetCounter(counter, 10.0);
                app.OnUpdate(host, 1.0f / 60.0f);
                profiler.EndFrame();
                GpuPassEvent pass = new GpuPassEvent(passName, 0, 0, 0, 2000)
                {
                    HasCounts = true,
                };
                pass.Counts.InputPrimitives = 30;
                pass.Counts.VertexInvocations = 90;
                pass.Counts.FragmentInvocations = 500;
                profiler.SubmitGpuPasses(profiler.LatestRecordedFrame, [pass]);
                updates++;
            }

            host.Subsystems.Shutdown();
            app.OnShutdown(host);

            Assert.True(host.ExitRequested && (host.ExitCode == 0), "it exits once measured");
            Assert.True(updates > 120, $"after the warm-up, not {updates} updates in");
            Assert.False(app.Measuring);
            string report = System.IO.File.ReadAllText(outPath);
            Assert.True(
                report.StartsWith("=== measure: probe, 3 frames after 120 warm-up ===",
                    StringComparison.Ordinal), report);
            Assert.True(report.Contains("cpu scopes, per frame", StringComparison.Ordinal)
                && report.Contains("gpu passes, per frame", StringComparison.Ordinal));

            // Per frame: what the GPU counted in each pass, and each counter, averaged.
            Assert.True(report.Contains(
                "  measure.pass: 30 primitives, 90 vertex invocations, 500 fragment invocations\n",
                StringComparison.Ordinal), report);
            Assert.True(report.Contains("  measure.probe: 10\n", StringComparison.Ordinal),
                report);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Folder);
        }
    }

    [Fact]
    public void ACountThatIsNotAPositiveNumberMeasuresNothing()
    {
        using DefaultApplication app = new DefaultApplication();
        app.SetMeasureArguments(["--measure", "zero"]);
        Assert.False(app.Measuring);
        app.SetMeasureArguments(["--measure", "-5"]);
        Assert.False(app.Measuring);
    }
}
