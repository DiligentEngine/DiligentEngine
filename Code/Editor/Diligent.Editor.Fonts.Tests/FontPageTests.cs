using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Fonts.Pipeline;
using Diligent.GUI;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Fonts.Tests;

/// The font page from the image pages' markup (Data/Editor/ImagePage.xml) over a font in a project:
/// its atlas baked and shown with its facts; the ramp's sizes a row of its own, one undo step, text
/// that is no list refused; the row gone while a distance field bakes one size.
public class FontPageTests
{
    [Fact]
    public void ItsAtlasBakedAndShownTheRampsSizesARowOfItsOwnOneUndoStepTextThatIsNoListRefused()
    {
        using Bed bed = new Bed();
        FontEditorPage page = bed.Open();
        Assert.False(page.LoadFailed);
        Assert.True(page.Preview!.View.HasImage);
        Assert.True(page.PreviewGlyphs > 50);
        Assert.Equal("roboto.ttf", page.SourceFile());
        Assert.NotEqual(string.Empty, page.Fact("Atlas"));
        Assert.Equal("12, 16", Sizes(page));

        FontAsset? asset = page.AssetObject as FontAsset;
        Assert.NotNull(asset);
        Assert.False(page.SetSizes("12, big"));
        Assert.NotEqual(string.Empty, page.Notice("sizes"));
        Assert.Equal("12, 16", Sizes(page));
        Assert.False(page.Commands.CanUndo);

        Assert.True(page.SetSizes("10 20.5"));
        Assert.Equal(string.Empty, page.Notice("sizes"));
        Assert.Equal(2, asset.Sizes.Count);
        Assert.True(System.Math.Abs(asset.Sizes[1] - 20.5f) < 1e-4f);
        Assert.Equal("10, 20.5", Sizes(page));

        page.Commands.Undo();
        Assert.Equal(2, asset.Sizes.Count);
        Assert.Equal(16.0f, asset.Sizes[1]);
        Assert.Equal("12, 16", Sizes(page));

        // A distance field bakes one size: the ramp's row goes while it does.
        page.Edit("Mode", new PropertyWrite(new Variant((long)FontBakeMode.DistanceField)));
        Assert.False(page.Ramp.FindInfo("sizes")!.Visible);
        page.Commands.Undo();
        Assert.True(page.Ramp.FindInfo("sizes")!.Visible);
        page.OnClose();
    }

    [Fact]
    public void BrowseOnTheSourceRowPicksAnotherFontFileOfTheProjectsTheRelinkIsOneUndoStep()
    {
        using Bed bed = new Bed();
        string sources = bed.Project.SourcesRoot();
        string faces = CorePath.Join(sources, "faces");
        Assert.True(FileSystem.CreateDirectory(faces));

        byte[] notAFont = [(byte)'x'];
        Assert.True(FileSystem.WriteFile(CorePath.Join(faces, "bold.otf"), notAFont).IsOk);
        Assert.True(FileSystem.WriteFile(CorePath.Join(sources, "readme.txt"), notAFont).IsOk);

        FontEditorPage page = bed.Open();
        Assert.False(page.LoadFailed);
        page.BrowseSource();

        PickerRequest? picked = bed.Picked;
        Assert.NotNull(picked);
        Assert.NotNull(picked.OnPicked);
        Assert.Equal("roboto.ttf", picked.Current);

        // The font files, not the text.
        Assert.Equal(2, picked.Items.Count);
        Assert.Equal("faces/bold.otf", picked.Items[0].Key);
        Assert.Equal("roboto.ttf", picked.Items[1].Key);

        picked.OnPicked("faces/bold.otf");
        Assert.Equal("faces/bold.otf", page.SourceFile());
        Assert.True(page.Commands.CanUndo);
        page.Commands.Undo();
        Assert.Equal("roboto.ttf", page.SourceFile());
        page.OnClose();
    }

    private static string Sizes(FontEditorPage page) => page.Ramp.GetValue("sizes", 0).AsString;

    /// Markup under the data root, with the elements the editor's window registers.
    private static Node? LoadMarkup(string relative)
    {
        string data = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, data);

        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(CorePath.Join(data, relative), bytes).IsOk);

        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        MarkupLoader loader = new MarkupLoader(ElementSet.All());
        return loader.LoadFromString(System.Text.Encoding.UTF8.GetString([.. bytes]));
    }

    /// A project holding Roboto ("roboto.ttf") as a raster ramp of 12 and 16 over printable ASCII.
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_font_page_project";

        internal Bed()
        {
            // Read back by its type, as the editor registers it.
            FontsPipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            string data = DataRoot.FindDataRoot();
            Assert.NotEqual(string.Empty, data);

            List<byte> bytes = [];
            Assert.True(FileSystem.ReadFile(
                CorePath.Join(data, "Engine/Fonts/roboto/Roboto-Bold.ttf"), bytes).IsOk);
            Assert.True(FileSystem.WriteFile(
                CorePath.Join(Project.SourcesRoot(), "roboto.ttf"), [.. bytes]).IsOk);

            Roboto = Project.SourceDb.RootGroup.CreateInstance("Roboto",
                typeof(FontAsset).FullName!)!;
            Assert.NotNull(Roboto);

            FontAsset asset = new FontAsset
            {
                Mode = FontBakeMode.RasterRamp,
                FirstCodepoint = 32,
                LastCodepoint = 126,
            };

            asset.FileName.Set("roboto.ttf");
            asset.Sizes.Clear();
            asset.Sizes.Add(12.0f);
            asset.Sizes.Add(16.0f);
            Assert.True(Roboto.WriteObject(asset).IsOk);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal Instance Roboto { get; }

        /// What the page last asked the picker to show.
        internal PickerRequest? Picked { get; private set; }

        /// The page over the font, its atlas baked: it bakes on the light lane, so the pool is
        /// drained before the page is handed back.
        internal FontEditorPage Open()
        {
            FontEditorPage page = new FontEditorPage(Context,
                new AssetPageServices
                {
                    LoadMarkup = LoadMarkup,
                    Pick = request => Picked = request,
                },
                Roboto);

            Context.Tasks.Finish();
            return page;
        }

        public void Dispose()
        {
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
