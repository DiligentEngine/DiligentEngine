using System;
using System.Text;
using Diligent.Animation.Pipeline;
using Diligent.Animation.Resource;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Geometry;
using Diligent.Geometry.Pipeline;
using Diligent.Materials.Pipeline;
using Diligent.Materials.Resource;
using Diligent.Models.Resource;
using Diligent.Physics.Pipeline;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Textures.Pipeline;
using Diligent.Textures.Resource;
using Diligent.VFS;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.IO.Path;

namespace Diligent.ModelImporter.Tests;

/// A scratch project: a source content database, a sources tree, and the context an import lands
/// against.
///
/// REAL directories and a real database, because a fan out is measured by what it wrote: the
/// instances it created, their types, their identities, and the files it copied.
internal sealed class ImportFixture : IDisposable
{
    public ImportFixture(string name)
    {
        Root = name;
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        foreach (string directory in new[] { "Content", "Cooked", "Sources", "Cache" })
        {
            _ = CreateDirectory(SubPath(directory));
        }

        ContentFs = new NativeFileSystem(SubPath("Content"));
        CookedFs = new NativeFileSystem(SubPath("Cooked"));
        SourcesFs = new NativeFileSystem(SubPath("Sources"));
        CacheFs = new NativeFileSystem(SubPath("Cache"));

        Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
        CookedFactory = (stream, mode) => new BinarySerializerContext(stream, mode);
        Db = new ContentDatabase(ContentFs, Factory, "xasset");
        CookedDb = new ContentDatabase(CookedFs, CookedFactory, "rasset");
        Context = new ImportContext(SubPath("Sources"));

        Builders.Register(new ModelManifestAssetBuilder());
        Builders.Register(new TextureAssetBuilder());
        Builders.Register(new StaticMeshAssetBuilder());
        Builders.Register(new SkinnedMeshAssetBuilder());
        Builders.Register(new MaterialAssetBuilder());
        Builders.Register(new SkeletonAssetBuilder());
        Builders.Register(new AnimationClipAssetBuilder());

        // Every asset type the fan out writes has to be deserializable for a case to read one back,
        // and the manifest names the rest.
        ModelImporterPipeline.RegisterAll();
        TexturePipeline.RegisterAll();
        GeometryPipeline.RegisterAll();
        MaterialsPipeline.RegisterAll();
        AnimationPipeline.RegisterAll();
        PhysicsPipeline.RegisterAll();

        // And the PRODUCT types beside them, because a case that cooks then reads a product back
        // goes through the same registry.
        ModelResources.RegisterAll();
        TextureResources.RegisterAll();
        GeometryResources.RegisterAll();
        MaterialResources.RegisterAll();
        AnimationResources.RegisterAll();
    }

    public NativeFileSystem ContentFs { get; }

    public NativeFileSystem CookedFs { get; }

    public NativeFileSystem SourcesFs { get; }

    public NativeFileSystem CacheFs { get; }

    public SerializerFactory Factory { get; }

    public SerializerFactory CookedFactory { get; }

    public ContentDatabase Db { get; }

    public ContentDatabase CookedDb { get; }

    public ImportContext Context { get; }

    /// Every builder the fan out's asset types need, so a case can cook what it imported.
    public BuilderRegistry Builders { get; } = new BuilderRegistry();

    public string Root { get; }

    public Group RootGroup => Db.RootGroup;

    /// Reads an instance's manifest asset back.
    public static ModelManifestAsset? ReadManifest(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        return instance.ReadObject() as ModelManifestAsset;
    }

    public string SubPath(string name) => Join(Root, name);

    /// The path a dropped file would have. Only its NAME matters to an import handed a prepared
    /// model, but the provenance copy still reads it, so it has to exist.
    public string WriteDroppedFile(string name, string text)
    {
        string path = SubPath(name);
        _ = WriteFile(path, Encoding.UTF8.GetBytes(text));
        return path;
    }

    /// A file beside the dropped one, in a subfolder when the name has a path in it, which is what a
    /// text model's references point at.
    public void WriteBeside(string relative, string text)
    {
        string path = SubPath(relative);
        int slash = path.LastIndexOf('/');
        if (slash > 0)
        {
            _ = CreateDirectory(path[..slash]);
        }

        _ = WriteFile(path, Encoding.UTF8.GetBytes(text));
    }

    public void Dispose() => _ = RemoveDirectoryRecursive(Root);
}
