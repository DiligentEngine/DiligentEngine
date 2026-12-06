using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.VG.Resource.Tests;

/// A cooked vector image read back through its factory, and the module the engine composition
/// takes it from.
public class VGResourceTests
{
    private const string Root = "scratch_vgresource_db";

    private const string HeartSvg =
        """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24"><path d="M12 21 L3 12 A5 5 0 0 1 12 5 A5 5 0 0 1 21 12 Z" fill="#E53935"/></svg>
        """;

    [Fact]
    public void ACookedVectorImageBindsAsItsProductTheSvgIntact()
    {
        RemoveDirectoryRecursive(Root);
        CreateDirectory(Root);
        try
        {
            SerializableRegistry serializables = new SerializableRegistry();
            VGResources.RegisterAll(serializables);
            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(mount, serializers, "rasset",
                serializables);

            Instance? heart = database.RootGroup.CreateInstance("heart",
                "Diligent.VG.Resource.VectorImageResource");
            Assert.NotNull(heart);

            VectorImageResource cooked = new VectorImageResource
            {
                Svg = HeartSvg,
            };

            Assert.True(heart.WriteObject(cooked).IsOk);

            VectorImageFactory factory = new VectorImageFactory();
            Assert.Equal(typeof(VectorImageResource), factory.CookedType);
            using ResourceManager manager = new ResourceManager(database);
            manager.AddFactory(factory);
            Proxy<VectorImage> image = manager.Bind<VectorImage>(heart.Id);
            Assert.NotNull(image.Get);
            Assert.Equal(HeartSvg, image.Get.Svg);
        }
        finally
        {
            RemoveDirectoryRecursive(Root);
        }
    }

    [Fact]
    public void TheModuleOffersTheVectorImagesFactoryUnderItsOwnId()
    {
        Assert.Equal("vg", VGResources.Module.Id);
        Assert.Single(VGResources.Module.Factories);
        Assert.Equal(typeof(VectorImageResource), VGResources.Module.Factories[0].Cooked);
    }
}
