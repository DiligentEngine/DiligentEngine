using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.RHI.Null;
using Diligent.Shaders;
using Diligent.Shaders.Resource;
using Diligent.Textures.Resource;
using Diligent.VFS;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Materials.Resource.Tests;

/// A scratch mount, a database, a null device, and the three factories a material's build
/// reaches through: its own, the shader's, and the texture's.
///
/// All three, because the point of the factory is the EDGES it records mid build, and a
/// fixture missing one would test the material in isolation from the thing it depends on.
///
/// DISPOSABLE, and the order is the whole reason the Beef's destructor was written the way it
/// was: the manager holds the bound resources, a bound texture owns a GPU texture it frees
/// through the device, and the shader system holds GPU modules. So the manager goes first, then
/// the system, then the device, then the backend.
public sealed class MaterialFixture : IDisposable
{
    public const string MaterialTypeName = "Diligent.Materials.Resource.MaterialSource";
    public const string ShaderTypeName = "Diligent.Shaders.Resource.ShaderSource";
    public const string TextureTypeName = "Diligent.Textures.Resource.TextureResource";

    private readonly string m_root;

    public MaterialFixture(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        MaterialResources.RegisterAll(Serializables);
        ShaderResources.RegisterAll(Serializables);
        TextureResources.RegisterAll(Serializables);

        Mount = new NativeFileSystem(m_root);
        Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Serializers, "asset", Serializables);
        Manager = new ResourceManager(Database);

        Backend = NullRhi.CreateBackend();
        Device = Backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;

        // No compiler: nothing here compiles a variant, and the material only needs the
        // shader's NAME.
        Shaders = new ShaderSystem(Device);
        Shader = new ShaderFactory(Shaders);
        Textures = new TextureFactory(Device);

        Manager.AddFactory(Materials);
        Manager.AddFactory(Shader);
        Manager.AddFactory(Textures);
    }

    public SerializableRegistry Serializables { get; } = new SerializableRegistry();

    public NativeFileSystem Mount { get; }

    public SerializerFactory Serializers { get; }

    public ContentDatabase Database { get; }

    public ResourceManager Manager { get; }

    public IBackend Backend { get; }

    public IDevice Device { get; }

    public ShaderSystem Shaders { get; }

    public MaterialFactory Materials { get; } = new MaterialFactory();

    public ShaderFactory Shader { get; }

    public TextureFactory Textures { get; }

    public void Dispose()
    {
        Manager.Dispose();
        Shaders.Dispose();
        Device.Destroy();
        Backend.Destroy();
        _ = RemoveDirectoryRecursive(m_root);
    }

    public Guid CookMaterial(string name, MaterialSource source)
    {
        Instance? instance = Database.RootGroup.CreateInstance(name, MaterialTypeName);
        Xunit.Assert.NotNull(instance);
        _ = instance.WriteObject(source);
        return instance.Id;
    }

    /// <paramref name="programs"/>: with its own depth and pick programs, used by every
    /// material on it when <paramref name="always"/>, else by a masked one only.
    public Guid CookShader(string name, bool programs = false, bool always = false,
        bool distortion = false)
    {
        Instance? instance = Database.RootGroup.CreateInstance(name, ShaderTypeName);
        Xunit.Assert.NotNull(instance);

        ShaderSource record = new ShaderSource
        {
            Name = name,
            VertexEntryPoint = "main",
            FragmentEntryPoint = "main",
            VertexSource = "float4 main() : SV_Position { return 0; }",
            FragmentSource = "float4 main() : SV_Target0 { return 1; }",
            DistortionSurface = distortion,
        };

        if (programs)
        {
            record.AddProgram(ShaderSource.DepthProgramSuffix, record.VertexSource, "main",
                ShaderFlags.None, record.FragmentSource, "main", ShaderFlags.None);
            record.AddProgram(ShaderSource.PickProgramSuffix, record.VertexSource, "main",
                ShaderFlags.None, record.FragmentSource, "main", ShaderFlags.None);
            record.DepthProgramsAlways = always;
        }

        _ = instance.WriteObject(record);
        return instance.Id;
    }

    public Guid CookTexture(string name)
    {
        Instance? instance = Database.RootGroup.CreateInstance(name, TextureTypeName);
        Xunit.Assert.NotNull(instance);

        TextureResource record = new TextureResource
        {
            Width = 2,
            Height = 2,
            Format = TextureFormat.RGBA8Unorm,
        };
        _ = instance.WriteObject(record);

        byte[] pixels = new byte[16];
        _ = instance.WriteData("data", pixels);
        return instance.Id;
    }
}
