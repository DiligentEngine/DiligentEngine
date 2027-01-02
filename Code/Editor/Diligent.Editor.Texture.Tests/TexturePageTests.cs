namespace Diligent.Editor.Texture.Tests;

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
using Diligent.Texture;
using Diligent.Texture.Pipeline;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using SourceUsage = Diligent.Texture.Compression.TextureUsage;

/// The texture page from the image pages' markup (Data/Editor/ImagePage.xml) over a texture in a
/// project: a preset from the bar's menu one undo step however many settings it moves; Usage
/// setting the colour space in the same step, and a colour space that disagrees with it a notice;
/// what it says of its source read only.
public class TexturePageTests
{
    [Fact]
    public void APresetFromTheBarsMenuIsOneUndoStepHoweverManySettingsItMoves()
    {
        using Bed bed = new Bed();
        TextureEditorPage page = bed.Open();
        Assert.False(page.LoadFailed);
        Assert.NotNull(page.PresetButton);
        Assert.Equal(TextureEditorPage.Presets.Length, page.PresetButton.Menu.ItemCount);

        TextureAsset? asset = page.AssetObject as TextureAsset;
        Assert.NotNull(asset);
        Assert.True(asset.GenerateMipmaps);
        Assert.Equal(TextureWrap.Repeat, asset.WrapU);

        Assert.True(page.ApplyPreset("UI"));
        Assert.False(asset.GenerateMipmaps);
        Assert.Equal(TextureWrap.ClampToEdge, asset.WrapU);
        Assert.True(page.IsDirty);
        Assert.Equal("1", page.Fact("Mip Levels"));

        page.Commands.Undo();
        Assert.True(asset.GenerateMipmaps);
        Assert.Equal(TextureWrap.Repeat, asset.WrapU);

        // 4x4, 2x2, 1x1.
        Assert.Equal("3", page.Fact("Mip Levels"));
        Assert.False(page.Commands.CanUndo);
        Assert.False(page.ApplyPreset("No Such Preset"));
        page.OnClose();
    }

    [Fact]
    public void UsageSetsTheColourSpaceInTheSameStepATextureWhoseTwoDisagreeSaysSo()
    {
        using Bed bed = new Bed();
        TextureEditorPage page = bed.Open();

        TextureAsset? asset = page.AssetObject as TextureAsset;
        Assert.NotNull(asset);
        Assert.Equal(ImageColorSpace.Srgb, asset.ColorSpace);
        Assert.Equal(string.Empty, page.Notice("colorSpace"));

        page.Edit("Usage", new PropertyWrite(new Variant((long)SourceUsage.Normal)));
        Assert.Equal(SourceUsage.Normal, asset.Usage);
        Assert.Equal(ImageColorSpace.Linear, asset.ColorSpace);
        Assert.Equal(string.Empty, page.Notice("colorSpace"));

        // The colour space overridden to sRGB on a normal map: the notice says why not.
        page.Edit("ColorSpace", new PropertyWrite(new Variant((long)ImageColorSpace.Srgb)));
        Assert.NotEqual(string.Empty, page.Notice("colorSpace"));

        // Each was one step: two undos put both back.
        page.Commands.Undo();
        Assert.Equal(ImageColorSpace.Linear, asset.ColorSpace);
        Assert.Equal(string.Empty, page.Notice("colorSpace"));
        page.Commands.Undo();
        Assert.Equal(SourceUsage.Color, asset.Usage);
        Assert.Equal(ImageColorSpace.Srgb, asset.ColorSpace);
        Assert.False(page.Commands.CanUndo);

        Assert.Equal("bricks.png", page.SourceFile());
        Assert.Equal("4 x 4  (LDR)", page.Fact("Size"));
        Assert.NotEqual(string.Empty, page.Fact("Cooks To"));
        page.OnClose();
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

    /// A project with a 4x4 opaque picture ("bricks.png") and a texture over it ("Bricks").
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_texture_page_project";

        internal Bed()
        {
            // Read back by its type, as the editor registers it.
            TexturePipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            Diligent.Image.Image picture = new Diligent.Image.Image(4, 4, PixelFormat.RGBA8);
            Span<byte> pixels = picture.PixelData;
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = (byte)(((i % 4) == 3) ? 255 : (i * 7));
            }

            Assert.True(ImageIO.SaveImage(picture,
                CorePath.Join(Project.SourcesRoot(), "bricks.png"), ImageFileFormat.PNG).IsOk);

            Bricks = Project.SourceDb.RootGroup.CreateInstance("Bricks",
                typeof(TextureAsset).FullName!)!;
            Assert.NotNull(Bricks);

            TextureAsset asset = new TextureAsset();
            asset.FileName.Set("bricks.png");
            asset.SetupFor3D();
            Assert.True(Bricks.WriteObject(asset).IsOk);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal Instance Bricks { get; }

        /// The page over the texture.
        internal TextureEditorPage Open() =>
            new TextureEditorPage(Context,
                new AssetPageServices { LoadMarkup = LoadMarkup }, Bricks);

        public void Dispose()
        {
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
