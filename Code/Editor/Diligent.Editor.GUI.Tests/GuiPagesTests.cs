using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.GUI.Pipeline;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.GUI.Tests;

/// The GUI asset pages over their markup: a document's code checked as the cook checks it, its
/// problems on their lines; a sheet previewed over markup of the page's own (first a little of
/// everything, which builds clean), whose edits never dirty the sheet and are kept in the project's
/// editor settings, whose problems are named apart, and which can be a copy of a document's markup;
/// and a document's preview built in the runtime's GUI, kept while the code does not build.
public class GuiPagesTests
{
    private const string Hud = "<Panel class=\"hud\">\n    <Label class=\"score\" text=\"0\"/>\n</Panel>\n";
    private const string Sheet = ".hud { padding: 8px; }\n.score { color: #ffcc00; }\n";

    [Fact]
    public void RegisteredForTheDocumentAndTheSheet()
    {
        // No services: the registration only, before the context it outlives.
        AssetPageServicesSource none = new AssetPageServicesSource();
        EditorContext context = new EditorContext();
        GuiEditor.Register(context, none);
        Assert.NotNull(context.Pages.FindFactory(typeof(GuiDocumentAsset)));
        Assert.NotNull(context.Pages.FindFactory(typeof(GuiStyleSheetAsset)));
    }

    [Fact]
    public void TheMarkupASheetIsFirstPreviewedOverBuildsClean()
    {
        List<GuiDiagnostic> found = [];
        Assert.True(GuiPipeline.ValidateDocument(GuiPages.StockPreviewMarkup, found));
        Assert.Empty(found);
    }

    [Fact]
    public void ADocumentsCodeCheckedAsTheCookChecksItItsProblemsOnTheirLines()
    {
        using Bed bed = new Bed();
        GuiAssetEditorPage page = bed.Open(bed.HudDocument, GuiAssetKind.Document);
        Assert.False(page.LoadFailed);
        Assert.NotNull(page.Code);
        Assert.Equal(Hud, page.Text());
        Assert.Equal(0, page.ErrorCount);

        // A document is previewed as it is.
        Assert.Null(page.PreviewMarkupEditor);
        Assert.False(page.Code.TokensOf(0).IsEmpty);

        CodeEditor code = page.Code;
        code.SetCaret(new CodePosition(1, 0));
        code.Type("<Label text=\"unclosed\n");
        page.CheckNow();
        Assert.True(page.ErrorCount > 0);
        Assert.Equal(string.Empty, page.Found[0].File);

        page.Commands.Undo();
        page.CheckNow();
        Assert.Equal(0, page.ErrorCount);
        page.OnClose();
    }

    [Fact]
    public void ASheetOverMarkupOfThePagesOwnKeptApartFromTheAssetItsProblemsNamedApart()
    {
        using Bed bed = new Bed();
        GuiAssetEditorPage page = bed.Open(bed.Theme, GuiAssetKind.StyleSheet);
        Assert.NotNull(page.PreviewMarkupEditor);
        Assert.Equal(GuiPages.StockPreviewMarkup, page.PreviewMarkup());
        Assert.Equal(0, page.ErrorCount);

        // Its edits: the preview's, not the sheet's.
        page.PreviewMarkupEditor.SetCaret(new CodePosition(0, 0));
        page.PreviewMarkupEditor.Type("<Broken\n");
        Assert.False(page.IsDirty);
        Assert.False(page.Commands.CanUndo);
        page.CheckNow();
        Assert.True(page.ErrorCount > 0);
        Assert.Equal(GuiPages.PreviewMarkupName, page.Found[0].File);

        // Kept for the sheet in the project's editor settings.
        GuiSheetPreviewSettings? kept = bed.Store.Find<GuiSheetPreviewSettings>();
        Assert.NotNull(kept);
        Assert.Equal(bed.Theme.Id, Assert.Single(kept.Sheets).Asset);
        Assert.StartsWith("<Broken", kept.Sheets[0].Markup, StringComparison.Ordinal);

        // Over a copy of a document's markup; the sheet opened again shows what was kept.
        page.PreviewOverDocument(bed.HudDocument.Id);
        Assert.Equal(Hud, page.PreviewMarkup());
        Assert.Equal(0, page.ErrorCount);
        page.OnClose();

        GuiAssetEditorPage again = bed.Open(bed.Theme, GuiAssetKind.StyleSheet);
        Assert.Equal(Hud, again.PreviewMarkup());
        again.OnClose();
    }

    /// With the runtime's GUI the preview builds from the code; code that does not build keeps the
    /// last good one and says so; closing lets it go.
    [Fact]
    public void ADocumentsPreviewBuildsInTheRuntimesGuiAndKeepsTheLastGoodOne()
    {
        using GuiPageHost host = new GuiPageHost();
        using Bed bed = new Bed();
        GuiAssetEditorPage page = bed.Open(bed.HudDocument, GuiAssetKind.Document, host);

        SceneRoot? good = page.PreviewRoot;
        Assert.NotNull(good);
        Assert.False(page.PreviewStale);

        CodeEditor code = page.Code!;
        code.SetCaret(new CodePosition(1, 0));
        code.Type("<Label text=\"unclosed\n");
        page.CheckNow();
        Assert.Same(good, page.PreviewRoot);
        Assert.True(page.PreviewStale);

        page.OnClose();
        Assert.Null(page.PreviewRoot);
    }

    private static bool ReadData(string relative, out string outText)
    {
        outText = string.Empty;
        string data = DataRoot.FindDataRoot();
        if (data.Length == 0)
        {
            return false;
        }

        List<byte> bytes = [];
        if (FileSystem.ReadFile(CorePath.Join(data, relative), bytes).IsError)
        {
            return false;
        }

        outText = System.Text.Encoding.UTF8.GetString([.. bytes]);
        return true;
    }

    /// Markup under the data root, with the elements the editor's window registers.
    private static Node? LoadMarkup(string relative)
    {
        Assert.True(ReadData(relative, out string text));

        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        Coding.RegisterCodeElements();
        MarkupLoader loader = new MarkupLoader(ElementSet.All());
        return loader.LoadFromString(text);
    }

    /// A project with a document ("Hud", Sources/Hud.xml) and a sheet ("Theme", Sources/Theme.css),
    /// its editor settings the context's.
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_gui_page_project";

        internal Bed()
        {
            // The instances' types, written and read back, and the settings section's type.
            GuiPipeline.RegisterAll();
            GuiEditorSerializables.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);
            Context.ProjectEditorSettings = Store;

            string sources = Project.SourcesRoot();
            Assert.True(FileSystem.WriteFile(CorePath.Join(sources, "Hud.xml"),
                System.Text.Encoding.UTF8.GetBytes(Hud)).IsOk);
            Assert.True(FileSystem.WriteFile(CorePath.Join(sources, "Theme.css"),
                System.Text.Encoding.UTF8.GetBytes(Sheet)).IsOk);

            HudDocument = Project.SourceDb.RootGroup.CreateInstance("Hud",
                typeof(GuiDocumentAsset).FullName!)!;
            Theme = Project.SourceDb.RootGroup.CreateInstance("Theme",
                typeof(GuiStyleSheetAsset).FullName!)!;
            Assert.NotNull(HudDocument);
            Assert.NotNull(Theme);

            GuiDocumentAsset document = new GuiDocumentAsset();
            document.FileName.Set("Hud.xml");
            Assert.True(HudDocument.WriteObject(document).IsOk);

            GuiStyleSheetAsset sheet = new GuiStyleSheetAsset();
            sheet.FileName.Set("Theme.css");
            Assert.True(Theme.WriteObject(sheet).IsOk);
        }

        internal EditorProject Project { get; }

        /// Borrowed by the context, which is cleared of it first.
        internal SettingsStore Store { get; } = new SettingsStore();

        internal EditorContext Context { get; } = new EditorContext();

        internal CodeLanguages Languages { get; } = new CodeLanguages(ReadData);

        internal Instance HudDocument { get; }

        internal Instance Theme { get; }

        /// The page over `instance`. `host` (may be null) is the runtime the preview builds in.
        internal GuiAssetEditorPage Open(Instance instance, GuiAssetKind kind,
            GuiPageHost? host = null) =>
            new GuiAssetEditorPage(Context,
                new AssetPageServices
                {
                    LoadMarkup = LoadMarkup,
                    Languages = Languages,
                    Host = host,
                },
                instance, kind);

        public void Dispose()
        {
            Context.ProjectEditorSettings = null;
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
