using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Render.Tests;

/// Meshes of several submeshes, and skinned ones: which of their draws join, and that none is lost.
public sealed class SubmeshDrawTests
{
    private const int ObjectCount = 6;

    /// Cut-outs with thresholds of their own join in a shadow on a skinned mesh, and slot by slot on
    /// a mesh of two materials.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CutOutsJoinInAShadowSkinnedAndSlotBySlot(bool posed)
    {
        using DrawCounter counter = new DrawCounter();
        if (!counter.Ready)
        {
            return;
        }

        StaticMesh mesh = posed ? SkinnedTriangle() : HalvedCube();
        Material[][] slots = new Material[ObjectCount][];
        for (int n = 0; n < ObjectCount; n++)
        {
            slots[n] = [CutOut(0.1f * (n + 1)), CutOut((0.1f * (n + 1)) + 0.05f)];
        }

        ulong DrawsOf(bool distinct, bool sun)
        {
            using ExtractedScene scene = new ExtractedScene();
            for (int n = 0; n < ObjectCount; n++)
            {
                Material[] own = slots[distinct ? n : 0];
                MeshRenderData data = scene.Add<MeshRenderData>();
                data.EntityId = (ulong)n + 1;
                data.World = Float4x4.Translation(new Float3(n - 3.0f, 0, 0));
                data.WorldCenter = new Float3(n - 3.0f, 0, 0);
                data.WorldRadius = 1.0f;
                data.Mesh = mesh;
                data.Material = own[0];
                if (posed)
                {
                    data.BoneMatrices = new[] { Float4x4.Identity() };
                }
                else
                {
                    data.SubmeshMaterials = own;
                }

                data.SortBatchKey = SortKeys.BatchKey(mesh, own[0], data.SubmeshMaterials);
                data.Category = RenderCategories.Masked;
            }

            return counter.Draws(scene, sun);
        }

        ulong alike = DrawsOf(false, true);
        Assert.True(alike > DrawsOf(false, false), "the sun's cascades do draw");
        Assert.Equal(alike, DrawsOf(true, true));
    }

    /// Each submesh of a level is a draw with records of its own in the forward, each set of them on
    /// the storage alignment: the frame's records must hold them all, or the draws past the end are
    /// dropped. One instance, as a larger batch fits in the room its alignment leaves.
    [Fact]
    public void EverySubmeshOfADetailChainUnderOneMaterialDraws()
    {
        const int submeshes = 40;
        using DrawCounter counter = new DrawCounter();
        if (!counter.Ready)
        {
            return;
        }

        Material material = MaterialPresets.CreatePbr("lit", new Float4(1, 1, 1, 1));
        ulong DrawsOf(StaticMesh mesh)
        {
            using ExtractedScene scene = new ExtractedScene();
            MeshRenderData data = scene.Add<MeshRenderData>();
            data.World = Float4x4.Identity();
            data.WorldRadius = 1.0f;
            data.Mesh = mesh;
            data.Material = material;
            data.SortBatchKey = SortKeys.BatchKey(mesh, material);
            data.Category = RenderCategories.Opaque;
            return counter.Draws(scene, false);
        }

        // The prepass and the forward each draw every submesh.
        ulong single = DrawsOf(Chain(1));
        Assert.Equal(single + (2u * (submeshes - 1)), DrawsOf(Chain(submeshes)));
    }

    /// A pass resolves the first batch of a kind and adds the others' instances to its draws. A mesh
    /// of two cut-out slots casts whole when both are one material and slot by slot when they are
    /// not; a two sided material, or a swaying one, is another kind again. Each scene of several
    /// draws what its batches draw alone, less the draws they truly share.
    [Fact]
    public void AMeshScenesBatchesShareDrawsOnlyWhereTheirsWouldBeTheSame()
    {
        using DrawCounter counter = new DrawCounter();
        if (!counter.Ready)
        {
            return;
        }

        StaticMesh mesh = HalvedCube();
        ulong DrawsOf(params Material[][] objects)
        {
            MeshScene meshes = new MeshScene();
            for (int n = 0; n < objects.Length; n++)
            {
                MeshObjectDescription description = new MeshObjectDescription
                {
                    Mesh = mesh,
                    Materials = objects[n],
                    Category = RenderCategories.Masked,
                    EntityId = (ulong)n + 1,
                };
                _ = meshes.Add(description,
                    Float4x4.Translation(new Float3((n * 1.5f) - 1.0f, 0, 0)), mesh.Bounds);
            }

            return counter.Draws(meshes, true);
        }

        ulong none = DrawsOf();
        ulong Alone(Material first, Material second) => DrawsOf([first, second]) - none;
        ulong Together(Material a0, Material a1, Material b0, Material b1) =>
            DrawsOf([a0, a1], [b0, b1]) - none;

        Material a = CutOut(0.2f);
        Material b = CutOut(0.4f);
        Material c = CutOut(0.6f);
        Material d = CutOut(0.8f);
        Material twoSided = CutOut(0.2f);
        twoSided.Pipeline.CullMode = CullModeConfig.None;
        Material sways = CutOut(0.2f);
        sways.AddEffectGroup(counter.Shaders.EffectForFlag(ShaderFlags.Wind)!);
        sways.SetDefaultFloat("Wind.Strength", 1.0f);

        ulong whole = Alone(a, a);
        ulong split = Alone(a, b);
        Assert.True(whole > 0);
        Assert.True(split > whole, "slot by slot in the cascades");

        // One kind: the same draws.
        Assert.Equal(split, Together(a, b, c, d));
        Assert.Equal(whole, Together(a, a, c, c));

        // Whichever comes first, one is cast whole and the other by its slots; the forward shares
        // its two.
        Assert.Equal(whole + split - 2, Together(a, a, c, d));
        Assert.Equal(whole + split - 2, Together(c, d, a, a));

        // Other pipelines: nothing is shared.
        Assert.Equal(split + Alone(twoSided, twoSided), Together(a, b, twoSided, twoSided));
        Assert.Equal(split + Alone(sways, sways), Together(a, b, sways, sways));
    }

    /// Blended draws are seen in their order, farthest first. Two whose materials differ only by
    /// values are one draw when nothing is sorted between them, and draws apart when something is:
    /// another pipeline, or a material with buffers of its own.
    [Fact]
    public void TransparentMeshesJoinOnlyTheirNeighbourInDepth()
    {
        using DrawCounter counter = new DrawCounter();
        if (!counter.Ready)
        {
            return;
        }

        StaticMesh cube = Primitives.Cube(1.0f);
        static Material Glass(float red, string shader = "forward")
        {
            Material material = MaterialPresets.CreatePbr("glass", new Float4(red, 1, 1, 0.5f),
                0.0f, 0.5f, shader);
            material.Pipeline.BlendMode = BlendMode.AlphaBlend;
            material.Pipeline.DepthMode = DepthMode.ReadOnly;
            return material;
        }

        // Nearest first, so the order drawn is the list's reversed.
        ulong DrawsOf(params Material[] panes)
        {
            using ExtractedScene scene = new ExtractedScene();
            for (int n = 0; n < panes.Length; n++)
            {
                MeshRenderData data = scene.Add<MeshRenderData>();
                data.EntityId = (ulong)n + 1;
                data.World = Float4x4.Translation(new Float3(0, 0, -2.0f * n));
                data.WorldCenter = new Float3(0, 0, -2.0f * n);
                data.WorldRadius = 1.0f;
                data.Mesh = cube;
                data.Material = panes[n];
                data.SortBatchKey = SortKeys.BatchKey(cube, panes[n]);
                data.Category = RenderCategories.Transparent;
            }

            return counter.Draws(scene, false);
        }

        Material a = Glass(0.2f);
        Material b = Glass(0.4f);
        Material c = Glass(0.6f);
        Material twoSided = Glass(0.2f);
        twoSided.Pipeline.CullMode = CullModeConfig.None;
        Material bound = Glass(0.2f, RenderFrameFixture.BufferShader);

        ulong none = DrawsOf();
        Assert.Equal(1u, DrawsOf(a) - none);
        Assert.Equal(1u, DrawsOf(a, b, c) - none);
        Assert.Equal(2u, DrawsOf(a, b, twoSided) - none);
        Assert.Equal(3u, DrawsOf(a, twoSided, b) - none);
        Assert.Equal(3u, DrawsOf(a, bound, b) - none);
    }

    private static Material CutOut(float cutoff)
    {
        Material material = MaterialPresets.CreatePbr("cut", new Float4(1, 1, 1, 1));
        material.Pipeline.BlendMode = BlendMode.Masked;
        material.SetDefaultFloat("AlphaCutoff", cutoff);
        return material;
    }

    /// A cube of two submeshes, a slot each.
    private static StaticMesh HalvedCube()
    {
        StaticMesh mesh = Primitives.Cube(1.0f);
        SubMesh first = Assert.Single(mesh.SubMeshes);
        SubMesh second = first;
        first.IndexCount /= 2;
        second.StartIndex += first.IndexCount;
        second.IndexCount -= first.IndexCount;
        second.MaterialIndex = 1;
        mesh.SubMeshes[0] = first;
        mesh.SubMeshes.Add(second);
        return mesh;
    }

    private static SkinnedMesh SkinnedTriangle()
    {
        SkinnedMesh mesh = new SkinnedMesh();
        for (uint i = 0; i < 3; i++)
        {
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(i, 0, 0), new Float3(0, 1, 0),
                new Float2(0, 0), 0xFFFFFFFF, new Float3(1, 0, 0)));
            mesh.Skinning.Add(new VertexSkinning { Weights = new Float4(1, 0, 0, 0) });
        }

        mesh.Indices.Resize(3);
        mesh.Indices.AddTriangle(0, 1, 2);
        return mesh;
    }

    /// A cube of two levels of detail, the second never chosen, each level of `submeshes` submeshes
    /// whose index ranges all differ, or their draws would join.
    private static StaticMesh Chain(int submeshes)
    {
        StaticMesh mesh = Primitives.Cube(1.0f);
        mesh.SubMeshes.Clear();
        for (int i = 0; i < submeshes; i++)
        {
            mesh.SubMeshes.Add(new SubMesh(3 * (i % 6), 3 * (1 + (i / 6)), 0,
                PrimitiveType.Triangles));
        }

        mesh.LodCount = 2;
        mesh.LodCoverage = [1.0f, 0.0f];
        mesh.LodSubMeshes.AddRange(mesh.SubMeshes);
        return mesh;
    }
}
