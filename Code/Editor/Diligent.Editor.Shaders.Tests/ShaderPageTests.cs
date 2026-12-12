using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Shaders;
using Diligent.Shaders.Pipeline;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Shaders.Tests;

/// The shader page over its markup without a host (no preview drawn): the source read and checked
/// against the engine's library (what the shader is, its properties), a broken edit's problem with
/// the preview kept on the last version that compiled and saying so, and one history for the code
/// and the asset's grid. Skipped where no shader compiler is available, as the pipeline's tests
/// are.
public class ShaderPageTests
{
    [Fact]
    public void RegisteredForTheShaderAsset()
    {
        // No services: the registration only, before the context it outlives.
        AssetPageServicesSource none = new AssetPageServicesSource();
        EditorContext context = new EditorContext();
        ShaderEditor.Register(context, none, "Engine/Shaders");

        IEditorPageFactory? found = context.Pages.FindFactory(typeof(ShaderAsset));
        Assert.NotNull(found);
        Assert.Equal(typeof(ShaderAsset), found.PrimaryType);
    }

    [Fact]
    public void CheckedAgainstTheEnginesLibraryABrokenEditsProblemWithThePreviewKeptOneHistoryWithTheGrid()
    {
        if (!HaveCompiler())
        {
            // No shader compiler: nothing to check against.
            return;
        }

        using Bed bed = new Bed();
        ShaderEditorPage page = bed.Open();
        Assert.False(page.LoadFailed);
        Assert.NotNull(page.Code);
        Assert.Equal(bed.Source, page.Text());
        Assert.Equal(0, page.ErrorCount);
        Assert.Equal("Unlit surface shader", page.Kind);
        Assert.Equal(1, page.PropertyCount);
        Assert.False(page.PreviewStale);

        // Broken: its problem, and the preview kept on the last version that compiled.
        uint last = page.Code!.Document!.LineCount - 1;
        page.Code.SetCaret(new CodePosition(last, 0));
        page.Code.Type("this is not hlsl\n");
        page.CheckNow();
        Assert.True(page.ErrorCount > 0);
        Assert.Equal(string.Empty, page.Kind);
        Assert.True(page.PreviewStale);

        // The grid's edit after the typing: one history, undone in order.
        page.Edit("Name", new PropertyWrite(new Variant("Paint")));
        ShaderAsset? asset = page.AssetObject as ShaderAsset;
        Assert.NotNull(asset);
        Assert.Equal("Paint", asset.Name);

        // The name.
        page.Commands.Undo();
        Assert.Equal("Colour", ((ShaderAsset)page.AssetObject!).Name);
        Assert.NotEqual(bed.Source, page.Text());

        // The typing.
        page.Commands.Undo();
        Assert.Equal(bed.Source, page.Text());
        page.CheckNow();
        Assert.Equal(0, page.ErrorCount);
        Assert.False(page.PreviewStale);
        page.OnClose();
    }

    private static bool HaveCompiler()
    {
        using ShaderCompiler compiler = new ShaderCompiler();
        return compiler.Initialize().IsOk;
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

    /// A project with the gallery's first lesson ("Colour", Sources/Colour.hlsl: an unlit surface
    /// shader with one property).
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_shader_page_project";

        internal Bed()
        {
            // The instance's type, written and read back.
            ShadersPipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            Assert.True(ReadData(
                "SampleProjects/ShaderGallery/Sources/Shaders/01_UnlitColour.hlsl",
                out string source));

            // Line feeds alone, as the page's code document holds a file's text: a Windows
            // checkout gives the sample CRLF endings.
            Source = source.Replace("\r", string.Empty, StringComparison.Ordinal);
            Assert.True(FileSystem.WriteFile(
                CorePath.Join(Project.SourcesRoot(), "Colour.hlsl"),
                System.Text.Encoding.UTF8.GetBytes(Source)).IsOk);

            Colour = Project.SourceDb.RootGroup.CreateInstance("Colour",
                typeof(ShaderAsset).FullName!)!;
            Assert.NotNull(Colour);

            ShaderAsset asset = new ShaderAsset
            {
                Name = "Colour",
            };

            asset.FileName.Set("Colour.hlsl");
            Assert.True(Colour.WriteObject(asset).IsOk);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal CodeLanguages Languages { get; } = new CodeLanguages(ReadData);

        internal Instance Colour { get; }

        internal string Source { get; }

        /// The page over the shader.
        internal ShaderEditorPage Open() =>
            new ShaderEditorPage(Context,
                new AssetPageServices { LoadMarkup = LoadMarkup, Languages = Languages },
                Colour, CorePath.Join(DataRoot.FindDataRoot(), "Engine/Shaders"));

        public void Dispose()
        {
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
