using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Project;
using Diligent.GUI.Resources;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Cook;
using Diligent.Pipeline.Importer;
using Diligent.Pipeline.Registration;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Tools.Cook.Tests;

/// The cooker's whole path on a real project directory, with the composition root's own importers
/// and builders: a source file dropped in, the asset cooked, the product read back through the
/// cooked database, and a second plan finding nothing to do. Every host that cooks runs exactly
/// this; the CLI only parses the flags around it.
///
/// THE DROPPED FILE IS A GUI DOCUMENT where the Beef's was an AngelScript class: scripting is not
/// ported (the host language is the script language), so there is no `.as` importer and no
/// `BehaviorClassSource` to read back. A `.xml` is the same shape of case: one importer claims the
/// extension, the import stages the file and links it, and the builder cooks it to a product the
/// runtime loads.
public class HeadlessCookTests
{
    [Fact]
    public void AFileDroppedIntoAProjectCooksToAProductAndStaysUpToDate()
    {
        const string Markup = """
            <Panel>
                <Label text="Hello" />
            </Panel>
            """;

        string dir = CorePath.Join(FileSystem.CurrentDirectory, "scratch_headless_cook");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "CookMe").IsOk);

            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);

            PipelineRegistration.RegisterPipelineTypes();

            BuilderRegistry builders = new BuilderRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());

            ImporterRegistry importers = new ImporterRegistry();
            PipelineRegistration.RegisterAllImporters(importers);

            // The drop: a markup file on disk, taken in by whichever importer claims ".xml".
            string dropped = CorePath.Join(dir, "Hud.xml");
            Assert.True(FileSystem.WriteFile(dropped,
                System.Text.Encoding.UTF8.GetBytes(Markup)).IsOk);

            IFileImporter? importer = importers.FindFor("xml");
            Assert.True(importer != null, "an importer claims .xml");

            ImportContext context = new ImportContext(project.SourcesMount);
            Result<Instance> imported = importer.Import(dropped, context,
                project.SourceDb.RootGroup, null, null, null);
            Assert.True(imported.IsOk, "imported");

            Guid assetId = imported.Value.Id;

            // The cook: the CLI's body, on the project's own mounts.
            NativeFileSystem sources = new NativeFileSystem(project.SourcesRoot());
            project.LinkSourceFolders(sources);

            NativeFileSystem cache = new NativeFileSystem(project.CacheRoot());
            CookDriver driver = new CookDriver(project.SourceDb, project.CookedDb, builders,
                sources, cache);
            CookPlan plan = new CookPlan();
            driver.Plan(plan);
            Assert.True(plan.Dirty.Count == 1,
                $"{plan.Dirty.Count} dirty, {plan.Unbuildable} unbuildable");

            CookStats stats = new CookStats();
            driver.Execute(plan, stats);
            Assert.True((stats.Cooked == 1) && (stats.Failed == 0),
                $"cooked {stats.Cooked}, failed {stats.Failed}");

            // The product, through the cooked database by the source's id: the document source
            // the runtime would load, its markup as dropped.
            ISerializable? product = project.CookedDb.ReadObject(assetId);
            Assert.True(product != null,
                "the product is in the cooked database and reads back by its registered type");

            GuiDocumentSource? source = product as GuiDocumentSource;
            Assert.NotNull(source);
            Assert.Contains("Hello", source.Markup, StringComparison.Ordinal);

            // Nothing changed: the second plan is clean.
            CookPlan again = new CookPlan();
            driver.Plan(again);
            Assert.True((again.Dirty.Count == 0) && (again.UpToDate == 1),
                $"{again.Dirty.Count} dirty on the second plan");
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }
}
