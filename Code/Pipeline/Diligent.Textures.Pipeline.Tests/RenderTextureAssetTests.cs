using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.RHI.Null;
using Diligent.Textures.Resource;
using Xunit;

namespace Diligent.Textures.Pipeline.Tests;

/// A render texture asset: authored, not imported. It cooks to the record its factory makes a render
/// target of, refuses a size past the limit at the cook, and round-trips as authored.
public sealed class RenderTextureAssetTests
{
    private const string ProductType = "Diligent.Textures.Resource.RenderTextureResource";

    [Fact]
    public void ARenderTextureAssetCooksToARecordItsFactoryMakesATargetOf()
    {
        using TexturePipelineFixture fixture = new TexturePipelineFixture("render_texture");
        RenderTextureAssetBuilder builder = new RenderTextureAssetBuilder();
        Assert.Equal(typeof(RenderTextureAsset), builder.AssetType);
        Assert.Equal(typeof(RenderTextureResource), builder.ProductType);

        Instance minimap = fixture.Database.RootGroup.CreateInstance("minimap", ProductType)!;
        RenderTextureAsset asset = new RenderTextureAsset
        {
            Width = 512,
            Height = 128,
            Format = RenderTextureFormat.Hdr,
        };
        fixture.Context.Output = minimap;
        Assert.True(builder.Build(asset, fixture.Context).IsOk);

        // A side past the limit is refused at the cook, not at the first frame.
        Instance huge = fixture.Database.RootGroup.CreateInstance("huge", ProductType)!;
        RenderTextureAsset tooBig = new RenderTextureAsset
        {
            Width = RenderTextureResource.MaxSize * 2,
        };
        fixture.Context.Output = huge;
        Assert.False(builder.Build(tooBig, fixture.Context).IsOk);
        fixture.Context.Output = null;

        IBackend backend = NullRhi.CreateBackend();
        IDevice device = backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;
        using ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(new TextureFactory(device));
        Texture? texture = manager.Bind<Texture>(minimap.Id).Get;
        Assert.NotNull(texture);
        Assert.Equal(512u, texture.Width);
        Assert.Equal(128u, texture.Height);
        Assert.Equal(TextureFormat.RGBA16Float, texture.Format);

        // The asset itself round-trips (what the editor saves and the asset form edits).
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            ((ISerializable)asset).Serialize(writer);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        RenderTextureAsset read = new RenderTextureAsset();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            ((ISerializable)read).Serialize(reader);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(512u, read.Width);
        Assert.Equal(128u, read.Height);
        Assert.Equal(RenderTextureFormat.Hdr, read.Format);
    }
}
