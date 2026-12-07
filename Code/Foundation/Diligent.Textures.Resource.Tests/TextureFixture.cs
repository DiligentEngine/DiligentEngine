using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.RHI;
using Diligent.RHI.Null;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Textures.Resource.Tests;

/// A scratch mount, a content database over it, a null device, and the texture factory registered.
/// The whole stack, because a device backed factory measured against a stand in would prove
/// nothing about the part that needs a device.
internal sealed class TextureFixture : IDisposable
{
    /// The type name an instance stores. Spelled out, because that string is the format: a reader
    /// resolves the primary by hashing it.
    public const string TypeName = "Diligent.Textures.Resource.TextureResource";

    private readonly string m_root;

    public TextureFixture(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        // Its own registry rather than the global one, so a test states exactly the types it
        // expects to resolve.
        Serializables = new SerializableRegistry();
        TextureResources.RegisterAll(Serializables);

        Mount = new NativeFileSystem(m_root);
        Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Factory, "asset", Serializables);

        Backend = NullRhi.CreateBackend();
        Device = Backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;
        Textures = new TextureFactory(Device);
    }

    public SerializableRegistry Serializables { get; }

    public NativeFileSystem Mount { get; }

    public SerializerFactory Factory { get; }

    public ContentDatabase Database { get; }

    public IBackend Backend { get; }

    public IDevice Device { get; }

    public TextureFactory Textures { get; }

    /// Cooks a texture: the record as the primary, the pixels as the "data" stream.
    public Guid Author(string name, TextureResource record, ReadOnlySpan<byte> pixels)
    {
        Instance instance = Database.RootGroup.CreateInstance(name, TypeName)!;
        Assert.True(instance.WriteObject(record).IsOk);
        if (!pixels.IsEmpty)
        {
            Assert.True(instance.WriteData("data", pixels).IsOk);
        }

        return instance.Id;
    }

    /// Cooks a render texture: the record alone, under its own type name.
    public Guid AuthorRenderTexture(string name, RenderTextureResource record)
    {
        Instance instance = Database.RootGroup.CreateInstance(name,
            "Diligent.Textures.Resource.RenderTextureResource")!;
        Assert.True(instance.WriteObject(record).IsOk);
        return instance.Id;
    }

    /// A 2x2 sRGB texture with recognisable bytes.
    public Guid AuthorSimple(string name, uint width = 2, uint height = 2)
    {
        TextureResource record = new TextureResource
        {
            Width = width,
            Height = height,
            Format = TextureFormat.RGBA8UnormSrgb,
            WrapU = TextureWrap.ClampToEdge,
            WrapV = TextureWrap.ClampToEdge,
            Anisotropy = 8.0f,
        };

        byte[] pixels = new byte[(int)width * (int)height * 4];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)(i * 3);
        }

        return Author(name, record, pixels);
    }

    /// The backend's Destroy frees its adapter's devices and their tables, which is what the
    /// Beef's `delete backend` ran. Nothing else here owns anything to release.
    public void Dispose()
    {
        Backend.Destroy();
        _ = RemoveDirectoryRecursive(m_root);
    }
}
