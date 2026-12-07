using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.GUI.Resources.Tests;

/// A cooked GUI document and style sheet read back through their factories, their text intact, and
/// the module the engine composition takes them from.
public class GuiResourceTests
{
    private const string Root = "scratch_guiresource_db";
    private const string Markup =
        "<Screen covers=\"true\"><Button id=\"play\" text=\"@menu.play\"/></Screen>";
    private const string Css = "screen:entering { opacity: 0; } "
        + "button { background: url(\"{6b1c0d3e-0000-4000-8000-000000000001}\"); }";

    [Fact]
    public void ACookedDocumentAndSheetBindAsTheirProductsTheTextIntact()
    {
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            SerializableRegistry serializables = new SerializableRegistry();
            GuiResources.RegisterAll(serializables);
            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database =
                new ContentDatabase(mount, serializers, "rasset", serializables);

            Instance? title = database.RootGroup.CreateInstance("title",
                "Diligent.GUI.Resources.GuiDocumentSource");
            Instance? theme = database.RootGroup.CreateInstance("theme",
                "Diligent.GUI.Resources.GuiStyleSheetSource");
            Assert.NotNull(title);
            Assert.NotNull(theme);

            GuiDocumentSource document = new GuiDocumentSource { Markup = Markup };
            Assert.True(title.WriteObject(document).IsOk);
            GuiStyleSheetSource sheet = new GuiStyleSheetSource { Css = Css };
            Assert.True(theme.WriteObject(sheet).IsOk);

            GuiDocumentFactory documents = new GuiDocumentFactory();
            GuiStyleSheetFactory sheets = new GuiStyleSheetFactory();
            Assert.Equal(ResourceManager.ProductTypeIdOf<GuiDocument>(), documents.ProductTypeId);
            Assert.Equal(typeof(GuiDocumentSource), documents.CookedType);
            Assert.Equal(ResourceManager.ProductTypeIdOf<GuiStyleSheet>(), sheets.ProductTypeId);
            Assert.Equal(typeof(GuiStyleSheetSource), sheets.CookedType);

            ResourceManager manager = new ResourceManager(database);
            manager.AddFactory(documents);
            manager.AddFactory(sheets);
            Proxy<GuiDocument> boundDocument = manager.Bind<GuiDocument>(title.Id);
            Proxy<GuiStyleSheet> boundSheet = manager.Bind<GuiStyleSheet>(theme.Id);
            Assert.NotNull(boundDocument.Get);
            Assert.NotNull(boundSheet.Get);
            Assert.Equal(Markup, boundDocument.Get.Markup);
            Assert.Equal(Css, boundSheet.Get.Css);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    [Fact]
    public void TheModuleOffersBothFactoriesUnderItsOwnId()
    {
        Assert.Equal("gui", GuiResources.Module.Id);
        Assert.Equal(2, GuiResources.Module.Factories.Count);
        Assert.Equal(typeof(GuiDocumentSource), GuiResources.Module.Factories[0].Cooked);
        Assert.Equal(typeof(GuiStyleSheetSource), GuiResources.Module.Factories[1].Cooked);
    }
}
