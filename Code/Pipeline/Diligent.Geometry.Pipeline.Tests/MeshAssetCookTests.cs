using System;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.VFS;
using Diligent.Xml.Serialization;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Geometry.Pipeline.Tests;

/// The mesh cook, and the sidecar split it writes through.
public sealed class MeshAssetCookTests
{
    private const string Root = "scratch_geometry_pipeline";
    private const string StaticProduct = "Diligent.Geometry.StaticMeshSource";
    private const string SkinnedProduct = "Diligent.Geometry.SkinnedMeshSource";
    private const string StaticAsset = "Diligent.Geometry.Pipeline.StaticMeshAsset";

    [Fact]
    public void AStaticMeshCooksIntoItsSource()
    {
        MakeRoot();
        try
        {
            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid id;
            {
                ContentDatabase database = new ContentDatabase(mount, serializers, "rasset");
                Instance? instance = database.RootGroup.CreateInstance("cube", StaticProduct);
                Assert.NotNull(instance);
                id = instance.Id;

                StaticMesh cube = Primitives.Cube(1.0f);

                StaticMeshAsset asset = new StaticMeshAsset();
                MeshImporter.Import(cube, asset);

                StaticMeshAssetBuilder builder = new StaticMeshAssetBuilder();
                Assert.Equal(typeof(StaticMeshAsset), builder.AssetType);
                AssetBuildContext context = new AssetBuildContext
                {
                    Output = instance,
                };
                Assert.True(builder.Build(asset, context).IsOk);
            }

            ContentDatabase reopened = new ContentDatabase(mount, serializers, "rasset");
            StaticMeshSource? cooked = reopened.ReadObject(id) as StaticMeshSource;
            Assert.NotNull(cooked);

            // A cube is twenty four vertices, because the six faces do not share normals.
            Assert.Equal(24 * Marshal.SizeOf<StaticMeshVertex>(), cooked.VertexBlob.Count);
            Assert.Equal(36, cooked.IndexData.Count);
            Assert.Single(cooked.SubStart);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    [Fact]
    public void ASkinnedMeshCooksWithItsParallelStream()
    {
        MakeRoot();
        try
        {
            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid id;
            {
                ContentDatabase database = new ContentDatabase(mount, serializers, "rasset");
                Instance? instance =
                    database.RootGroup.CreateInstance("skinned", SkinnedProduct);
                Assert.NotNull(instance);
                id = instance.Id;

                SkinnedMesh mesh = new SkinnedMesh
                {
                    SkeletonIndex = 4,
                };
                mesh.Vertices.Add(new StaticMeshVertex());
                mesh.Vertices.Add(new StaticMeshVertex());
                VertexSkinning bind = new VertexSkinning();
                bind.Joints[1] = 9;
                mesh.Skinning.Add(bind);
                mesh.Skinning.Add(bind);

                SkinnedMeshAsset asset = new SkinnedMeshAsset();
                MeshImporter.Import(mesh, asset);

                AssetBuildContext context = new AssetBuildContext
                {
                    Output = instance,
                };
                Assert.True(new SkinnedMeshAssetBuilder().Build(asset, context).IsOk);
            }

            ContentDatabase reopened = new ContentDatabase(mount, serializers, "rasset");
            SkinnedMeshSource? cooked = reopened.ReadObject(id) as SkinnedMeshSource;
            Assert.NotNull(cooked);

            Assert.Equal(2 * Marshal.SizeOf<StaticMeshVertex>(), cooked.VertexBlob.Count);
            Assert.Equal(2 * Marshal.SizeOf<VertexSkinning>(), cooked.SkinningBlob.Count);
            Assert.Equal(4, cooked.SkeletonIndex);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    /// The envelope no longer scales with the geometry.
    ///
    /// The incident behind the split: an imported scene wrote a 170 megabyte text envelope, vertex
    /// arrays and all, and every project open parsed the whole thing to read three header fields.
    /// The bulk now travels in a binary sidecar beside it.
    [Fact]
    public void TheEnvelopeStaysTinyAndTheSidecarCarriesTheGeometry()
    {
        MakeRoot();
        try
        {
            NativeFileSystem mount = new NativeFileSystem(Root);

            // TEXT on purpose: the envelope's size is only a question worth asking in the format
            // that made it one.
            SerializerFactory serializers =
                (stream, mode) => new XmlSerializerContext(stream, mode);

            Guid id;
            int authoredBytes;
            {
                ContentDatabase database = new ContentDatabase(mount, serializers, "xasset");
                Instance? instance = database.RootGroup.CreateInstance("sphere", StaticAsset);
                Assert.NotNull(instance);
                id = instance.Id;

                // Real bulk.
                StaticMesh sphere = Primitives.Sphere(1.0f, 32, 32);

                StaticMeshAsset asset = new StaticMeshAsset();
                MeshImporter.Import(sphere, asset);
                authoredBytes = asset.Source.VertexBlob.Count;
                Assert.True(authoredBytes > 0);
                Assert.True(MeshAssetStorage.WriteStatic(instance, asset).IsOk);
            }

            {
                IStream? envelope = mount.Open("sphere.xasset", Core.IO.FileMode.Read);
                Assert.NotNull(envelope);
                try
                {
                    // Inline, this sphere was half a megabyte.
                    Assert.True(envelope.Size() < (4 * 1024));
                }
                finally
                {
                    (envelope as IDisposable)?.Dispose();
                }
            }

            ContentDatabase reopened = new ContentDatabase(mount, serializers, "xasset");
            Instance? stored = reopened.GetInstance(id);
            Assert.NotNull(stored);

            StaticMeshAsset? asset2 = stored.ReadObject() as StaticMeshAsset;
            Assert.NotNull(asset2);

            // The envelope carries no bulk.
            Assert.Empty(asset2.Source.VertexBlob);
            Assert.True(MeshAssetStorage.EnsureStaticLoaded(stored, asset2).IsOk);
            Assert.Equal(authoredBytes, asset2.Source.VertexBlob.Count);

            // And the BUILD loads the sidecar itself, given only the envelope's read.
            Instance? outInstance =
                reopened.RootGroup.CreateInstance("sphere_cooked", StaticProduct);
            Assert.NotNull(outInstance);

            StaticMeshAsset? fresh = stored.ReadObject() as StaticMeshAsset;
            Assert.NotNull(fresh);

            AssetBuildContext context = new AssetBuildContext
            {
                Source = stored,
                Output = outInstance,
            };
            Assert.True(new StaticMeshAssetBuilder().Build(fresh, context).IsOk);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    private static void MakeRoot()
    {
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        GeometryPipeline.RegisterAll();
        GeometryResources.RegisterAll();
    }
}
