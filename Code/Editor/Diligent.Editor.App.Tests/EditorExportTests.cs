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
using Diligent.VFS;
using Xunit;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App.Tests;

/// An asset whose cook always fails.
[Serialized]
public sealed partial class ExportBrokenAsset : Asset
{
}

public sealed class ExportBrokenBuilder : IAssetBuilder
{
    public Type AssetType => typeof(ExportBrokenAsset);

    public Type ProductType => typeof(ExportBrokenAsset);

    public Result Build(Asset asset, AssetBuildContext context) =>
        Result.Fail(ErrorCode.Unknown);
}

/// EditorExport: an export asks for a project and runs one at a time; it cooks first, then hands
/// the job to the job service, whose failure is a notice; the templates' folder is the user's
/// override when there is one; the presets save to the project and are read back when it opens
/// again; a resource report with no project is a line in the log, not a fault. A cook that fails
/// an asset stops the export.
public class EditorExportTests
{
    [Fact]
    public void AnExportWithNoProjectSaysToOpenOneAndTheTemplatesFollowTheOverride()
    {
        using Bench bench = new Bench();
        EditorExport exporter = new EditorExport(bench.Services());

        exporter.Run("Linux", false);
        Assert.Equal("Open a project first.", bench.Last);
        Assert.False(exporter.IsPending);

        bench.User.Section<EditorExportSettings>().TemplatesRoot = "/shared/templates";
        Assert.Equal("/shared/templates", exporter.TemplatesRoot());

        // No project: said in the log.
        EditorExport.ReportResourceMemory(null);
    }

    /// An Android preset signed with a keystore asks for its password when the environment lacks
    /// it; one signed with the debug key does not.
    [Fact]
    public void AnAndroidPresetSignedWithAKeystoreAsksForItsPasswordWhenTheEnvironmentLacksIt()
    {
        string? was = Environment.GetEnvironmentVariable(ExportAndroid.StorePasswordVariable);
        Environment.SetEnvironmentVariable(ExportAndroid.StorePasswordVariable, string.Empty);
        try
        {
            using Bench bench = new Bench();
            bench.OpenProject("scratch_export_keystore_project");

            List<NameRequest> asked = [];
            EditorExport Make()
            {
                EditorExportServices services = bench.Services();
                services.AskName = asked.Add;
                EditorExport made = new EditorExport(services);
                made.SetProject(bench.Project);
                return made;
            }

            EditorExport first = Make();
            ExportPreset phone = new ExportPreset
            {
                Name = "Phone",
                Platform = "Android64",
                AndroidKeystore = "release.jks",
            };

            _ = first.Presets.Add(phone);
            _ = first.Presets.Add(new ExportPreset
            {
                Name = "Phone Test",
                Platform = "Android64",
            });

            first.SavePresets();

            // The debug key needs no password: the export goes ahead.
            EditorExport second = Make();
            second.Run("Phone Test", false);
            Assert.Empty(asked);
            Assert.True(second.IsPending);

            // The keystore's password is asked for, masked, and the export waits for it.
            EditorExport exporter = Make();
            exporter.Run("Phone", false);
            Assert.Single(asked);
            Assert.True(asked[0].Secret);
            Assert.False(exporter.IsPending);

            StringBuilder why = new StringBuilder();
            asked[0].Refusal!(string.Empty, why);
            Assert.NotEqual(0, why.Length);

            // Given, it is kept in the environment, where the export's build reads it, and the
            // export runs.
            asked[0].Accepted!("secret");
            Assert.Equal("secret",
                Environment.GetEnvironmentVariable(ExportAndroid.StorePasswordVariable));
            Assert.True(exporter.IsPending);
            Assert.Single(asked);
        }
        finally
        {
            Environment.SetEnvironmentVariable(ExportAndroid.StorePasswordVariable,
                was ?? string.Empty);
        }
    }

    /// No user settings at all reads as no override: the root is the CLI's own resolution.
    [Fact]
    public void NoUserSettingsResolveTheTemplatesAsTheCliDoes()
    {
        using Bench bench = new Bench();
        EditorExportServices services = bench.Services();
        services.UserSettings = null;

        EditorExport exporter = new EditorExport(services);
        Assert.Equal(ExportTemplates.ResolveRoot(string.Empty), exporter.TemplatesRoot());

        // The main thread's registry is what the templates root holds, and no template of this
        // editor's own: a desktop or web player is published for its export.
        TemplateRegistry registry = new TemplateRegistry();
        exporter.BuildTemplateRegistry(registry);
        TemplateRegistry fromRoot = new TemplateRegistry();
        fromRoot.Refresh(ExportTemplates.ResolveRoot(string.Empty));
        Assert.Equal(fromRoot.Count, registry.Count);
    }

    /// The flow the menu takes: a cook first, a second export refused while one is pending, the
    /// job submitted by the pump once the cook is done, and its failure (a preset the project
    /// does not have) a notice, never the success callback.
    [Fact]
    public void AnExportCooksFirstThenRunsOneJobWhoseFailureIsANotice()
    {
        using Bench bench = new Bench();
        bench.OpenProject("scratch_editor_export_run");

        EditorExportServices services = bench.Services();
        int exported = 0;
        services.OnExported = folder => exported++;

        EditorExport exporter = new EditorExport(services);
        exporter.SetProject(bench.Project);

        exporter.Run("No Such Preset", false);
        Assert.Equal("Cooking before export...", bench.Last);
        Assert.True(exporter.IsPending);

        exporter.Run("No Such Preset", false);
        Assert.Equal("An export is already in progress.", bench.Last);

        // The editor's frame: the services' pumps, then the exporter's.
        bool sawJob = false;
        for (int i = 0; i < 5000; i++)
        {
            bench.Cook.Update();
            bench.Tasks.Pump();
            exporter.Pump();

            // Submitted by the pump above, handed back by the next.
            sawJob = sawJob || (bench.Tasks.InFlight > 0);
            if (!exporter.IsPending && (bench.Tasks.InFlight == 0)
                && (bench.Last == "Export failed (see Console)."))
            {
                break;
            }

            Thread.Sleep(1);
        }

        Assert.False(exporter.IsPending);
        Assert.True(sawJob);
        Assert.Equal("Export failed (see Console).", bench.Last);

        // The export's cook went through the cook service.
        Assert.Equal(1ul, bench.Cook.Revision);
        Assert.Equal(0, exported);
    }

    /// The dialog's presets save to the project's export_presets.xml and read back; with no
    /// project the save does nothing.
    [Fact]
    public void ThePresetsSaveToTheProject()
    {
        using Bench bench = new Bench();
        EditorExport exporter = new EditorExport(bench.Services());

        // No project: nothing, and no notice.
        exporter.SavePresets();
        Assert.Empty(bench.Said);

        bench.OpenProject("scratch_editor_export_presets");
        exporter.SetProject(bench.Project);
        ExportPresetsFile.Defaults(exporter.Presets.Set);
        Assert.Equal(1, exporter.Presets.Count);
        exporter.SavePresets();
        Assert.Empty(bench.Said);

        ExportPresetSet loaded = new ExportPresetSet();
        NativeFileSystem projectFs = new NativeFileSystem(bench.Project!.Directory);
        Assert.True(ExportPresetsFile.Load(projectFs, loaded).IsOk);
        Assert.Single(loaded.Presets);
        Assert.Equal(exporter.Presets.At(0).Name, loaded.Presets[0].Name);
    }

    /// A project's presets saved are read back when it opens again: a new export over the same
    /// project has them (they were saved and never read back, so a restart lost them).
    [Fact]
    public void AProjectsPresetsAreReadBackWhenItOpensAgain()
    {
        using Bench bench = new Bench();
        bench.OpenProject("scratch_editor_export_presets_again");

        EditorExport first = new EditorExport(bench.Services());
        first.SetProject(bench.Project);
        int defaults = first.Presets.Count;
        _ = first.Presets.Add(new ExportPreset
        {
            Name = "Steam Deck",
            Platform = "Linux64",
        });

        first.SavePresets();
        Assert.Equal(defaults + 1, first.Presets.Count);

        // The next session: a new export over the same project.
        EditorExport again = new EditorExport(bench.Services());
        again.SetProject(bench.Project);

        bool found = false;
        foreach (ExportPreset preset in again.Presets.Set.Presets)
        {
            found = found || (preset.Name == "Steam Deck");
        }

        Assert.True(found);
    }

    /// A cook that fails an asset stops the export, said, and no export job runs: the game would
    /// ship without it.
    [Fact]
    public void ACookThatFailsAnAssetStopsTheExportAndNoJobRuns()
    {
        EditorAppTestSerializables.RegisterAll();

        using Bench bench = new Bench();
        bench.Builders.Register(new ExportBrokenBuilder());
        bench.OpenProject("scratch_editor_export_cook_failed");

        string typeName = typeof(ExportBrokenAsset).FullName!;
        Instance? broken = bench.Project!.SourceDb.RootGroup.CreateInstance("Broken", typeName);
        Assert.NotNull(broken);
        Assert.True(broken.WriteObject(new ExportBrokenAsset()).IsOk);

        EditorExport exporter = new EditorExport(bench.Services());
        exporter.SetProject(bench.Project);

        exporter.Run("Linux", false);
        Assert.True(exporter.IsPending);
        for (int i = 0; i < 5000; i++)
        {
            bench.Cook.Update();
            bench.Tasks.Pump();
            exporter.Pump();
            if (!exporter.IsPending)
            {
                break;
            }

            Thread.Sleep(1);
        }

        Assert.False(exporter.IsPending);
        Assert.StartsWith("Export stopped: 1 asset(s) failed to cook", bench.Last,
            StringComparison.Ordinal);
        Assert.Equal(0, bench.Tasks.InFlight);
    }

    /// The services an exporter runs on, over the real cook and job services; the notices land
    /// in Said, the last one in Last.
    private sealed class Bench : IDisposable
    {
        private string m_dir = string.Empty;

        internal Bench()
        {
            Lane = Tasks.CreateLane("Build");
            Context.OnNotice = (kind, message) => Said.Add(message);
        }

        internal EditorContext Context { get; } = new EditorContext();

        internal BuilderRegistry Builders { get; } = new BuilderRegistry();

        internal EditorCookService Cook { get; } = new EditorCookService();

        internal TaskPool Tasks { get; } = new TaskPool(2);

        internal TaskLane Lane { get; }

        internal SettingsStore User { get; } = new SettingsStore();

        internal List<string> Said { get; } = [];

        internal EditorProject? Project { get; private set; }

        internal string Last => (Said.Count == 0) ? string.Empty : Said[^1];

        /// A scratch project, the cook initialised over it as the application does.
        internal void OpenProject(string leaf)
        {
            m_dir = leaf;
            _ = FileSystem.RemoveDirectoryRecursive(m_dir);
            Assert.True(EditorProject.Create(m_dir, "Export").IsOk);
            EditorProject? project = EditorProject.Open(m_dir);
            Assert.NotNull(project);
            Project = project;
            Cook.Initialize(Project, Builders);
            Cook.ExternalMutationLock = () => Tasks.IsLaneBusy(Lane);
        }

        /// The services over this bench.
        internal EditorExportServices Services() =>
            new EditorExportServices
            {
                Context = Context,
                Cook = Cook,
                Tasks = Tasks,
                Lane = Lane,
                Builders = Builders,
                UserSettings = User,
            };

        public void Dispose()
        {
            Cook.Shutdown();

            // Drops what waits and joins what runs, before the project goes.
            Tasks.Dispose();
            if (Project != null)
            {
                Project.Dispose();
                Project = null;
                _ = FileSystem.RemoveDirectoryRecursive(m_dir);
            }
        }
    }
}
