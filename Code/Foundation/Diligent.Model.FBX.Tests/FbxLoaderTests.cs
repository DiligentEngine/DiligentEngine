using System.IO;
using Diligent.Core;
using Diligent.Models;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Model.FBX.Tests;

/// The ufbx backed loader, driven with OBJ fixtures.
///
/// These cover the parts that are this loader's own work rather than ufbx's: the triangulation,
/// the deduplication, the vertex layout and the material mapping.
public sealed unsafe class FbxLoaderTests
{
    /// A single quad: four positions, one face.
    private const string Quad = """
        o quad
        v 0 0 0
        v 1 0 0
        v 1 1 0
        v 0 1 0
        vn 0 0 1
        vt 0 0
        vt 1 0
        vt 1 1
        vt 0 1
        f 1/1/1 2/2/1 3/3/1 4/4/1
        """;

    private static bool Near(float a, float b, float tolerance = 0.001f) => Abs(a - b) <= tolerance;

    private static Diligent.Models.Model LoadObj(ObjFixture fixture)
    {
        Diligent.Models.Model model = new Diligent.Models.Model();
        using FbxLoader loader = new FbxLoader();
        Assert.Equal(ModelLoadResult.Ok, loader.Load(fixture.Path, model));
        return model;
    }

    [Fact]
    public void OnlyFbxAndObjAreClaimed()
    {
        using FbxLoader loader = new FbxLoader();
        Assert.True(loader.SupportsExtension(".fbx"));
        Assert.True(loader.SupportsExtension(".obj"));
        Assert.True(loader.SupportsExtension(".FBX"), "extensions arrive in any case");
        Assert.False(loader.SupportsExtension(".gltf"));
        Assert.False(loader.SupportsExtension(""));
    }

    [Fact]
    public void AMissingFileIsReportedRatherThanCrashing()
    {
        Diligent.Models.Model model = new Diligent.Models.Model();
        using FbxLoader loader = new FbxLoader();
        Assert.Equal(ModelLoadResult.FileNotFound, loader.Load("no-such-model.obj", model));
    }

    /// A quad is FOUR corners and a GPU wants triangles, so the loader triangulates it into two,
    /// sharing the vertices along the split.
    [Fact]
    public void AQuadIsTriangulated()
    {
        using ObjFixture fixture = new ObjFixture("quad", Quad);
        Diligent.Models.Model model = LoadObj(fixture);

        Assert.Equal(1, model.Meshes.Length);
        ModelMesh mesh = model.Meshes[0];
        Assert.Equal(PrimitiveTopology.Triangles, mesh.Topology);
        Assert.Equal(6, mesh.IndexCount);
        Assert.Equal(4, mesh.VertexCount);
    }

    /// Every index has to land inside the vertex buffer. A deduplication that returned a stale
    /// index would break exactly here and nowhere else.
    [Fact]
    public void EveryIndexIsInsideTheVertexBuffer()
    {
        using ObjFixture fixture = new ObjFixture("range", Quad);
        Diligent.Models.Model model = LoadObj(fixture);

        ModelMesh mesh = model.Meshes[0];
        Assert.False(mesh.Use32BitIndices, "far under the short limit");
        fixed (byte* indexBytes = mesh.IndexData)
        {
            ushort* indices = (ushort*)indexBytes;
            for (int i = 0; i < mesh.IndexCount; i++)
            {
                Assert.True(indices[i] < (ushort)mesh.VertexCount, $"index {i} out of range");
            }
        }
    }

    /// Corners that agree in every attribute are ONE vertex; corners that differ in any of them
    /// are not. Two quads sharing an edge with the same normal collapse along it.
    [Fact]
    public void IdenticalCornersAreWelded()
    {
        const string Shared = """
            o strip
            v 0 0 0
            v 1 0 0
            v 1 1 0
            v 0 1 0
            v 2 0 0
            v 2 1 0
            vn 0 0 1
            f 1//1 2//1 3//1 4//1
            f 2//1 5//1 6//1 3//1
            """;
        using ObjFixture fixture = new ObjFixture("weld", Shared);
        Diligent.Models.Model model = LoadObj(fixture);

        ModelMesh mesh = model.Meshes[0];

        // Six positions, one normal, no UVs: eight corners across the two quads, of which two
        // pairs are identical, so six vertices survive.
        Assert.Equal(6, mesh.VertexCount);
        Assert.Equal(12, mesh.IndexCount); // four triangles
    }

    /// The same position with DIFFERENT normals is two vertices, which is why a cube has twenty
    /// four and not eight.
    [Fact]
    public void CornersThatDifferAreNotWelded()
    {
        const string Creased = """
            o crease
            v 0 0 0
            v 1 0 0
            v 1 1 0
            v 0 1 0
            v 1 0 1
            v 1 1 1
            vn 0 0 1
            vn 1 0 0
            f 1//1 2//1 3//1 4//1
            f 2//2 5//2 6//2 3//2
            """;
        using ObjFixture fixture = new ObjFixture("crease", Creased);
        Diligent.Models.Model model = LoadObj(fixture);

        // The shared edge carries two different normals, so nothing welds across it: four corners
        // per quad, eight in all.
        Assert.Equal(8, model.Meshes[0].VertexCount);
    }

    /// Every vertex carries a full slot set whether the file supplies it or not, so one shader
    /// serves every model. The defaults are neutral, not zero.
    [Fact]
    public void AbsentAttributesGetNeutralDefaults()
    {
        const string Bare = """
            o bare
            v 0 0 0
            v 1 0 0
            v 0 1 0
            f 1 2 3
            """;
        using ObjFixture fixture = new ObjFixture("bare", Bare);
        Diligent.Models.Model model = LoadObj(fixture);

        ModelMesh mesh = model.Meshes[0];
        int colorOffset = mesh.OffsetOf(VertexSemantic.Color);
        int tangentOffset = mesh.OffsetOf(VertexSemantic.Tangent);
        Assert.True((colorOffset >= 0) && (tangentOffset >= 0), "the slots exist unsupplied");

        fixed (byte* vertexBytes = mesh.VertexData)
        {
            uint color = *(uint*)(vertexBytes + colorOffset);
            Assert.Equal(0xFFFFFFFF, color); // opaque white multiplies to a no-op

            Float4 tangent = *(Float4*)(vertexBytes + tangentOffset);
            Assert.True(Near(tangent.W, 1.0f) || Near(tangent.W, -1.0f),
                "the handedness is a sign");
        }

        // Nothing here is skinned, so there are no skinning slots to pay for.
        Assert.Equal((sizeof(Float3) * 2) + sizeof(Float2) + sizeof(uint) + sizeof(Float4),
            mesh.VertexStride);
    }

    /// FBX and OBJ put V zero at the BOTTOM; the renderer puts it at the top. Not flipping shows
    /// as every texture upside down, which is the kind of thing that gets "fixed" in the shader
    /// and then breaks glTF.
    [Fact]
    public void TextureCoordinatesAreFlippedToTheRendererConvention()
    {
        // ASYMMETRIC on purpose: a V set of 0 and 1 is its own mirror, so a fixture built from
        // those passes whether the flip happens or not. A quarter does not.
        const string Asymmetric = """
            o uv
            v 0 0 0
            v 1 0 0
            v 0 1 0
            vn 0 0 1
            vt 0 0.25
            vt 1 0.25
            vt 0 0.25
            f 1/1/1 2/2/1 3/3/1
            """;
        using ObjFixture fixture = new ObjFixture("uv", Asymmetric);
        Diligent.Models.Model model = LoadObj(fixture);

        ModelMesh mesh = model.Meshes[0];
        int uvOffset = mesh.OffsetOf(VertexSemantic.TexCoord);
        Assert.True(mesh.VertexCount > 0);

        fixed (byte* vertexBytes = mesh.VertexData)
        {
            for (int i = 0; i < mesh.VertexCount; i++)
            {
                Float2 uv = *(Float2*)(vertexBytes + (i * mesh.VertexStride) + uvOffset);
                Assert.True(Near(uv.Y, 0.75f),
                    $"V is {uv.Y}, so it was not flipped from 0.25");
            }
        }
    }

    /// A node carries the mesh it draws, which is what a renderer walks.
    [Fact]
    public void NodesReferenceTheirMesh()
    {
        using ObjFixture fixture = new ObjFixture("nodes", Quad);
        Diligent.Models.Model model = LoadObj(fixture);

        Assert.True(model.Bones.Length > 0);
        bool sawMesh = false;
        foreach (ModelBone bone in model.Bones)
        {
            if (bone.MeshIndex == 0)
            {
                sawMesh = true;
            }

            Assert.True(bone.Index >= 0, "every bone knows its own index");
        }

        Assert.True(sawMesh, "some node draws the mesh");
    }

    /// ufbx converts to Y up on the way in, so there is nothing left to detect.
    [Fact]
    public void TheUpAxisIsAlreadyConverted()
    {
        using ObjFixture fixture = new ObjFixture("axis", Quad);
        Diligent.Models.Model model = LoadObj(fixture);
        Assert.Equal(CoordinateAxis.PositiveY, model.OriginalUpAxis);
    }

    /// Loading twice through one loader has to free the first scene, and the second load must not
    /// read through the freed one.
    [Fact]
    public void ALoaderCanBeReused()
    {
        using ObjFixture fixture = new ObjFixture("reuse", Quad);
        using FbxLoader loader = new FbxLoader();

        Diligent.Models.Model first = new Diligent.Models.Model();
        Assert.Equal(ModelLoadResult.Ok, loader.Load(fixture.Path, first));
        Diligent.Models.Model second = new Diligent.Models.Model();
        Assert.Equal(ModelLoadResult.Ok, loader.Load(fixture.Path, second));

        Assert.Equal(first.Meshes.Length, second.Meshes.Length);
        Assert.Equal(first.Meshes[0].VertexCount, second.Meshes[0].VertexCount);
    }

    /// Nonsense is a parse error rather than an empty model, so a caller can tell a broken file
    /// from an empty one.
    [Fact]
    public void NonsenseDoesNotProduceAModel()
    {
        string path = "scratch_fbx_garbage.fbx";
        File.WriteAllText(path, "this is not a model at all");
        try
        {
            Diligent.Models.Model model = new Diligent.Models.Model();
            using FbxLoader loader = new FbxLoader();
            Assert.NotEqual(ModelLoadResult.Ok, loader.Load(path, model));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
