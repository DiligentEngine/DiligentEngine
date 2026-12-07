using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.RHI;
using Xunit;

namespace Diligent.Textures.Resource.Tests;

/// The cooked record, and the registration without which it cannot be read back.
public class TextureRecordTests
{
    [Fact]
    public void TheRecordRoundTrips()
    {
        TextureResource authored = new TextureResource
        {
            Width = 256,
            Height = 128,
            DepthOrArrayLayers = 4,
            MipLevels = 9,
            Format = TextureFormat.BC7RGBAUnormSrgb,
            Shape = TextureShape.Texture2DArray,
            MinFilter = TextureFilter.MipmapLinear,
            MagFilter = TextureFilter.Nearest,
            WrapU = TextureWrap.MirroredRepeat,
            WrapV = TextureWrap.ClampToBorder,
            WrapW = TextureWrap.ClampToEdge,
            GenerateMipmaps = false,
            Anisotropy = 16.0f,
        };

        ISerializable writable = authored;
        MemoryStream buffer = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
            writable.Serialize(writer);
            Assert.True(writer.IsOk);
        }

        Assert.Equal(0, buffer.Seek(0, System.IO.SeekOrigin.Begin));

        TextureResource loaded = new TextureResource();
        ISerializable readable = loaded;
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        readable.Serialize(reader);
        Assert.True(reader.IsOk);

        Assert.Equal(256u, loaded.Width);
        Assert.Equal(128u, loaded.Height);
        Assert.Equal(4u, loaded.DepthOrArrayLayers);
        Assert.Equal(9u, loaded.MipLevels);
        Assert.Equal(TextureFormat.BC7RGBAUnormSrgb, loaded.Format);
        Assert.Equal(TextureShape.Texture2DArray, loaded.Shape);
        Assert.Equal(TextureFilter.MipmapLinear, loaded.MinFilter);
        Assert.Equal(TextureFilter.Nearest, loaded.MagFilter);
        Assert.Equal(TextureWrap.MirroredRepeat, loaded.WrapU);
        Assert.Equal(TextureWrap.ClampToBorder, loaded.WrapV);
        Assert.Equal(TextureWrap.ClampToEdge, loaded.WrapW);
        Assert.False(loaded.GenerateMipmaps);
        Assert.Equal(16.0f, loaded.Anisotropy);
    }

    /// A fresh record describes a plain 2D texture with no mips, which is what an importer that
    /// sets only the dimensions gets.
    [Fact]
    public void TheDefaultsAreAPlain2DTexture()
    {
        TextureResource record = new TextureResource();
        Assert.Equal(1u, record.DepthOrArrayLayers);
        Assert.Equal(1u, record.MipLevels);
        Assert.Equal(TextureFormat.RGBA8Unorm, record.Format);
        Assert.Equal(TextureShape.Texture2D, record.Shape);
        Assert.Equal(TextureWrap.Repeat, record.WrapU);
        Assert.Equal(1.0f, record.Anisotropy);
    }

    [Fact]
    public void TheRecordTypeRegisters()
    {
        SerializableRegistry registry = new SerializableRegistry();
        TextureResources.RegisterAll(registry);

        Assert.True(registry.IsRegistered(TextureResource.StableTypeId));

        // Registered under the name an instance stores.
        Assert.True(registry.IsRegistered(
            TypeId.Of("Diligent.Textures.Resource.TextureResource")));

        ISerializable? created = registry.Create(TextureResource.StableTypeId);
        Assert.IsType<TextureResource>(created);
    }
}
