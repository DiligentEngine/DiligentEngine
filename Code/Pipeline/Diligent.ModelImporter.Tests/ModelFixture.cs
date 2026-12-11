using Diligent.Core;
using Diligent.Models;

namespace Diligent.ModelImporter.Tests;

/// Whole models built by hand, standing in for the files an import is dropped.
///
/// Built rather than loaded because the importer takes a PREPARED model in its two phase path
/// anyway: the fan out reads a loaded model, never a file, so a fixture that states its own contents
/// measures exactly what the fan out does with them.
internal static class ModelFixture
{
    /// A skinned character with a static prop beside it: two textures, one material, two meshes, a
    /// skin, a clip and a node per mesh.
    ///
    /// Everything one import can produce, in one model, so a case can assert what landed and what
    /// did not without a different fixture per question.
    public static void Character(Models.Model model)
    {
        model.Name = "character";

        // The first image's authored name DISAGREES with its file, which is the shape a well known
        // texture library ships and the reason naming prefers the file stem.
        _ = model.AddTexture(MeshFixture.Gray(180, "authored_name_lies", "textures/Texture.png"));
        _ = model.AddTexture(MeshFixture.Gray(90, "Occlusion"));

        ModelMaterial material = new ModelMaterial
        {
            Name = "Skin",
            BaseColorTextureIndex = 0,
            OcclusionTextureIndex = 1,
            BaseColorFactor = new Float4(1, 1, 1, 1),
        };
        _ = model.AddMaterial(material);

        ModelMesh body = MeshFixture.SkinnedTriangle("Body", 0.0f, 1);
        body.AddPart(new ModelMeshPart(0, 3, 0));
        _ = model.AddMesh(body);

        ModelMesh prop = MeshFixture.Row("Prop", 10.0f, 3, [0, 1, 2]);
        prop.AddPart(new ModelMeshPart(0, 3, 0));
        _ = model.AddMesh(prop);

        ModelBone root = new ModelBone
        {
            Name = "Root",
        };
        _ = model.AddBone(root);

        ModelBone joint = new ModelBone
        {
            Name = "Joint",
            ParentIndex = 0,
        };
        _ = model.AddBone(joint);

        ModelBone bodyNode = new ModelBone
        {
            Name = "BodyNode",
            ParentIndex = 0,
            MeshIndex = 0,
        };
        _ = model.AddBone(bodyNode);

        ModelBone propNode = new ModelBone
        {
            Name = "PropNode",
            ParentIndex = 0,
            MeshIndex = 1,
        };
        _ = model.AddBone(propNode);

        ModelSkin skin = new ModelSkin
        {
            Name = "Armature",
        };
        skin.AddJoint(0, Float4x4.Identity());
        skin.AddJoint(1, Float4x4.Identity());
        _ = model.AddSkin(skin);

        ModelAnimation animation = new ModelAnimation
        {
            Name = "Idle",
        };
        AnimationChannel channel = new AnimationChannel
        {
            TargetBone = 1,
            Path = AnimationPath.Translation,
        };
        channel.AddKeyframe(0.0f, new Float4(0, 0, 0, 0));
        channel.AddKeyframe(1.0f, new Float4(0, 1, 0, 0));
        animation.AddChannel(channel);
        animation.CalculateDuration();
        _ = model.AddAnimation(animation);

        model.CalculateBounds();
    }

    /// Two meshes where the LEVEL comes FIRST and the base second, which is the order that once
    /// shifted every manifest slot after it.
    public static void LevelBeforeBase(Models.Model model)
    {
        ModelMesh level = MeshFixture.Row("Part_LOD1", 0.0f, 3, [0, 1, 2]);
        level.AddPart(new ModelMeshPart(0, 3, 0));
        _ = model.AddMesh(level);

        ModelMesh @base = MeshFixture.Row("Part", 0.0f, 3, [0, 1, 2]);
        @base.AddPart(new ModelMeshPart(0, 3, 0));
        _ = model.AddMesh(@base);

        ModelBone node = new ModelBone
        {
            Name = "PartNode",

            // The BASE, by MODEL index.
            MeshIndex = 1,
        };
        _ = model.AddBone(node);

        model.CalculateBounds();
    }
}
