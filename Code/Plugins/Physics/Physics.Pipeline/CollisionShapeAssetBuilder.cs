using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Geometry;
using Diligent.Geometry.Pipeline;
using Diligent.Physics.Resource;
using Diligent.Pipeline.Core;

namespace Diligent.Physics.Pipeline;

/// Cooks a mesh into a collision shape.
public sealed class CollisionShapeAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(CollisionShapeAsset);

    public Type ProductType => typeof(CollisionShapeSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// 2: the cooked shape holds its geometry with the backend's shape as a cache.
    public int Version => 2;

    /// The backend that cooks: a shape is reduced to its limits and carries its cache, so changing
    /// the project's backend recooks every shape.
    public ulong EnvironmentHash
    {
        get
        {
            IPhysicsBackend? backend = PhysicsBackends.Active;
            return (backend != null) ? Hashing.HashText(backend.Id) : 0;
        }
    }

    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        CollisionShapeAsset shape = (CollisionShapeAsset)asset;
        if (shape.SourceMesh != Guid.Empty)
        {
            // Hash chained: re-importing the mesh re-cooks this.
            outDeps.Reads.Add(shape.SourceMesh);
        }
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        CollisionShapeAsset shape = (CollisionShapeAsset)asset;
        if ((context.Output == null) || (context.Database == null))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        Instance? meshInstance = context.Database.GetInstance(shape.SourceMesh);
        if (meshInstance == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Physics: the collision shape's source mesh is not in the database");
            return Result.Fail(ErrorCode.NotFound);
        }

        ISerializable? read = meshInstance.ReadObject();

        // A reads edge resolves the identity to the mesh's cooked PRODUCT, which carries exactly the
        // geometry a shape is cooked from, and that is what a real editor cook hands over here. A
        // headless or source database path yields the ASSET that embeds the same source instead, so
        // both are accepted: what matters is which one the database resolved to.
        StaticMeshSource? meshSource = read as StaticMeshSource;
        if ((meshSource == null) && (read is StaticMeshAsset meshAsset))
        {
            // The envelope carries no geometry, so pull the sidecar first.
            Result loaded = MeshAssetStorage.EnsureStaticLoaded(meshInstance, meshAsset);
            if (!loaded.IsOk)
            {
                return loaded;
            }

            meshSource = meshAsset.Source;
        }

        if (meshSource == null)
        {
            string name = meshInstance.Name;
            if (read == null)
            {
                // The instance header names a type but nothing came back: the MESH did not
                // deserialize, which a stale on disk layout is the usual cause of. The collision is
                // a downstream victim rather than the break itself.
                GlobalLogger.Log(LogLevel.Error,
                    $"Physics: the collision cook's source mesh '{name}' did not deserialize, which a stale record usually explains");
            }
            else
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Physics: the collision cook's source '{name}' is neither a mesh product nor a mesh asset. A skinned mesh has no collision; re-import to regenerate");
            }

            return Result.Fail(ErrorCode.InvalidArgument);
        }

        CollisionShapeSource cooked = new CollisionShapeSource();
        Result shaped = CookFromMeshSource(meshSource, shape, cooked);
        if (!shaped.IsOk)
        {
            return shaped;
        }

        return context.Output.WriteObject(cooked);
    }

    /// Shared with the model importer's generate collision path, which cooks without a database in
    /// reach.
    public static Result CookFromMeshSource(StaticMeshSource mesh, CollisionShapeAsset settings,
        CollisionShapeSource outSource)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(outSource);

        int stride = Marshal.SizeOf<StaticMeshVertex>();
        int vertexCount = mesh.VertexBlob.Count / stride;
        if (vertexCount == 0)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Physics: the collision cook's source mesh has no vertices, so there is no shape to cook");
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        // Positions sit at offset nought of each vertex.
        ReadOnlySpan<StaticMeshVertex> vertices = MemoryMarshal.Cast<byte, StaticMeshVertex>(
            CollectionsMarshal.AsSpan(mesh.VertexBlob));
        List<Float3> positions = new List<Float3>(vertexCount);
        for (int v = 0; v < vertexCount; v++)
        {
            positions.Add(vertices[v].Position);
        }

        IPhysicsBackend? backend = PhysicsBackends.Active;
        if (backend == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Physics: collision cook: no physics backend is registered to cook with");
            return Result.Fail(ErrorCode.NotFound);
        }

        CookedShape cooked = new CookedShape();
        bool ok;
        if (settings.Cook == CollisionCookKind.ConvexHull)
        {
            ok = backend.CookConvexHull(CollectionsMarshal.AsSpan(positions),
                settings.HullTolerance, cooked);
        }
        else
        {
            // Triangle list submeshes only, and each triangle carries its submesh's material slot,
            // which a ray hit surfaces.
            List<uint> indices = [];
            List<uint> slots = [];
            for (int s = 0; s < mesh.SubStart.Count; s++)
            {
                byte stored = (s < mesh.SubPrimitive.Count) ? mesh.SubPrimitive[s] : (byte)0;
                if ((PrimitiveType)stored != PrimitiveType.Triangles)
                {
                    continue;
                }

                int start = mesh.SubStart[s];
                int count = mesh.SubCount[s];
                uint slot = (uint)((s < mesh.SubMaterial.Count) ? mesh.SubMaterial[s] : 0);
                for (int i = 0; (i + 2) < count; i += 3)
                {
                    indices.Add(mesh.IndexData[start + i + 0]);
                    indices.Add(mesh.IndexData[start + i + 1]);
                    indices.Add(mesh.IndexData[start + i + 2]);
                    slots.Add(slot);
                }
            }

            ok = backend.CookTriangleMesh(CollectionsMarshal.AsSpan(positions),
                CollectionsMarshal.AsSpan(indices), CollectionsMarshal.AsSpan(slots), cooked);
        }

        if (!ok)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Physics: the collision cook failed over {vertexCount} vertices");
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        outSource.Assign(cooked);
        return Result.Ok;
    }
}
