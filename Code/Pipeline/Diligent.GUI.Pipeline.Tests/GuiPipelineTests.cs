using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.GUI.Resources;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.IO.Path;

namespace Diligent.GUI.Pipeline.Tests;

/// The GUI pipeline's tests: a `.xml` document and a `.css` sheet cooked through their validating
/// builders and loaded as products; what cannot be read fails the cook, what was dropped is said
/// with its line; the guids a source names are found; the importer takes the two extensions and the
/// creators make the two kinds.
[Collection("GuiPipeline")]
public sealed class GuiPipelineTests
{
    private const string Title = """
        <Screen covers="true" nav-default="play">
          <Button id="play" text="@menu.play"/>
          <Prompt action="pause"/>
        </Screen>

        """;

    private const string Sheet = """
        screen:entering { opacity: 0; }
        button { background-image: url("{6b1c0d3e-0000-4000-8000-000000000001}"); }

        """;

    [Fact]
    public void ADocumentAndASheetCookValidatedAndLoadAsTheirProducts()
    {
        using Bed bed = new Bed("roundtrip");
        bed.Stage("title.xml", Title);
        bed.Stage("game.css", Sheet);

        Instance documentInstance = bed.Output("title", typeof(GuiDocumentSource));
        {
            GuiDocumentAsset asset = new GuiDocumentAsset();
            asset.FileName.Set("title.xml");
            bed.Context.Output = documentInstance;
            Assert.True(new GuiDocumentAssetBuilder().Build(asset, bed.Context).IsOk);
        }

        Instance sheetInstance = bed.Output("game", typeof(GuiStyleSheetSource));
        {
            GuiStyleSheetAsset asset = new GuiStyleSheetAsset();
            asset.FileName.Set("game.css");
            bed.Context.Output = sheetInstance;
            Assert.True(new GuiStyleSheetAssetBuilder().Build(asset, bed.Context).IsOk);
        }

        // Through the resource manager, as a game reaches them.
        using ResourceManager manager = new ResourceManager(bed.Cooked);
        manager.AddFactory(new GuiDocumentFactory());
        manager.AddFactory(new GuiStyleSheetFactory());
        GuiDocument? document = manager.Bind<GuiDocument>(documentInstance.Id).Get;
        GuiStyleSheet? sheet = manager.Bind<GuiStyleSheet>(sheetInstance.Id).Get;
        Assert.NotNull(document);
        Assert.NotNull(sheet);
        Assert.Equal(Title, document.Markup);
        Assert.Equal(Sheet, sheet.Css);
    }

    [Fact]
    public void MarkupThatCannotBeReadFailsTheCookAndWhatWasDroppedIsSaidWithItsLine()
    {
        List<GuiDiagnostic> said = [];
        Assert.True(GuiPipeline.ValidateDocument(Title, said),
            "the gamekit's Screen and Prompt are known");
        Assert.Empty(said);

        said.Clear();
        Assert.False(GuiPipeline.ValidateDocument(
            "<Panel>\n  <Label text=\"unclosed\"\n</Panel>", said));
        Assert.True(Says(said, "does not parse"));
        said.Clear();
        Assert.False(GuiPipeline.ValidateDocument("<NotAnElement/>", said), "nothing to make");
        said.Clear();
        Assert.False(GuiPipeline.ValidateDocument(string.Empty, said));
        said.Clear();
        Assert.True(GuiPipeline.ValidateDocument(
            "<Panel><Lable/><Label txet=\"x\"/></Panel>", said), "read, with what it dropped");
        Assert.True(Says(said, "<Lable>"));
        Assert.True(Says(said, "'txet'"));

        said.Clear();
        GuiPipeline.ValidateStyleSheet(
            ".a { colour: red; }\n.b:hovr { color: blue; }\nscreen { covers: true; }\n", said);
        Assert.True(Says(said, "'colour'"));
        Assert.True(Says(said, ".b:hovr"));
        Assert.False(Says(said, "covers"), "the gamekit's Screen takes it");
        foreach (GuiDiagnostic diagnostic in said)
        {
            Assert.NotEqual(0u, diagnostic.Line);
        }

        // The builder: an unreadable document, no link, or a missing file fails.
        using Bed bed = new Bed("bad");
        bed.Stage("bad.xml", "<Panel><Label text=\"x\"</Panel>");
        bed.Context.Output = bed.Output("bad", typeof(GuiDocumentSource));
        GuiDocumentAssetBuilder builder = new GuiDocumentAssetBuilder();
        GuiDocumentAsset bad = new GuiDocumentAsset();
        bad.FileName.Set("bad.xml");
        Assert.False(builder.Build(bad, bed.Context).IsOk);
        GuiDocumentAsset unlinked = new GuiDocumentAsset();
        Assert.False(builder.Build(unlinked, bed.Context).IsOk);
        GuiDocumentAsset missing = new GuiDocumentAsset();
        missing.FileName.Set("missing.xml");
        Assert.False(builder.Build(missing, bed.Context).IsOk);
    }

    [Fact]
    public void TheGuidsASourceNamesAreFoundEachOnce()
    {
        List<Guid> found = [];
        GuiPipeline.FindGuidReferences(
            "url(\"{6b1c0d3e-0000-4000-8000-000000000001}\") source=\"{6b1c0d3e-0000-4000-8000-000000000002}\" again {6b1c0d3e-0000-4000-8000-000000000001} not {a-guid} nor {}",
            found);
        Assert.Equal(2, found.Count);
        Assert.Equal(Guid.Parse("6b1c0d3e-0000-4000-8000-000000000001"), found[0]);
        Assert.Equal(Guid.Parse("6b1c0d3e-0000-4000-8000-000000000002"), found[1]);
    }

    /// What a source names by guid is the product's runtime reference when it is an asset; a guid
    /// naming no asset is not.
    [Fact]
    public void TheGuidsThatAreAssetsAreTheProductsReferences()
    {
        using Bed bed = new Bed("refs");
        Instance icon = bed.Output("icon", typeof(GuiStyleSheetSource));
        string css =
            $"button {{ background-image: url(\"{{{icon.Id}}}\"); }}\nlabel {{ background-image: url(\"{{6b1c0d3e-0000-4000-8000-000000000009}}\"); }}\n";
        bed.Stage("refs.css", css);
        GuiStyleSheetAsset asset = new GuiStyleSheetAsset();
        asset.FileName.Set("refs.css");
        AssetDependencies deps = new AssetDependencies();
        new GuiStyleSheetAssetBuilder().ScanDependencies(asset, bed.Context, deps);
        Assert.Single(deps.References);
        Assert.Equal(icon.Id, deps.References[0]);
    }

    [Fact]
    public void TheImporterTakesXmlAndCssAndTheCreatorsMakeADocumentAndASheet()
    {
        GuiFileImporter importer = new GuiFileImporter();
        Assert.True(importer.Accepts("xml"));
        Assert.True(importer.Accepts("css"));
        Assert.False(importer.Accepts("gml"));
        Assert.False(importer.Accepts("sml"));
        AssetCreatorRegistry creators = new AssetCreatorRegistry();
        GuiCreators.Register(creators);
        Assert.Equal(2, creators.Count);

        // The starters cook clean.
        List<GuiDiagnostic> said = [];
        Assert.True(GuiPipeline.ValidateDocument(GuiPipeline.DocumentStarter, said));
        GuiPipeline.ValidateStyleSheet(GuiPipeline.StyleSheetStarter, said);
        Assert.Empty(said);
    }

    /// A document's file goes in its group's folder: a second "Menu" document in another group takes
    /// its own file there, never over a file already in that folder, and a name that is not one file
    /// name is refused.
    [Fact]
    public void AFileBackedCreationNeverWritesOverAnotherAssetsSource()
    {
        AssetCreatorRegistry creators = new AssetCreatorRegistry();
        GuiCreators.Register(creators);
        AssetCreator? document = creators.FindByLabel("GUI Document");
        Assert.NotNull(document);

        string root = "scratch_guipipe_flat";
        _ = RemoveDirectoryRecursive(root);
        try
        {
            string sources = Join(root, "Sources");
            string dbRoot = Join(root, "db");
            Assert.True(CreateDirectory(root));
            Assert.True(CreateDirectory(sources));
            Assert.True(CreateDirectory(dbRoot));
            NativeFileSystem mount = new NativeFileSystem(dbRoot);
            NativeFileSystem sourcesMount = new NativeFileSystem(sources);
            SerializerFactory factory =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase db = new ContentDatabase(mount, factory, "asset");
            Group a = db.RootGroup.CreateGroup("A")!;
            Group b = db.RootGroup.CreateGroup("B")!;

            // Each in its group's folder; a file already in B's (edited, of no asset) is kept, the
            // creation taking the next free name.
            Assert.NotNull(document.Create(a, db.RootGroup, sourcesMount, "Menu"));
            Assert.True(FileExists(Join(sources, "A/Menu.xml")));
            string first = Join(sources, "B/Menu.xml");
            Assert.True(CreateDirectory(Join(sources, "B")));
            Write(first, "<edited/>");

            Assert.NotNull(document.Create(b, db.RootGroup, sourcesMount, "Menu"));
            Assert.Equal("<edited/>", ReadText(first));
            Assert.True(FileExists(Join(sources, "B/Menu.2.xml")));

            Assert.Null(document.Create(b, db.RootGroup, sourcesMount, "../Escape"));
            Assert.False(FileExists(Join(root, "Escape.xml")));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    /// The import's name clash rule, through the GUI importer (a document and a sheet share a stem
    /// easily): a sheet over a document of the same name is refused, the document untouched;
    /// re-importing the document's own file replaces it in place (its guid kept); another folder's
    /// file of the same name is refused, kept beside ("menu.2", its own copy "menu.2.xml"), or takes
    /// the asset over (guid kept, the other file's bytes in the asset's own copy, nothing left
    /// behind), as the context says; and the window's check (FindClash) says so first.
    [Fact]
    public void AnImportsNameClashesAnotherTypeRefusedAnotherFileRefusedKeptBesideOrReplacing()
    {
        GuiPipeline.RegisterAll();
        string root = "scratch_guipipe_clash";
        _ = RemoveDirectoryRecursive(root);
        try
        {
            string sources = Join(root, "Sources");
            string one = Join(root, "one");
            string two = Join(root, "two");
            string dbRoot = Join(root, "db");
            foreach (string folder in new[] { sources, one, two, dbRoot })
            {
                Assert.True(CreateDirectory(folder));
            }

            string doc = Join(one, "menu.xml");
            string sheet = Join(one, "menu.css");
            string otherDoc = Join(two, "menu.xml");
            Write(doc, "<Panel/>\n");
            Write(sheet, "label { color: #fff; }\n");
            Write(otherDoc, "<Label/>\n");

            NativeFileSystem mount = new NativeFileSystem(dbRoot);
            SerializerFactory factory =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase sourceDb = new ContentDatabase(mount, factory, "asset");
            Group group = sourceDb.RootGroup;
            IFileImporter importer = new GuiFileImporter();
            ImportContext context = new ImportContext(new NativeFileSystem(sources))
            {
                LedgerPath = ImportPaths.ImportLedgerPath(Join(root, ".cache")),
            };

            Result<Instance> made = importer.Import(doc, context, group, null, null, null);
            Assert.True(made.IsOk);
            Instance firstInstance = made.Value;
            Guid id = firstInstance.Id;
            Assert.Equal("Diligent.GUI.Pipeline.GuiDocumentAsset", firstInstance.TypeName);

            // A sheet named "menu": another type holds it. Said first, refused, nothing changed.
            ImportPlan plan = new ImportPlan();
            ImportPaths.SingleAssetPlan(sheet, plan);
            ImportClash typeClash = new ImportClash();
            importer.FindClash(group, sheet, plan, context.LedgerPath, typeClash);
            Assert.Equal(ImportClashKind.OtherType, typeClash.Kind);
            Assert.Contains("GuiDocumentAsset", ImportPaths.DescribeImportClash(typeClash),
                StringComparison.Ordinal);

            // No choice lets another type through.
            context.OnConflict = ImportConflictChoice.Replace;
            Assert.False(importer.Import(sheet, context, group, null, null, null).IsOk);
            Assert.Equal("Diligent.GUI.Pipeline.GuiDocumentAsset",
                group.GetInstance("menu")!.TypeName);

            // Under another name it comes in.
            ImportOptions named = new ImportOptions();
            ImportPaths.SingleAssetPlan(sheet, named.Selection);
            named.Selection.Entries[0].TargetName = "menu sheet";
            Assert.True(importer.Import(sheet, context, group, named, null, null).IsOk);
            context.OnConflict = ImportConflictChoice.Refuse;

            // The document's own file again (edited): a re-import, in place, no question.
            Write(doc, "<Panel id=\"edited\"/>\n");
            ImportClash reimport = new ImportClash();
            importer.FindClash(group, doc, null, context.LedgerPath, reimport);
            Assert.Equal(ImportClashKind.Reimport, reimport.Kind);
            Result<Instance> remade = importer.Import(doc, context, group, null, null, null);
            Assert.True(remade.IsOk);
            Assert.Equal(id, remade.Value.Id);
            Assert.Equal("menu.xml", FileOf(remade.Value));

            // Another folder's menu.xml: refused by default.
            ImportClash other = new ImportClash();
            importer.FindClash(group, otherDoc, null, context.LedgerPath, other);
            Assert.Equal(ImportClashKind.SameType, other.Kind);
            Assert.False(importer.Import(otherDoc, context, group, null, null, null).IsOk);
            Assert.Null(group.GetInstance("menu.2"));

            // Kept beside: its own asset and its own copy; the first's untouched.
            context.OnConflict = ImportConflictChoice.KeepBoth;
            Result<Instance> beside = importer.Import(otherDoc, context, group, null, null, null);
            Assert.True(beside.IsOk);
            Assert.Equal("menu.2", beside.Value.Name);
            Assert.NotEqual(id, beside.Value.Id);
            Assert.Equal("menu.2.xml", FileOf(beside.Value));
            Assert.Equal("menu.xml", FileOf(group.GetInstance("menu")!));

            // Replacing: the first asset takes the other file, its guid kept, into its own copy (no
            // copy beside it, none orphaned); the kept-beside asset's copy is untouched.
            context.OnConflict = ImportConflictChoice.Replace;
            Result<Instance> replaced =
                importer.Import(otherDoc, context, group, null, null, null);
            Assert.True(replaced.IsOk);
            Assert.Equal(id, replaced.Value.Id);
            Assert.Equal("menu.xml", FileOf(replaced.Value));
            Assert.Equal("<Label/>\n", ReadText(Join(sources, "menu.xml")));
            Assert.Equal("menu.2.xml", FileOf(group.GetInstance("menu.2")!));
            Assert.False(FileExists(Join(sources, "menu.3.xml")));
            Assert.Equal(otherDoc, ImportPaths.ImportOriginOf(context.LedgerPath, "menu.xml"));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    /// Replace over an asset whose copy another asset shares (the same bytes imported from two
    /// folders share one copy): the shared copy is left as it is, for the other asset, and the
    /// replaced asset takes a copy of its own.
    [Fact]
    public void ReplaceLeavesACopyAnotherAssetSharesAndCopiesInBesideIt()
    {
        GuiPipeline.RegisterAll();
        string root = "scratch_guipipe_shared";
        _ = RemoveDirectoryRecursive(root);
        try
        {
            string sources = Join(root, "Sources");
            string one = Join(root, "one");
            string two = Join(root, "two");
            string three = Join(root, "three");
            string dbRoot = Join(root, "db");
            foreach (string folder in new[] { sources, one, two, three, dbRoot })
            {
                Assert.True(CreateDirectory(folder));
            }

            string first = Join(one, "menu.xml");
            string twin = Join(two, "menu.xml");
            string other = Join(three, "menu.xml");
            Write(first, "<Panel/>\n");

            // The same bytes.
            Write(twin, "<Panel/>\n");
            Write(other, "<Label/>\n");

            NativeFileSystem mount = new NativeFileSystem(dbRoot);
            SerializerFactory factory =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase sourceDb = new ContentDatabase(mount, factory, "asset");
            Group group = sourceDb.RootGroup;
            IFileImporter importer = new GuiFileImporter();
            ImportContext context = new ImportContext(new NativeFileSystem(sources))
            {
                LedgerPath = ImportPaths.ImportLedgerPath(Join(root, ".cache")),
            };

            Assert.True(importer.Import(first, context, group, null, null, null).IsOk);
            context.OnConflict = ImportConflictChoice.KeepBoth;
            Result<Instance> beside = importer.Import(twin, context, group, null, null, null);
            Assert.True(beside.IsOk);
            Assert.Equal("menu.2", beside.Value.Name);
            Assert.Equal("menu.xml", FileOf(beside.Value));

            context.OnConflict = ImportConflictChoice.Replace;
            Result<Instance> replaced = importer.Import(other, context, group, null, null, null);
            Assert.True(replaced.IsOk);
            Assert.Equal("menu", replaced.Value.Name);
            Assert.NotEqual("menu.xml", FileOf(replaced.Value));
            Assert.Equal("<Panel/>\n", ReadText(Join(sources, "menu.xml")));
            Assert.Equal("menu.xml", FileOf(group.GetInstance("menu.2")!));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    private static bool Says(List<GuiDiagnostic> all, string part)
    {
        foreach (GuiDiagnostic diagnostic in all)
        {
            if (diagnostic.Message.Contains(part, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static void Write(string path, string text) =>
        Assert.True(WriteFile(path, Encoding.UTF8.GetBytes(text)).IsOk);

    private static string ReadText(string path)
    {
        List<byte> bytes = [];
        Assert.True(ReadFile(path, bytes).IsOk, path);
        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    /// The asset file an instance names.
    private static string FileOf(Instance instance) =>
        ((Asset)instance.ReadObject()!).FileName.Value;

    /// A scratch sources tree and a scratch cooked database over it, with a build context wired to
    /// both: real mounts, as a cook runs against.
    private sealed class Bed : IDisposable
    {
        private readonly string m_sourcesRoot;
        private readonly string m_cookedRoot;

        public Bed(string name)
        {
            m_sourcesRoot = $"scratch_guipipe_{name}_src";
            m_cookedRoot = $"scratch_guipipe_{name}_db";
            _ = RemoveDirectoryRecursive(m_sourcesRoot);
            _ = RemoveDirectoryRecursive(m_cookedRoot);
            _ = CreateDirectory(m_sourcesRoot);
            _ = CreateDirectory(m_cookedRoot);
            Sources = new NativeFileSystem(m_sourcesRoot);
            CookedMount = new NativeFileSystem(m_cookedRoot);
            Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
            Cooked = new ContentDatabase(CookedMount, Factory, "rasset");
            Context.Sources = Sources;
            Context.Database = Cooked;
            Context.Serializers = Factory;
            GuiResources.RegisterAll();
            GuiPipeline.RegisterAll();
        }

        public NativeFileSystem Sources { get; }

        public NativeFileSystem CookedMount { get; }

        public SerializerFactory Factory { get; }

        public ContentDatabase Cooked { get; }

        public AssetBuildContext Context { get; } = new AssetBuildContext();

        public void Stage(string fileName, string text) =>
            _ = WriteFile(Join(m_sourcesRoot, fileName), Encoding.UTF8.GetBytes(text));

        public Instance Output(string name, Type type) =>
            Cooked.RootGroup.CreateInstance(name, type.FullName!)!;

        public void Dispose()
        {
            _ = RemoveDirectoryRecursive(m_sourcesRoot);
            _ = RemoveDirectoryRecursive(m_cookedRoot);
        }
    }
}
