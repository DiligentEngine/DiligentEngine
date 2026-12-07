using System;
using System.IO;
using Diligent.Core;
using Diligent.Models;
using Xunit;

using static Diligent.Core.Math;
using static Diligent.Model.GLTF.Tests.GltfFixtures;

namespace Diligent.Model.GLTF.Tests;

/// One document exercised from several angles: node transforms in both spellings, several
/// primitives merged into one mesh, a primitive with no indices, missing attributes filled with
/// defaults, sampler defaulting, and animation channels.
public sealed unsafe class GltfLoaderTests
{
    [Fact]
    public void OnlyGltfAndGlbAreClaimed()
    {
        using GltfLoader loader = new GltfLoader();
        Assert.True(loader.SupportsExtension(".gltf"));
        Assert.True(loader.SupportsExtension(".glb"));
        Assert.True(loader.SupportsExtension(".GLTF"), "extensions arrive in any case");
        Assert.False(loader.SupportsExtension(".fbx"));
        Assert.False(loader.SupportsExtension(""));
    }

    [Fact]
    public void AMissingFileIsReportedRatherThanCrashing()
    {
        Diligent.Models.Model model = new Diligent.Models.Model();
        using GltfLoader loader = new GltfLoader();
        Assert.Equal(ModelLoadResult.FileNotFound, loader.Load("no-such-model.gltf", model));
    }

    [Fact]
    public void NonsenseIsAParseErrorNotAnEmptyModel()
    {
        string path = "scratch_gltf_garbage.gltf";
        File.WriteAllText(path, "this is not glTF at all");
        try
        {
            Diligent.Models.Model model = new Diligent.Models.Model();
            using GltfLoader loader = new GltfLoader();
            Assert.Equal(ModelLoadResult.ParseError, loader.Load(path, model));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// Validation is what keeps accessors inside their buffers. A file whose accessor claims more
    /// than its buffer holds fails the load rather than being read past the buffer's end.
    [Fact]
    public void AFileThatFailsValidationFailsTheLoad()
    {
        // One float3 (12 bytes of zeros) in the buffer; the accessor claims COUNT of them.
        const string Template = """
            {"asset":{"version":"2.0"},
            "buffers":[{"byteLength":12,"uri":"data:application/octet-stream;base64,AAAAAAAAAAAAAAAA"}],
            "bufferViews":[{"buffer":0,"byteLength":12}],
            "accessors":[{"bufferView":0,"componentType":5126,"count":COUNT,"type":"VEC3","min":[0,0,0],"max":[0,0,0]}],
            "meshes":[{"primitives":[{"attributes":{"POSITION":0}}]}],
            "nodes":[{"mesh":0}],
            "scenes":[{"nodes":[0]}]}
            """;
        string path = "scratch_gltf_invalid.gltf";
        try
        {
            Assert.Equal(ModelLoadResult.Ok, LoadWithCount(path, Template, "1"));

            // 12000 bytes claimed from a buffer of 12.
            Assert.Equal(ModelLoadResult.InvalidData, LoadWithCount(path, Template, "1000"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static ModelLoadResult LoadWithCount(string path, string template, string count)
    {
        File.WriteAllText(path, template.Replace("COUNT", count, StringComparison.Ordinal));
        Diligent.Models.Model model = new Diligent.Models.Model();
        using GltfLoader loader = new GltfLoader();
        return loader.Load(path, model);
    }

    /// A node carrying only a matrix has to populate the translation, rotation and scale fields
    /// too, because that is what every consumer reads. Leaving them at identity puts the node at
    /// the origin, which only shows up on models exported with baked matrices.
    [Fact]
    public void AMatrixNodeAgreesWithTheEquivalentTrsNode()
    {
        WithDocument("scratch_gltf_nodes.gltf", model =>
        {
            ModelBone? viaMatrix = FindBone(model, "viaMatrix");
            ModelBone? viaTrs = FindBone(model, "viaTrs");
            Assert.NotNull(viaMatrix);
            Assert.NotNull(viaTrs);

            Assert.True(Near(viaMatrix.Translation.X, 10.0f));
            Assert.True(Near(viaMatrix.Translation.Y, 0.0f));
            Assert.True(Near(viaMatrix.Translation.Z, 0.0f));
            Assert.True(Near(viaMatrix.Scale.X, 2.0f));
            Assert.True(Near(viaMatrix.Scale.Y, 2.0f));
            Assert.True(Near(viaMatrix.Scale.Z, 2.0f));
            Assert.True(Near(viaMatrix.Rotation.W, 1.0f), "no rotation");

            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    Assert.True(
                        Near(viaMatrix.LocalTransform[r, c], viaTrs.LocalTransform[r, c]),
                        $"element {r},{c} differs");
                }
            }

            // Scaled by two then moved ten along X, in the engine's row vector convention.
            Float3 point = TransformPoint(new Float3(1, 0, 0), viaMatrix.LocalTransform);
            Assert.True(Near(point.X, 12.0f), $"got {point.X}");
        });
    }

    [Fact]
    public void ParentsAreResolvedAfterEveryNodeExists()
    {
        WithDocument("scratch_gltf_parents.gltf", model =>
        {
            ModelBone? child = FindBone(model, "nonIndexedNode");
            ModelBone? parent = FindBone(model, "mergedNode");
            Assert.NotNull(child);
            Assert.NotNull(parent);
            Assert.Equal(parent.Index, child.ParentIndex);
            Assert.Equal(-1, parent.ParentIndex); // and the parent is a root

            // BuildBoneHierarchy has run, so the parent knows its child too.
            Assert.Equal(1, parent.Children.Length);
            Assert.Same(child, parent.Children[0]);
        });
    }

    [Fact]
    public void ANodesMeshAndSkinAreRecorded()
    {
        WithDocument("scratch_gltf_meshref.gltf", model =>
        {
            Assert.Equal(0, FindBone(model, "mergedNode")!.MeshIndex);
            Assert.Equal(1, FindBone(model, "nonIndexedNode")!.MeshIndex);
            Assert.Equal(-1, FindBone(model, "viaTrs")!.MeshIndex);
            Assert.Equal(-1, FindBone(model, "viaTrs")!.SkinIndex);
        });
    }

    /// Two primitives become one mesh with two parts sharing a buffer, and the second primitive's
    /// indices are shifted by where its vertices landed.
    [Fact]
    public void PrimitivesAreMergedWithRemappedIndices()
    {
        WithDocument("scratch_gltf_merge.gltf", model =>
        {
            ModelMesh? mesh = FindMesh(model, "merged");
            Assert.NotNull(mesh);
            Assert.Equal(6, mesh.VertexCount); // three vertices from each primitive
            Assert.Equal(6, mesh.IndexCount);
            Assert.Equal(2, mesh.Parts.Length);
            Assert.False(mesh.Use32BitIndices, "far under the short limit");

            Assert.Equal(0, mesh.Parts[0].IndexStart);
            Assert.Equal(3, mesh.Parts[0].IndexCount);
            Assert.Equal(0, mesh.Parts[0].MaterialIndex);
            Assert.Equal(3, mesh.Parts[1].IndexStart);
            Assert.Equal(1, mesh.Parts[1].MaterialIndex);

            fixed (byte* indexBytes = mesh.IndexData)
            {
                ushort* indices = (ushort*)indexBytes;
                Assert.True((indices[0] == 0) && (indices[1] == 1) && (indices[2] == 2));
                Assert.True((indices[3] == 3) && (indices[4] == 4) && (indices[5] == 5),
                    "the second primitive's 0,1,2 shifted by three");
            }

            // The positions of the second primitive really are the second primitive's.
            fixed (byte* vertexBytes = mesh.VertexData)
            {
                Float3 fourth = *(Float3*)(vertexBytes + (3 * mesh.VertexStride));
                Assert.True(Near(fourth.X, 2.0f), $"got {fourth.X}");
            }
        });
    }

    /// glTF allows geometry with no index accessor. Rendering it here does not, so sequential
    /// indices are generated rather than the primitive being dropped.
    [Fact]
    public void ANonIndexedPrimitiveGetsSequentialIndices()
    {
        WithDocument("scratch_gltf_nonindexed.gltf", model =>
        {
            ModelMesh? mesh = FindMesh(model, "nonIndexed");
            Assert.NotNull(mesh);
            Assert.Equal(3, mesh.VertexCount);
            Assert.Equal(3, mesh.IndexCount);
            Assert.Equal(1, mesh.Parts.Length);

            fixed (byte* indexBytes = mesh.IndexData)
            {
                ushort* indices = (ushort*)indexBytes;
                Assert.True((indices[0] == 0) && (indices[1] == 1) && (indices[2] == 2));
            }
        });
    }

    /// Every vertex carries a full slot set whether the file supplies it or not, so one shader
    /// serves every model. The defaults have to be neutral, not zero: a zero normal lights black
    /// and a zero colour multiplies everything away.
    [Fact]
    public void AbsentAttributesGetNeutralDefaults()
    {
        WithDocument("scratch_gltf_defaults.gltf", model =>
        {
            ModelMesh? mesh = FindMesh(model, "merged");
            Assert.NotNull(mesh);
            Assert.False(mesh.HasNormals);
            Assert.False(mesh.HasTangents);

            int stride = mesh.VertexStride;
            int normalOffset = mesh.OffsetOf(VertexSemantic.Normal);
            int colorOffset = mesh.OffsetOf(VertexSemantic.Color);
            int tangentOffset = mesh.OffsetOf(VertexSemantic.Tangent);
            Assert.True((normalOffset >= 0) && (colorOffset >= 0) && (tangentOffset >= 0),
                "the slots exist even unsupplied");

            fixed (byte* vertexBytes = mesh.VertexData)
            {
                Float3 normal = *(Float3*)(vertexBytes + normalOffset);
                Assert.True(Near(normal.Y, 1.0f), "up, which at least lights consistently");

                uint color = *(uint*)(vertexBytes + colorOffset);
                Assert.Equal(0xFFFFFFFF, color); // opaque white multiplies to a no-op

                Float4 tangent = *(Float4*)(vertexBytes + tangentOffset);
                Assert.True(Near(tangent.X, 1.0f) && Near(tangent.W, 1.0f));
            }

            // And the vertex is as wide as the elements say, with no skinning slots since nothing
            // in the document is skinned.
            Assert.Equal((sizeof(Float3) * 2) + sizeof(Float2) + sizeof(uint) + sizeof(Float4),
                stride);
        });
    }

    [Fact]
    public void SuppliedAttributesAreRead()
    {
        WithDocument("scratch_gltf_uv.gltf", model =>
        {
            ModelMesh? mesh = FindMesh(model, "textured");
            Assert.NotNull(mesh);
            int stride = mesh.VertexStride;
            int uvOffset = mesh.OffsetOf(VertexSemantic.TexCoord);

            fixed (byte* vertexBytes = mesh.VertexData)
            {
                Float2 first = *(Float2*)(vertexBytes + uvOffset);
                Float2 second = *(Float2*)(vertexBytes + stride + uvOffset);
                Assert.True(Near(first.X, 0.0f) && Near(first.Y, 0.0f));
                Assert.True(Near(second.X, 1.0f) && Near(second.Y, 0.0f));
            }
        });
    }

    [Fact]
    public void MaterialFactorsAndTextureIndicesSurvive()
    {
        WithDocument("scratch_gltf_materials.gltf", model =>
        {
            Assert.Equal(2, model.Materials.Length);
            ModelMaterial cutout = model.Materials[0];

            Assert.Equal("cutout", cutout.Name);
            Assert.True(Near(cutout.BaseColorFactor.X, LinearToSrgb(0.5f)),
                "glTF's linear factor, encoded");
            Assert.True(Near(cutout.BaseColorFactor.W, 1.0f));
            Assert.True(Near(cutout.MetallicFactor, 0.75f));
            Assert.True(Near(cutout.RoughnessFactor, 0.4f));
            Assert.Equal(0, cutout.BaseColorTextureIndex);
            Assert.Equal(1, cutout.NormalTextureIndex);
            Assert.True(Near(cutout.NormalScale, 0.5f));
            Assert.Equal(1, cutout.OcclusionTextureIndex);
            Assert.True(Near(cutout.OcclusionStrength, 0.25f),
                "occlusion strength is the view's scale");
            Assert.True(Near(cutout.EmissiveFactor.X, 1.0f)
                && Near(cutout.EmissiveFactor.Y, LinearToSrgb(0.5f)));
            Assert.Equal(AlphaMode.Mask, cutout.AlphaMode);
            Assert.True(Near(cutout.AlphaCutoff, 0.25f));
            Assert.True(cutout.DoubleSided);

            // A material that says nothing gets the glTF defaults, not zeroes.
            ModelMaterial plain = model.Materials[1];
            Assert.Equal(AlphaMode.Opaque, plain.AlphaMode);
            Assert.False(plain.DoubleSided);
            Assert.Equal(-1, plain.BaseColorTextureIndex);
        });
    }

    /// A texture with no sampler of its own gets the glTF default rather than being left unset, so
    /// no renderer has to invent the policy.
    [Fact]
    public void ATextureWithoutASamplerGetsTheDefault()
    {
        WithDocument("scratch_gltf_samplers.gltf", model =>
        {
            Assert.Equal(2, model.Textures.Length);
            ModelTexture noSampler = model.Textures[0];
            ModelTexture clamped = model.Textures[1];

            Assert.Equal(0, clamped.SamplerIndex); // the one the document declared
            Assert.Equal(TextureWrap.ClampToEdge, model.Samplers[0].WrapS);
            Assert.Equal(TextureWrap.MirroredRepeat, model.Samplers[0].WrapT);
            Assert.Equal(TextureMagFilter.Nearest, model.Samplers[0].MagFilter);

            Assert.True(noSampler.SamplerIndex >= 0, "and one was invented for the other");
            Assert.Equal(TextureWrap.Repeat, model.Samplers[noSampler.SamplerIndex].WrapS);
            Assert.Equal(TextureWrap.Repeat, model.Samplers[noSampler.SamplerIndex].WrapT);
        });
    }

    /// An image the loader cannot find leaves the texture without pixels rather than failing the
    /// whole load: a model with a missing texture is still a usable model.
    [Fact]
    public void AMissingImageDoesNotFailTheLoad()
    {
        WithDocument("scratch_gltf_missingimage.gltf", model =>
        {
            ModelTexture texture = model.Textures[0];
            Assert.Equal("missing-on-purpose.png", texture.Uri);
            Assert.False(texture.HasEmbeddedData);
            Assert.Equal(TexturePixelFormat.Unknown, texture.PixelFormat);
        });
    }

    [Fact]
    public void AnimationChannelsAndDurationAreRead()
    {
        WithDocument("scratch_gltf_animation.gltf", model =>
        {
            Assert.Equal(1, model.Animations.Length);
            ModelAnimation animation = model.Animations[0];
            Assert.Equal("bob", animation.Name);
            Assert.Equal(1, animation.ChannelCount);
            Assert.True(Near(animation.Duration, 1.5f), "the last keyframe time");

            AnimationChannel channel = animation.Channels[0];
            Assert.Equal(AnimationPath.Translation, channel.Path);
            Assert.Equal(AnimationInterpolation.Step, channel.Interpolation);
            Assert.Equal(FindBone(model, "viaTrs")!.Index, channel.TargetBone);
            Assert.Equal(2, channel.KeyframeCount);

            Assert.True(Near(channel.Keyframes[0].Time, 0.0f));
            Assert.True(Near(channel.Keyframes[1].Time, 1.5f));
            Assert.True(Near(channel.Keyframes[1].Value.Y, 5.0f));
            Assert.True(Near(channel.Keyframes[1].Value.W, 0.0f),
                "a translation leaves the fourth component alone");

            // Stepped, so a time between keys holds the earlier value rather than blending.
            Assert.True(Near(channel.Sample(0.75f).Y, 0.0f));
        });
    }

    /// Y up by specification, so it is set rather than guessed at.
    [Fact]
    public void TheUpAxisIsSetFromTheSpecification()
    {
        WithDocument("scratch_gltf_upaxis.gltf",
            model => Assert.Equal(CoordinateAxis.PositiveY, model.OriginalUpAxis));
    }

    /// Loading twice through one loader has to free the first document, and must not leave the
    /// second reading through freed accessors.
    [Fact]
    public void ALoaderCanBeReused()
    {
        string path = "scratch_gltf_reuse.gltf";
        File.WriteAllText(path, Document);
        try
        {
            using GltfLoader loader = new GltfLoader();

            Diligent.Models.Model first = new Diligent.Models.Model();
            Assert.Equal(ModelLoadResult.Ok, loader.Load(path, first));
            Diligent.Models.Model second = new Diligent.Models.Model();
            Assert.Equal(ModelLoadResult.Ok, loader.Load(path, second));

            Assert.Equal(first.Bones.Length, second.Bones.Length);
            Assert.True(Near(FindBone(second, "viaMatrix")!.Translation.X, 10.0f));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
