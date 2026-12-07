using System;
using System.IO;
using Diligent.Models;

namespace Diligent.Model.GLTF.Tests;

/// The glTF documents the cases are run against.
///
/// Taken from the Beef VERBATIM, so a difference in behaviour cannot be a difference in the
/// fixture. A C# raw string literal carries the JSON with its quotes unchanged, as the Beef's
/// `"""` literal did.
internal static class GltfFixtures
{
    /// One document exercised from several angles: node transforms in both spellings, several
    /// primitives merged into one mesh, a primitive with no indices, missing attributes filled
    /// with defaults, sampler defaulting, and animation channels.
    ///
    /// The buffer is a base64 data URI, so the whole fixture is this one file and no binary sits
    /// beside it going stale.
    ///
    /// glTF is column major for column vectors; the engine is row major for row vectors. The two
    /// nodes below describe the SAME transform, one as a matrix and one as a TRS triple, so any
    /// convention slip makes them disagree.
    public const string Document = """
{"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0,1,2]}],"buffers":[{"byteLength":144,"uri":"data:application/octet-stream;base64,AAAAAAAAAAAAAAAAAACAPwAAAAAAAAAAAAAAAAAAgD8AAAAAAAABAAIAAAAAAABAAAAAAAAAAAAAAEBAAAAAAAAAAAAAAABAAACAPwAAAAAAAAEAAgAAAAAAAAAAAMA/AAAAAAAAAAAAAAAAAAAAAAAAoEAAAAAAAAAAAAAAAAAAAIA/AAAAAAAAAAAAAIA/"}],"bufferViews":[{"buffer":0,"byteOffset":0,"byteLength":36},{"buffer":0,"byteOffset":36,"byteLength":6},{"buffer":0,"byteOffset":44,"byteLength":36},{"buffer":0,"byteOffset":80,"byteLength":6},{"buffer":0,"byteOffset":88,"byteLength":8},{"buffer":0,"byteOffset":96,"byteLength":24},{"buffer":0,"byteOffset":120,"byteLength":24}],"accessors":[{"bufferView":0,"componentType":5126,"count":3,"type":"VEC3","min":[0,0,0],"max":[1,1,0]},{"bufferView":1,"componentType":5123,"count":3,"type":"SCALAR"},{"bufferView":2,"componentType":5126,"count":3,"type":"VEC3","min":[2,0,0],"max":[3,1,0]},{"bufferView":3,"componentType":5123,"count":3,"type":"SCALAR"},{"bufferView":4,"componentType":5126,"count":2,"type":"SCALAR","min":[0.0],"max":[1.5]},{"bufferView":5,"componentType":5126,"count":2,"type":"VEC3","min":[0,0,0],"max":[0,5,0]},{"bufferView":6,"componentType":5126,"count":3,"type":"VEC2","min":[0,0],"max":[1,1]}],"materials":[{"name":"cutout","alphaMode":"MASK","alphaCutoff":0.25,"doubleSided":true,"pbrMetallicRoughness":{"baseColorFactor":[0.5,0.25,0.125,1.0],"metallicFactor":0.75,"roughnessFactor":0.4,"baseColorTexture":{"index":0}},"emissiveFactor":[1.0,0.5,0.0],"normalTexture":{"index":1,"scale":0.5},"occlusionTexture":{"index":1,"strength":0.25}},{"name":"plain"}],"images":[{"uri":"missing-on-purpose.png"}],"samplers":[{"wrapS":33071,"wrapT":33648,"minFilter":9728,"magFilter":9728}],"textures":[{"name":"noSampler","source":0},{"name":"clamped","source":0,"sampler":0}],"meshes":[{"name":"merged","primitives":[{"attributes":{"POSITION":0},"indices":1,"material":0},{"attributes":{"POSITION":2},"indices":3,"material":1}]},{"name":"nonIndexed","primitives":[{"attributes":{"POSITION":0}}]},{"name":"textured","primitives":[{"attributes":{"POSITION":0,"TEXCOORD_0":6},"indices":1}]}],"nodes":[{"name":"viaMatrix","matrix":[2,0,0,0,0,2,0,0,0,0,2,0,10,0,0,1]},{"name":"viaTrs","translation":[10,0,0],"scale":[2,2,2]},{"name":"mergedNode","mesh":0,"children":[3]},{"name":"nonIndexedNode","mesh":1}],"animations":[{"name":"bob","channels":[{"sampler":0,"target":{"node":1,"path":"translation"}}],"samplers":[{"input":4,"output":5,"interpolation":"STEP"}]}]}
""";

    /// The wide index fixture's document, whose buffer is a real file beside it.
    public const string WideDocument = """
{"asset":{"version":"2.0"},"buffers":[{"byteLength":132072,"uri":"scratch_gltf_wide.bin"}],"bufferViews":[{"buffer":0,"byteOffset":0,"byteLength":36},{"buffer":0,"byteOffset":36,"byteLength":36},{"buffer":0,"byteOffset":72,"byteLength":66000},{"buffer":0,"byteOffset":66072,"byteLength":66000}],"accessors":[{"bufferView":0,"componentType":5126,"count":3,"type":"VEC3"},{"bufferView":1,"componentType":5126,"count":3,"type":"VEC3"},{"bufferView":2,"componentType":5123,"count":33000,"type":"SCALAR"},{"bufferView":3,"componentType":5123,"count":33000,"type":"SCALAR"}],"meshes":[{"name":"wide","primitives":[{"attributes":{"POSITION":0},"indices":2},{"attributes":{"POSITION":1},"indices":3}]}],"nodes":[{"name":"wideNode","mesh":0}],"scenes":[{"nodes":[0]}],"scene":0}
""";

    public static bool Near(float a, float b, float tolerance = 0.001f)
        => System.Math.Abs(a - b) <= tolerance;

    public static ModelBone? FindBone(Diligent.Models.Model model, string name)
    {
        foreach (ModelBone bone in model.Bones)
        {
            if (bone.Name == name)
            {
                return bone;
            }
        }

        return null;
    }

    public static ModelMesh? FindMesh(Diligent.Models.Model model, string name)
    {
        foreach (ModelMesh mesh in model.Meshes)
        {
            if (mesh.Name == name)
            {
                return mesh;
            }
        }

        return null;
    }

    /// Writes the fixture, runs the body, and cleans up afterwards whatever happens.
    ///
    /// The Beef needed a BRACED defer here, because `defer a.B().C()` evaluates a.B() at once; a
    /// C# try/finally has no such trap.
    public static void WithDocument(string name, Action<Diligent.Models.Model> body)
    {
        File.WriteAllText(name, Document);
        try
        {
            Diligent.Models.Model model = new Diligent.Models.Model();
            using GltfLoader loader = new GltfLoader();
            Xunit.Assert.Equal(ModelLoadResult.Ok, loader.Load(name, model));
            body(model);
        }
        finally
        {
            File.Delete(name);
        }
    }
}
