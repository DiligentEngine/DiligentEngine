namespace Diligent.Editor.Heightfield.Tests;

using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Heightfield.Pipeline;
using Diligent.Image.IO;
using Diligent.Image;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

/// The heightfield page from the image pages' markup (Data/Editor/ImagePage.xml) over a
/// heightfield in a project: its heights normalised from its own lowest sample to its highest, a
/// sample read in metres, its facts following an edit, and a blank field said in the picture's
/// place.
public class HeightfieldPageTests
{
    [Fact]
    public void ItsHeightsFromTheLowestToTheHighestASampleInMetresItsFactsFollowingAnEdit()
    {
        using Bed bed = new Bed();
        HeightfieldEditorPage page = bed.Open(bed.Ridge);
        Assert.False(page.LoadFailed);

        ImageInspectView view = page.Preview!.View;
        Assert.True(view.HasImage);
        Assert.True(view.ValueAt(0, 0, out ImagePixel pixel));
        Assert.Equal(0, pixel.R);
        Assert.True(view.ValueAt(1, 0, out pixel));
        Assert.Equal(255, pixel.R);
        Assert.True(view.ValueAt(2, 0, out pixel));
        Assert.Equal(128, pixel.R);

        Assert.True(page.SampleAt(1, 0, out ushort sample));
        Assert.Equal(192 * 257, sample);
        Assert.True(Near(page.HeightOf(65535), 90.0f));
        Assert.True(Near(page.HeightOf(0), -10.0f));
        Assert.False(page.SampleAt(3, 0, out _));
        Assert.Equal("3 x 1", page.Fact("Source Size"));

        // 192/255 of the way from -10 to 90.
        Assert.Equal("65.29 m", page.Fact("Highest"));

        page.Edit("MaxY", new PropertyWrite(new Variant(190.0)));
        Assert.Equal("140.59 m", page.Fact("Highest"));
        page.Commands.Undo();
        Assert.Equal("65.29 m", page.Fact("Highest"));
        Assert.Equal("-0.50 m", HeightfieldEditorPage.MetresText(-0.5f));
        page.OnClose();
    }

    [Fact]
    public void ABlankHeightfieldSaidInThePicturesPlace()
    {
        using Bed bed = new Bed();
        HeightfieldEditorPage page = bed.Open(bed.Flat);
        Assert.False(page.LoadFailed);
        Assert.False(page.Preview!.View.HasImage);
        Assert.True(page.Content.FindElement("image-empty")!.Displayed);
        Assert.Equal("Not set", page.SourceFile());
        page.OnClose();
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-3f;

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

    /// A project with a 3x1 heightmap ("ridge.png": 64, 192, 128), a heightfield over it ("Ridge")
    /// and a blank one ("Flat"), both from -10 to 90 m.
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_heightfield_page_project";

        internal Bed()
        {
            // Read back by its type, as the editor registers it.
            HeightfieldPipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            Diligent.Image.Image map = new Diligent.Image.Image(3, 1, PixelFormat.R8, [64, 192, 128]);
            Assert.True(ImageIO.SaveImage(map,
                CorePath.Join(Project.SourcesRoot(), "ridge.png"), ImageFileFormat.PNG).IsOk);

            Group top = Project.SourceDb.RootGroup;
            string typeName = typeof(HeightfieldAsset).FullName!;
            Ridge = top.CreateInstance("Ridge", typeName)!;
            Flat = top.CreateInstance("Flat", typeName)!;
            Assert.NotNull(Ridge);
            Assert.NotNull(Flat);

            HeightfieldAsset asset = new HeightfieldAsset
            {
                MinY = -10.0f,
                MaxY = 90.0f,
            };

            Assert.True(Flat.WriteObject(asset).IsOk);
            asset.FileName.Set("ridge.png");
            Assert.True(Ridge.WriteObject(asset).IsOk);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal Instance Ridge { get; }

        internal Instance Flat { get; }

        /// The page over `instance`.
        internal HeightfieldEditorPage Open(Instance instance) =>
            new HeightfieldEditorPage(Context,
                new AssetPageServices { LoadMarkup = LoadMarkup }, instance);

        public void Dispose()
        {
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
