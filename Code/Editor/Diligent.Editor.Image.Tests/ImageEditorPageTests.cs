namespace Diligent.Editor.Image.Tests;

using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Image.IO;
using Diligent.Image;
using Diligent.Image.Pipeline;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using Label = Diligent.GUI.Label;
using PropertyInfo = Diligent.GUI.PropertyInfo;

/// The image editor's registration, then the page from the image pages' markup
/// (Data/Editor/ImagePage.xml) over an image in a project: its picture decoded from the source
/// file and its pixels read, its facts read only, an edit of its colour space one undo step, a
/// source file that is not there said in the picture's place, and an asset that did not read.
public class ImageEditorPageTests
{
    [Fact]
    public void TheFactoryReportsTheImageAssetPrimaryType()
    {
        AssetPageServicesSource none = new AssetPageServicesSource();
        ImageEditorPageFactory factory = new ImageEditorPageFactory(none);
        Assert.Equal(typeof(ImageAsset), factory.PrimaryType);
    }

    [Fact]
    public void RegisteringRoutesImageAssetToTheFactory()
    {
        // No services: the registration only, before the context it outlives.
        AssetPageServicesSource none = new AssetPageServicesSource();
        EditorContext context = new EditorContext();
        ImageEditor.Register(context, none);

        IEditorPageFactory? found = context.Pages.FindFactory(typeof(ImageAsset));
        Assert.NotNull(found);
        Assert.Equal(typeof(ImageAsset), found.PrimaryType);
        Assert.Equal("RGBA32F (HDR)",
            ImageAssetEdit.PixelFormatLabel(PixelFormat.RGBA32F));
        Assert.Equal("?", ImageAssetEdit.PixelFormatLabel(PixelFormat.R16F));
    }

    [Fact]
    public void TheSourceDecodedIntoThePictureItsPixelsReadItsFactsReadOnlyItsKindNamed()
    {
        using Bed bed = new Bed();
        ImageEditorPage page = bed.Open(bed.Dot);
        Assert.False(page.LoadFailed);

        // The kit's bar: save, undo, redo, discard, cook, rebuild.
        Assert.NotNull(page.Bar);
        Assert.Equal(6, page.Bar.Count);
        Assert.NotNull(page.Preview);

        ImageInspectView view = page.Preview.View;
        Assert.True(view.HasImage);
        Assert.Equal(4u, view.Pixels!.Width);
        Assert.Equal(2u, view.Pixels.Height);
        Assert.True(view.ValueAt(0, 0, out ImagePixel pixel));
        Assert.Equal(255, pixel.R);
        Assert.Equal(0, pixel.G);
        Assert.Equal(128, pixel.A);
        Assert.False(page.Content.FindElement("image-empty")!.Displayed);
        Assert.Equal("Image", ((Label)page.Content.FindElement("page-kind")!).Text);

        Assert.Equal("dot.png", page.SourceFile());
        Assert.Equal("4 x 2", page.Fact("Dimensions"));
        Assert.Equal("RGBA8", page.Fact("Pixel Format"));

        List<PropertyInfo> facts = [];
        page.Facts.GetProperties(string.Empty, facts);
        Assert.NotEmpty(facts);
        foreach (PropertyInfo info in facts)
        {
            Assert.True(info.ReadOnly);
        }

        // The grid: the notices' section, the asset's, then the facts'.
        Assert.Same(page.Sections, page.Grid!.Source);
        Assert.Equal(3, page.Sections.SectionCount);
        page.OnClose();
    }

    [Fact]
    public void AnEditOfTheColourSpaceIsOneUndoStepAndSaveWritesIt()
    {
        using Bed bed = new Bed();
        ImageEditorPage page = bed.Open(bed.Dot);

        ImageAsset? asset = page.AssetObject as ImageAsset;
        Assert.NotNull(asset);
        Assert.Equal(ImageColorSpace.Srgb, asset.ColorSpace);

        page.Edit("ColorSpace",
            new PropertyWrite(new Variant((long)ImageColorSpace.Linear)));
        Assert.Equal(ImageColorSpace.Linear, asset.ColorSpace);
        Assert.True(page.IsDirty);

        page.Commands.Undo();
        Assert.Equal(ImageColorSpace.Srgb, asset.ColorSpace);
        Assert.Equal((long)ImageColorSpace.Srgb,
            page.Properties!.GetValue("ColorSpace", 0).AsInt);

        page.Commands.Redo();
        Assert.Equal(ImageColorSpace.Linear, asset.ColorSpace);
        Assert.True(page.Save().IsOk);
        Assert.False(page.IsDirty);

        ImageAsset? read = bed.Dot.ReadObject() as ImageAsset;
        Assert.NotNull(read);
        Assert.Equal(ImageColorSpace.Linear, read.ColorSpace);
        page.OnClose();
    }

    [Fact]
    public void ASourceFileThatIsNotThereIsSaidInThePicturesPlaceAnUnreadAssetInTheGrids()
    {
        using Bed bed = new Bed();
        ImageEditorPage gone = bed.Open(bed.Gone);
        Assert.False(gone.LoadFailed);
        Assert.False(gone.Preview!.View.HasImage);
        Assert.True(gone.Content.FindElement("image-empty")!.Displayed);
        Assert.False(gone.Content.FindElement("image-stage")!.Displayed);
        Assert.Equal("gone.png is missing or did not decode.",
            ((Label)gone.Content.FindElement("image-empty-text")!).Text);
        gone.OnClose();

        ImageEditorPage unread = bed.Open(bed.Unread);
        Assert.True(unread.LoadFailed);
        Assert.True(unread.Content.FindElement("page-state")!.Displayed);
        Assert.False(unread.Grid!.Displayed);
        Assert.True(unread.Save().IsError);
        unread.OnClose();
    }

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

    /// A project with a 4x2 picture ("dot.png": its top left pixel red, half transparent), an
    /// image over it ("Dot"), one over a file that is not there ("Gone") and one with nothing
    /// written ("Unread").
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_image_page_project";

        internal Bed()
        {
            // Read back by its type, as the editor registers it.
            ImagePipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            Diligent.Image.Image picture = new Diligent.Image.Image(4, 2, PixelFormat.RGBA8);
            Span<byte> pixels = picture.PixelData;
            pixels.Fill(255);
            pixels[1] = 0;
            pixels[2] = 0;
            pixels[3] = 128;
            Assert.True(ImageIO.SaveImage(picture,
                CorePath.Join(Project.SourcesRoot(), "dot.png"), ImageFileFormat.PNG).IsOk);

            Group top = Project.SourceDb.RootGroup;
            string typeName = typeof(ImageAsset).FullName!;
            Dot = top.CreateInstance("Dot", typeName)!;
            Gone = top.CreateInstance("Gone", typeName)!;
            Unread = top.CreateInstance("Unread", typeName)!;
            Assert.NotNull(Dot);
            Assert.NotNull(Gone);
            Assert.NotNull(Unread);

            ImageAsset asset = new ImageAsset();
            asset.FileName.Set("dot.png");
            Assert.True(Dot.WriteObject(asset).IsOk);
            asset.FileName.Set("gone.png");
            Assert.True(Gone.WriteObject(asset).IsOk);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal Instance Dot { get; }

        internal Instance Gone { get; }

        internal Instance Unread { get; }

        /// The page over `instance`.
        internal ImageEditorPage Open(Instance instance) =>
            new ImageEditorPage(Context,
                new AssetPageServices { LoadMarkup = LoadMarkup }, instance);

        public void Dispose()
        {
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
