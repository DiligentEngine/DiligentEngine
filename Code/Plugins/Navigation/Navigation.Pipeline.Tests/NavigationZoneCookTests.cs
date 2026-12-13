using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Navigation.Tests;

/// A baked zone from the bake to a query: the blob into an asset, cooked into a product, bound
/// through the factory, and pathed across.
///
/// The whole chain in one case on purpose. A blob that survives the cook but arrives unreadable
/// is a zone nothing can walk, and only the query at the end says which.
public class NavigationZoneCookTests
{
    private const string SourceRoot = "scratch_nav_pipeline_src";
    private const string CookedRoot = "scratch_nav_pipeline_out";
    private const string AssetTypeName = "Navigation.NavigationZoneAsset";
    private const string ProductTypeName = "Navigation.NavigationZoneSource";

    [Fact]
    public void ABakedZoneCooksAndPathsAcross()
    {
        foreach (string root in new[] { SourceRoot, CookedRoot })
        {
            _ = RemoveDirectoryRecursive(root);
            _ = CreateDirectory(root);
        }

        try
        {
            // Its own registry rather than the global one, so the case states exactly which
            // types it expects to resolve, on both sides of the cook.
            SerializableRegistry serializables = new SerializableRegistry();
            NavigationPipeline.RegisterAll(serializables);
            NavigationResources.RegisterAll(serializables);

            NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers = (stream, mode) =>
                new BinarySerializerContext(stream, mode);
            ContentDatabase sourceDb = new ContentDatabase(sourceMount, serializers, "xasset",
                serializables);
            ContentDatabase cookedDb = new ContentDatabase(cookedMount, serializers, "rasset",
                serializables);

            List<Float3> vertices = [];
            List<uint> indices = [];
            GroundSoup(vertices, indices);

            List<byte> blob = [];
            Assert.True(NavigationMeshBuilder.Build(vertices.ToArray(), indices.ToArray(),
                new NavigationBakeParams(), blob).IsOk);
            Assert.NotEmpty(blob);

            Instance? zoneInstance = sourceDb.RootGroup.CreateInstance("zone", AssetTypeName);
            Assert.NotNull(zoneInstance);

            NavigationZoneAsset authored = new NavigationZoneAsset();
            authored.NavMeshBlob.AddRange(blob);
            Assert.True(NavigationZoneStorage.Write(zoneInstance!, authored).IsOk);

            // The envelope alone carries NO blob. It is a text capable format, and a navmesh in
            // it would be megabytes of encoded bytes every project open has to parse.
            NavigationZoneAsset readBack =
                Assert.IsType<NavigationZoneAsset>(zoneInstance!.ReadObject());
            Assert.Empty(readBack.NavMeshBlob);
            Assert.True(NavigationZoneStorage.EnsureNavMeshLoaded(zoneInstance!, readBack).IsOk);

            // The sidecar has it.
            Assert.Equal(blob.Count, readBack.NavMeshBlob.Count);

            Instance? outInstance = cookedDb.RootGroup.CreateInstance("zone", ProductTypeName);
            Assert.NotNull(outInstance);

            NavigationZoneAsset asset = new NavigationZoneAsset();
            AssetBuildContext context = new AssetBuildContext
            {
                Sources = sourceMount,
                Database = sourceDb,

                // The sidecar lives on the SOURCE instance.
                Source = zoneInstance,
                Output = outInstance,
            };

            NavigationZoneAssetBuilder builder = new NavigationZoneAssetBuilder();

            // The baked sidecar IS the build's input, so the recipe has to cover it: the
            // envelope carries nothing, and a re-bake would otherwise not dirty the cook.
            AssetDependencies dependencies = new AssetDependencies();
            builder.ScanDependencies(asset, context, dependencies);
            Assert.Single(dependencies.SourceStreams);
            Assert.Equal("navmesh", dependencies.SourceStreams[0]);

            Assert.True(builder.Build(asset, context).IsOk);

            NavigationZoneSource product =
                Assert.IsType<NavigationZoneSource>(outInstance!.ReadObject());
            Assert.Equal(blob.Count, product.NavMeshBlob.Count);

            using ResourceManager manager = new ResourceManager(cookedDb);
            NavigationZoneFactory factory = new NavigationZoneFactory();
            NavigationResources.AddFactories(manager, factory);

            NavigationZoneResource? zone =
                manager.Bind<NavigationZoneResource>(outInstance!.Id).Get;
            Assert.NotNull(zone);
            Assert.True(zone!.IsValid);

            using NavigationMeshQuery query = new NavigationMeshQuery(zone!.Mesh);
            Assert.True(query.IsValid);
            NavigationPath path = new NavigationPath();
            Assert.True(query.FindPath(new Float3(-8, 0, 0), new Float3(8, 0, 0), path).IsOk);
            Assert.True(path.Complete);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(SourceRoot);
            _ = RemoveDirectoryRecursive(CookedRoot);
        }
    }

    /// A twenty by twenty ground quad on the zero plane, wound so both triangles are walkable.
    private static void GroundSoup(List<Float3> outVertices, List<uint> outIndices)
    {
        outVertices.Add(new Float3(-10, 0, -10));
        outVertices.Add(new Float3(10, 0, -10));
        outVertices.Add(new Float3(10, 0, 10));
        outVertices.Add(new Float3(-10, 0, 10));
        outIndices.AddRange([0u, 3u, 2u, 0u, 2u, 1u]);
    }
}
