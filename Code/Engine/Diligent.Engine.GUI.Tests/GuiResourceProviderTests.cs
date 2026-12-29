using System;
using System.Collections.Generic;
using System.Text;
using Diligent.GUI;
using Diligent.Imaging;
using Diligent.VG.SVG;
using Xunit;

namespace Diligent.Engine.GUI.Tests;

/// The GUI's resources by asset guid: documents, sheets, vector images and textures, each only as
/// what it was cooked as, and a re-cook seen at the next poll.
public sealed class GuiResourceProviderTests
{
    [Fact]
    public void TheProviderAnswersDocumentsSheetsVectorImagesAndTexturesByGuidOnlyAsWhatTheyAre()
    {
        // DISPOSED LAST: the provider lets go of its bindings through it.
        using GuiTestProject project = new GuiTestProject("scratch_engine_gui_provider");
        Guid menu = project.Document("menu", "<Panel id=\"menu\"/>");
        Guid sheet = project.Sheet("game", "#menu { width: 10px; }");
        Guid icon = project.Vector("icon",
            "<svg width='8' height='8'><rect width='8' height='8'/></svg>");
        Guid map = project.Texture("map", 128, 64);
        string menuPath = GuiTestProject.Braced(menu);

        // The bare guid too.
        string sheetPath = sheet.ToString();
        string iconPath = GuiTestProject.Braced(icon);
        string mapPath = GuiTestProject.Braced(map);

        List<ImageData?> told = [];
        using GuiResourceProvider provider = new GuiResourceProvider();
        StringBuilder text = new StringBuilder();
        Assert.True(!provider.LoadText(menuPath, text), "no resource manager yet");
        provider.SetResourceManager(project.Resources);
        provider.SetTextureSink((key, view) => told.Add(view.IsValid ? key : null));

        Assert.True(provider.LoadText(menuPath, text));
        Assert.Equal("<Panel id=\"menu\"/>", text.ToString());
        _ = text.Clear();
        Assert.True(provider.LoadText(sheetPath, text));
        Assert.Equal("#menu { width: 10px; }", text.ToString());
        Assert.True(!provider.LoadText("menu.xml", text), "a path is not a guid");
        Assert.True(!provider.LoadText(iconPath, text), "a vector image is no text");

        SVGDocument? picture = provider.LoadSvg(iconPath);
        Assert.NotNull(picture);
        Assert.True(ReferenceEquals(provider.LoadSvg(iconPath), picture), "parsed once");
        Assert.Null(provider.LoadSvg(GuiTestProject.Braced(sheet)));

        ImageData? image = provider.LoadImage(mapPath);
        Assert.NotNull(image);
        Assert.Equal(128u, image.Width);
        Assert.Equal(64u, image.Height);
        Assert.True(ReferenceEquals(provider.LoadImage(mapPath), image),
            "one key per texture");
        Assert.Single(told);
        Assert.True(ReferenceEquals(told[0], image), "the renderers learn it");
        Assert.Null(provider.LoadImage(menuPath));

        // Another project (or none): the key stops standing for the texture, and nothing resolves.
        provider.SetResourceManager(null);
        Assert.Equal(2, told.Count);
        Assert.Null(told[1]);
        Assert.False(provider.LoadText(menuPath, text));
        Assert.Null(provider.LoadImage(mapPath));
    }

    [Fact]
    public void ASheetCookedAgainIsSeenAtTheNextPollOnce()
    {
        using GuiTestProject project = new GuiTestProject("scratch_engine_gui_poll");
        Guid sheet = project.Sheet("game", "#a { width: 1px; }");
        string sheetPath = GuiTestProject.Braced(sheet);
        using GuiResourceProvider provider = new GuiResourceProvider();
        provider.SetResourceManager(project.Resources);
        try
        {
            StringBuilder text = new StringBuilder();
            Assert.True(provider.LoadText(sheetPath, text));
            Assert.False(provider.Poll());
            project.RewriteSheet(sheet, "#a { width: 2px; }");
            Assert.True(provider.Poll());
            _ = text.Clear();
            Assert.True(provider.LoadText(sheetPath, text));
            Assert.Equal("#a { width: 2px; }", text.ToString());
            Assert.False(provider.Poll());
        }
        finally
        {
            // Before the project goes.
            provider.SetResourceManager(null);
        }
    }

    [Fact]
    public void TheProviderCutsASpriteAtlassFramesAndClipsFromItsSheetsTexture()
    {
        using GuiTestProject project = new GuiTestProject("scratch_engine_gui_atlas");
        Guid map = project.Texture("map", 128, 64);
        Guid walker = project.Atlas("walker", map);
        using GuiResourceProvider provider = new GuiResourceProvider();
        provider.SetResourceManager(project.Resources);
        string atlas = GuiTestProject.Braced(walker);

        Assert.True(provider.LoadSprite(atlas, "b", out SpriteImage sprite));
        Assert.Same(provider.LoadImage(GuiTestProject.Braced(map)), sprite.Sheet); // the sheet's own key
        Assert.Equal(16.0f, sprite.Region.X);
        Assert.Equal(16.0f, sprite.Region.Width);
        Assert.Equal(0.0f, sprite.FrameSize.X); // untrimmed

        Assert.True(provider.LoadSprite(atlas, "trim", out sprite));
        Assert.Equal(32.0f, sprite.FrameSize.X);
        Assert.Equal(11.0f, sprite.FrameOffset.X);
        Assert.Equal(6.0f, sprite.FrameOffset.Y);
        Assert.Equal(32.0f, sprite.Size.Y);

        Assert.False(provider.LoadSprite(atlas, "turned", out _)); // rotated: not drawn
        Assert.False(provider.LoadSprite(atlas, "nobody", out _));
        Assert.False(provider.LoadSprite(GuiTestProject.Braced(map), "a", out _)); // a texture is no atlas
        Assert.Null(provider.LoadImage(atlas)); // nor an atlas a texture

        // Through a source, as an Image asks.
        Assert.True(provider.Raster(atlas + "#a", out sprite));
        Assert.Equal(0.0f, sprite.Region.X);

        Assert.True(provider.LoadSpriteClip(atlas, "walk", out SpriteClipImage? clip));
        Assert.NotNull(clip);
        Assert.Equal(2, clip.Frames.Count);
        Assert.Equal(16.0f, clip.Frames[1].Region.X);
        Assert.Equal(0.2f, clip.SecondsPerFrame);
        Assert.False(clip.Loop);
        Assert.False(provider.LoadSpriteClip(atlas, "turned", out _)); // a frame it cannot draw
    }

    [Fact]
    public void AGuidIsReadBracedOrBareAndNeverNil()
    {
        Guid id = Guid.NewGuid();
        Assert.True(GuiResourceProvider.ParseGuid(GuiTestProject.Braced(id), out Guid braced)
            && (braced == id));
        Assert.True(GuiResourceProvider.ParseGuid(id.ToString(), out Guid bare) && (bare == id));
        Assert.False(GuiResourceProvider.ParseGuid("menu.xml", out _));
        Assert.False(
            GuiResourceProvider.ParseGuid("{00000000-0000-0000-0000-000000000000}", out _));
    }
}
