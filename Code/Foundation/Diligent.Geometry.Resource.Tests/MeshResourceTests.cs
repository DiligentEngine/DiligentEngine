using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Resource;
using Xunit;

namespace Diligent.Geometry.Resource.Tests;

/// Meshes as resources: cook a mesh into the content database, then build it back through the
/// ResourceManager and check the runtime mesh is the one that went in.
[Collection(GeometryResourceGlobals.Name)]
public class MeshResourceTests
{
    /// Every part of the mesh that was stored comes back, and the part that was NOT stored is
    /// recomputed. Bounds are derived rather than serialized precisely so they cannot disagree
    /// with the vertices they describe.
    [Fact]
    public void ACubeRoundTripsThroughTheResourceManager()
    {
        using MeshFixture fixture = new MeshFixture("scratch_mesh_static");
        StaticMesh cube = Primitives.Cube(2.0f);

        Guid id = fixture.CookStatic("cube", cube);
        Proxy<StaticMesh> proxy = fixture.Manager.Bind<StaticMesh>(id);

        Assert.Equal(ResourceState.Ready, proxy.State);
        StaticMesh? built = proxy.Get;
        Assert.NotNull(built);

        Assert.Equal(cube.VertexCount, built.VertexCount);
        Assert.Equal(cube.IndexCount, built.IndexCount);
        Assert.Equal(cube.SubMeshes.Count, built.SubMeshes.Count);
        Assert.Equal(cube.Name, built.Name);

        for (int i = 0; i < (int)cube.VertexCount; i++)
        {
            Assert.True(built.Vertices[i].Position == cube.Vertices[i].Position, $"vertex {i}");
            Assert.Equal(cube.Vertices[i].Normal, built.Vertices[i].Normal);
            Assert.True(built.Vertices[i].Tangent == cube.Vertices[i].Tangent,
                "handedness survived");
            Assert.Equal(cube.Vertices[i].Color, built.Vertices[i].Color);
        }

        for (uint i = 0; i < cube.IndexCount; i++)
        {
            Assert.True(built.Indices.Get(i) == cube.Indices.Get(i), $"index {i}");
        }

        Assert.Equal(cube.SubMeshes[0].StartIndex, built.SubMeshes[0].StartIndex);
        Assert.Equal(cube.SubMeshes[0].IndexCount, built.SubMeshes[0].IndexCount);
        Assert.Equal(cube.SubMeshes[0].Primitive, built.SubMeshes[0].Primitive);

        // Recomputed on build rather than stored.
        Assert.True(Near(built.Bounds.Min.X, -1.0f));
        Assert.True(Near(built.Bounds.Max.Z, 1.0f));
    }

    /// The identity a cooked mesh gets is its own, and a mesh built twice from one identity is the
    /// same product rather than two copies.
    [Fact]
    public void OneIdentityBuildsOneSharedProduct()
    {
        using MeshFixture fixture = new MeshFixture("scratch_mesh_shared");
        StaticMesh sphere = Primitives.Sphere(1.0f, 8, 4);

        Guid id = fixture.CookStatic("sphere", sphere);
        Proxy<StaticMesh> first = fixture.Manager.Bind<StaticMesh>(id);
        Proxy<StaticMesh> second = fixture.Manager.Bind<StaticMesh>(id);

        Assert.NotNull(first.Get);
        Assert.True(ReferenceEquals(first.Get, second.Get),
            "the cache handed back the same mesh");
        Assert.Equal(second.Get!.Uid, first.Get.Uid);
    }

    /// The whole point of the two stage path for a mesh: the product is pure CPU, so the entire
    /// build runs on a worker and the result is identical to the synchronous one.
    [Fact]
    public void AnAsyncLoadMatchesTheSynchronousProduct()
    {
        using TaskPool tasks = new TaskPool(2);
        using MeshFixture fixture = new MeshFixture("scratch_mesh_async", tasks);
        StaticMesh source = Primitives.Cylinder(0.5f, 2.0f, 12);

        Guid id = fixture.CookStatic("cylinder", source);

        Proxy<StaticMesh> async = fixture.Manager.BindAsync<StaticMesh>(id);
        Assert.True(async.State == ResourceState.Pending,
            "it did not build on the calling thread");

        fixture.Manager.WaitAll();
        Assert.Equal(ResourceState.Ready, async.State);

        StaticMesh built = async.Get!;
        Assert.Equal(source.VertexCount, built.VertexCount);
        Assert.Equal(source.IndexCount, built.IndexCount);
        for (int i = 0; i < (int)source.VertexCount; i++)
        {
            Assert.True(built.Vertices[i].Position == source.Vertices[i].Position, $"vertex {i}");
        }

        Assert.True(Near(built.Bounds.Max.Y, 1.0f));
    }

    /// Many decodes at once. Each one reads its own stream and touches nothing shared, which is
    /// the claim the async path rests on; a race here would show up as a mesh with another mesh's
    /// contents.
    [Fact]
    public void ManyConcurrentDecodesEachProduceTheirOwnMesh()
    {
        using TaskPool tasks = new TaskPool(4);
        using MeshFixture fixture = new MeshFixture("scratch_mesh_many", tasks);

        const int Count = 12;
        List<Guid> ids = [];
        List<uint> expectedVertices = [];

        for (int i = 0; i < Count; i++)
        {
            // Deliberately different sizes, so a mesh holding another's contents is visible as a
            // count rather than only as different bytes.
            uint segments = 6 + (uint)i;
            StaticMesh mesh = Primitives.Sphere(1.0f, segments, 4);
            ids.Add(fixture.CookStatic($"sphere{i}", mesh));
            expectedVertices.Add(mesh.VertexCount);
        }

        List<Proxy<StaticMesh>> proxies = [];
        foreach (Guid id in ids)
        {
            proxies.Add(fixture.Manager.BindAsync<StaticMesh>(id));
        }

        fixture.Manager.WaitAll();

        for (int i = 0; i < Count; i++)
        {
            Assert.True(proxies[i].State == ResourceState.Ready, $"mesh {i}");
            Assert.True(proxies[i].Get!.VertexCount == expectedVertices[i],
                $"mesh {i} has {proxies[i].Get!.VertexCount} vertices, "
                + $"expected {expectedVertices[i]}");
        }

        Assert.Equal(0, fixture.Manager.PendingCount);
    }

    /// The submesh table carries more than its ranges. Every primitive built here is a triangle
    /// list with material 0, so a build that dropped the material or the topology would look
    /// perfectly correct in every other test; this one uses values that differ from the defaults
    /// on purpose.
    [Fact]
    public void TheSubmeshTableKeepsItsMaterialsAndTopology()
    {
        using MeshFixture fixture = new MeshFixture("scratch_mesh_submeshes");

        StaticMesh mesh = new StaticMesh();
        for (int i = 0; i < 6; i++)
        {
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(i, 0, 0), new Float3(0, 1, 0),
                new Float2(0, 0), 0xFFFFFFFF, new Float3(1, 0, 0)));
        }

        mesh.Indices.Resize(6);
        for (uint i = 0; i < 6; i++)
        {
            mesh.Indices.Set(i, i);
        }

        mesh.SubMeshes.Add(new SubMesh(0, 3, 7, PrimitiveType.Triangles));
        mesh.SubMeshes.Add(new SubMesh(3, 2, 2, PrimitiveType.LineStrip));
        mesh.SubMeshes.Add(new SubMesh(5, 1, 4, PrimitiveType.Points));

        Guid id = fixture.CookStatic("multi", mesh);
        StaticMesh? built = fixture.Manager.Bind<StaticMesh>(id).Get;
        Assert.NotNull(built);
        Assert.Equal(3, built.SubMeshes.Count);

        for (int i = 0; i < 3; i++)
        {
            Assert.True(built.SubMeshes[i].StartIndex == mesh.SubMeshes[i].StartIndex,
                $"submesh {i} start");
            Assert.True(built.SubMeshes[i].IndexCount == mesh.SubMeshes[i].IndexCount,
                $"submesh {i} count");
            Assert.True(built.SubMeshes[i].MaterialIndex == mesh.SubMeshes[i].MaterialIndex,
                $"submesh {i} material: got {built.SubMeshes[i].MaterialIndex}, "
                + $"expected {mesh.SubMeshes[i].MaterialIndex}");
            Assert.True(built.SubMeshes[i].Primitive == mesh.SubMeshes[i].Primitive,
                $"submesh {i} topology: got {built.SubMeshes[i].Primitive}");
        }
    }

    [Fact]
    public void ASkinnedMeshRoundTripsBothStreams()
    {
        using MeshFixture fixture = new MeshFixture("scratch_mesh_skinned");
        SkinnedMesh source = new SkinnedMesh
        {
            Name = "arm",
            SkeletonIndex = 4,
        };
        for (int i = 0; i < 3; i++)
        {
            source.Vertices.Add(new StaticMeshVertex(new Float3(i, 0, 0), new Float3(0, 1, 0),
                new Float2(i, 0), 0xFF00FF00, new Float3(1, 0, 0)));
            VertexSkinning influence = new VertexSkinning();
            influence.Joints[0] = (ushort)i;
            influence.Joints[1] = (ushort)(i + 1);
            influence.Weights = new Float4(0.75f, 0.25f, 0, 0);
            source.Skinning.Add(influence);
        }

        source.Indices.Resize(3);
        source.Indices.AddTriangle(0, 1, 2);
        source.SubMeshes.Add(new SubMesh(0, 3, 0, PrimitiveType.Triangles));

        Guid id = fixture.CookSkinned("arm", source);
        Proxy<SkinnedMesh> proxy = fixture.Manager.Bind<SkinnedMesh>(id);

        Assert.Equal(ResourceState.Ready, proxy.State);
        SkinnedMesh built = proxy.Get!;
        Assert.Equal(4, built.SkeletonIndex);
        Assert.Equal("arm", built.Name);
        Assert.True(built.VertexCount == 3, "the inherited static stream came back");
        Assert.True(built.Skinning.Count == 3, "and so did the parallel one");

        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(source.Vertices[i].Position, built.Vertices[i].Position);
            Assert.True(built.Skinning[i].Joints[0] == (ushort)i, $"joint {i}");
            Assert.Equal((ushort)(i + 1), built.Skinning[i].Joints[1]);
            Assert.Equal(source.Skinning[i].Weights, built.Skinning[i].Weights);
        }
    }

    /// A reference typed as a StaticMesh can legitimately name a SKINNED asset, because a skinned
    /// source is a static source. Building only the static half would drop the skin stream, and
    /// the mesh would then never animate while every status said it loaded.
    [Fact]
    public void ASkinnedAssetBoundAsStaticStillBuildsSkinned()
    {
        using MeshFixture fixture = new MeshFixture("scratch_mesh_polymorphic");
        SkinnedMesh source = new SkinnedMesh
        {
            SkeletonIndex = 2,
        };
        source.Vertices.Add(new StaticMeshVertex(new Float3(0, 0, 0), new Float3(0, 1, 0),
            new Float2(0, 0), 0xFFFFFFFF, new Float3(1, 0, 0)));
        source.Skinning.Add(new VertexSkinning());

        Guid id = fixture.CookSkinned("skinned", source);

        // Bound as the BASE product type, which is what a Ref<StaticMesh> does.
        Proxy<StaticMesh> proxy = fixture.Manager.Bind<StaticMesh>(id);
        Assert.Equal(ResourceState.Ready, proxy.State);

        StaticMesh built = proxy.Get!;
        Assert.True(built.IsSkinned, "it built the real skinned mesh, not just the static half");
        Assert.Equal(1, built.SkinningStream.Length);

        SkinnedMesh skinned = Assert.IsType<SkinnedMesh>(built);
        Assert.Equal(2, skinned.SkeletonIndex);
    }

    /// A skinning stream that is not parallel to the vertices means the payload was read at the
    /// wrong offset. The build FAILS rather than producing a mesh that animates into garbage while
    /// reporting success.
    [Fact]
    public void ASkinningStreamThatIsNotParallelFailsTheBuild()
    {
        using MeshFixture fixture = new MeshFixture("scratch_mesh_mismatched");

        SkinnedMeshSource source = new SkinnedMeshSource();

        // Two vertices worth of static stream, one influence: a cook could not produce this, but a
        // misaligned read can.
        Grow(source.VertexBlob, 2 * Marshal.SizeOf<StaticMeshVertex>());
        Grow(source.SkinningBlob, Marshal.SizeOf<VertexSkinning>());
        Assert.False(source.HasParallelSkinningStream);

        Guid id = fixture.Store("broken", "Diligent.Geometry.SkinnedMeshSource", source);

        Proxy<SkinnedMesh> proxy = fixture.Manager.Bind<SkinnedMesh>(id);
        Assert.Null(proxy.Get);
        Assert.True(proxy.State == ResourceState.Failed,
            "tried and failed, which is not the same as never tried");

        // And through the static entry point too, which is the path that would otherwise quietly
        // fill only half the mesh.
        Proxy<StaticMesh> asStatic = fixture.Manager.Bind<StaticMesh>(fixture.Store("broken2",
            "Diligent.Geometry.SkinnedMeshSource", source));
        Assert.Equal(ResourceState.Failed, asStatic.State);
    }

    /// Reloading rebuilds in place, so a proxy taken before the change sees the new mesh. This is
    /// what makes an asset edit visible without restarting.
    [Fact]
    public void ReloadingRebuildsWhatTheProxyPointsAt()
    {
        using MeshFixture fixture = new MeshFixture("scratch_mesh_reload");
        StaticMesh first = Primitives.Cube(2.0f);

        Guid id = fixture.CookStatic("shape", first);
        Proxy<StaticMesh> proxy = fixture.Manager.Bind<StaticMesh>(id);
        Assert.Equal(24u, proxy.Get!.VertexCount);

        // Re-cook the same identity as something else entirely.
        StaticMesh second = Primitives.Sphere(1.0f, 8, 4);
        Content.Instance? instance = fixture.Database.GetInstance(id);
        Assert.NotNull(instance);
        StaticMeshSource source = new StaticMeshSource();
        StaticMeshSource.FromMesh(second, source);
        _ = instance.WriteObject(source);

        fixture.Manager.Reload(id);

        Assert.True(proxy.Get!.VertexCount == second.VertexCount,
            "the proxy sees the new mesh");
        Assert.True(Near(proxy.Get.Bounds.Max.X, 1.0f), "and its bounds were recomputed");
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        System.Math.Abs(a - b) <= epsilon;

    /// The Beef's `List.Resize`, which has no C# counterpart for growing a list of zeroes.
    private static void Grow(List<byte> list, int count)
    {
        for (int i = 0; i < count; i++)
        {
            list.Add(0);
        }
    }
}
