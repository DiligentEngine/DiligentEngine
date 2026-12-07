using System.Collections.Generic;
using System.IO;
using Diligent.Models;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Model.FBX.Tests;

/// The material mapping, through OBJ's material library.
///
/// An OBJ material is the legacy non-PBR kind, which is the branch that maps a Lambert or Phong
/// material onto the PBR fields. The PBR branch needs a real FBX to reach and is not covered here;
/// nor is skinning or animation, which OBJ cannot express at all.
public sealed class FbxMaterialTests
{
    private const string TwoMaterials = """
        o shapes
        v 0 0 0
        v 1 0 0
        v 0 1 0
        v 2 0 0
        v 3 0 0
        v 2 1 0
        usemtl red
        f 1 2 3
        usemtl blue
        f 4 5 6
        """;

    private const string MaterialLibrary = """
        newmtl red
        Kd 0.8 0.1 0.1

        newmtl blue
        Kd 0.1 0.1 0.8
        """;

    private static bool Near(float a, float b, float tolerance = 0.01f) => Abs(a - b) <= tolerance;

    private static Diligent.Models.Model LoadObj(ObjFixture fixture)
    {
        Diligent.Models.Model model = new Diligent.Models.Model();
        using FbxLoader loader = new FbxLoader();
        Assert.Equal(ModelLoadResult.Ok, loader.Load(fixture.Path, model));
        return model;
    }

    private static Diligent.Models.Model LoadDocument(string path, string document)
    {
        File.WriteAllText(path, document);
        try
        {
            Diligent.Models.Model model = new Diligent.Models.Model();
            using FbxLoader loader = new FbxLoader();
            Assert.Equal(ModelLoadResult.Ok, loader.Load(path, model));
            return model;
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// Two materials means two parts, each naming its own, so the mesh can be drawn in two calls.
    [Fact]
    public void MaterialsBecomePartsThatNameThem()
    {
        using ObjFixture fixture = new ObjFixture("mats", TwoMaterials, MaterialLibrary);
        Diligent.Models.Model model = LoadObj(fixture);

        Assert.Equal(2, model.Materials.Length);
        ModelMesh mesh = model.Meshes[0];
        Assert.Equal(2, mesh.Parts.Length);

        // Each part names a real material, and the two are different ones.
        List<int> seen = [];
        foreach (ModelMeshPart part in mesh.Parts)
        {
            Assert.True(part.MaterialIndex >= 0, "a part with a material must name it");
            Assert.True(part.MaterialIndex < model.Materials.Length);
            Assert.DoesNotContain(part.MaterialIndex, seen);
            seen.Add(part.MaterialIndex);
            Assert.Equal(3, part.IndexCount); // a triangle each
        }

        // The parts partition the index buffer: together they cover it exactly once.
        int covered = 0;
        foreach (ModelMeshPart part in mesh.Parts)
        {
            covered += part.IndexCount;
        }

        Assert.Equal(mesh.IndexCount, covered);
    }

    /// A diffuse colour becomes the base colour factor, and an old material gets PBR defaults that
    /// do not turn it into a mirror.
    [Fact]
    public void ALegacyMaterialMapsOntoThePbrFields()
    {
        using ObjFixture fixture = new ObjFixture("legacy", TwoMaterials, MaterialLibrary);
        Diligent.Models.Model model = LoadObj(fixture);

        bool sawRed = false;
        bool sawBlue = false;
        foreach (ModelMaterial material in model.Materials)
        {
            Diligent.Core.Float4 c = material.BaseColorFactor;

            // The file's scene linear 0.8 and 0.1, encoded to the sRGB colours they are.
            if (Near(c.X, LinearToSrgb(0.8f)) && Near(c.Y, LinearToSrgb(0.1f)))
            {
                sawRed = true;
            }

            if (Near(c.Z, LinearToSrgb(0.8f)) && Near(c.X, LinearToSrgb(0.1f)))
            {
                sawBlue = true;
            }

            Assert.True(Near(material.MetallicFactor, 0.0f),
                "a material from before PBR is not metal");
            Assert.True(material.RoughnessFactor > 0.5f, "and it is not a mirror either");
            Assert.True(Near(c.W, 1.0f), "opaque");
            Assert.Equal(AlphaMode.Opaque, material.AlphaMode);
        }

        Assert.True(sawRed && sawBlue, "both diffuse colours came through");
    }

    /// A mesh with no material at all is ONE part with no material index, rather than no parts: the
    /// geometry still has to be drawn.
    [Fact]
    public void AMeshWithNoMaterialIsStillOnePart()
    {
        const string Plain = """
            o plain
            v 0 0 0
            v 1 0 0
            v 0 1 0
            f 1 2 3
            """;
        using ObjFixture fixture = new ObjFixture("nomat", Plain);
        Diligent.Models.Model model = LoadObj(fixture);

        ModelMesh mesh = model.Meshes[0];
        Assert.Equal(1, mesh.Parts.Length);
        Assert.Equal(3, mesh.Parts[0].IndexCount);
        Assert.Equal(0, mesh.Parts[0].IndexStart);
    }

    /// An OBJ naming a material library that is not there still LOADS. Refusing the whole model
    /// over an absent sidecar would reject files that render perfectly well, only untextured, and
    /// that is the caller's decision rather than the loader's.
    [Fact]
    public void AnAbsentMaterialLibraryIsNotAnError()
    {
        // The mtllib line is written, the .mtl is not: the loader goes looking and misses.
        using ObjFixture fixture = new ObjFixture("nolib", TwoMaterials, MaterialLibrary, false);
        Diligent.Models.Model model = new Diligent.Models.Model();
        using FbxLoader loader = new FbxLoader();

        Assert.Equal(ModelLoadResult.Ok, loader.Load(fixture.Path, model));
        Assert.Equal(1, model.Meshes.Length); // and the geometry still arrived
        Assert.Equal(6, model.Meshes[0].IndexCount); // both triangles
    }

    /// A material colour is the DCC's scene linear value in the file; read, it is the authored
    /// sRGB colour: linear 0.2140 is sRGB 0.5.
    [Fact]
    public void AMaterialColourReadsAsAuthoredSrgb()
    {
        using ObjFixture fixture = new ObjFixture("grey",
            "o quad\nv 0 0 0\nv 1 0 0\nv 0 1 0\nusemtl grey\nf 1 2 3\n",
            "newmtl grey\nKd 0.2140 0.2140 0.2140\n");
        Diligent.Models.Model model = LoadObj(fixture);

        Assert.True(model.Materials.Length >= 1);
        Diligent.Core.Float4 grey = model.Materials[0].BaseColorFactor;
        Assert.True(Near(grey.X, 0.5f, 0.002f) && Near(grey.Y, 0.5f, 0.002f),
            $"{grey.X}, {grey.Y}");
    }

    /// Blender writes DiffuseFactor 0.8 beside a legacy material's colour, and the same model's
    /// glTF carries the colour alone: the factor is ignored, so linear 0.2140 reads as sRGB 0.5
    /// whatever it says.
    [Fact]
    public void ALegacyMaterialsColourIgnoresItsDiffuseFactor()
    {
        Diligent.Models.Model model = LoadDocument("scratch_fbx_factor.fbx", """
            ; FBX 7.4.0 project file
            FBXHeaderExtension:  {
                FBXHeaderVersion: 1003
                FBXVersion: 7400
            }
            Objects:  {
                Material: 1000, "Material::Grey", "" {
                    Version: 102
                    ShadingModel: "phong"
                    Properties70:  {
                        P: "DiffuseColor", "Color", "", "A",0.2140,0.2140,0.2140
                        P: "DiffuseFactor", "Number", "", "A",0.8
                    }
                }
            }
            Connections:  {
            }
            """);

        Assert.True(model.Materials.Length >= 1);
        Assert.True(Near(model.Materials[0].BaseColorFactor.X, 0.5f, 0.002f),
            $"{model.Materials[0].BaseColorFactor.X}");
    }

    /// Imported as authored: an FBX Phong material keeps its highlight (its specular colour times
    /// its factor, as sRGB, and its exponent), a Lambert one has none; both are told apart from
    /// PBR by the shading model the file names.
    [Fact]
    public void APhongMaterialKeepsItsHighlightALambertOneIsDiffuseAlone()
    {
        Diligent.Models.Model model = LoadDocument("scratch_fbx_phong.fbx", """
            ; FBX 7.4.0 project file
            FBXHeaderExtension:  {
                FBXHeaderVersion: 1003
                FBXVersion: 7400
            }
            Objects:  {
                Material: 1000, "Material::Shiny", "" {
                    Version: 102
                    ShadingModel: "phong"
                    Properties70:  {
                        P: "DiffuseColor", "Color", "", "A",1,1,1
                        P: "SpecularColor", "Color", "", "A",0.2140,0.2140,0.2140
                        P: "SpecularFactor", "Number", "", "A",1
                        P: "ShininessExponent", "Number", "", "A",32
                    }
                }
                Material: 1001, "Material::Matte", "" {
                    Version: 102
                    ShadingModel: "lambert"
                    Properties70:  {
                        P: "DiffuseColor", "Color", "", "A",0.2140,0.2140,0.2140
                    }
                }
            }
            Connections:  {
            }
            """);

        ModelMaterial? shiny = null;
        ModelMaterial? matte = null;
        foreach (ModelMaterial material in model.Materials)
        {
            if (material.Name == "Shiny")
            {
                shiny = material;
            }

            if (material.Name == "Matte")
            {
                matte = material;
            }
        }

        Assert.NotNull(shiny);
        Assert.NotNull(matte);
        Assert.Equal(ShadingModel.Phong, shiny.Shading);

        // Linear 0.2140 is sRGB 0.5.
        Assert.True(Near(shiny.SpecularColor.X, 0.5f, 0.002f), $"{shiny.SpecularColor.X}");
        Assert.True(Near(shiny.Shininess, 32.0f));
        Assert.Equal(ShadingModel.Lambert, matte.Shading);
        Assert.Equal(0.0f, matte.SpecularColor.X);
        Assert.True(Near(matte.BaseColorFactor.X, 0.5f, 0.002f));
    }

    [Fact]
    public void AClassicMtlIsPhongOneWithPbrKeysStaysPbr()
    {
        {
            using ObjFixture fixture = new ObjFixture("classic", TwoMaterials,
                "newmtl red\nKd 1 0 0\nKs 0.2140 0.2140 0.2140\nNs 50\n");
            Diligent.Models.Model model = LoadObj(fixture);
            Assert.True(model.Materials.Length >= 1);
            ModelMaterial red = model.Materials[0];
            Assert.Equal(ShadingModel.Phong, red.Shading);
            Assert.True(Near(red.SpecularColor.X, 0.5f, 0.002f), $"{red.SpecularColor.X}");
            Assert.True(Near(red.Shininess, 50.0f));
        }

        {
            using ObjFixture fixture = new ObjFixture("pbrmtl", TwoMaterials,
                "newmtl red\nKd 1 0 0\nPr 0.4\nPm 0.0\n");
            Diligent.Models.Model model = LoadObj(fixture);
            Assert.True(model.Materials.Length >= 1);
            Assert.Equal(ShadingModel.Pbr, model.Materials[0].Shading);
        }
    }

    [Fact]
    public void BlendersExportStaysPbrThoughItNamesEveryMaterialPhong()
    {
        Diligent.Models.Model model = LoadDocument("scratch_fbx_blender.fbx", """
            ; FBX 7.4.0 project file
            FBXHeaderExtension:  {
                FBXHeaderVersion: 1003
                FBXVersion: 7400
                Creator: "Blender (stable FBX IO) - 4.2.0 - 5.12.3"
            }
            Creator: "Blender (stable FBX IO) - 4.2.0 - 5.12.3"
            Objects:  {
                Material: 1000, "Material::Painted", "" {
                    Version: 102
                    ShadingModel: "Phong"
                    Properties70:  {
                        P: "DiffuseColor", "Color", "", "A",0.8,0.8,0.8
                        P: "SpecularColor", "Color", "", "A",0.8,0.8,0.8
                        P: "ShininessExponent", "Number", "", "A",25
                    }
                }
            }
            Connections:  {
            }
            """);

        Assert.True(model.Materials.Length >= 1);
        Assert.Equal(ShadingModel.Pbr, model.Materials[0].Shading);
    }
}
