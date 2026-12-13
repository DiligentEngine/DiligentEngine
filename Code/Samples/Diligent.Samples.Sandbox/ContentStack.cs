using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Engine.Composition;
using Diligent.Imaging;
using Diligent.Models.Resource;
using Diligent.ModelImporter;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.Textures;
using Diligent.Textures.Pipeline;
using Diligent.Textures.Resource;
using Diligent.VFS;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Samples.Sandbox;

/// The cook and bind stack: a content database over a scratch directory, a resource manager,
/// and every factory the sandbox's assets need.
///
/// It is one object because the pieces have one LIFETIME between them: the manager owns the
/// cooked products the scene points at, the database backs the manager, and the mount backs the
/// database. Tearing any of them down early leaves live entities holding freed meshes.
public sealed class ContentStack : IDisposable
{
    /// Every factory the engine composition describes that this host allows: the texture
    /// factory needs the device, so a headless run goes without it and the materials fall back
    /// to their untextured colours.
    private readonly ResourceFactorySet m_factories = new ResourceFactorySet();

    private SerializerFactory? m_serializers;
    private NativeFileSystem? m_mount;
    private ContentDatabase? m_database;
    private ResourceManager? m_resources;

    public bool IsOpen => m_database != null;

    public ContentDatabase? Database => m_database;

    public ResourceManager? Resources => m_resources;

    /// Whether textures can load: the manager has the factory, which needs a device.
    public bool HasTextures => (m_resources != null)
        && m_resources.HasFactory(ResourceManager.ProductTypeIdOf<Texture>());

    public bool Open(string outputDirectory, IDevice? device)
    {
        if (!CreateDirectory(outputDirectory) && !DirectoryExists(outputDirectory))
        {
            return false;
        }

        ModelResources.RegisterAll();
        TextureResources.RegisterAll();

        m_serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        m_mount = new NativeFileSystem(outputDirectory);
        m_database = new ContentDatabase(m_mount, m_serializers, "rasset");
        m_resources = new ResourceManager(m_database, null);

        ResourceServiceTable services = new ResourceServiceTable();
        services.Add(typeof(IDevice), device);
        EngineComposition.CreateFactories(m_factories, services);
        m_factories.Register(m_resources);

        return true;
    }

    /// Cooks a model file and binds it back. Null when the file is missing or did not parse.
    public ModelResource? CookModel(string namePrefix, string path)
    {
        if (m_database == null)
        {
            return null;
        }

        Result<Guid, Diligent.Models.ModelLoadResult> cooked =
            ModelLoadAndCook.LoadAndCook(path, m_database, namePrefix);
        if (!cooked.TryGetValue(out Guid modelId))
        {
            Console.Error.WriteLine(
                $"Sandbox: model import failed ({cooked.Error}) for {namePrefix}");
            return null;
        }

        ModelResource? bound = m_resources!.Bind<ModelResource>(modelId).Get;
        if (bound == null)
        {
            Console.Error.WriteLine("Sandbox: model bind failed");
        }

        return bound;
    }

    /// Imports an image through the asset pipeline and binds the runtime texture that owns its
    /// GPU view. Null when there is no device, or the file is not there.
    public Texture? CookTexture(string instanceName, string sourceDirectory, string fileName)
    {
        if ((m_database == null) || !HasTextures)
        {
            return null;
        }

        TextureAsset asset = new TextureAsset();
        TextureImporter.Import2D(fileName, ImageColorSpace.Srgb, asset);

        Instance? instance = m_database.RootGroup.CreateInstance(instanceName,
            "Diligent.Textures.Resource.TextureResource");
        if (instance == null)
        {
            return null;
        }

        // The SOURCE mount is separate from the output one: the importer resolves the file name
        // against where the images live, not against where the cooked bytes go.
        NativeFileSystem sources = new NativeFileSystem(sourceDirectory);
        TextureAssetBuilder builder = new TextureAssetBuilder();
        AssetBuildContext context = new AssetBuildContext
        {
            Sources = sources,
            Output = instance,
            Database = m_database,
            Serializers = m_serializers,
        };
        return builder.Build(asset, context).IsError
            ? null
            : m_resources!.Bind<Texture>(instance.Id).Get;
    }

    /// The manager first, then what backs it: live entities point at its products.
    public void Dispose() => m_resources?.Dispose();
}
