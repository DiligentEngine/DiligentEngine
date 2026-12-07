using System;
using System.IO;
using Diligent.Models;
using Xunit;

using static Diligent.Core.Math;
using static Diligent.Model.GLTF.Tests.GltfFixtures;

namespace Diligent.Model.GLTF.Tests;

/// The material extensions, each with its own small document: colour factors read as authored
/// sRGB, unlit, transmission, and the cubic spline keyframe layout.
///
/// The Beef kept these in GltfLoaderTests beside the shared fixture; they are split out here
/// because each writes a document of its own rather than using that one.
public sealed class GltfMaterialExtensionTests
{
    /// Loads one inline document and hands back the model.
    private static Diligent.Models.Model Load(string path, string document)
    {
        File.WriteAllText(path, document);
        try
        {
            Diligent.Models.Model model = new Diligent.Models.Model();
            using GltfLoader loader = new GltfLoader();
            ModelLoadResult result = loader.Load(path, model);
            Assert.Equal(ModelLoadResult.Ok, result);
            return model;
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// glTF's colour factors are linear by its specification; read, they are the engine's authored
    /// sRGB colours: a baseColorFactor of 0.2140 is sRGB 0.5, and the emissive strength extension
    /// is the emissive intensity.
    [Fact]
    public void ColourFactorsAreReadAsAuthoredSrgbColours()
    {
        Diligent.Models.Model model = Load("scratch_gltf_colour_factors.gltf", """
            {
              "asset": {"version": "2.0"},
              "extensionsUsed": ["KHR_materials_emissive_strength"],
              "materials": [{
                "name": "grey",
                "pbrMetallicRoughness": {"baseColorFactor": [0.2140, 0.2140, 1.0, 0.5]},
                "emissiveFactor": [1.0, 0.2140, 0.0],
                "extensions": {"KHR_materials_emissive_strength": {"emissiveStrength": 4.0}}
              }]
            }
            """);

        Assert.Equal(1, model.Materials.Length);
        ModelMaterial material = model.Materials[0];
        Assert.True(Abs(material.BaseColorFactor.X - 0.5f) < 0.002f);
        Assert.True(Near(material.BaseColorFactor.Z, 1.0f));
        Assert.True(Near(material.BaseColorFactor.W, 0.5f), "alpha is coverage, as stored");
        Assert.True(Near(material.EmissiveFactor.X, 1.0f));
        Assert.True(Abs(material.EmissiveFactor.Y - 0.5f) < 0.002f);
        Assert.True(Near(material.EmissiveIntensity, 4.0f));
    }

    /// KHR_materials_unlit: the material comes in on the built-in Unlit, its colour read from the
    /// metallic-roughness block as the extension says; a material without it is PBR.
    [Fact]
    public void AMaterialWithKhrMaterialsUnlitIsUnlitOneWithoutIsPbr()
    {
        Diligent.Models.Model model = Load("scratch_gltf_unlit.gltf", """
            {
              "asset": {"version": "2.0"},
              "extensionsUsed": ["KHR_materials_unlit"],
              "materials": [
                {"name": "flat", "pbrMetallicRoughness": {"baseColorFactor": [0.2140, 0.2140, 0.2140, 1.0]},
                 "extensions": {"KHR_materials_unlit": {}}},
                {"name": "lit", "pbrMetallicRoughness": {"baseColorFactor": [1.0, 1.0, 1.0, 1.0]}}
              ]
            }
            """);

        Assert.Equal(2, model.Materials.Length);
        Assert.Equal(ShadingModel.Unlit, model.Materials[0].Shading);
        Assert.True(Near(model.Materials[0].BaseColorFactor.X, 0.5f, 0.002f),
            $"{model.Materials[0].BaseColorFactor.X}");
        Assert.Equal(ShadingModel.Pbr, model.Materials[1].Shading);
    }

    /// KHR_materials_transmission: its factor is read (glass); a material without it transmits
    /// nothing.
    [Fact]
    public void KhrMaterialsTransmissionsFactorIsReadAMaterialWithoutItTransmitsNothing()
    {
        Diligent.Models.Model model = Load("scratch_gltf_transmission.gltf", """
            {
              "asset": {"version": "2.0"},
              "extensionsUsed": ["KHR_materials_transmission"],
              "materials": [
                {"name": "glass", "pbrMetallicRoughness": {"baseColorFactor": [1.0, 1.0, 1.0, 1.0]},
                 "extensions": {"KHR_materials_transmission": {"transmissionFactor": 0.8}}},
                {"name": "brick", "pbrMetallicRoughness": {"baseColorFactor": [1.0, 1.0, 1.0, 1.0]}}
              ]
            }
            """);

        Assert.Equal(2, model.Materials.Length);
        Assert.True(Near(model.Materials[0].Transmission, 0.8f),
            $"{model.Materials[0].Transmission}");
        Assert.Equal(0.0f, model.Materials[1].Transmission);
    }

    /// A cubic sampler stores in-tangent, value, out-tangent for each key; reading element k took
    /// key 0's value from its in-tangent and key 1's from key 0's out-tangent, and the tangents
    /// were dropped. One translation channel, two keys: values (1,2,3) and (7,8,9), key 0 leaving
    /// along (4,0,0), key 1 arriving along (0,5,0).
    [Fact]
    public void ACubicSplineKeyReadsItsValueAndKeepsItsTangents()
    {
        Diligent.Models.Model model = Load("scratch_gltf_cubic.gltf", """
            {
              "asset": {"version": "2.0"},
              "buffers": [{"byteLength": 80, "uri": "data:application/octet-stream;base64,AAAAAAAAgD8AAAAAAAAAAAAAAAAAAIA/AAAAQAAAQEAAAIBAAAAAAAAAAAAAAAAAAACgQAAAAAAAAOBAAAAAQQAAEEEAAAAAAAAAAAAAAAA="}],
              "bufferViews": [{"buffer": 0, "byteOffset": 0, "byteLength": 8},
                              {"buffer": 0, "byteOffset": 8, "byteLength": 72}],
              "accessors": [{"bufferView": 0, "componentType": 5126, "count": 2, "type": "SCALAR", "min": [0], "max": [1]},
                            {"bufferView": 1, "componentType": 5126, "count": 6, "type": "VEC3"}],
              "nodes": [{"name": "mover"}],
              "scenes": [{"nodes": [0]}],
              "scene": 0,
              "animations": [{"name": "Swing",
                              "samplers": [{"input": 0, "output": 1, "interpolation": "CUBICSPLINE"}],
                              "channels": [{"sampler": 0, "target": {"node": 0, "path": "translation"}}]}]
            }
            """);

        Assert.Equal(1, model.Animations.Length);
        ModelAnimation animation = model.Animations[0];
        Assert.Equal(1, animation.ChannelCount);
        AnimationChannel channel = animation.Channels[0];
        Assert.Equal(AnimationInterpolation.CubicSpline, channel.Interpolation);

        ReadOnlySpan<AnimationKeyframe> keys = channel.Keyframes;
        Assert.Equal(2, keys.Length);
        Assert.True(Near(keys[0].Value.X, 1.0f) && Near(keys[0].Value.Z, 3.0f),
            $"key 0 value {keys[0].Value.X}");
        Assert.True(Near(keys[0].OutTangent.X, 4.0f), "key 0's out-tangent");
        Assert.True(Near(keys[1].Value.X, 7.0f), $"key 1 value {keys[1].Value.X}");
        Assert.True(Near(keys[1].InTangent.Y, 5.0f), "key 1's in-tangent");

        // The curve leaves key 0 at its tangent's slope: a hundredth of a second on, 0.04 along x.
        float early = channel.Sample(0.01f).X;
        Assert.True(Near(early, 1.04f, 0.002f), $"at 0.01 s: {early}");
    }
}
