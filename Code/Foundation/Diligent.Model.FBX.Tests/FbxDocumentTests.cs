using System.IO;
using Diligent.Models;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Model.FBX.Tests;

/// What OBJ cannot express, driven with small ASCII FBX documents: skeleton bones, a held
/// animation channel, and the opacity rules.
///
/// The Beef kept these in FbxLoaderTests; they are split out here because each writes a document
/// of its own rather than using the shared OBJ fixture.
public sealed class FbxDocumentTests
{
    private static bool Near(float a, float b, float tolerance = 0.001f) => Abs(a - b) <= tolerance;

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

    /// A limb node is a bone of the file's skeleton, an empty (null) node is not: what tells 3ds
    /// Max's Dummy helper bone, animated with the pose, from Blender's armature object.
    [Fact]
    public void ALimbNodeIsASkeletonBoneANullNodeIsNot()
    {
        Diligent.Models.Model model = LoadDocument("scratch_fbx_limb.fbx", """
            ; FBX 7.4.0 project file
            FBXHeaderExtension:  {
                FBXHeaderVersion: 1003
                FBXVersion: 7400
            }
            Objects:  {
                NodeAttribute: 10, "NodeAttribute::Dummy", "LimbNode" {
                    TypeFlags: "Skeleton"
                }
                Model: 1, "Model::Dummy001", "LimbNode" {
                    Version: 232
                }
                NodeAttribute: 11, "NodeAttribute::Armature", "Null" {
                    TypeFlags: "Null"
                }
                Model: 2, "Model::Armature", "Null" {
                    Version: 232
                }
            }
            Connections:  {
                C: "OO",1,0
                C: "OO",10,1
                C: "OO",2,0
                C: "OO",11,2
            }
            """);

        ModelBone? dummy = null;
        ModelBone? armature = null;
        foreach (ModelBone bone in model.Bones)
        {
            if (bone.Name == "Dummy001")
            {
                dummy = bone;
            }

            if (bone.Name == "Armature")
            {
                armature = bone;
            }
        }

        Assert.NotNull(dummy);
        Assert.NotNull(armature);
        Assert.True(dummy.IsSkeletonBone);
        Assert.False(armature.IsSkeletonBone);
    }

    /// A take that holds a bone somewhere other than its default pose for the whole clip (3ds Max
    /// poses a head and leaves it there) keeps that as a channel: skipped as constant, the bone
    /// played its default pose and the head never turned. One held at its default still says
    /// nothing.
    [Fact]
    public void AChannelTheTakeHoldsConstantAwayFromTheDefaultPoseIsKept()
    {
        Diligent.Models.Model model = LoadDocument("scratch_fbx_held.fbx", """
            ; FBX 7.4.0 project file
            FBXHeaderExtension:  {
                FBXHeaderVersion: 1003
                FBXVersion: 7400
            }
            Objects:  {
                NodeAttribute: 10, "NodeAttribute::Head", "LimbNode" {
                    TypeFlags: "Skeleton"
                }
                Model: 1, "Model::Head", "LimbNode" {
                    Version: 232
                }
                NodeAttribute: 11, "NodeAttribute::Tail", "LimbNode" {
                    TypeFlags: "Skeleton"
                }
                Model: 2, "Model::Tail", "LimbNode" {
                    Version: 232
                }
                AnimationStack: 100, "AnimStack::idle", "" {
                    Properties70:  {
                        P: "LocalStop", "KTime", "Time", "",46186158000
                        P: "ReferenceStop", "KTime", "Time", "",46186158000
                    }
                }
                AnimationLayer: 101, "AnimLayer::BaseLayer", "" {
                }
                AnimationCurveNode: 102, "AnimCurveNode::R", "" {
                    Properties70:  {
                        P: "d|X", "Number", "", "A",0
                        P: "d|Y", "Number", "", "A",0
                        P: "d|Z", "Number", "", "A",45
                    }
                }
                AnimationCurveNode: 103, "AnimCurveNode::R", "" {
                    Properties70:  {
                        P: "d|X", "Number", "", "A",0
                        P: "d|Y", "Number", "", "A",0
                        P: "d|Z", "Number", "", "A",0
                    }
                }
            }
            Connections:  {
                C: "OO",1,0
                C: "OO",10,1
                C: "OO",2,0
                C: "OO",11,2
                C: "OO",101,100
                C: "OO",102,101
                C: "OO",103,101
                C: "OP",102,1, "Lcl Rotation"
                C: "OP",103,2, "Lcl Rotation"
            }
            """);

        Assert.Equal(1, model.Animations.Length);
        int head = -1;
        for (int b = 0; b < model.Bones.Length; b++)
        {
            if (model.Bones[b].Name == "Head")
            {
                head = b;
            }
        }

        Assert.True(head >= 0);
        int rotations = 0;
        foreach (AnimationChannel channel in model.Animations[0].Channels)
        {
            if (channel.Path != AnimationPath.Rotation)
            {
                continue;
            }

            rotations++;
            Assert.Equal(head, channel.TargetBone);
            Assert.NotEqual(0, channel.KeyframeCount);
            Assert.True(Abs(channel.Keyframes[0].Value.Z - 0.38268f) < 0.001f,
                "45 degrees about z");
        }

        Assert.Equal(1, rotations);
    }

    /// A classic material's transparency is its opacity, carried by the base colour's alpha (the
    /// blend reads it); it is not glass. A 3ds Max Physical material's transparency is
    /// transmission: glass, which the import draws blended.
    [Fact]
    public void AClassicMaterialsTransparencyIsItsOpacityAPbrShadersTransmissionIsGlass()
    {
        Diligent.Models.Model model = LoadDocument("scratch_fbx_opacity.fbx", """
            ; FBX 7.4.0 project file
            FBXHeaderExtension:  {
                FBXHeaderVersion: 1003
                FBXVersion: 7400
            }
            Objects:  {
                Material: 1000, "Material::Tinted", "" {
                    Version: 102
                    ShadingModel: "phong"
                    Properties70:  {
                        P: "DiffuseColor", "Color", "", "A",1,1,1
                        P: "TransparencyFactor", "Number", "", "A",0.6
                    }
                }
                Material: 1001, "Material::Solid", "" {
                    Version: 102
                    ShadingModel: "lambert"
                    Properties70:  {
                        P: "DiffuseColor", "Color", "", "A",1,1,1
                    }
                }
                Material: 1002, "Material::Glass", "" {
                    Version: 102
                    ShadingModel: "unknown"
                    Properties70:  {
                        P: "3dsMax|ClassIDa", "int", "Integer", "",1030429932
                        P: "3dsMax|ClassIDb", "int", "Integer", "",-559038463
                        P: "3dsMax|Parameters|transparency", "Float", "", "A",0.9
                    }
                }
            }
            Connections:  {
            }
            """);

        ModelMaterial? tinted = null;
        ModelMaterial? solid = null;
        ModelMaterial? glass = null;
        foreach (ModelMaterial material in model.Materials)
        {
            if (material.Name == "Tinted")
            {
                tinted = material;
            }
            else if (material.Name == "Solid")
            {
                solid = material;
            }
            else if (material.Name == "Glass")
            {
                glass = material;
            }
        }

        Assert.NotNull(tinted);
        Assert.NotNull(solid);
        Assert.NotNull(glass);

        Assert.Equal(AlphaMode.Blend, tinted.AlphaMode);
        Assert.True(Near(tinted.BaseColorFactor.W, 0.4f),
            $"{tinted.BaseColorFactor.W}"); // 1 - 0.6
        Assert.Equal(0.0f, tinted.Transmission); // classic transparency is not glass
        Assert.Equal(AlphaMode.Opaque, solid.AlphaMode);
        Assert.True(Near(solid.BaseColorFactor.W, 1.0f));
        Assert.True(Near(glass.Transmission, 0.9f), $"{glass.Transmission}");
        Assert.Equal(AlphaMode.Opaque, glass.AlphaMode);
    }
}
