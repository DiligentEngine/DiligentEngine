using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Geometry;
using Diligent.Geometry.Pipeline;
using Diligent.Physics.Resource;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;

namespace Diligent.Physics.Pipeline.Tests;

/// The collision cook from a mesh to a body that simulates.
///
/// End to end, because a blob that cooks but that the engine refuses is a collider that is simply
/// not there, and only creating a real body says which.
///
/// Jolt's allocator and registries are process wide, so the suite shares the physics collection the
/// runtime module's cases use.
[Collection("PhysicsPipeline")]
public sealed class CollisionShapeCookTests
{
    private const string SourceRoot = "scratch_physics_pipeline_src";
    private const string CookedRoot = "scratch_physics_pipeline_out";
    private const string MeshAssetType = "Diligent.Geometry.Pipeline.StaticMeshAsset";
    private const string MeshProductType = "Diligent.Geometry.StaticMeshSource";
    private const string ShapeProductType = "Diligent.Physics.Resource.CollisionShapeSource";

    /// A backend that cooks with Jolt's cook but names its cache as its own, counting the cooks.
    private sealed class CookingBackend : IPhysicsBackend
    {
        public int Cooks { get; private set; }

        public string Id => "cooking";

        public PhysicsFeatures Features => new PhysicsFeatures();

        public IPhysicsWorld? CreateWorld(PhysicsWorldSettings settings) => null;

        public bool CookConvexHull(ReadOnlySpan<Float3> points, float tolerance,
            CookedShape outShape)
        {
            Cooks++;
            bool ok = ShapeCooking.CookConvexHull(points, outShape, tolerance);
            outShape.CacheBackend = Id;
            return ok;
        }

        public bool CookTriangleMesh(ReadOnlySpan<Float3> positions, ReadOnlySpan<uint> indices,
            ReadOnlySpan<uint> slots, CookedShape outShape)
        {
            Cooks++;
            bool ok = ShapeCooking.CookTriangleMesh(positions, indices, slots, outShape);
            outShape.CacheBackend = Id;
            return ok;
        }
    }

    /// Both cook kinds produce a shape that loads and drives a real body. A triangle mesh has to be
    /// static; a hull may fall.
    [Fact]
    public void BothCookKindsProduceAShapeABodyCanUse()
    {
        MakeRoots();
        try
        {
            Register();

            NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase sourceDb = new ContentDatabase(sourceMount, serializers, "xasset");
            ContentDatabase cookedDb = new ContentDatabase(cookedMount, serializers, "rasset");

            Instance? meshInstance = sourceDb.RootGroup.CreateInstance("cube", MeshAssetType);
            Assert.NotNull(meshInstance);
            {
                StaticMeshAsset meshAsset = new StaticMeshAsset();
                StaticMesh cube = Primitives.Cube(1.0f);
                StaticMeshSource.FromMesh(cube, meshAsset.Source);
                Assert.True(MeshAssetStorage.WriteStatic(meshInstance, meshAsset).IsOk);
            }

            foreach (CollisionCookKind kind in
                new[] { CollisionCookKind.ConvexHull, CollisionCookKind.TriangleMesh })
            {
                CollisionShapeAsset asset = new CollisionShapeAsset
                {
                    SourceMesh = meshInstance.Id,
                    Cook = kind,
                };

                CollisionShapeAssetBuilder builder = new CollisionShapeAssetBuilder();
                AssetBuildContext context = new AssetBuildContext
                {
                    Sources = sourceMount,
                    SourceDatabase = sourceDb,
                    Database = sourceDb,
                };

                // The mesh is a hash chained READ: editing it has to re-cook the shape, because the
                // shape IS the mesh in another form.
                AssetDependencies dependencies = new AssetDependencies();
                builder.ScanDependencies(asset, context, dependencies);
                Assert.Single(dependencies.Reads);
                Assert.Equal(meshInstance.Id, dependencies.Reads[0]);

                Instance? outInstance = cookedDb.RootGroup.GetInstance("shape")
                    ?? cookedDb.RootGroup.CreateInstance("shape", ShapeProductType);
                Assert.NotNull(outInstance);
                context.Output = outInstance;
                Assert.True(builder.Build(asset, context).IsOk);

                using ResourceManager manager = new ResourceManager(cookedDb);
                manager.AddFactory(new CollisionShapeFactory());

                CollisionShape? shape = manager.Bind<CollisionShape>(outInstance.Id).Get;
                Assert.NotNull(shape);
                Assert.Equal(kind == CollisionCookKind.ConvexHull, shape.Convex);
                Assert.NotEmpty(shape.Geometry.Indices);
                Assert.False(shape.CacheFor(JoltPhysics.BackendId).IsEmpty);
                Assert.NotEmpty(shape.Outline);
                // The outline is the geometry's triangles.
                Assert.Equal(shape.Geometry.Indices.Length, shape.Outline.Count);

                using PhysicsWorld world = new PhysicsWorld();
                BodyDesc desc = new BodyDesc
                {
                    Motion = (kind == CollisionCookKind.ConvexHull)
                        ? MotionKind.Dynamic
                        : MotionKind.Static,
                };
                desc.Layer = (desc.Motion == MotionKind.Static)
                    ? PhysicsLayer.Static
                    : PhysicsLayer.Dynamic;
                ShapeDesc shapeDesc = new ShapeDesc
                {
                    Kind = ShapeKind.Cooked,
                    Geometry = shape.Geometry.View,
                    Cache = shape.CacheFor(JoltPhysics.BackendId),
                };
                desc.Shapes.Add(shapeDesc);
                Assert.True(world.CreateBody(desc).IsValid);
            }
        }
        finally
        {
            RemoveRoots();
        }
    }

    /// The cook reads the mesh's cooked PRODUCT, not its authoring envelope.
    ///
    /// Which is what the driver hands it: by the time a shape cooks, the mesh it names has already
    /// cooked, and the identity resolves to a StaticMeshSource. Casting to the asset instead failed
    /// every generated collision cook.
    [Fact]
    public void TheCookReadsTheMeshProduct()
    {
        MakeRoots();
        try
        {
            Register();

            NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase productDb = new ContentDatabase(sourceMount, serializers, "rasset");
            ContentDatabase cookedDb = new ContentDatabase(cookedMount, serializers, "rasset");

            Instance? meshInstance = productDb.RootGroup.CreateInstance("cube", MeshProductType);
            Assert.NotNull(meshInstance);
            {
                StaticMeshSource meshSource = new StaticMeshSource();
                StaticMesh cube = Primitives.Cube(1.0f);
                StaticMeshSource.FromMesh(cube, meshSource);
                Assert.True(meshInstance.WriteObject(meshSource).IsOk);
            }

            CollisionShapeAsset asset = new CollisionShapeAsset
            {
                SourceMesh = meshInstance.Id,
                Cook = CollisionCookKind.ConvexHull,
            };

            Instance? outInstance =
                cookedDb.RootGroup.CreateInstance("shape", ShapeProductType);
            Assert.NotNull(outInstance);

            AssetBuildContext context = new AssetBuildContext
            {
                Sources = sourceMount,
                SourceDatabase = productDb,
                Database = productDb,
                Output = outInstance,
            };
            Assert.True(new CollisionShapeAssetBuilder().Build(asset, context).IsOk);

            using ResourceManager manager = new ResourceManager(cookedDb);
            manager.AddFactory(new CollisionShapeFactory());
            CollisionShape? shape = manager.Bind<CollisionShape>(outInstance.Id).Get;
            Assert.NotNull(shape);
            Assert.True(shape.Convex);
            Assert.NotEmpty(shape.Cache);
            Assert.Equal(JoltPhysics.BackendId, shape.CacheBackend);

            // The project's backend cooks, and is in the cook key: another backend's cook recooks.
            CollisionShapeAssetBuilder builder = new CollisionShapeAssetBuilder();
            ulong joltKey = builder.EnvironmentHash;
            Assert.NotEqual(0ul, joltKey);
            CookingBackend cooking = new CookingBackend();
            PhysicsBackends.Register(cooking);
            Assert.True(PhysicsBackends.SetActive("cooking"));
            Assert.NotEqual(joltKey, builder.EnvironmentHash);
            Assert.True(builder.Build(asset, context).IsOk);
            Assert.Equal(1, cooking.Cooks);
            asset.Cook = CollisionCookKind.TriangleMesh;
            Assert.True(builder.Build(asset, context).IsOk);
            Assert.Equal(2, cooking.Cooks);
            Assert.True(PhysicsBackends.SetActive(JoltPhysics.BackendId));
            Assert.Equal(joltKey, builder.EnvironmentHash);
            Assert.True(PhysicsBackends.Unregister("cooking"));
        }
        finally
        {
            RemoveRoots();
        }
    }

    [Fact]
    public void APhysicalMaterialCooksAndLoads()
    {
        MakeRoots();
        try
        {
            Register();

            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase cookedDb = new ContentDatabase(cookedMount, serializers, "rasset");

            Instance? instance = cookedDb.RootGroup.CreateInstance("surface",
                "Diligent.Physics.Resource.PhysicalMaterialSource");
            Assert.NotNull(instance);

            PhysicalMaterialAsset asset = new PhysicalMaterialAsset
            {
                Friction = 0.9f,
                Restitution = 0.25f,
                Density = 2500.0f,
            };

            AssetBuildContext context = new AssetBuildContext
            {
                Output = instance,
            };
            Assert.True(new PhysicalMaterialAssetBuilder().Build(asset, context).IsOk);

            using ResourceManager manager = new ResourceManager(cookedDb);
            manager.AddFactory(new PhysicalMaterialFactory());

            PhysicalMaterial? material = manager.Bind<PhysicalMaterial>(instance.Id).Get;
            Assert.NotNull(material);
            Assert.True(Abs(material.Friction - 0.9f) < 0.001f);
            Assert.True(Abs(material.Restitution - 0.25f) < 0.001f);
            Assert.True(Abs(material.Density - 2500.0f) < 0.01f);
        }
        finally
        {
            RemoveRoots();
        }
    }

    private static void MakeRoots()
    {
        foreach (string root in new[] { SourceRoot, CookedRoot })
        {
            _ = RemoveDirectoryRecursive(root);
            _ = CreateDirectory(root);
        }
    }

    private static void RemoveRoots()
    {
        _ = RemoveDirectoryRecursive(SourceRoot);
        _ = RemoveDirectoryRecursive(CookedRoot);
    }

    private static void Register()
    {
        JoltPhysics.Register(); // the backend the cook asks
        PhysicsPipeline.RegisterAll();
        PhysicsResources.RegisterAll();
        GeometryPipeline.RegisterAll();
        GeometryResources.RegisterAll();
    }
}
